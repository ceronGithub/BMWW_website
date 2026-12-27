using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Sheet 3 (BA682): isang table kada GROUP sa ilalim ng Lot tracking, awtomatiko.
/// Ang group ay ang apat na header: SHIFT | LOT UNIT (wafer) | MACHINE | DATE. Kapag nagbago ang isa (hal. nagpalit ang shift), bagong table agad.
/// NEW chip = bagong group; nawawala kapag in-click ang group o pagkalipas ng 2 oras. Lokal lang ito sa Dashboard (hindi sinusulat sa server),
/// kaya hindi nagkakagulo ang mga computer. Ang Excel ng bawat group ay ginagawa ng BMWW (GroupLotMonitoringExport) na may parehong key.
/// Rename: ang key ay laging ang apat na header; ang pangalan ay display name lang, nasa [Sender folder]\group_lot_monitoring\names.json.
/// </summary>
public sealed class LotGroupsView
{
    public const string Folder = "group_lot_monitoring";
    public const string NamesFile = "names.json";
    private static readonly TimeSpan NewFor = TimeSpan.FromHours(2);

    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _newSince = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FrameworkElement> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _open = new(StringComparer.OrdinalIgnoreCase);   // bukas/sara na pinili ng user (nananatili kahit mag-refresh)
    private bool _initialized;

    public sealed record Grp(string Key, string Shift, string LotUnit, string Machine, string Date, string SenderDir, List<LotRowVm> Rows);

    public int NewCount => _newSince.Count;

    // ---------- pag-group (kapareho ng BMWW: GroupLotMonitoringExport.KeyOf) ----------

    public static string Clean(string t)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '-');
        return t.Replace(' ', '_').Replace('/', '-').Trim('_', '-');
    }

    public static (string Name, string DayKey) ShiftOf(DateTime t, ShiftTimesJson shifts)
    {
        var s = DashShift.ShiftOf(t, shifts);
        if (s != null) return (s.Value.Name, s.Value.DayKey);
        // labas sa shift (puwang sa Settings): pinakamalapit na shift ang katapat ng ShiftAssigner ng BMWW; dito, hati ng araw
        return t.Hour < 12 ? ("Morning", t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : ("Night", t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    public static List<Grp> Build(IEnumerable<LotRowVm> rows, ShiftTimesJson shifts)
    {
        var map = new Dictionary<string, Grp>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows.OrderBy(x => x.StartTime))
        {
            var (shift, day) = ShiftOf(r.StartTime, shifts);
            var lot = r.Wafer.Length == 0 ? "UNKNOWN" : r.Wafer;
            var key = Clean(day + "_" + shift + "_" + lot + "_" + r.Machine);
            if (!map.TryGetValue(key, out var g)) map[key] = g = new Grp(key, shift, lot, r.Machine, day, r.SenderDir, new List<LotRowVm>());
            g.Rows.Add(r);
        }
        // pinakabago sa taas
        return map.Values.OrderByDescending(g => g.Rows.Max(x => x.StartTime)).ToList();
    }

    /// <summary>
    /// S5-03: idagdag sa group ang PREVIOUS ng wafer: lahat ng mas naunang row ng parehong wafer mula sa LAHAT ng machine (all = hindi naka-filter).
    /// Kopya ang idinadagdag (PrevFrom = "[machine] \u00B7 [shift] [MM-dd]"); hindi nagbabago ang key ng group, kaya pareho pa rin ang Excel, rename at NEW.
    /// Ang UCL / CL / LCL, OUT OF LIMIT at chart ay sinusukat sa limit ng machine ng group (BuildBody).
    /// </summary>
    public static Grp WithPrevious(Grp g, IReadOnlyList<LotRowVm> all, ShiftTimesJson shifts)
    {
        if (g.LotUnit == "UNKNOWN" || g.Rows.Count == 0) return g;
        var first = g.Rows.Min(r => r.StartTime);
        var inGroup = new HashSet<string>(g.Rows.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
        var previous = all
            .Where(r => r.Wafer.Equals(g.LotUnit, StringComparison.OrdinalIgnoreCase) && r.StartTime < first && !inGroup.Contains(r.Key))
            .Select(r =>
            {
                var (shift, day) = ShiftOf(r.StartTime, shifts);
                return r.AsPrevious($"{r.Machine} \u00B7 {shift} {(day.Length >= 10 ? day.Substring(5) : day)}");
            })
            .ToList();
        if (previous.Count == 0) return g;
        var rows = new List<LotRowVm>(g.Rows);
        rows.AddRange(previous);
        return g with { Rows = rows };
    }

    /// <summary>S5-03b: path ng Excel ng group ([Sender folder]\\group_lot_monitoring\\[key].xlsx).</summary>
    public static string ExcelPath(Grp g) => string.IsNullOrWhiteSpace(g.SenderDir) ? "" : ShiftFolder.Locate(Path.Combine(g.SenderDir, Folder), g.Key);

    /// <summary>S5-03b: indication kung kailan huling na-update ng BMWW ang Excel ng group (oras ng file sa server). Hindi nagta-throw.</summary>
    public static string ExcelStamp(Grp g)
    {
        try
        {
            var path = ExcelPath(g);
            if (path.Length == 0 || !File.Exists(path)) return "Excel not created yet";
            var t = File.GetLastWriteTime(path);
            return "Excel updated " + (t.Date == DateTime.Today ? t.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) : t.ToString("MM-dd hh:mm tt", CultureInfo.InvariantCulture));
        }
        catch { return "Excel status unknown"; }
    }

    // ---------- names.json ----------

    private static readonly Dictionary<string, (DateTime Stamp, Dictionary<string, string> Names)> NameCache = new(StringComparer.OrdinalIgnoreCase);

    private static string NamesPath(string senderDir) => Path.Combine(senderDir, Folder, NamesFile);

    public static Dictionary<string, string> ReadNames(string senderDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(senderDir)) return new(StringComparer.OrdinalIgnoreCase);
            var path = NamesPath(senderDir);
            if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
            var stamp = File.GetLastWriteTimeUtc(path);
            if (NameCache.TryGetValue(path, out var c) && c.Stamp == stamp) return c.Names;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(fs) ?? new();
            var names = new Dictionary<string, string>(d, StringComparer.OrdinalIgnoreCase);
            NameCache[path] = (stamp, names);
            return names;
        }
        catch (Exception ex) { DashLog.Error("Group names read", ex); return new(StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>Isulat ang display name (blangko = alisin, balik sa apat na header). Temp muna saka palitan. Ibabalik ang null kung ok.</summary>
    public static string? WriteName(string senderDir, string key, string name)
    {
        if (ViewerMode.BmwwViewer) return ViewerMode.ReadOnlyMessage;       // VW-03
        try
        {
            var path = NamesPath(senderDir);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var names = ReadNames(senderDir);
            names = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
            if (name.Length == 0) names.Remove(key); else names[key] = name;
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(names, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
            File.Move(tmp, path, true);
            DashSaving.Copy(path);
            NameCache.Remove(path);
            GroupExcelPatch.RenameAsync(senderDir, key, name);      // S5-03d: i-update agad ang NAME sa umiiral na group Excel
            return null;
        }
        catch (Exception ex) { DashLog.Error("Group names write", ex); return ex.Message; }
    }

    // ---------- UI ----------

    /// <summary>Alamin kung alin ang bagong group (NEW chip). Ibabalik ang false kung wala pang unang data. Ginagamit ng Render at ng Per shift (kasama na ang mga group).</summary>
    public bool Track(IReadOnlyList<LotRowVm> all, ShiftTimesJson shifts)
    {
        var allKeys = Build(all, shifts).Select(g => g.Key).ToList();
        if (!_initialized)
        {
            if (all.Count == 0) return false;            // hintayin ang unang data: ang lahat ng nasa umpisa ay hindi "bago"
            foreach (var k in allKeys) _known.Add(k);
            _initialized = true;
        }
        else
        {
            foreach (var k in allKeys)
                if (_known.Add(k)) _newSince[k] = DateTime.Now;
        }
        foreach (var k in _newSince.Where(p => DateTime.Now - p.Value > NewFor).Select(p => p.Key).ToList()) _newSince.Remove(k);
        return true;
    }

    public void ClearCards() => _cards.Clear();

    public bool IsNew(string key) => _newSince.ContainsKey(key);
    public void RegisterCard(string key, FrameworkElement card) => _cards[key] = card;      // para sa ScrollToNew ng accordion group
    public bool MarkSeen(string key) => _newSince.Remove(key);                              // in-click = seen (lokal lang)

    // ---------- dialog ng group (non-modal; isa lang kada group; nare-refresh kapag nag-refresh ang Lot tracking) ----------

    private static readonly Dictionary<string, GroupDetailWindow> Dialogs = new(StringComparer.OrdinalIgnoreCase);

    private static void ShowDialog(Grp g, string four, Window owner, Action onChanged, Func<Grp, DataGrid> gridFactory)
    {
        if (Dialogs.TryGetValue(g.Key, out var open))
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var win = new GroupDetailWindow(four, owner);
        Dialogs[g.Key] = win;
        win.Closed += (_, _) => Dialogs.Remove(g.Key);
        win.Fill(BuildBody(g, owner, onChanged, gridFactory));
        win.Show();
    }

    /// <summary>Kapag may bukas na dialog ng group, ilagay ang bagong laman (pagkatapos mag-refresh ang Lot tracking).</summary>
    public void RefreshDialog(Grp g, Window owner, Action onChanged, Func<Grp, DataGrid> gridFactory)
    {
        if (Dialogs.TryGetValue(g.Key, out var win)) win.Fill(BuildBody(g, owner, onChanged, gridFactory));
    }

    /// <summary>Group card na nasa loob ng shift card (combined Per shift + Groups). gridFactory = ang table ng group (kapareho ng Per shift: may BAR TYPE / TAG at AVERAGE).</summary>
    public FrameworkElement CardFor(Grp g, Window owner, Action onChanged, Func<Grp, DataGrid> gridFactory, Action? openShift = null)
    {
        var card = BuildCard(g, owner, onChanged, gridFactory, openShift);
        _cards[g.Key] = card;
        if (card is Border b)
        {
            // nasa loob ng shift card (kulay panel na rin), kaya may sariling gilid para makita ang hangganan
            b.Background = Application.Current.TryFindResource("SubtleBrush") as Brush ?? b.Background;
            b.BorderBrush = Application.Current.TryFindResource("CardEdgeBrush") as Brush;
            b.BorderThickness = new Thickness(1);
            b.Margin = new Thickness(0, 4, 0, 6);
        }
        return card;
    }

    /// <summary>Palitan ang pangalan ng group (kapareho ng RENAME sa group card); tinatawag ng shift card.</summary>
    public void Rename(Grp g, Window owner, Action onChanged)
    {
        if (ViewerMode.BmwwViewer) { MessageBox.Show(owner, ViewerMode.ReadOnlyMessage, "Rename group"); return; }       // VW-03
        ReadNames(g.SenderDir).TryGetValue(g.Key, out var display);
        var dlg = new RenameWindow(display ?? "") { Owner = owner };
        if (dlg.ShowDialog() != true) return;
        var err = WriteName(g.SenderDir, g.Key, dlg.NewName);
        if (err != null) MessageBox.Show(owner, "Could not save the name: " + err, "Rename group");
        onChanged();
    }

    /// <summary>Iguhit ulit ang mga table ng group. all = lahat ng lot (para sa NEW), shown = naka-filter (ang ipinapakita).</summary>
    public void Render(StackPanel host, IReadOnlyList<LotRowVm> all, IReadOnlyList<LotRowVm> shown, ShiftTimesJson shifts, Window owner, Action onChanged)
    {
        if (!Track(all, shifts)) return;

        var groups = Build(shown, shifts);
        const int MaxShown = 40;                         // mabigat ang daan-daang DataGrid; ang mas luma ay makikita sa filter / search
        int hidden = Math.Max(0, groups.Count - MaxShown);
        if (hidden > 0) groups = groups.Take(MaxShown).ToList();
        host.Children.Clear();
        _cards.Clear();
        foreach (var g in groups)
        {
            var card = BuildCard(g, owner, onChanged);
            _cards[g.Key] = card;
            host.Children.Add(card);
        }
        if (hidden > 0)
            host.Children.Add(new TextBlock { Text = $"Showing the latest {MaxShown} groups ({hidden} older hidden). Use the filters or Search wafer to find older ones.", Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(4, 0, 0, 8) });
        if (groups.Count == 0)
            host.Children.Add(new TextBlock { Text = "No groups yet.", Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(4, 8, 0, 0) });
    }

    /// <summary>Mag-scroll sa pinakabagong NEW group (chip sa taas).</summary>
    public void ScrollToNew()
    {
        var key = _newSince.OrderByDescending(p => p.Value).Select(p => p.Key).FirstOrDefault();
        if (key != null && _cards.TryGetValue(key, out var el)) el.BringIntoView();
    }

    private FrameworkElement BuildCard(Grp g, Window owner, Action onChanged, Func<Grp, DataGrid>? gridFactory = null, Action? openShift = null)
    {
        var names = ReadNames(g.SenderDir);
        names.TryGetValue(g.Key, out var display);
        var four = $"{g.Shift} | {g.LotUnit} | {ShortMachine(g.Machine)} | {g.Date}";
        bool isNew = _newSince.ContainsKey(g.Key);

        var title = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(display) ? four : display + "   (" + four + ")",
            FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 6) };
        head.Children.Add(title);

        if (isNew)
        {
            head.Children.Add(new Border
            {
                Background = (Brush)Application.Current.FindResource("BadBrush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 1, 9, 1),
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "NEW", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 },
            });
        }

        var rename = new Button { Content = "RENAME", Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(12, 0, 0, 0) };
        rename.Click += (_, _) =>
        {
            if (ViewerMode.BmwwViewer) { MessageBox.Show(owner, ViewerMode.ReadOnlyMessage, "Rename group"); return; }       // VW-03
            var dlg = new RenameWindow(display ?? "") { Owner = owner };
            if (dlg.ShowDialog() != true) return;
            var err = WriteName(g.SenderDir, g.Key, dlg.NewName);
            if (err != null) MessageBox.Show(owner, "Could not save the name: " + err, "Rename group");
            onChanged();
        };
        // RENAME button inalis (hiniling ni Ceron); hindi na idinadagdag sa header ng group card.

        // Open file location: ang folder ng Excel ng group ([Sender folder]\group_lot_monitoring\[key].xlsx); kapag may file, naka-select ito sa Explorer
        var open = new Button { Content = "OPEN FILE LOCATION", Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Open the folder of this group's Excel file in File Explorer" };
        open.Click += (_, _) => OpenGroupLocation(g, owner);
        if (openShift == null) head.Children.Add(open);

        // S5-03e: EXPORT TO EXCEL (ang Dashboard ang gumagawa ng Excel mula sa laman ng screen; Save As)
        var export = new Button { Content = "EXPORT TO EXCEL", Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Export this group (with previous data of the wafer) to an Excel file you choose" };
        export.Click += (_, _) => GroupExcelExport.Export(g, owner);
        if (openShift == null) head.Children.Add(export);

        // Collapsible: ang NEW at ONGOING na group lang ang bukas sa umpisa; ang pinili ng user ang nananatili. Ang table ay ginagawa lang kapag binuksan.
        int done = g.Rows.Count(r => r.Status == "DONE");
        int ongoing = g.Rows.Count(r => r.Status == "ONGOING");
        bool isOpen = _open.TryGetValue(g.Key, out var chosen) ? chosen : (isNew || ongoing > 0);

        head.Children.Add(new TextBlock
        {
            Text = $"{g.Rows.Count} lots  \u00B7  {done} DONE" + (ongoing > 0 ? $"  \u00B7  {ongoing} ONGOING" : ""),
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
        });

        var toggle = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Width = 30, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Show / hide the table of this group" };
        head.Children.Insert(0, toggle);

        var bodyHost = new Border();
        FrameworkElement? body = null;
        void Show()
        {
            if (isOpen && body == null) body = BuildBody(g, owner, onChanged, gridFactory);
            bodyHost.Child = isOpen ? body : null;
            toggle.Content = isOpen ? "\u25BE" : "\u25B8";
        }
        void Toggle() { isOpen = !isOpen; _open[g.Key] = isOpen; Show(); }
        // combined (Per shift + Groups): ang laman ng group (limits, chart, table) ay nasa dialog, hindi na inline
        void OpenDialog()
        {
            ShowDialog(g, four, owner, onChanged, gridFactory!);
            if (_newSince.Remove(g.Key)) onChanged();
        }
        if (gridFactory != null)
        {
            // iisa na lang ang OPEN: sa shift card (OPEN) na ang limits (UCL / CL / LCL), chart at table ng lahat ng group; wala nang hiwalay na OPEN kada group
            isOpen = false;
            if (openShift != null) head.Children.Remove(toggle);
            else
            {
                toggle.Width = 64;
                toggle.Content = "OPEN";
                toggle.ToolTip = "Open the limits, chart and table of this group in a window";
                toggle.Click += (_, _) => OpenDialog();
            }
        }
        else
        {
        Show();
        toggle.Click += (_, _) => Toggle();
        title.Cursor = System.Windows.Input.Cursors.Hand;
        title.MouseLeftButtonUp += (_, _) => Toggle();
        }
        if (gridFactory != null)
        {
            title.Cursor = System.Windows.Input.Cursors.Hand;
            title.MouseLeftButtonUp += (_, _) => { if (openShift != null) openShift(); else OpenDialog(); };
        }

        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        box.Children.Add(head);
        box.Children.Add(bodyHost);
        var card = new Border { Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(8), Child = box, Background = (Brush)Application.Current.FindResource("PanelBrush"), Margin = new Thickness(0, 0, 0, 10) };
        card.MouseLeftButtonUp += (_, _) => { if (_newSince.Remove(g.Key)) onChanged(); };      // in-click = seen (lokal lang)
        try { BMWW.ButtonIcons.Apply(card); } catch { /* icon lang; ligtas laktawan */ }     // S4-29
        return card;
    }

    /// <summary>S4-15: limits ng wafer (UCL / CL / LCL), chart ng average ng bawat rowbar, at ang table. Ang limit ay galing sa wafer_limits.json ng machine.</summary>
    public static FrameworkElement BuildBody(Grp g, Window owner, Action onChanged, Func<Grp, DataGrid>? gridFactory = null, bool chartLeft = false)
    {
        bool known = g.LotUnit != "UNKNOWN";
        var limit = known ? WaferLimitStore.Read(g.SenderDir, g.LotUnit) : new WaferLimit();
        WaferLimitUi.Mark(g.Rows, limit);

        var body = new StackPanel();
        if (known) body.Children.Add(WaferLimitUi.BuildBar(g.SenderDir, g.LotUnit, limit, owner, onChanged));
        var chart = WaferLimitUi.BuildChart(g.Rows, limit);
        FrameworkElement table = gridFactory != null ? gridFactory(g) : BuildGrid(g);
        if (chart != null && chartLeft)
        {
            // Layout #2: chart sa kaliwa, table sa kanan (may sariling horizontal scroll ang table)
            var side = new Grid();
            side.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 370, MaxWidth = 560 });
            side.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star), MinWidth = 0 });
            chart.VerticalAlignment = VerticalAlignment.Top;
            chart.Margin = new Thickness(2, 0, 10, 8);
            table.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(table, 1);
            side.Children.Add(chart);
            side.Children.Add(table);
            body.Children.Add(side);
            return body;
        }
        if (chart != null) body.Children.Add(chart);
        else body.Children.Add(new TextBlock
        {
            Text = "No chart: no rowbar here has an AVERAGE yet. The AVERAGE is computed by BMWW on the machine PC after the lot is DONE.",
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 6),
        });
        body.Children.Add(table);
        return body;
    }

    /// <summary>MASTER UNIT ng lote: PASS / FAIL; ang value at UCL / CL / LCL ay nasa tooltip.</summary>
    public static DataGridTextColumn MasterUnitColumn()
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(LotRowVm.MuTip))));
        style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
        foreach (var (text, brush) in new[] { ("PASS", "OkBrush"), ("FAIL", "BadBrush") })
        {
            var t = new DataTrigger { Binding = new Binding(nameof(LotRowVm.MuText)), Value = text };
            t.Setters.Add(new Setter(TextBlock.ForegroundProperty, Application.Current.FindResource(brush)));
            style.Triggers.Add(t);
        }
        return new DataGridTextColumn
        {
            Header = "MASTER UNIT", Binding = new Binding(nameof(LotRowVm.MuText)), ElementStyle = style, MinWidth = 120, CanUserSort = false,
            Width = new DataGridLength(1, DataGridLengthUnitType.Auto),
        };
    }

    private static DataGrid BuildGrid(Grp g)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column, MaxHeight = 320, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            ItemsSource = g.Rows.OrderByDescending(r => r.StartTime).ToList(),
        };
        // Auto = kasya ang header at laman (walang cut-off); ang REMARKS ang pumupuno sa sobrang lapad
        void Col(string header, string path, double minWidth, bool fill = false) =>
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path), MinWidth = minWidth, CanUserSort = false,
                Width = new DataGridLength(1, fill ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Auto),
            });
        Col("ROWBAR NO.", nameof(LotRowVm.RowbarNo), 115);
        Col("BLOCK", nameof(LotRowVm.Block), 80);
        Col("START MEASURING TIME", nameof(LotRowVm.Start), 205);
        Col("END MEASURING TIME", nameof(LotRowVm.End), 205);
        Col("BARCODE", nameof(LotRowVm.RawBarcode), 140);
        // S4-15: AVERAGE ng rowbar; pulang cell na puti ang font kapag labas sa UCL / LCL ng wafer
        var avgStyle = new Style(typeof(TextBlock));
        var outside = new DataTrigger { Binding = new Binding(nameof(LotRowVm.AverageOut)), Value = true };
        outside.Setters.Add(new Setter(TextBlock.BackgroundProperty, Application.Current.FindResource("BadBrush")));
        outside.Setters.Add(new Setter(TextBlock.ForegroundProperty, Brushes.White));
        outside.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
        avgStyle.Triggers.Add(outside);
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = "AVERAGE", Binding = new Binding(nameof(LotRowVm.Average)), ElementStyle = avgStyle, MinWidth = 100, CanUserSort = false,
            Width = new DataGridLength(1, DataGridLengthUnitType.Auto),
        });
        grid.Columns.Add(LotGroupsView.MasterUnitColumn());
        Col("OPERATOR", nameof(LotRowVm.Operator), 120);
        Col("BAR TYPE", nameof(LotRowVm.BarType), 100);
        Col("PROJECT", nameof(LotRowVm.Project), 100);
        Col("PROJECT MODEL", nameof(LotRowVm.ProjectModel), 120);
        Col("PROJECT NAME", nameof(LotRowVm.ProjectName), 170);
        Col("REMARKS", nameof(LotRowVm.Note), 160, fill: true);
        Col("STATUS", nameof(LotRowVm.StatusText), 170);
        Col("TAG", nameof(LotRowVm.Tag), 130);
        Col("TYPE", nameof(LotRowVm.Type), 80);
        // green = DONE, red = ONGOING (kapareho ng main table)
        grid.LoadingRow += (_, e) =>
        {
            if (e.Row.Item is not LotRowVm r) return;
            e.Row.Background = r.Status == "DONE" ? new SolidColorBrush(Color.FromArgb(0x26, 0x2E, 0x7D, 0x4F))
                             : r.Status == "ONGOING" ? new SolidColorBrush(Color.FromArgb(0x33, 0xC0, 0x39, 0x2B)) : e.Row.Background;
            // S4-13: Incomplete = pulang row, puting font
            if (r.Tag == "Incomplete") { e.Row.Background = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)); e.Row.Foreground = Brushes.White; }
        };
        return grid;
    }

    public static void OpenGroupLocation(Grp g, Window owner)
    {
        try
        {
            var dir = string.IsNullOrWhiteSpace(g.SenderDir) ? "" : Path.Combine(g.SenderDir, Folder);
            if (dir.Length == 0 || !Directory.Exists(dir))
            {
                MessageBox.Show(owner, "The group folder was not found on the server yet:\n" + dir, "Open file location", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var file = ShiftFolder.Locate(dir, g.Key);
            var args = File.Exists(file) ? $"/select,\"{file}\"" : $"\"{dir}\"";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open group location", ex);
            MessageBox.Show(owner, "Could not open the folder.", "Open file location");
        }
    }

    private static string ShortMachine(string m)
    {
        var i = m.IndexOf('/');
        return i >= 0 ? m[(i + 1)..].Trim() : m;           // "MWWP1A01 / MWW 1" -> "MWW 1"
    }
}

/// <summary>Maliit na dialog: bagong pangalan ng group (blangko = balik sa apat na header). Ang key ng group ay hindi nagbabago.</summary>
public sealed class RenameWindow : Window
{
    private readonly TextBox _box = new() { Height = 32, FontSize = 14, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 60 };
    public string NewName => _box.Text.Trim();

    public RenameWindow(string current)
    {
        Title = "Rename group";
        Width = 380; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");
        _box.Text = current;

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = "Monitoring name (blank = use the 4 headers)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(_box);
        var ok = new Button { Content = "SAVE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 100, IsDefault = true };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Cancel", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Children = { ok, cancel } });
        Content = panel;
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); };
    }
}

/// <summary>Dialog ng isang group: limits, chart at table. Hindi nagba-block ang main window; puwedeng i-resize at i-maximize.</summary>
public sealed class GroupDetailWindow : Window
{
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(18, 12, 18, 18) };

    public GroupDetailWindow(string title, Window owner)
    {
        Title = title;
        Width = 1200; Height = 760; MinWidth = 700; MinHeight = 420;
        ResizeMode = ResizeMode.CanResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = owner;
        Style = (Style)Application.Current.FindResource("AppWindow");
        Content = _scroll;
    }

    /// <summary>Palitan ang laman; nananatili ang scroll position.</summary>
    public void Fill(FrameworkElement body)
    {
        double y = _scroll.VerticalOffset;
        _scroll.Content = body;
        _scroll.UpdateLayout();
        _scroll.ScrollToVerticalOffset(y);
    }
}
