using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Dashboard;

/// <summary>
/// CLO1A tab > MASTER correlation (read-only). Ang MASTER na file na ipinasa ng clo1a_sync (hal. 12061AP07M1: header + "RES:" na linya, 150 values)
/// ay AUTOMATIC na iniuugnay (sumusunod sa pinakabagong MASTER ng server) sa master standard na naka-upload sa [Saving path]\master_standard (SLIDER NO n = position n; ELG-RESISTANCE).
/// Kung wala pang na-upload na master standard, ang dating reference ng Master preparation (Targeting\reference.json > Clo1aDeltaH) ang gamit, may label.
/// Kapareho ng Master correl ng BMWW: X = Master (reference), Y = Actual (RES), regression (R2, Slope, Intercept), kulay Green / Yellow / Red kada point,
/// at status PASS / WARNING / FAIL ayon sa R2 (kaparehong limit ng MasterConfig: PASS &gt;= 0.99, FAIL &lt; 0.97).
/// Mga value na 0.00 = walang reading (hindi binibilang). Mga value na Max / Min ng header (saturated) at mga spike = Red, hindi kasama sa regression.
/// Walang sinusulat sa server o sa source; binabasa lang ang file (galing sa lokal na kopya ng CLO1A_server_reader.bat, o direkta sa server kung wala pa roon).
/// </summary>
public static class Clo1aMaster
{
    // kapareho ng MasterConfig ng BMWW (PassMin / FailBelow)
    private const double PassMin = 0.99;
    private const double FailBelow = 0.97;
    // Green: hanggang 2 sigma ng residual; Yellow: hanggang 3 sigma; lampas diyan = spike (Red, hindi kasama sa regression)
    private const double GreenSigma = 2;
    private const double SpikeSigma = 3;
    private const int MaxChoices = 60;

    public sealed class Pt
    {
        public int Pos { get; set; }
        public double Master { get; set; }
        public double Actual { get; set; }
        public double Fit { get; set; }
        public double Resid { get; set; }
        public string Level { get; set; } = "";
        public string Note { get; set; } = "";
    }

    private sealed class Result
    {
        public string Machine = "", FileName = "", Path = "", RefLabel = "", RefAxis = "Master (DELTA_H)", Date = "", Error = "";
        public double Max = 2400, Min = 650;
        public int Count, Used, Saturated, Spikes, Missing;
        public double Slope, Intercept, R2, Sigma;
        public bool HasFit;
        public string Status = "";
        public List<Pt> Points = new();
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static Panel? _host;
    private static ComboBox _combo = null!;                // record picker (lalabas lang kapag higit sa isa ang MASTER sa napiling petsa)
    private static DatePicker _date = null!;
    private static ComboBox _shift = null!;
    private static StackPanel _pickPanel = null!;
    private static TextBlock _pickNote = null!;
    private static List<Clo1aPage.Row> _all = new();        // lahat ng MASTER row (pinakabago muna), hindi lang ang unang MaxChoices
    private static string _excelPath = "";                // ang Excel na nagawa / na-update (OPEN FILE / OPEN FOLDER)
    private static string _shiftFilter = "All";             // shift na pinili sa MASTER CORREL (para sa Compare vs previous)
    private static bool _manual;                            // true = ang user ang pumili ng petsa (MASTER CORREL); hindi na susunod sa pinakabago
    private static StackPanel _bar = null!;
    private static TextBlock _info = null!;
    private static WrapPanel _chips = null!;
    private static Border _chartHost = null!;
    private static DataGrid _grid = null!;
    private static Clo1aPage.Row? _shownRow;                // ang MASTER na ipinapakita (para sa REMOVE / RESTORE)
    private static bool _filling;
    private static int _seq;
    private static string _root = "", _server = "", _lastSig = "", _currentPath = "";
    private static bool _lastOk;

    // SRV-03: VIEWER PC (Server path lang, walang CLO1A Saving path) = binabasa ang correlation na nasa Server; walang sariling correlation
    private static bool _viewer;
    private static bool _vBusy;
    private static bool _vLocal;                             // viewer na wala pang correlation sa Server: lokal na MASTER ang ipinapakita (walang sulat)
    private static DateTime _vLastScan = DateTime.MinValue;
    private static string _vSig = "";
    private const int ViewerScanSeconds = 10;
    // CM-3: ang X ng correl ay ang master standard (Excel) sa [Saving path]\master_standard; kada position, null = over-range / walang halaga.
    private sealed class Ref { public List<double?> Values = new(); public string Label = "", Axis = "", Key = "", Error = "", FileName = ""; public bool IsStandard; public DateTime WriteUtc; }
    private static Ref? _ref;

    private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static Brush Res(string key, string fallback) => Application.Current?.TryFindResource(key) as Brush ?? Hex(fallback);

    // ---------- UI ----------

    /// <summary>Idagdag ang MASTER correlation section sa dulo ng CLO1A tab (isang beses).</summary>
    public static void Init(Panel host)
    {
        _host = host;
        // Kapareho ng Master Correl ng BMWW: Date + Shift, tapos MASTER CORREL; kapag higit sa isang record sa araw, pipili ang user (USE THIS RECORD).
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var muted = Res("MutedBrush", "#8B98A8");
        bar.Children.Add(new TextBlock { Text = "Date", Foreground = muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        _date = new DatePicker { Width = 150, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0), SelectedDate = DateTime.Today, DisplayDateEnd = DateTime.Today };
        _date.SelectedDateChanged += (_, _) => HidePicker();
        bar.Children.Add(_date);
        bar.Children.Add(new TextBlock { Text = "Shift", Foreground = muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        _shift = new ComboBox { Width = 120, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        _shift.Items.Add(new ComboBoxItem { Content = "All shifts", Tag = "All" });
        _shift.Items.Add(new ComboBoxItem { Content = "Morning", Tag = "Morning" });
        _shift.Items.Add(new ComboBoxItem { Content = "Night", Tag = "Night" });
        _shift.SelectedIndex = 0;
        _shift.SelectionChanged += (_, _) => HidePicker();
        bar.Children.Add(_shift);
        var go = Btn("MASTER CORREL", (_, _) => CorrelClick());
        if (Application.Current?.TryFindResource("PrimaryButton") is Style ps) go.Style = ps;
        go.MinWidth = 140;
        bar.Children.Add(go);
        bar.Children.Add(Btn("OPEN FILE", (_, _) => OpenPath(false)));
        bar.Children.Add(Btn("OPEN FOLDER", (_, _) => OpenPath(true)));
        bar.Visibility = Visibility.Collapsed;               // lalabas lang kapag may MASTER file
        _bar = bar;
        host.Children.Add(bar);

        _pickNote = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        _combo = new ComboBox { MinWidth = 440, Margin = new Thickness(0, 8, 12, 0), VerticalContentAlignment = VerticalAlignment.Center };
        var use = Btn("USE THIS RECORD", (_, _) =>
        {
            if (_combo.SelectedItem is ComboBoxItem { Tag: Clo1aPage.Row row }) { _manual = true; _ = ShowAsync(row); }
            else if (_combo.SelectedItem is ComboBoxItem { Tag: Clo1aServerCorrel.Entry en }) { _manual = true; _ = ShowServerAsync(en); }      // SRV-03: viewer
        });
        if (Application.Current?.TryFindResource("PrimaryButton") is Style ps2) use.Style = ps2;
        use.Margin = new Thickness(0, 8, 0, 0);
        var pickRow = new StackPanel { Orientation = Orientation.Horizontal };
        pickRow.Children.Add(_combo);
        pickRow.Children.Add(use);
        _pickPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        _pickPanel.Children.Add(_pickNote);
        _pickPanel.Children.Add(pickRow);
        host.Children.Add(_pickPanel);

        _info = new TextBlock { Margin = new Thickness(2, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
        host.Children.Add(_info);

        _chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        host.Children.Add(_chips);

        _chartHost = new Border { HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 760, Margin = new Thickness(0, 0, 0, 10) };
        host.Children.Add(_chartHost);

        var edit = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        edit.Children.Add(Btn("REMOVE SELECTED", (_, _) => SetRemoved(true)));
        edit.Children.Add(Btn("RESTORE SELECTED", (_, _) => SetRemoved(false)));
        host.Children.Add(edit);

        _grid = BuildGrid();
        host.Children.Add(_grid);
    }

    private static Button Btn(string text, RoutedEventHandler click)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 5, 14, 5) };
        if (Application.Current?.TryFindResource("GhostButton") is Style st) b.Style = st;
        b.Click += click;
        return b;
    }

    private static DataGrid BuildGrid()
    {
        var g = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        void Col(string header, string path, double minWidth, string? fmt = null)
        {
            var b = new System.Windows.Data.Binding(path);
            if (fmt != null) b.StringFormat = fmt;
            g.Columns.Add(new DataGridTextColumn { Header = header, Binding = b, MinWidth = minWidth, Width = DataGridLength.Auto });
        }
        Col("POS", nameof(Pt.Pos), 60);
        Col("MASTER (DELTA_H)", nameof(Pt.Master), 140, "0.###");
        Col("ACTUAL (RES)", nameof(Pt.Actual), 110, "0.##");
        Col("FIT", nameof(Pt.Fit), 90, "0.##");
        Col("RESIDUAL", nameof(Pt.Resid), 100, "0.##");
        Col("LEVEL", nameof(Pt.Level), 80);
        Col("NOTE", nameof(Pt.Note), 140);
        return g;
    }

    // ---------- tawag mula sa Clo1aPage (UI thread, kada refresh) ----------

    /// <summary>Ilista ang mga MASTER file ng log (pinakabago muna). Hindi binabasa ulit kapag walang bago.</summary>
    public static void Update(string root, string server, IEnumerable<Clo1aPage.Row> rows)
    {
        if (_host == null) return;
        _root = root ?? "";
        _server = server ?? "";

        // SRV-03: viewer PC = babasahin lang ang correlation sa Server (walang correlate, walang auto-save, walang kopya)
        bool viewer = Clo1aServerCorrel.IsViewer(_server);
        if (viewer != _viewer) { _viewer = viewer; _vSig = ""; _lastSig = ""; _lastOk = false; _manual = false; HidePicker(); }
        if (_viewer)
        {
            _all = rows.Where(r => string.Equals(r.Kind, "MASTER", StringComparison.OrdinalIgnoreCase))
                       .OrderByDescending(r => r.Time, StringComparer.Ordinal).ToList();
            if (!_vBusy && (DateTime.Now - _vLastScan).TotalSeconds >= ViewerScanSeconds) _ = ViewerRefreshAsync(_server);
            return;
        }

        _all = rows.Where(r => string.Equals(r.Kind, "MASTER", StringComparison.OrdinalIgnoreCase))
                   .OrderByDescending(r => r.Time, StringComparer.Ordinal).ToList();
        var masters = _all.Take(MaxChoices).ToList();
        _ = AutoSaveAsync(masters, _root, _server);          // CM-3f / CM-7: awtomatiko, kapag may bagong MASTER file lang (kahit iba ang napili)
        Clo1aServerSaving.RunInBackground(_server);          // SRV-01: kopya ng master_standard at correlation sa [Server]\CLO1A\_saving\[PC] (walang ginagawa kung walang Saving path)

        var sig = StandardKey() + "#" + string.Join("|", masters.Select(m => m.Machine + "/" + m.RelPath + "/" + m.Time));
        if (sig == _lastSig && _lastOk) return;
        _lastSig = sig;

        if (masters.Count == 0)
        {
            _lastOk = false;
            _currentPath = "";
            _chips.Children.Clear();
            _chartHost.Child = null;
            _grid.ItemsSource = null;
            _info.Foreground = Res("MutedBrush", "#8B98A8");
            _info.Text = "";
            _bar.Visibility = Visibility.Collapsed;
            HidePicker();
            return;
        }
        _bar.Visibility = Visibility.Visible;
        _date.DisplayDateEnd = DateTime.Today;
        if (_manual) return;                                  // ang user ang pumili ng petsa / record: huwag nang sundan ang pinakabago

        // wala pang manual na pili: ipakita ang pinakabago (at ilagay ang petsa niya sa Date)
        var st = Clo1aShift.Load();
        if (DateTime.TryParseExact(DayShiftOf(masters[0], st).Day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) _date.SelectedDate = d;
        _ = ShowAsync(masters[0], false);                     // CM-7: display lang; ang auto ay sa AutoSaveAsync (bagong file lang)
    }

    // ---------- SRV-03: VIEWER PC (basa lang mula sa Server) ----------

    /// <summary>Kunin ang pinakabagong correlation sa Server tuwing ViewerScanSeconds, at ipakita ang pinakabago maliban kung ang user ang pumili ng petsa.</summary>
    private static async Task ViewerRefreshAsync(string server)
    {
        _vBusy = true;
        _vLastScan = DateTime.Now;
        try
        {
            var entries = await Task.Run(() => Clo1aServerCorrel.ListRecent(server));
            if (!_viewer) return;
            _vLocal = entries.Count == 0 && _all.Count > 0;
            if (_vLocal)
            {
                _bar.Visibility = Visibility.Visible;
                _date.DisplayDateEnd = DateTime.Today;
                if (_manual) return;
                var sig = "local|" + NewKey(_all[0]);
                if (sig == _vSig && _lastOk) return;
                _vSig = sig;
                if (DateTime.TryParseExact(DayShiftOf(_all[0], Clo1aShift.Load()).Day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var day)) _date.SelectedDate = day;
                await ShowAsync(_all[0], false);             // save: false = walang isinusulat
                return;
            }
            if (entries.Count == 0)
            {
                _lastOk = false;
                _vSig = "";
                _currentPath = "";
                _excelPath = "";
                _chips.Children.Clear();
                _chartHost.Child = null;
                _grid.ItemsSource = null;
                _bar.Visibility = Visibility.Collapsed;
                HidePicker();
                _info.Foreground = Res("MutedBrush", "#8B98A8");
                _info.Text = "No correlation on the Server yet. The main PC of CLO1A (Saving path set, Dashboard CLO1A or CLO1A_auto_correlate.bat running) creates it and copies it to the Server.";
                return;
            }
            _bar.Visibility = Visibility.Visible;
            _date.DisplayDateEnd = DateTime.Today;
            if (_manual) return;                              // ang user ang pumili ng petsa / record: huwag nang sundan ang pinakabago
            var latest = entries[0];
            if (latest.Signature == _vSig && _lastOk) return;        // walang bago
            _vSig = latest.Signature;
            if (DateTime.TryParseExact(latest.Day, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) _date.SelectedDate = d;
            await ShowServerAsync(latest);
        }
        catch (Exception ex) { DashLog.Error("CLO1A server correlation", ex); }
        finally { _vBusy = false; }
    }

    /// <summary>MASTER CORREL sa viewer: hanapin sa Server ang correlation ng napiling petsa (at shift). Isa = ipakita; higit sa isa = pipili ang user.</summary>
    private static async Task ViewerCorrelClickAsync()
    {
        HidePicker();
        if (_date.SelectedDate is not DateTime date)
        {
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Choose a valid date.";
            return;
        }
        _manual = true;
        string shift = (_shift.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        string abbr = shift == "All" ? "" : ShiftFolder.Abbrev(shift);
        string day = date.ToString("yyyy-MM-dd", Inv);
        string server = _server;
        _info.Foreground = Res("MutedBrush", "#8B98A8");
        _info.Text = "Looking for the correlation of " + day + " on the Server ...";
        List<Clo1aServerCorrel.Entry> hits;
        try
        {
            hits = (await Task.Run(() => Clo1aServerCorrel.ListDay(server, day)))
                   .Where(x => abbr.Length == 0 || string.Equals(x.Shift, abbr, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A server correlation (find)", ex);
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Cannot read the Server: " + ex.Message;
            return;
        }

        if (hits.Count == 0)
        {
            _seq++;
            _currentPath = "";
            _excelPath = "";
            _lastOk = false;
            _chips.Children.Clear();
            _chartHost.Child = null;
            _grid.ItemsSource = null;
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "No correlation found on the Server for " + day + (shift == "All" ? "" : " (" + shift + " shift)") + ".";
            return;
        }
        if (hits.Count == 1) { await ShowServerAsync(hits[0]); return; }

        _filling = true;
        try
        {
            foreach (var h in hits) _combo.Items.Add(new ComboBoxItem { Content = h.Label, Tag = h });
            _combo.SelectedIndex = 0;                         // ang pinakabago ang nakapili
        }
        finally { _filling = false; }
        _pickNote.Text = hits.Count + " correlation results found on the Server for " + day + (shift == "All" ? "" : " (" + shift + " shift)") + ". Choose one; the latest is selected.";
        _pickPanel.Visibility = Visibility.Visible;
        _info.Text = "";
    }

    /// <summary>Basahin ang resulta sa Server at ipakita (parehong 3 chart at chips ng Dashboard). Walang correlation dito; walang sinusulat.</summary>
    private static async Task ShowServerAsync(Clo1aServerCorrel.Entry e)
    {
        int token = ++_seq;
        _info.Foreground = Res("MutedBrush", "#8B98A8");
        _info.Text = "Reading the correlation of " + e.Machine + " from the Server ...";
        try
        {
            _shownRow = null;                                 // viewer: read only
            var data = await Task.Run(() => Clo1aServerCorrel.Load(e));
            if (token != _seq) return;                        // may mas bago nang pinili
            if (data == null || data.Points.Count == 0)
            {
                _lastOk = false;
                _vSig = "";                                    // ulitin sa susunod na refresh
                _info.Foreground = Res("WarnBrush", "#F59E0B");
                _info.Text = e.Machine + ": the correlation data on the Server cannot be read right now. It will be tried again.";
                return;
            }
            Render(new Result
            {
                Machine = data.Machine, FileName = data.FileBarcode, Path = e.JsonPath, Date = data.MasterFileDate,
                RefLabel = "master standard " + data.StandardName, RefAxis = "Master standard (ELG-RESISTANCE)",
                Count = data.Points.Count, Used = data.Used, Saturated = data.Saturated, Spikes = data.Spikes, Missing = data.Missing,
                Slope = data.Slope, Intercept = data.Intercept, R2 = data.R2, Sigma = data.Sigma,
                HasFit = true, Status = data.Status, Points = data.Points
            });
            _excelPath = e.ExcelPath;
            _info.Text += "     Server copy from " + e.Pc + ", " + e.WriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv) + " (read only; this PC does not correlate)";
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A server correlation (show)", ex);
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Cannot show the correlation from the Server: " + ex.Message;
        }
    }

    // ---------- Date + Shift (kapareho ng Master Correl ng BMWW) ----------

    private static void HidePicker()
    {
        if (_pickPanel == null) return;
        _pickPanel.Visibility = Visibility.Collapsed;
        _filling = true;
        try { _combo.Items.Clear(); } finally { _filling = false; }
    }

    /// <summary>Petsa (yyyy-MM-dd) at shift ng row, gamit ang parehong tuntunin ng Excel (oras ng file kung maabot; kung hindi, oras ng pagpasa) at ang Shift sa CLO1A Settings.</summary>
    private static (string Day, string Shift) DayShiftOf(Clo1aPage.Row r, ShiftTimesJson st)
    {
        DateTime when;
        var path = Resolve(r, _root, _server);
        if (path != null && SafeWriteUtc(path) > DateTime.MinValue.AddDays(2)) when = SafeWriteUtc(path).ToLocalTime();
        else if (!DateTime.TryParse(r.Time, Inv, DateTimeStyles.None, out when)) when = DateTime.Now;
        var key = DashShift.KeyAt(when, st).Split('|');
        return key.Length == 2 && key[0].Length > 0 ? (key[0], key[1]) : (when.ToString("yyyy-MM-dd", Inv), "Morning");
    }

    /// <summary>MASTER CORREL: hanapin ang MASTER file ng napiling petsa (at shift). Isa = i-correlate agad; higit sa isa = pipili ang user; wala = sabihin.</summary>
    private static void CorrelClick()
    {
        if (_viewer && !_vLocal) { _ = ViewerCorrelClickAsync(); return; }
        HidePicker();
        if (_date.SelectedDate is not DateTime date)
        {
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Choose a valid date.";
            return;
        }
        _manual = true;
        string shift = (_shift.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        _shiftFilter = shift;
        string day = date.ToString("yyyy-MM-dd", Inv);
        var st = Clo1aShift.Load();
        var hits = _all.Select(r => (Row: r, K: DayShiftOf(r, st)))
                       .Where(x => x.K.Day == day && (shift == "All" || x.K.Shift == shift))
                       .OrderByDescending(x => x.Row.Time, StringComparer.Ordinal)
                       .Select(x => x.Row).ToList();

        if (hits.Count == 0)
        {
            _seq++;                                           // may binabasa pang nauna: huwag nang ipakita
            _currentPath = "";
            _excelPath = "";
            _lastOk = false;
            _chips.Children.Clear();
            _chartHost.Child = null;
            _grid.ItemsSource = null;
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "No MASTER record found on " + day + (shift == "All" ? "" : " (" + shift + " shift)") + ".";
            return;
        }
        if (hits.Count == 1) { _ = ShowAsync(hits[0]); return; }

        _filling = true;
        try
        {
            foreach (var m in hits) _combo.Items.Add(new ComboBoxItem { Content = Label(m), Tag = m });
            _combo.SelectedIndex = 0;                         // ang pinakabago ang nakapili
        }
        finally { _filling = false; }
        _pickNote.Text = hits.Count + " MASTER records found on " + day + (shift == "All" ? "" : " (" + shift + " shift)") + ". Choose one; the latest is selected.";
        _pickPanel.Visibility = Visibility.Visible;
        _info.Foreground = Res("MutedBrush", "#8B98A8");
        _info.Text = "";
    }

    private static string Key(Clo1aPage.Row r) => r.Machine + "/" + r.RelPath;

    private static string Label(Clo1aPage.Row r)
    {
        var when = r.Time.Length >= 16 ? r.Time.Substring(5, 11) : r.Time;     // MM-dd HH:mm
        return r.MachineShow + "   " + r.FileName + "   " + when;
    }

    // ---------- mga reading na tinanggal ng user (REMOVE / RESTORE) ----------

    private const string RemovedNote = "removed";

    private static string RemovedFile(string saving) => Path.Combine(saving, "correlation_removed.json");

    private static Dictionary<string, List<int>> LoadRemoved(string saving)
    {
        var file = RemovedFile(saving);
        if (saving.Length == 0 || !File.Exists(file)) return new();
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, List<int>>>(File.ReadAllText(file)) ?? new();
    }

    private static void SetRemoved(bool remove)
    {
        var row = _shownRow;
        var picked = _grid.SelectedItems.OfType<Pt>().ToList();
        if (_viewer || row == null || picked.Count == 0) return;
        try
        {
            var saving = Clo1aSaving.Load();
            if (saving.Length == 0) { _info.Text = "Set the CLO1A Saving path in Settings first."; return; }
            if (remove && (_grid.ItemsSource as IEnumerable<Pt> ?? Array.Empty<Pt>()).Count(p => p.Note.Length == 0 && !picked.Contains(p)) < 3)
            {
                _info.Text = "At least 3 readings must remain.";
                return;
            }
            var all = LoadRemoved(saving);
            var set = new SortedSet<int>(all.TryGetValue(Key(row), out var old) ? old : new List<int>());
            foreach (var p in picked) { if (remove) set.Add(p.Pos); else set.Remove(p.Pos); }
            all[Key(row)] = set.ToList();
            File.WriteAllText(RemovedFile(saving), System.Text.Json.JsonSerializer.Serialize(all));
            _ = ShowAsync(row);                               // kuwentahin ulit, i-redraw at i-update ang Excel
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A remove reading", ex);
            _info.Text = "Cannot save the removed readings: " + ex.Message;
        }
    }

    // ---------- basahin at i-correlate (background) ----------

    /// <summary>Lagda ng ACTIVE na master standard (path + oras ng pagbabago + Saving path); nagbabago kapag may bagong upload.</summary>
    private static string StandardKey()
    {
        try
        {
            var saving = Clo1aSaving.Load();
            var file = Clo1aMasterStandard.FindActive(saving);
            return file == null ? "none|" + saving : file + "|" + File.GetLastWriteTimeUtc(file).Ticks.ToString(Inv);
        }
        catch { return "unreadable"; }
    }

    /// <summary>
    /// CM-3: reference ng correl = ang master standard sa [Saving path]\master_standard (SLIDER NO n = position n - 1 ng RES, ELG-RESISTANCE).
    /// Kung wala pang na-upload, babalik sa dating DELTA_H ng Master preparation (may malinaw na label) para hindi mawala ang correl.
    /// Kung may na-upload pero sira ang file, Error ang ibabalik (walang tahimik na pagbalik sa DELTA_H).
    /// </summary>
    private static Ref Reference()
    {
        var key = StandardKey();
        if (_ref != null && _ref.Key == key) return _ref;
        var r = new Ref { Key = key };
        try
        {
            var saving = Clo1aSaving.Load();
            var std = Clo1aMasterStandard.LoadActive(saving);
            if (std.Error.Length > 0)
            {
                r.Error = "The active CLO1A master standard cannot be used. " + std.Error;
            }
            else if (std.Info != null)
            {
                int max = std.Info.Points.Count == 0 ? 0 : std.Info.Points.Max(p => p.SliderNo);
                for (int i = 0; i < max; i++) r.Values.Add(null);
                foreach (var p in std.Info.Points) r.Values[p.SliderNo - 1] = p.Resistance;
                r.Label = "master standard " + Path.GetFileName(std.Info.FilePath) + (std.Info.SliderType.Length > 0 ? " (" + std.Info.SliderType + ")" : "");
                r.Axis = "Master standard (ELG-RESISTANCE)";
                r.IsStandard = true;
                r.FileName = Path.GetFileName(std.Info.FilePath);
                r.WriteUtc = File.GetLastWriteTimeUtc(std.Info.FilePath);
            }
            else
            {
                foreach (var row in TargetingStore.LoadReference().Clo1aDeltaH)
                {
                    var vals = new List<double?>();
                    foreach (var t in (row.Values ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (!double.TryParse(t, NumberStyles.Float, Inv, out var v)) break;     // pagkatapos ng mga number: TASK / petsa / oras
                        vals.Add(v);
                    }
                    if (vals.Count >= 10)
                    {
                        r.Values = vals;
                        r.Label = (row.Wafer + " " + row.Param + " " + row.Control).Trim() + " (built-in DELTA_H; no master standard uploaded in Settings yet)";
                        r.Axis = "Master (DELTA_H)";
                        break;
                    }
                }
            }
        }
        catch (Exception ex) { DashLog.Error("CLO1A master reference", ex); r.Error = "Cannot read the master reference: " + ex.Message; }
        _ref = r;
        return r;
    }

    /// <param name="save">true = manual (ang user ang pumili sa dropdown): i-save sa Excel. false = ipinapakita lang ang pinakabago (walang save; ang auto ay sa AutoSaveAsync).</param>
    private static async Task ShowAsync(Clo1aPage.Row row, bool save = true)
    {
        int token = ++_seq;
        _info.Foreground = Res("MutedBrush", "#8B98A8");
        _info.Text = "Reading " + row.FileName + " ...";
        var reference = Reference();                         // sa UI thread (embedded resource)
        string root = _root, server = _server;
        try
        {
            var result = await Task.Run(() => Analyze(row, root, server, reference));
            if (token != _seq) return;                       // may mas bago nang pinili
            _shownRow = row;
            Render(result);
            _excelPath = "";
            if (result.HasFit && reference.IsStandard)
            {
                // OPEN FILE / OPEN FOLDER: ang Excel ng petsa at shift ng MASTER na ito, kung nagawa na
                try
                {
                    var sv = Clo1aSaving.Load();
                    if (sv.Length > 0)
                    {
                        var tp = Clo1aCorrelExcel.TargetPath(sv, BuildData(result, row, reference));
                        if (File.Exists(tp)) _excelPath = tp;
                    }
                }
                catch (Exception ex) { DashLog.Error("CLO1A master excel path", ex); }
            }
            if (save && result.HasFit) await SaveExcelAsync(result, row, reference, token);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master show", ex);
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Cannot show the MASTER correlation: " + ex.Message;
        }
    }

    /// <summary>
    /// CM-3d / CM-6: i-save ang correlation sa Excel ng araw at shift ng MASTER file: [Saving path]\correlation\[petsa]\[petsa]_[DS|NS]_master_correlation.xlsx (isang sheet kada machine).
    /// Ito ang dinadaanan ng manual (pagpili sa dropdown); ang auto ay sa AutoSaveAsync. Parehong Clo1aCorrelExcel.Save: may Excel na para sa petsa at shift = i-update, wala pa = gawin.
    /// Sa master standard lang (hindi sa built-in DELTA_H, dahil iba ang ibig sabihin ng "standard reading" doon).
    /// </summary>
    private static async Task SaveExcelAsync(Result r, Clo1aPage.Row row, Ref reference, int token)
    {
        if (!reference.IsStandard) return;
        var saving = Clo1aSaving.Load();
        if (saving.Length == 0)
        {
            _info.Text += "     Excel: not saved (set the CLO1A Saving path in Settings)";
            return;
        }
        var data = BuildData(r, row, reference);
        var all = _all.ToList();
        string shiftFilter = _shiftFilter;
        // Compare vs previous (sariling sheet sa parehong Excel) at force = laging i-update ang Excel kada pindot ng MASTER CORREL
        var saved = await Task.Run(() =>
        {
            data.Compare = BuildCompare(r, row, reference, shiftFilter, all, _root, _server);
            return Clo1aCorrelExcel.Save(saving, data, true);
        });
        if (token != _seq) return;                           // may mas bago nang pinili
        if (saved.Path.Length > 0 && (saved.Error.Length == 0 || File.Exists(saved.Path))) _excelPath = saved.Path;
        if (saved.Error.Length > 0)
        {
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text += "     " + saved.Error;
        }
        else _info.Text += (saved.Written ? (saved.Created ? "     Excel CREATED: " : "     Excel UPDATED: ") : "     Excel (already up to date): ") + saved.Path;     // CM-4
        if (saved.Error.Length == 0 && data.Compare != null)
        {
            var cd = data.Compare;
            _info.Text += cd.HasPrevious
                ? "     Compare vs previous (" + cd.PrevFileBarcode + "): " + cd.Rows.Count(x => x.Trend == "Worse") + " worse, " + cd.Rows.Count(x => x.Trend == "Better") + " better, " + cd.Rows.Count(x => x.Trend == "Same") + " same (sheet \"compare\")"
                : "     Compare vs previous: " + cd.Note;
        }
    }

    // ---------- Compare vs previous (kapareho ng BMWW: ang kasalukuyang MASTER laban sa naunang MASTER ng parehong machine, hanggang 7 araw pabalik) ----------

    private const int CompareLookbackDays = 7;

    private static int Rank(string level) => level == "Red" ? 2 : level == "Yellow" ? 1 : level == "Green" ? 0 : -1;

    /// <summary>
    /// Hanapin ang pinakabagong MASTER ng parehong machine BAGO ang kasalukuyan (kung may piniling shift, parehong shift lang) at ihambing kada SLIDER NO.
    /// Difference = Actual - Standard; Change = kasalukuyang difference - dating difference. Trend: unahin ang Level (Green &lt; Yellow &lt; Red); kung pareho, ang pagbabago ng
    /// |residual| na 0.5 sigma pataas = Worse / Better, kung hindi = Same; walang dating reading = Unknown. Hindi nagtatapon ng exception.
    /// </summary>
    private static Clo1aCorrelExcel.CompareData BuildCompare(Result cur, Clo1aPage.Row row, Ref reference, string shiftFilter, List<Clo1aPage.Row> all, string root, string server)
    {
        var cd = new Clo1aCorrelExcel.CompareData();
        try
        {
            var st = Clo1aShift.Load();
            bool haveCur = DateTime.TryParse(row.Time, Inv, DateTimeStyles.None, out var curTime);
            var cands = all.Where(r => string.Equals(r.Machine, row.Machine, StringComparison.OrdinalIgnoreCase)
                                       && string.CompareOrdinal(r.Time, row.Time) < 0
                                       && !(haveCur && DateTime.TryParse(r.Time, Inv, DateTimeStyles.None, out var t) && (curTime - t).TotalDays > CompareLookbackDays))
                           .OrderByDescending(r => r.Time, StringComparer.Ordinal).Take(15).ToList();
            foreach (var c in cands)
            {
                if (shiftFilter != "All" && DayShiftOf(c, st).Shift != shiftFilter) continue;
                var prev = Analyze(c, root, server, reference);
                if (!prev.HasFit) continue;

                cd.HasPrevious = true;
                cd.PrevFileBarcode = Path.GetFileNameWithoutExtension(prev.FileName);
                cd.PrevDate = prev.Date;
                cd.PrevStatus = prev.Status;
                cd.PrevR2 = prev.R2;
                var pm = prev.Points.ToDictionary(p => p.Pos);
                foreach (var p in cur.Points)
                {
                    var row2 = new Clo1aCorrelExcel.CompareRow { Pos = p.Pos, CurActual = p.Actual, Standard = p.Master, CurDiff = p.Actual - p.Master, CurLevel = p.Level };
                    if (pm.TryGetValue(p.Pos, out var q))
                    {
                        row2.PrevActual = q.Actual;
                        row2.PrevDiff = q.Actual - q.Master;
                        row2.PrevLevel = q.Level;
                        row2.Change = row2.CurDiff - row2.PrevDiff;
                        int rc = Rank(p.Level), rp = Rank(q.Level);
                        double dr = Math.Abs(p.Resid) - Math.Abs(q.Resid), unit = cur.Sigma > 0 ? 0.5 * cur.Sigma : 0;
                        row2.Trend = rc > rp ? "Worse" : rc < rp ? "Better" : unit > 0 && dr >= unit ? "Worse" : unit > 0 && dr <= -unit ? "Better" : "Same";
                    }
                    else row2.Trend = "Unknown";
                    cd.Rows.Add(row2);
                }
                return cd;
            }
            cd.Note = "No earlier MASTER record" + (shiftFilter == "All" ? "" : " in the " + shiftFilter + " shift") + " was found for this machine in the last " + CompareLookbackDays + " days.";
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A compare vs previous", ex);
            cd = new Clo1aCorrelExcel.CompareData { Note = "Compare vs previous could not be computed: " + ex.Message };
        }
        return cd;
    }

    private static Clo1aCorrelExcel.Data BuildData(Result r, Clo1aPage.Row row, Ref reference) => new()
    {
        Machine = r.Machine,
        FileBarcode = Path.GetFileNameWithoutExtension(r.FileName),
        MasterFileDate = r.Date,
        StandardName = reference.FileName,
        Status = r.Status,
        R2 = r.R2, Slope = r.Slope, Intercept = r.Intercept, Sigma = r.Sigma,
        Used = r.Used, Saturated = r.Saturated, Spikes = r.Spikes, Missing = r.Missing,
        FolderDate = FolderDateOf(row, r.Path),
        MasterWriteUtc = SafeWriteUtc(r.Path),
        StandardWriteUtc = reference.WriteUtc,
        Points = r.Points.Where(p => p.Note != RemovedNote).ToList()
    };

    // ---------- CM-3f / CM-7: AWTOMATIKONG correlate, KADA MAY NA-DETECT LANG NA BAGONG MASTER FILE sa server ----------

    private static readonly HashSet<string> _seen = new(StringComparer.Ordinal);       // mga MASTER na tapos nang na-correlate (o lumang file noong unang takbo); kopya ng AutoStateFile
    private static readonly Dictionary<string, (Clo1aPage.Row Row, int Tries)> _pending = new(StringComparer.Ordinal);   // bago pero hindi pa tapos (hal. wala pa ang file sa lokal na kopya)
    private static bool _autoBusy;
    private const int MaxTries = 150;                                                  // ilang ulit susubukan ang isang file bago sumuko
    private const int MaxStateKeys = 2000;
    // iisang lock para sa Dashboard window AT sa background watcher (BMWW-Dashboard.exe --clo1a-autocorrel): hindi sabay na nagsusulat sa Excel
    private const string AutoMutexName = @"Local\BMWW-Dashboard.Clo1aAutoCorrel";

    /// <summary>
    /// Sheet3 #6 (2026-12-11): listahan ng MASTER na na-correlate na. Pinaghahatian ng Dashboard window at ng background watcher,
    /// kaya walang nauulit at walang nalalaktawan kahit sarado ang Dashboard.
    /// </summary>
    private static string AutoStateFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "clo1a_auto_correlated.txt");

    /// <summary>Basahin ulit ang AutoStateFile (baka may naisulat ang ibang proseso). False = wala pa ang file (unang takbo).</summary>
    private static bool LoadAutoState()
    {
        try
        {
            if (!File.Exists(AutoStateFile)) return false;
            foreach (var line in File.ReadLines(AutoStateFile))
                if (line.Trim().Length > 0) _seen.Add(line.Trim());
            return true;
        }
        catch (Exception ex) { DashLog.Error("CLO1A auto correlation state (read)", ex); return true; }   // hindi mabasa: huwag ituring na unang takbo (iwas na ulitin ang lahat)
    }

    private static void SaveAutoState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AutoStateFile)!);
            var keys = _seen.OrderByDescending(k => k.Substring(k.LastIndexOf('|') + 1), StringComparer.Ordinal).Take(MaxStateKeys).ToList();
            var temp = AutoStateFile + ".tmp";
            File.WriteAllLines(temp, keys);
            File.Move(temp, AutoStateFile, true);
        }
        catch (Exception ex) { DashLog.Error("CLO1A auto correlation state (write)", ex); }
    }

    /// <summary>Pagkakakilanlan ng isang naipasang MASTER: machine / daan ng file / oras ng pagpasa (kapag ipinasa ulit ang parehong pangalan, bago ulit).</summary>
    private static string NewKey(Clo1aPage.Row r) => Key(r) + "|" + r.Time;

    /// <summary>
    /// Dashboard window: tinatawag sa bawat refresh ng CLO1A (kahit hindi nakabukas ang CLO1A page; Clo1aHeader background timer).
    /// Ang mismong trabaho ay nasa RunAutoCore (kapareho ng background watcher).
    /// </summary>
    private static async Task AutoSaveAsync(List<Clo1aPage.Row> masters, string root, string server)
    {
        if (masters.Count == 0 || _autoBusy) return;
        var saving = Clo1aSaving.Load();
        if (saving.Length == 0) return;
        var reference = Reference();                          // sa UI thread (embedded resource)
        if (!reference.IsStandard) return;                    // DELTA_H fallback: hindi sine-save; maghihintay
        _autoBusy = true;
        var snapshot = _all.ToList();                         // UI thread, bago ang unang await
        try { await Task.Run(() => RunAutoCore(masters, snapshot, root, server, saving, reference)); }
        catch (Exception ex) { DashLog.Error("CLO1A auto correlation", ex); }
        finally { _autoBusy = false; }
    }

    /// <summary>
    /// Background watcher (BMWW-Dashboard.exe --clo1a-autocorrel, CLO1A_auto_correlate.bat): isang ikot. Walang window; tumatakbo kahit sarado ang Dashboard.
    /// Ibinabalik ang bilang ng MASTER na na-correlate at naisulat sa Excel.
    /// </summary>
    public static int RunAutoOnce(string root, string server, IEnumerable<Clo1aPage.Row> rows)
    {
        var all = rows.Where(r => string.Equals(r.Kind, "MASTER", StringComparison.OrdinalIgnoreCase))
                      .OrderByDescending(r => r.Time, StringComparer.Ordinal).ToList();
        var masters = all.Take(MaxChoices).ToList();
        if (masters.Count == 0) return 0;
        var saving = Clo1aSaving.Load();
        if (saving.Length == 0) return 0;
        var reference = Reference();
        if (!reference.IsStandard) return 0;
        return RunAutoCore(masters, all, root, server, saving, reference);
    }

    /// <summary>
    /// AUTO CORRELATE: ang bawat MASTER na wala pa sa AutoStateFile ay ikinukulaan (isa-isa, pinakaluma muna) at isinusulat sa Excel ng petsa at shift nito
    /// (Clo1aCorrelExcel.Save: may Excel na = i-update, wala pa = gawin; 3 chart: Correlation, Cycle curve overlay, Deviation). Kasama ang dumating habang sarado ang Dashboard.
    /// Unang takbo pa lang (walang AutoStateFile): ang PINAKABAGONG MASTER kada machine lang (gaya ng CM-3f); ang mas luma ay tinatandaan lang.
    /// Kapag wala pa ang file, o nakabukas ang Excel, uulitin sa susunod na ikot (hanggang MaxTries). Kapag may ibang proseso na gumagawa nito, laktaw muna.
    /// </summary>
    private static int RunAutoCore(List<Clo1aPage.Row> masters, List<Clo1aPage.Row> all, string root, string server, string saving, Ref reference)
    {
        using var mutex = new System.Threading.Mutex(false, AutoMutexName);
        bool got;
        try { got = mutex.WaitOne(0); }
        catch (System.Threading.AbandonedMutexException) { got = true; }
        if (!got) return 0;

        int written = 0;
        try
        {
            if (!LoadAutoState())
            {
                var latest = new HashSet<string>(masters.GroupBy(m => m.Machine ?? "", StringComparer.OrdinalIgnoreCase)
                                                        .Select(g => NewKey(g.OrderByDescending(r => r.Time, StringComparer.Ordinal).First())), StringComparer.Ordinal);
                foreach (var m in masters) if (!latest.Contains(NewKey(m))) _seen.Add(NewKey(m));
                SaveAutoState();
            }

            // alisin sa pending ang wala na sa listahan; idagdag ang bago
            var current = new HashSet<string>(masters.Select(NewKey), StringComparer.Ordinal);
            foreach (var gone in _pending.Keys.Where(x => !current.Contains(x) || _seen.Contains(x)).ToList()) _pending.Remove(gone);
            foreach (var m in masters)
            {
                var k = NewKey(m);
                if (!_seen.Contains(k) && !_pending.ContainsKey(k)) _pending[k] = (m, 0);
            }

            foreach (var item in _pending.OrderBy(p => p.Value.Row.Time, StringComparer.Ordinal).ToList())
            {
                var m = item.Value.Row;
                var result = Analyze(m, root, server, reference);
                bool retry = result.Path.Length == 0;         // wala pa ang file: ulitin sa susunod
                if (!retry && result.HasFit)
                {
                    var data = BuildData(result, m, reference);
                    data.Compare = BuildCompare(result, m, reference, "All", all, root, server);
                    var saved = Clo1aCorrelExcel.Save(saving, data);
                    if (saved.Error.Length > 0) { DashLog.Info("CLO1A auto correlation", m.MachineShow + " " + m.FileName + ": " + saved.Error); retry = true; }   // ulitin
                    else if (saved.Written) { written++; DashLog.Info("CLO1A auto correlation", m.MachineShow + " " + m.FileName + " -> " + saved.Path); }
                }
                if (retry && item.Value.Tries + 1 < MaxTries) { _pending[item.Key] = (m, item.Value.Tries + 1); continue; }
                _pending.Remove(item.Key);
                _seen.Add(item.Key);
                SaveAutoState();
            }
        }
        catch (Exception ex) { DashLog.Error("CLO1A auto correlation", ex); }
        finally { try { mutex.ReleaseMutex(); } catch { /* hindi hawak */ } }
        return written;
    }

    /// <summary>Petsa ng date folder ng file (yyyy-MM-dd sa RelPath); kung wala, ang date modified ng file.</summary>
    private static DateTime FolderDateOf(Clo1aPage.Row row, string path)
    {
        foreach (var seg in row.RelPath.Replace('\\', '/').Split('/'))
            if (DateTime.TryParseExact(seg, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) return d;
        try { return File.GetLastWriteTime(path).Date; } catch { return DateTime.Today; }
    }

    private static DateTime SafeWriteUtc(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); } catch { return DateTime.MinValue; }
    }

    private static string? Resolve(Clo1aPage.Row row, string root, string server)
    {
        var rel = row.RelPath.Replace('/', Path.DirectorySeparatorChar);
        var machine = row.Machine ?? "";
        var candidates = new List<string>();
        if (root.Length > 0) candidates.Add(Path.Combine(root, machine, "MASTER", rel));
        if (server.Length > 0) candidates.Add(Path.Combine(server, "CLO1A", machine, "MASTER", rel));
        foreach (var c in candidates)
        {
            try { if (File.Exists(c)) return c; } catch { /* hindi maabot */ }
        }
        return null;
    }

    private static Result Analyze(Clo1aPage.Row row, string root, string server, Ref reference)
    {
        var r = new Result { Machine = row.MachineShow, FileName = row.FileName, RefLabel = reference.Label, RefAxis = reference.Axis };
        try
        {
            if (reference.Error.Length > 0) { r.Error = reference.Error; return r; }
            if (reference.Values.Count(v => v != null) < 2) { r.Error = "No CLO1A master standard was found. Upload it in CLO1A Settings (Saving path > master standard)."; return r; }
            var path = Resolve(row, root, server);
            if (path == null) { r.Error = "The file is not available yet (not copied by the reader / not reachable): " + row.RelPath; return r; }
            r.Path = path;

            var lines = new List<string>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
            {
                string? l;
                while ((l = sr.ReadLine()) != null) lines.Add(l);
            }

            double[]? res = null;
            foreach (var line in lines)
            {
                var t = line.Trim();
                if (t.StartsWith("RES:", StringComparison.OrdinalIgnoreCase))
                {
                    var vals = new List<double>();
                    foreach (var p in t.Substring(4).Split(',', StringSplitOptions.RemoveEmptyEntries))
                        if (double.TryParse(p.Trim(), NumberStyles.Float, Inv, out var v)) vals.Add(v);
                    res = vals.ToArray();
                }
                else if (t.Contains(',') && t.Contains(':'))
                {
                    // header: File:...,Date:...,Count:...,Max:...,Min:...
                    foreach (var seg in t.Split(','))
                    {
                        int c = seg.IndexOf(':');
                        if (c <= 0) continue;
                        var k = seg.Substring(0, c).Trim();
                        var v = seg.Substring(c + 1).Trim();
                        if (k.Equals("Date", StringComparison.OrdinalIgnoreCase)) r.Date = v;
                        else if (k.Equals("Count", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out var n)) r.Count = n;
                        else if (k.Equals("Max", StringComparison.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, Inv, out var mx)) r.Max = mx;
                        else if (k.Equals("Min", StringComparison.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, Inv, out var mn)) r.Min = mn;
                    }
                }
            }
            if (res == null || res.Length == 0) { r.Error = "No RES line was found in " + row.FileName + "."; return r; }

            // position i ng RES = position i ng reference
            // CM-3c: sa MASTER file ng server, ang UNANG 0.000 ng RES ay hindi slider (walang kasamang reading), kaya hindi kasama.
            // Dati res[i] = SLIDER NO i + 1, kaya kapag may unang 0.000, lahat ng sumunod ay napupunta sa maling SLIDER NO (lipat ng isa).
            // Ngayon, sa master standard: kung 0 ang unang value, tinatanggal ito, at res[offset + i] = SLIDER NO i + 1.
            // Sa built-in DELTA_H (fallback) ay hindi ginalaw ang dating pagtutugma.
            int offset = reference.IsStandard && res[0] == 0 ? 1 : 0;
            int n2 = Math.Min(res.Length - offset, reference.Values.Count);
            for (int i = 0; i < n2; i++)
            {
                double a = res[offset + i];
                if (reference.Values[i] is not double master) continue;        // over-range ("*****") sa master standard: hindi ginagamit
                if (a == 0) { r.Missing++; continue; }
                bool sat = a >= r.Max - 1e-6 || a <= r.Min + 1e-6;
                r.Points.Add(new Pt { Pos = i, Master = master, Actual = a, Level = sat ? "Red" : "", Note = sat ? (a >= r.Max - 1e-6 ? "saturated (Max)" : "saturated (Min)") : "" });
            }
            if (LoadRemoved(Clo1aSaving.Load()).TryGetValue(Key(row), out var gone))
                foreach (var p in r.Points.Where(p => gone.Contains(p.Pos))) { p.Note = RemovedNote; p.Level = "Red"; }
            r.Saturated = r.Points.Count(p => p.Note.StartsWith("saturated", StringComparison.Ordinal));

            // regression: unang ikot sa lahat ng hindi saturated, tanggalin ang spike, ikalawang ikot
            var use = r.Points.Where(p => p.Note.Length == 0).ToList();
            var fit = Fit(use);
            if (fit != null)
            {
                foreach (var p in use)
                    if (Math.Abs(p.Actual - (fit.Value.Slope * p.Master + fit.Value.Intercept)) > SpikeSigma * fit.Value.Sigma) { p.Note = "spike"; p.Level = "Red"; }
                r.Spikes = use.Count(p => p.Note == "spike");
                use = use.Where(p => p.Note.Length == 0).ToList();
                fit = Fit(use) ?? fit;
            }
            if (fit == null) { r.Error = "Not enough readings to correlate (need at least 3)."; return r; }

            r.HasFit = true;
            r.Slope = fit.Value.Slope; r.Intercept = fit.Value.Intercept; r.R2 = fit.Value.R2; r.Sigma = fit.Value.Sigma;
            r.Used = use.Count;
            foreach (var p in r.Points)
            {
                p.Fit = r.Slope * p.Master + r.Intercept;
                p.Resid = p.Actual - p.Fit;
                if (p.Level.Length == 0) p.Level = Math.Abs(p.Resid) <= GreenSigma * r.Sigma ? "Green" : "Yellow";
            }
            r.Status = r.R2 >= PassMin ? "PASS" : r.R2 < FailBelow ? "FAIL" : "WARNING";
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master correlation", ex);
            r.Error = ex.Message;
        }
        return r;
    }

    private static (double Slope, double Intercept, double R2, double Sigma)? Fit(List<Pt> pts)
    {
        int n = pts.Count;
        if (n < 3) return null;
        double mx = pts.Average(p => p.Master), my = pts.Average(p => p.Actual);
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var p in pts)
        {
            sxx += (p.Master - mx) * (p.Master - mx);
            syy += (p.Actual - my) * (p.Actual - my);
            sxy += (p.Master - mx) * (p.Actual - my);
        }
        if (sxx == 0 || syy == 0) return null;
        double slope = sxy / sxx, icpt = my - slope * mx;
        double sse = pts.Sum(p => Math.Pow(p.Actual - (slope * p.Master + icpt), 2));
        return (slope, icpt, sxy * sxy / (sxx * syy), Math.Sqrt(sse / (n - 2)));
    }

    // ---------- ipakita (UI thread) ----------

    private static void Render(Result r)
    {
        var ink = Res("InkBrush", "#E6EDF3");
        _chips.Children.Clear();
        _chartHost.Child = null;
        _grid.ItemsSource = null;
        _currentPath = r.Path;
        _lastOk = r.Error.Length == 0;

        if (r.Error.Length > 0)
        {
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = r.Machine + "  -  " + r.FileName + ":  " + r.Error;
            return;
        }

        _info.Foreground = ink;
        _info.Text = r.Machine + "  -  " + r.FileName + (r.Date.Length > 0 ? "  -  " + r.Date : "") + "     Master reference: " + r.RefLabel;

        Brush statusBrush = r.Status == "PASS" ? Res("OkBrush", "#2EA043") : r.Status == "FAIL" ? Res("BadBrush", "#E5484D") : Res("WarnBrush", "#F59E0B");
        AddChip(r.Status, "R\u00B2 " + r.R2.ToString("0.####", Inv), statusBrush);
        AddChip("Slope", r.Slope.ToString("0.##", Inv), null);
        AddChip("Intercept", r.Intercept.ToString("0.##", Inv), null);
        AddChip("Points used", r.Used.ToString(Inv) + " / " + r.Points.Count.ToString(Inv), null);
        AddChip("Saturated", r.Saturated.ToString(Inv), r.Saturated > 0 ? Res("BadBrush", "#E5484D") : null);
        AddChip("Spikes", r.Spikes.ToString(Inv), r.Spikes > 0 ? Res("BadBrush", "#E5484D") : null);
        AddChip("No reading", r.Missing.ToString(Inv), null);

        // Sheet3 #6: 3 chart (kapareho ng correlation Excel): Correlation (R2), Cycle curve overlay, Deviation; isa-isa pababa
        var allPoints = r.Points;
        r.Points = allPoints.Where(p => p.Note != RemovedNote).ToList();     // wala sa chart ang tinanggal
        var charts = new StackPanel();
        foreach (var ch in new[]
                 {
                     BuildChart(r.Machine + "  -  " + r.FileName + "  Correl", r),
                     BuildCycleChart(r.Machine + "  -  " + r.FileName + "  Cycle curve overlay", r),
                     BuildDeviationChart(r.Machine + "  -  " + r.FileName + "  Deviation (Actual - Standard)", r)
                 })
            if (ch != null) { ch.Margin = new Thickness(0, 0, 0, 14); charts.Children.Add(ch); }
        _chartHost.Child = charts.Children.Count > 0 ? charts : null;
        r.Points = allPoints;
        _grid.ItemsSource = r.Points;                       // nasa table pa rin para ma-RESTORE
    }

    private static void AddChip(string label, string value, Brush? color)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold, Foreground = color ?? Res("InkBrush", "#E6EDF3"), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "   " + value, Foreground = Res("MutedBrush", "#8B98A8"), VerticalAlignment = VerticalAlignment.Center });
        _chips.Children.Add(new Border
        {
            Child = panel,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 8),
            Background = Res("AccentSoftBrush", "#1B2A3D")
        });
    }

    // ---------- chart (kapareho ng itsura ng CorrelChart; magkahiwalay ang scale ng X at Y dahil magkaiba ang unit) ----------

    private const double W = 700, H = 460, PadL = 78, PadR = 30, PadT = 56, PadB = 74;

    private static TextBlock Text(string t, double size, Brush fg, bool bold = false) =>
        new() { Text = t, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };

    private static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

    private static FrameworkElement? BuildChart(string title, Result r)
    {
        var pts = r.Points;
        if (pts.Count < 2) return null;

        var ink = Res("InkBrush", "#E6EDF3");
        var muted = Res("MutedBrush", "#8B98A8");
        var rule = Res("RuleBrush", "#243040");
        var ok = Res("OkBrush", "#2EA043");
        var bad = Res("BadBrush", "#E5484D");
        var warn = Res("WarnBrush", "#F59E0B");

        double xmin = pts.Min(p => p.Master), xmax = pts.Max(p => p.Master);
        double ymin = pts.Min(p => p.Actual), ymax = pts.Max(p => p.Actual);
        double px = Math.Max((xmax - xmin) * 0.06, 0.0001), py = Math.Max((ymax - ymin) * 0.06, 0.0001);
        xmin -= px; xmax += px; ymin -= py; ymax += py;

        double pw = W - PadL - PadR, ph = H - PadT - PadB;
        double X(double v) => PadL + (v - xmin) / (xmax - xmin) * pw;
        double Y(double v) => PadT + ph - (v - ymin) / (ymax - ymin) * ph;

        var c = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, SnapsToDevicePixels = true };
        Put(c, Text(title, 16, ink, true), PadL, 12);
        Put(c, Text(r.RefAxis, 13, muted), PadL + pw / 2 - r.RefAxis.Length * 3.2, H - 26);
        var yl = Text("Actual (RES)", 13, muted);
        yl.LayoutTransform = new RotateTransform(-90);
        Put(c, yl, 12, PadT + ph / 2 - 36);

        const int ticks = 5;
        for (int i = 0; i <= ticks; i++)
        {
            double vy = ymin + (ymax - ymin) * i / ticks, vx = xmin + (xmax - xmin) * i / ticks;
            string sy = vy.ToString("0", Inv), sx = vx.ToString("0.###", Inv);
            c.Children.Add(new Line { X1 = PadL, X2 = PadL + pw, Y1 = Y(vy), Y2 = Y(vy), Stroke = rule, StrokeThickness = 1, IsHitTestVisible = false });
            Put(c, Text(sy, 11, muted), PadL - 8 - sy.Length * 6.5, Y(vy) - 8);
            Put(c, Text(sx, 11, muted), X(vx) - sx.Length * 3, PadT + ph + 8);
        }
        c.Children.Add(new Rectangle { Width = pw, Height = ph, Stroke = rule, StrokeThickness = 1, Fill = Brushes.Transparent, IsHitTestVisible = false, Margin = new Thickness(PadL, PadT, 0, 0) });

        // guhit ng regression (putol), hanggang sa loob lang ng plot
        if (r.HasFit)
        {
            double x1 = xmin, x2 = xmax;
            if (Math.Abs(r.Slope) > 1e-12)
            {
                double xa = (ymin - r.Intercept) / r.Slope, xb = (ymax - r.Intercept) / r.Slope;
                x1 = Math.Max(x1, Math.Min(xa, xb));
                x2 = Math.Min(x2, Math.Max(xa, xb));
            }
            if (x1 < x2)
                c.Children.Add(new Line
                {
                    X1 = X(x1), Y1 = Y(r.Slope * x1 + r.Intercept), X2 = X(x2), Y2 = Y(r.Slope * x2 + r.Intercept),
                    Stroke = muted, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 5, 3 }, IsHitTestVisible = false
                });
        }

        foreach (var p in pts)
        {
            Brush fill = p.Level == "Red" ? bad : p.Level == "Yellow" ? warn : ok;
            var dot = new Ellipse { Width = 10, Height = 10, Fill = fill, Stroke = Brushes.White, StrokeThickness = 0.8 };
            dot.ToolTip = $"Position {p.Pos}\nMaster {p.Master:0.###}\nActual {p.Actual:0.##}\n{p.Level}{(p.Note.Length > 0 ? " - " + p.Note : "")}";
            Put(c, dot, X(p.Master) - 5, Y(p.Actual) - 5);
        }

        string eq = $"R\u00B2 = {r.R2.ToString("0.####", Inv)}    Slope = {r.Slope.ToString("0.##", Inv)}    Intercept = {r.Intercept.ToString("0.##", Inv)}";
        Put(c, Text(eq, 12, ink), PadL, PadT - 24);

        return new Viewbox { Stretch = Stretch.Uniform, Child = c };
    }

    // ---------- Sheet3 #6: Cycle curve overlay at Deviation (kapareho ng chart 2 at 3 ng correlation Excel) ----------

    /// <summary>Axis, grid at pamagat na pareho sa dalawang chart; X = SLIDER NO (Pos + 1).</summary>
    private static Canvas Frame(string title, string xTitle, string yTitle, double xmin, double xmax, double ymin, double ymax,
                                out Func<double, double> X, out Func<double, double> Y)
    {
        var ink = Res("InkBrush", "#E6EDF3");
        var muted = Res("MutedBrush", "#8B98A8");
        var rule = Res("RuleBrush", "#243040");
        double pw = W - PadL - PadR, ph = H - PadT - PadB;
        double x0 = xmin, x1 = xmax, y0 = ymin, y1 = ymax;
        X = v => PadL + (v - x0) / (x1 - x0) * pw;
        Y = v => PadT + ph - (v - y0) / (y1 - y0) * ph;

        var c = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, SnapsToDevicePixels = true };
        Put(c, Text(title, 16, ink, true), PadL, 12);
        Put(c, Text(xTitle, 13, muted), PadL + pw / 2 - xTitle.Length * 3.2, H - 26);
        var yl = Text(yTitle, 13, muted);
        yl.LayoutTransform = new RotateTransform(-90);
        Put(c, yl, 12, PadT + ph / 2 - yTitle.Length * 3.2);

        const int ticks = 5;
        for (int i = 0; i <= ticks; i++)
        {
            double vy = y0 + (y1 - y0) * i / ticks, vx = x0 + (x1 - x0) * i / ticks;
            string sy = vy.ToString(Math.Abs(y1 - y0) < 10 ? "0.##" : "0", Inv), sx = vx.ToString("0", Inv);
            c.Children.Add(new Line { X1 = PadL, X2 = PadL + pw, Y1 = Y(vy), Y2 = Y(vy), Stroke = rule, StrokeThickness = 1, IsHitTestVisible = false });
            Put(c, Text(sy, 11, muted), PadL - 8 - sy.Length * 6.5, Y(vy) - 8);
            Put(c, Text(sx, 11, muted), X(vx) - sx.Length * 3, PadT + ph + 8);
        }
        c.Children.Add(new Rectangle { Width = pw, Height = ph, Stroke = rule, StrokeThickness = 1, Fill = Brushes.Transparent, IsHitTestVisible = false, Margin = new Thickness(PadL, PadT, 0, 0) });
        return c;
    }

    private static void Legend(Canvas c, double x, (string Label, Brush Color, bool Dashed)[] items)
    {
        foreach (var (label, color, dashed) in items)
        {
            c.Children.Add(new Line { X1 = x, X2 = x + 20, Y1 = PadT - 16, Y2 = PadT - 16, Stroke = color, StrokeThickness = 2.2, StrokeDashArray = dashed ? new DoubleCollection { 4, 2 } : null, IsHitTestVisible = false });
            Put(c, Text(label, 12, Res("InkBrush", "#E6EDF3")), x + 26, PadT - 25);
            x += 40 + label.Length * 7;
        }
    }

    /// <summary>Cycle curve overlay: Standard (putol-putol) at Actual (asul, may point) kada SLIDER NO, magkapatong; pula = hindi kasama sa regression.</summary>
    private static FrameworkElement? BuildCycleChart(string title, Result r)
    {
        var pts = r.Points.OrderBy(p => p.Pos).ToList();
        if (pts.Count < 2) return null;
        var std = Res("InkBrush", "#E6EDF3");
        var act = Res("AccentBrush", "#3B82F6");
        var bad = Res("BadBrush", "#E5484D");

        double xmin = pts.Min(p => p.Pos + 1), xmax = pts.Max(p => p.Pos + 1);
        double ymin = Math.Min(pts.Min(p => p.Actual), pts.Min(p => p.Master)), ymax = Math.Max(pts.Max(p => p.Actual), pts.Max(p => p.Master));
        double px = Math.Max((xmax - xmin) * 0.03, 1), py = Math.Max((ymax - ymin) * 0.06, 0.0001);
        var c = Frame(title, "Slider no", "Reading (ELG-RESISTANCE)", xmin - px, xmax + px, ymin - py, ymax + py, out var X, out var Y);

        var stdLine = new Polyline { Stroke = std, StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 5, 3 }, IsHitTestVisible = false };
        var actLine = new Polyline { Stroke = act, StrokeThickness = 1.8, IsHitTestVisible = false };
        foreach (var p in pts)
        {
            stdLine.Points.Add(new Point(X(p.Pos + 1), Y(p.Master)));
            actLine.Points.Add(new Point(X(p.Pos + 1), Y(p.Actual)));
        }
        c.Children.Add(stdLine);
        c.Children.Add(actLine);
        foreach (var p in pts)
        {
            bool excluded = p.Level == "Red";
            var dot = new Ellipse { Width = excluded ? 9 : 6, Height = excluded ? 9 : 6, Fill = excluded ? bad : act };
            dot.ToolTip = $"Slider no {p.Pos + 1}\nStandard {p.Master:0.###}\nActual {p.Actual:0.##}{(p.Note.Length > 0 ? "\n" + p.Note : "")}";
            Put(c, dot, X(p.Pos + 1) - dot.Width / 2, Y(p.Actual) - dot.Height / 2);
        }
        Legend(c, PadL, new[] { ("Standard", std, true), ("Actual", act, false), ("Excluded (saturated / spike)", bad, false) });
        return new Viewbox { Stretch = Stretch.Uniform, Child = c };
    }

    /// <summary>Deviation (Actual - Standard) kada SLIDER NO: bar na may kulay ng Level (Green / Yellow / Red) at guhit sa 0.</summary>
    private static FrameworkElement? BuildDeviationChart(string title, Result r)
    {
        var pts = r.Points.OrderBy(p => p.Pos).ToList();
        if (pts.Count < 2) return null;
        var ok = Res("OkBrush", "#2EA043");
        var warn = Res("WarnBrush", "#F59E0B");
        var bad = Res("BadBrush", "#E5484D");
        var muted = Res("MutedBrush", "#8B98A8");

        var dev = pts.Select(p => p.Actual - p.Master).ToList();
        double xmin = pts.Min(p => p.Pos + 1), xmax = pts.Max(p => p.Pos + 1);
        double ymin = Math.Min(0, dev.Min()), ymax = Math.Max(0, dev.Max());
        double py = Math.Max((ymax - ymin) * 0.08, 0.0001);
        var c = Frame(title, "Slider no", "Deviation (Actual - Standard)", xmin - 1, xmax + 1, ymin - py, ymax + py, out var X, out var Y);

        double pw = W - PadL - PadR;
        double bw = Math.Max(1.5, Math.Min(10, pw / Math.Max(1, xmax - xmin + 2) * 0.7));
        double zero = Y(0);
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            double y = Y(dev[i]);
            Brush fill = p.Level == "Red" ? bad : p.Level == "Yellow" ? warn : ok;
            var bar = new Rectangle { Width = bw, Height = Math.Max(1, Math.Abs(y - zero)), Fill = fill };
            bar.ToolTip = $"Slider no {p.Pos + 1}\nDeviation {dev[i]:0.##}\nStandard {p.Master:0.###}\nActual {p.Actual:0.##}\n{p.Level}{(p.Note.Length > 0 ? " - " + p.Note : "")}";
            Put(c, bar, X(p.Pos + 1) - bw / 2, Math.Min(y, zero));
        }
        c.Children.Add(new Line { X1 = PadL, X2 = PadL + pw, Y1 = zero, Y2 = zero, Stroke = muted, StrokeThickness = 1.4, IsHitTestVisible = false });
        Legend(c, PadL, new[] { ("Green", ok, false), ("Yellow", warn, false), ("Red (excluded)", bad, false) });
        return new Viewbox { Stretch = Stretch.Uniform, Child = c };
    }

    // ---------- link: buksan ang file / folder ----------

    private static void OpenPath(bool folder)
    {
        try
        {
            // ang bubuksan ay ang Excel na nagawa / na-update ng MASTER CORREL (hindi ang MASTER txt)
            if (_excelPath.Length == 0 || !File.Exists(_excelPath))
            {
                MessageBox.Show(_viewer ? "The correlation Excel is not on the Server yet." : "The correlation Excel has not been created yet. Press MASTER CORREL first.", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (folder) Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _excelPath + "\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(_viewer ? Clo1aServerCorrel.LocalViewCopy(_excelPath) : _excelPath) { UseShellExecute = true });   // viewer: kopya sa %TEMP%, hindi ang file sa Server
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master open", ex);
            MessageBox.Show("Cannot open: " + ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
