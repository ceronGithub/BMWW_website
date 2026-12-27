using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BMWW;

/// <summary>
/// Sec 11 - Endorsement tab. Read-only; ang data ay galing sa Server path lang. Kada 10 segundo tinitingnan ang server
/// (sa background); kapag may nabago lang ang muling iginuguhit. Walang file = "No data".
/// Design B: isang pahina kada machine (tab). Bagong shift = malinis ang pahina (Master, Calibration, Trend, Lots ng shift na ito lang);
/// ang shift na katatapos ay kusang nase-save bilang PDF (Sec 11.5, EndorsementReport).
/// </summary>
public partial class EndorsementView : UserControl
{
    private AppSettings _settings = new();
    private bool _started;
    private int _busy;
    private string _signature = "\u0001";       // hindi kailanman tumutugma sa unang beses
    private DispatcherTimer? _timer;
    private List<EndorsementCard> _cards = new();
    // Sheet5 #182: huling na-load na data ng screen, para magamit sa report (PDF / print) na may pahina kada recipe
    private List<EndorsementMachine> _machines = new();
    private Dictionary<string, ImageSource?> _imgs = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _errs = new(StringComparer.OrdinalIgnoreCase);
    private string _shiftKey = "";

    /// <summary>True sa Monitor window (--monitor): read-only. Walang isinusulat sa Server path / Saving path (shift times, live Excel).</summary>
    public bool ReadOnly { get; set; }

    public EndorsementView()
    {
        InitializeComponent();
        UpdateActions();
    }

    public void Start(AppSettings s)
    {
        _settings = s;
        _started = true;
        _signature = "\u0001";
        if (!ReadOnly)
        {
            EndorsementPage.CaptureHandler = (title, source, target) => EndorsementCapture.Add(_settings, title, source, target);
        }
        if (!ReadOnly) _ = Task.Run(() => ServerShift.Write(s));        // shift times sa Server path para sa Dashboard
        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
    }

    public void UpdateSettings(AppSettings s)
    {
        if (!_started) { Start(s); return; }
        _settings = s;
        _signature = "\u0001";
        _ = RefreshAsync();
    }

    public void ShowTab()
    {
        if (_started) _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (!_started || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var s = _settings;
            if (string.IsNullOrWhiteSpace(s.ServerPath))
            {
                InfoText.Text = "No Server path is set. Set it in Settings (Change) to see the machines.";
                ShowCards(new List<EndorsementCard>());
                _signature = "\u0001";
                return;
            }

            var shiftKey = ShiftClock.KeyNow(s.Shifts);      // bagong shift = malinis ang pahina, kaya kasama sa signature
            var result = await Task.Run(() =>
            {
                var machines = EndorsementLoader.Load(s, out var reachable);
                var sig = shiftKey + "\n" + EndorsementCapture.Signature(s, shiftKey) + "\n" + EndorsementAutoImages.Signature(EndorsementReport.ServerRoot(s), shiftKey) + "\n" + string.Join("\n", machines.Select(m => m.Signature));
                // ihanda na ang mga larawan sa background (naka-freeze, hindi nakakandado ang file)
                var images = sig != _signature ? ReadImages(machines) : new Dictionary<string, (byte[]? Data, string Error)>(StringComparer.OrdinalIgnoreCase);
                return (machines, reachable, sig, images);
            });

            if (!ReferenceEquals(s, _settings)) return;

            if (!result.reachable)
            {
                InfoText.Text = "The Server path cannot be reached right now: " + EndorsementLoader.Root(s) + ". Will try again.";
                return;
            }

            var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
            InfoText.Text = result.machines.Count == 0
                ? "No data: no machine has sent anything to the Server path yet."
                : $"{ShiftLabelOf(shiftKey)}   |   {result.machines.Count} machine(s)   |   checked {time}   |   refreshes by itself when the server changes.";

            if (result.sig == _signature) return;
            _signature = result.sig;
            QueueLiveXlsx(s, shiftKey, result.machines, result.images);     // may nabago: i-update ang Excel ng shift na ito
            // i-decode ang mga larawan dito sa UI thread; kung pumalpak, itatabi ang dahilan
            DecodeImages(result.images, out var imgs, out var errs);
            _machines = result.machines; _imgs = imgs; _errs = errs; _shiftKey = shiftKey;
            ShowCards(result.machines.Select(m => BuildCard(m, imgs, errs, s.Shifts, shiftKey, true)).ToList());
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    // ---------- live Excel: ina-update ang Endorsement_[petsa]-[shift].xlsx ng shift ngayon kapag may nabago ----------
    // Bagong shift = bagong shiftKey = bagong file. Isang save lang ang sabay; ang pinakabago lang ang itatabi kung abala pa.

    private sealed record LiveXlsxJob(AppSettings S, string Key, List<EndorsementMachine> Machines,
        Dictionary<string, (byte[]? Data, string Error)> Images);

    private readonly object _xlsxLock = new();
    private LiveXlsxJob? _xlsxNext;
    private bool _xlsxBusy;

    private void QueueLiveXlsx(AppSettings s, string shiftKey, List<EndorsementMachine> machines,
        Dictionary<string, (byte[]? Data, string Error)> images)
    {
        if (ReadOnly) return;                            // Monitor: read-only, hindi sumusulat ng Excel
        if (machines.Count == 0 || string.IsNullOrWhiteSpace(shiftKey)) return;
        if (string.IsNullOrWhiteSpace(s.SavingPath) && string.IsNullOrWhiteSpace(s.ServerPath)) return;

        lock (_xlsxLock)
        {
            _xlsxNext = new LiveXlsxJob(s, shiftKey, machines, images);
            if (_xlsxBusy) return;
            _xlsxBusy = true;
        }

        _ = Task.Run(() =>
        {
            while (true)
            {
                LiveXlsxJob? job;
                lock (_xlsxLock)
                {
                    job = _xlsxNext;
                    _xlsxNext = null;
                    if (job == null) { _xlsxBusy = false; return; }
                }
                try
                {
                    // ang error (hal. nakabukas ang file sa Excel) ay nasa error.log; susubukan ulit sa susunod na pagbabago
                    EndorsementXlsx.Save(job.S, job.Key, job.Machines, job.Images);
                }
                catch (Exception ex) { ErrorTrap.Log("Endorsement live xlsx", ex); }
            }
        });
    }

    private static Dictionary<string, (byte[]? Data, string Error)> ReadImages(List<EndorsementMachine> machines)
    {
        var images = new Dictionary<string, (byte[]? Data, string Error)>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in machines)
        {
            if (m.MasterImage != null) images[m.MasterImage] = ImageLoader.ReadBytes(m.MasterImage);
            if (m.TrendImage != null) images[m.TrendImage] = ImageLoader.ReadBytes(m.TrendImage);
            if (m.TrendLatestImage != null) images[m.TrendLatestImage] = ImageLoader.ReadBytes(m.TrendLatestImage);
            foreach (var f in m.TrendMetricFiles.Concat(m.MasterTrendMetricFiles)) images[f.Path] = ImageLoader.ReadBytes(f.Path);
            if (m.MasterRepeat?.Png != null) images[m.MasterRepeat.Png] = ImageLoader.ReadBytes(m.MasterRepeat.Png);
            if (m.CalibrationRepeat?.Png != null) images[m.CalibrationRepeat.Png] = ImageLoader.ReadBytes(m.CalibrationRepeat.Png);
            if (m.Runs.Count > 1)                                    // Sheet5 #182: chart ng bawat recipe (fallback ng pahina kada recipe)
                foreach (var run in m.Runs)
                {
                    if (run.MasterImage != null) images[run.MasterImage] = ImageLoader.ReadBytes(run.MasterImage);
                    if (run.CalImage != null) images[run.CalImage] = ImageLoader.ReadBytes(run.CalImage);
                    if (run.TrendLatestImage != null) images[run.TrendLatestImage] = ImageLoader.ReadBytes(run.TrendLatestImage);      // Sheet5 #177
                    foreach (var f in run.TrendMetricFiles.Concat(run.MasterTrendMetricFiles)) images[f.Path] = ImageLoader.ReadBytes(f.Path);
                    if (run.MasterRepeat?.Png != null) images[run.MasterRepeat.Png] = ImageLoader.ReadBytes(run.MasterRepeat.Png);
                    if (run.CalibrationRepeat?.Png != null) images[run.CalibrationRepeat.Png] = ImageLoader.ReadBytes(run.CalibrationRepeat.Png);
                }
        }
        return images;
    }

    private static void DecodeImages(Dictionary<string, (byte[]? Data, string Error)> images,
        out Dictionary<string, ImageSource?> imgs, out Dictionary<string, string> errs)
    {
        imgs = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
        errs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in images)
        {
            if (kv.Value.Data == null) { imgs[kv.Key] = null; errs[kv.Key] = kv.Value.Error; continue; }
            var src = ImageLoader.Decode(kv.Value.Data, out var decodeError);
            imgs[kv.Key] = src;
            if (src == null) errs[kv.Key] = decodeError;
        }
    }

    /// <summary>Ipakita ang mga pahina bilang tab (isang tab kada machine); nananatili ang napiling machine.</summary>
    private void ShowCards(List<EndorsementCard> cards)
    {
        var keep = (MachineTabs.SelectedItem as EndorsementCard)?.Key;
        _cards = cards;
        MachineTabs.ItemsSource = cards.Count == 0 ? null : cards;
        EndorsementAttention.Apply(AttentionBox, AttentionText, cards);
        if (cards.Count > 0)
        {
            var idx = keep == null ? 0 : cards.FindIndex(c => c.Key == keep);
            MachineTabs.SelectedIndex = idx < 0 ? 0 : idx;
            Motion.FadeIn(MachineTabs, 0, 300);
        }
        UpdateActions();
    }

    private void UpdateActions()
    {
        bool any = _cards.Count > 0;
        PrintButton.IsEnabled = any;
        SaveButton.IsEnabled = any;
        EmailButton.IsEnabled = any || EndorsementReport.LatestPdf(_settings) != null;
        FolderButton.IsEnabled = !string.IsNullOrWhiteSpace(_settings.SavingPath) || !string.IsNullOrWhiteSpace(_settings.ServerPath);
    }

    private void ShowAction(string text, bool bad)
    {
        ActionText.Text = text;
        ActionText.Foreground = Res(bad ? "BadBrush" : "MutedBrush");
    }

    // ---------- report: shift snapshot (PDF), save, print, email ----------

    /// <summary>
    /// SHIFT HANDOVER: recommendation mula sa mga card ng shift na may key na ito (ang nakaraang shift), para sa lockdown dialog / reminder.
    /// Walang larawan na binabasa (mga KPI at lot lang ang kailangan). Null = hindi maabot ang Server path (susubukan ulit).
    /// </summary>
    public async Task<List<string>?> RecommendationForAsync(AppSettings s, string shiftKey)
    {
        try
        {
            var loaded = await Task.Run(() =>
            {
                var machines = EndorsementLoader.Load(s, out var reachable);
                return (machines, reachable);
            });
            if (!loaded.reachable) return null;
            var images = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
            var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var cards = loaded.machines.Select(m => BuildCard(m, images, errors, s.Shifts, shiftKey, false)).ToList();
            return ShiftRecommendation.From(cards);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Shift handover recommendation", ex);
            return null;
        }
    }

    /// <summary>
    /// Pagpasok ng bagong shift: kunin ang laman ng shift na katatapos (shiftKey = lumang shift), isang pahina kada machine,
    /// at i-save bilang PDF sa Saving path at Server path (endorsement\[petsa]-[shift]\). Tinatawag ng MainWindow.
    /// </summary>
    public async Task SaveShiftReportAsync(AppSettings s, string shiftKey)
    {
        if (string.IsNullOrWhiteSpace(shiftKey) || (string.IsNullOrWhiteSpace(s.SavingPath) && string.IsNullOrWhiteSpace(s.ServerPath))) return;
        try
        {
            var loaded = await Task.Run(() =>
            {
                var machines = EndorsementLoader.Load(s, out var reachable);
                return (machines, reachable, images: reachable ? ReadImages(machines) : new Dictionary<string, (byte[]? Data, string Error)>());
            });
            if (!loaded.reachable || loaded.machines.Count == 0) return;     // walang maabot na data: walang report

            DecodeImages(loaded.images, out var imgs, out var errs);
            var cards = loaded.machines.Select(m => BuildCard(m, imgs, errs, s.Shifts, shiftKey, false)).ToList();
            cards = AddRecipePages(loaded.machines, cards, imgs, errs, s.Shifts, shiftKey, false);      // Sheet5 #182: dagdag na pahina kada recipe
            var pages = EndorsementReport.RenderPages(cards);
            var saved = await Task.Run(() => EndorsementReport.SavePdf(s, shiftKey, pages));

            // Excel (.xlsx) ng parehong shift, sa parehong folder: lahat ng machine, Master / Calibration correl + chart, trend at lots ng shift
            var xlsx = await Task.Run(() => EndorsementXlsx.Save(s, shiftKey, loaded.machines, loaded.images));
            if (xlsx.Error != null) ErrorTrap.Log("Endorsement xlsx", new Exception(xlsx.Error));

            var file = saved.SavingFile ?? saved.ServerFile;
            if (file != null)
                ShowAction($"Shift report saved: {Path.GetFileName(file)}" + (saved.Error != null ? "   (" + saved.Error + ")" : ""), saved.Error != null);
            else if (saved.Error != null)
                ShowAction("The shift report could not be saved: " + saved.Error, true);
            UpdateActions();
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement shift report", ex);
        }
    }

    /// <summary>I-save bilang PDF ang pahina ngayon (shift na ito). Ibabalik ang path ng file, null kung pumalpak.</summary>
    private string? SaveLiveReport()
    {
        var key = ShiftClock.KeyNow(_settings.Shifts);
        var pages = EndorsementReport.RenderPages(ReportCards());
        var saved = EndorsementReport.SavePdf(_settings, key, pages);
        var file = saved.SavingFile ?? saved.ServerFile;
        if (file == null)
            ShowAction("The report could not be saved: " + (saved.Error ?? "set the Saving path or Server path in Settings."), true);
        else
            ShowAction($"Saved: {file}" + (saved.Error != null ? "   (" + saved.Error + ")" : ""), saved.Error != null);
        UpdateActions();
        return file;
    }

    /// <summary>
    /// Create Report: Excel na lang (hindi na PDF). Kung may Endorsement_[petsa]-[shift].xlsx na ang shift ngayon, ina-update; kung wala, ginagawa.
    /// Ang PDF ay ginagawa pa rin sa palitan ng shift (SaveShiftReportAsync) at kapag walang PDF ang EMAIL.
    /// </summary>
    private async void SavePdf_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        SaveButton.IsEnabled = false;
        try
        {
            var s = _settings;
            var key = ShiftClock.KeyNow(s.Shifts);
            var existed = new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) }
                .Any(root => root != null && File.Exists(Path.Combine(root, EndorsementReport.NameOf(key), EndorsementXlsx.FileName(key))));

            var loaded = await Task.Run(() =>
            {
                var machines = EndorsementLoader.Load(s, out var reachable);
                return (machines, reachable, images: reachable ? ReadImages(machines) : new Dictionary<string, (byte[]? Data, string Error)>());
            });
            if (!loaded.reachable || loaded.machines.Count == 0)
            {
                ShowAction("The Excel could not be saved: the Server path cannot be reached or has no machine data.", true);
                return;
            }

            var saved = await Task.Run(() => EndorsementXlsx.Save(s, key, loaded.machines, loaded.images));
            var file = saved.SavingFile ?? saved.ServerFile;
            if (file == null)
                ShowAction("The Excel could not be saved: " + (saved.Error ?? "set the Saving path or Server path in Settings."), true);
            else
                ShowAction((existed ? "Excel updated: " : "Excel created: ") + file + (saved.Error != null ? "   (" + saved.Error + ")" : ""), saved.Error != null);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement save excel", ex);
            ShowAction("The Excel could not be saved: " + ex.Message, true);
        }
        finally
        {
            SaveButton.IsEnabled = _cards.Count > 0;
            UpdateActions();
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        try
        {
            var pages = EndorsementReport.RenderPages(ReportCards());
            var title = "Endorsement " + ShiftLabelOf(ShiftClock.KeyNow(_settings.Shifts));
            ShowAction(EndorsementReport.Print(pages, title) ? "Sent to the printer." : "Print cancelled.", false);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement print", ex);
            ShowAction("Cannot print: " + ex.Message, true);
        }
    }

    private void Email_Click(object sender, RoutedEventArgs e)
    {
        if (EmailButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = EmailButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void EmailOutlook_Click(object sender, RoutedEventArgs e) => SendEmail(true);
    private void EmailGmail_Click(object sender, RoutedEventArgs e) => SendEmail(false);

    /// <summary>Bagong email na nakakabit ang pinakabagong report (PDF). Kung wala pang report, ise-save muna ang pahina ngayon.</summary>
    private void SendEmail(bool outlook)
    {
        try
        {
            var pdf = EndorsementReport.LatestPdf(_settings);
            if (pdf == null)
            {
                if (_cards.Count == 0) { ShowAction("There is no report to send yet.", true); return; }
                pdf = SaveLiveReport();
                if (pdf == null) return;
            }

            var label = Path.GetFileNameWithoutExtension(pdf);
            if (label.StartsWith("Endorsement_", StringComparison.OrdinalIgnoreCase)) label = label.Substring("Endorsement_".Length);
            var subject = "Endorsement - " + label;
            var body = "Endorsement report: " + label + Environment.NewLine +
                       "Attached: " + Path.GetFileName(pdf) + " (one page per machine; a machine with 2 or more recipes has one more page per recipe)." + Environment.NewLine + Environment.NewLine +
                       "Saved at: " + pdf;

            var error = outlook ? EndorsementReport.EmailOutlook(pdf, subject, body) : EndorsementReport.EmailGmail(pdf, subject, body);
            if (error != null) ShowAction(error, true);
            else ShowAction(outlook ? $"Outlook message opened with {Path.GetFileName(pdf)} attached. Press Send there."
                                    : $"Gmail opened. Drag {Path.GetFileName(pdf)} from the folder that opened into the message.", false);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement email", ex);
            ShowAction("Cannot create the email: " + ex.Message, true);
        }
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Buksan ang folder ng kasalukuyang shift (hal. 2026-12-20-Morning), Saving path muna bago Server path.
            // Kung wala pa ang folder na iyon, ang pangunahing reports folder ang bubuksan (hindi gagawa ng walang laman na folder).
            var current = EndorsementReport.NameOf(ShiftClock.KeyNow(_settings.Shifts));
            foreach (var r in new[] { EndorsementReport.SavingRoot(_settings), EndorsementReport.ServerRoot(_settings) })
            {
                if (r == null) continue;
                var dir = Path.Combine(r, current);
                if (!Directory.Exists(dir)) continue;
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                return;
            }

            var root = EndorsementReport.SavingRoot(_settings) ?? EndorsementReport.ServerRoot(_settings);
            if (root == null) return;
            Directory.CreateDirectory(root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{root}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement folder", ex);
            ShowAction("Cannot open the reports folder: " + ex.Message, true);
        }
    }

    // ---------- pagbuo ng pahina ----------

    private static string Time(DateTime? t) =>
        t.HasValue ? t.Value.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture) : "-";

    private static string ShortTime(DateTime? t) =>
        t.HasValue ? t.Value.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture) : "-";

    /// <summary>"2026-12-03|Morning" -> "Morning shift  |  2026-12-03".</summary>
    private static string ShiftLabelOf(string key)
    {
        var p = key.Split('|');
        return p.Length == 2 ? $"{p[1]} shift  |  {p[0]}" : key;
    }

    private static string Why(Dictionary<string, string> errors, string path) =>
        errors.TryGetValue(path, out var e) && e.Length > 0 ? e : "unknown reason";

    private Brush Res(string key) => (Brush)FindResource(key);

    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "-";

    private Brush StatusWordBrush(string word) => word.ToUpperInvariant() switch
    {
        "PASS" => Res("OkBrush"),
        "WARNING" => Res("WarnBrush"),
        "FAIL" => Res("BadBrush"),
        _ => Res("InkBrush")
    };

    private Brush LevelWordBrush(string level) => level.ToLowerInvariant() switch
    {
        "green" => Res("OkBrush"),
        "yellow" => Res("WarnBrush"),
        "red" => Res("BadBrush"),
        _ => Res("InkBrush")
    };

    /// <summary>Mga linya ng huling Master table: Barcode, Actual, Master, Diff at Level (blangko kung walang nabasa).</summary>
    private List<MasterLine> BuildMasterLines(EndorsementMachine m) => BuildMasterLines(m.MasterRows);

    private List<MasterLine> BuildMasterLines(IEnumerable<MasterReadingRow> rows)
    {
        var list = new List<MasterLine>();
        foreach (var r in rows)
        {
            var lvl = (r.Level ?? "").Trim();
            Brush back = Res("SubtleBrush"), fore = Res("MutedBrush");
            if (lvl.Equals("Green", StringComparison.OrdinalIgnoreCase)) { back = Res("OkSoftBrush"); fore = Res("OkBrush"); }
            else if (lvl.Equals("Yellow", StringComparison.OrdinalIgnoreCase)) { back = Res("WarnSoftBrush"); fore = Res("WarnBrush"); }
            else if (lvl.Equals("Red", StringComparison.OrdinalIgnoreCase)) { back = Res("BadSoftBrush"); fore = Res("BadBrush"); }
            list.Add(new MasterLine
            {
                Barcode = r.Barcode, ActualText = Num(r.Actual), MasterText = Num(r.Master), DiffText = Num(r.Diff),
                Level = lvl, LevelBack = back, LevelFore = fore
            });
        }
        return list;
    }

    /// <summary>Repeatability (Master o Calibration) ng machine: summary lines, table kada slider at chart. Walang file = No data.</summary>
    private RepeatBlock BuildRepeat(string title, string kind, RepeatFileData? d, Dictionary<string, ImageSource?> images,
        Dictionary<string, string> errors, Func<DateTime?, bool> inShift)
    {
        var b = new RepeatBlock { Title = title, NoDataText = $"No {kind} Repeatability yet." };
        if (d == null) return b;

        b.HasData = true;
        b.Note = Path.GetFileName(d.File) + "   |   updated " + Time(d.Time) + (inShift(d.Time) ? "" : "   (none made in this shift yet)");
        foreach (var (label, value) in d.Lines)
        {
            var brush = label.Equals("Status", StringComparison.OrdinalIgnoreCase) ? StatusWordBrush(value) : Res("InkBrush");
            b.Lines.Add(new RepeatLine { Label = label, Value = value, Brush = brush });
        }

        bool hasLast = d.Heads.Length == 6;          // Barcode, Master, huling record, Actual Avg, Avg Diff, Max Diff
        if (hasLast) b.LastHead = d.Heads[2];
        foreach (var r in d.Rows)
        {
            var v = r.Values;
            b.Rows.Add(hasLast
                ? new RepeatRow { Barcode = r.Barcode, Master = Num(v[0]), Last = Num(v[1]), ActualAvg = Num(v[2]), AvgDiff = Num(v[3]), MaxDiff = Num(v[4]) }
                : new RepeatRow { Barcode = r.Barcode, Master = Num(v[0]), ActualAvg = Num(v.ElementAtOrDefault(1)), AvgDiff = Num(v.ElementAtOrDefault(2)), MaxDiff = Num(v.ElementAtOrDefault(3)) });
        }

        if (d.Png != null && images.TryGetValue(d.Png, out var img))
        {
            b.Image = img;
            if (img == null) b.ImageNote = $"The chart cannot be loaded ({Why(errors, d.Png)}).";
        }
        return b;
    }

    /// <summary>Gawing mga item ng grid ang mga png ng parameter; kapag hindi ma-load ang isa, may note sa lugar niya.</summary>
    private static List<EndorsementMetricImage> MetricImages(List<TrendMetricFile> files, Dictionary<string, ImageSource?> images,
        Dictionary<string, string> errors)
    {
        var list = new List<EndorsementMetricImage>();
        foreach (var f in files)
        {
            images.TryGetValue(f.Path, out var src);
            list.Add(new EndorsementMetricImage
            {
                Label = f.Label,
                Source = src,
                Note = src == null ? $"cannot be loaded ({Why(errors, f.Path)})" : ""
            });
        }
        return list;
    }

    // ---------- Sheet5 #182 / #189-192: report (PDF / print / email) kada recipe ----------

    /// <summary>Mga card para sa report ng screen ngayon: ang mga card ng screen, may dagdag na pahina kada recipe ng machine na may 2 o higit pang recipe sa shift.</summary>
    private List<EndorsementCard> ReportCards() =>
        _machines.Count == 0 ? _cards : AddRecipePages(_machines, _cards, _imgs, _errs, _settings.Shifts, _shiftKey, true);

    /// <summary>
    /// Machine na may 2 o higit pang recipe sa shift (Master / Calibration na may @recipe sa pangalan ng file): ang unang pahina ay hindi nagbabago
    /// (may paalala lang ng mga recipe), tapos isang pahina kada recipe na Master, Calibration, Trend, Master trend at Repeatability ng recipe na iyon lang
    /// (Sheet5 #177; ang Lots ay nasa unang pahina). Isang recipe lang o walang recipe = walang nagbabago. Hindi nagta-throw.
    /// </summary>
    private List<EndorsementCard> AddRecipePages(List<EndorsementMachine> machines, List<EndorsementCard> cards, Dictionary<string, ImageSource?> images,
        Dictionary<string, string> errors, ShiftTimes shifts, string shiftKey, bool showActions)
    {
        var result = new List<EndorsementCard>();
        bool InShift(DateTime? t) => t.HasValue && ShiftClock.KeyAt(t.Value, shifts) == shiftKey;
        foreach (var card in cards)
        {
            try
            {
                var m = machines.FirstOrDefault(x => x.Pc + "|" + x.Sender == card.Key);
                var runs = m == null ? new List<RecipeRun>() : EndorsementXlsx.RunsInShift(m, InShift).Where(r => r.Recipe.Length > 0).ToList();
                if (m == null || runs.Count < 2) { result.Add(card); continue; }

                var first = BuildCard(m, images, errors, shifts, shiftKey, showActions);
                first.ShiftLabel += "   |   RECIPES: " + string.Join("; ", runs.Select(r => r.Recipe)) + "  (Master / Calibration, Trend and Repeatability of each recipe on the next pages)";
                result.Add(first);
                foreach (var run in runs) result.Add(BuildRecipeCard(m, run, images, errors, shifts, shiftKey, showActions, InShift));
            }
            catch (Exception ex)
            {
                ErrorTrap.Log("Endorsement recipe pages", ex);
                if (!result.Contains(card)) result.Add(card);
            }
        }
        return result;
    }

    /// <summary>Pahina ng isang recipe: Master, Calibration, Trend, Master trend at Repeatability ng recipe na iyon lang. Ang Lots ay nasa unang pahina ng machine.</summary>
    private EndorsementCard BuildRecipeCard(EndorsementMachine m, RecipeRun run, Dictionary<string, ImageSource?> images, Dictionary<string, string> errors,
        ShiftTimes shifts, string shiftKey, bool showActions, Func<DateTime?, bool> inShift)
    {
        var c = BuildCard(m, images, errors, shifts, shiftKey, showActions);
        c.ShiftLabel += "   |   RECIPE: " + run.Recipe;

        bool masterIn = EndorsementXlsx.RunMasterIn(m, run, inShift);
        bool calIn = EndorsementXlsx.RunCalIn(m, run, inShift);

        // Master ng recipe na ito
        c.MasterLines = masterIn ? BuildMasterLines(run.MasterRows) : new List<MasterLine>();
        c.MasterRecord = masterIn && !string.IsNullOrWhiteSpace(run.MasterRecord) ? "Record: " + run.MasterRecord : "";
        c.MasterText = masterIn ? $"Last Master: {(run.MasterStatus.Length > 0 ? run.MasterStatus : "-")} on {Time(run.MasterTime)}" : "No Master of this recipe in this shift.";
        c.MasterImage = null; c.MasterImageNote = "";
        if (masterIn && run.MasterImage != null && images.TryGetValue(run.MasterImage, out var mi)) c.MasterImage = mi;
        c.MasterFile = masterIn && run.MasterFile != null ? run.MasterFile : "";
        c.MasterFileName = c.MasterFile.Length > 0 ? Path.GetFileName(c.MasterFile) + "   (updated " + Time(File.GetLastWriteTime(c.MasterFile)) + ")" : "";

        // Calibration ng recipe na ito
        c.CalibrationLines = calIn ? BuildMasterLines(run.CalRows) : new List<MasterLine>();
        c.CalibrationRecord = calIn && !string.IsNullOrWhiteSpace(run.CalRecord) ? "Record: " + run.CalRecord : "";

        // KPI: Last Master, Last Calibration, Worst Slider ng recipe na ito
        var kMaster = new EndorsementKpi { Label = "LAST MASTER", Brush = Res("MutedBrush"), Sub = "No Master of this recipe" };
        if (masterIn) { kMaster.Value = run.MasterStatus.Length > 0 ? run.MasterStatus : "-"; kMaster.Brush = StatusWordBrush(run.MasterStatus); kMaster.Sub = ShortTime(run.MasterTime); }
        var kCal = new EndorsementKpi { Label = "LAST CALIBRATION", Brush = Res("MutedBrush"), Sub = "No Calibration of this recipe" };
        if (calIn) { kCal.Value = run.CalStatus.Length > 0 ? run.CalStatus : "-"; kCal.Brush = StatusWordBrush(run.CalStatus); kCal.Sub = ShortTime(run.CalTime); }
        var kWorst = new EndorsementKpi { Label = "WORST SLIDER", Brush = Res("MutedBrush"), Sub = "No Master reading" };
        var worst = masterIn ? run.MasterRows.Where(r => r.Diff.HasValue).OrderByDescending(r => Math.Abs(r.Diff!.Value)).FirstOrDefault() : null;
        if (worst != null) { kWorst.Value = worst.Barcode; kWorst.Brush = LevelWordBrush(worst.Level ?? ""); kWorst.Sub = "diff " + Num(worst.Diff); }
        c.Kpis = new List<EndorsementKpi> { kMaster, kCal, kWorst };
        c.FailDetailMaster = c.FailDetailCalibration = c.MissingCalibration = "";

        // ang ibang bahagi ay nasa unang pahina ng machine (hindi inuulit sa bawat recipe)
        const string onFirst = "On the first page of this machine.";
        c.TrendNativeFactory = null; c.MasterTrendNativeFactory = null;
        c.TrendImage = null; c.TrendLatestImage = null; c.TrendMetrics = new(); c.MasterTrendMetrics = new();
        c.TrendFile = ""; c.TrendOpenFile = ""; c.TrendImageNote = ""; c.TrendLatestNote = ""; c.MasterTrendNote = "";
        c.TrendImageCaption = ""; c.TrendLatestCaption = ""; c.TrendMetricsCaption = ""; c.MasterTrendMetricsCaption = "";

        // Sheet5 #177: Trend (ng shift na ito lang), Master trend at Repeatability ng recipe na ito lang
        bool latestIn = run.TrendLatestImage != null && inShift(run.TrendLatestTime);
        if (latestIn)
        {
            c.TrendLatestCaption = "trend_latest.png  -  latest run of this recipe, updated " + Time(run.TrendLatestTime);
            if (images.TryGetValue(run.TrendLatestImage!, out var tl)) c.TrendLatestImage = tl;
            else c.TrendLatestNote = $"trend_latest.png cannot be loaded ({Why(errors, run.TrendLatestImage!)}).";
        }
        var runTrendFiles = run.TrendMetricFiles.Where(f => inShift(f.Time)).ToList();
        c.TrendMetrics = MetricImages(runTrendFiles, images, errors);
        if (runTrendFiles.Count > 0)
            c.TrendMetricsCaption = "One chart per parameter  -  latest run of this recipe, updated " + Time(runTrendFiles.Max(f => f.Time));
        c.MasterTrendMetrics = MetricImages(run.MasterTrendMetricFiles, images, errors);
        if (run.MasterTrendMetricFiles.Count > 0)
            c.MasterTrendMetricsCaption = "One chart per parameter  -  all Data source 1 of this recipe, updated " + Time(run.MasterTrendMetricFiles.Max(f => f.Time));
        c.TrendText = c.HasTrendMetrics || c.HasMasterTrendMetrics || c.TrendLatestImage != null ? "" : "No Trend or Master trend of this recipe yet.";

        c.MasterRep = BuildRepeat("MASTER REPEATABILITY", "Master", run.MasterRepeat, images, errors, inShift);
        c.CalRep = BuildRepeat("CALIBRATION REPEATABILITY", "Calibration", run.CalibrationRepeat, images, errors, inShift);
        if (run.MasterRepeat == null) c.MasterRep.NoDataText = "No Master Repeatability of this recipe yet.";
        if (run.CalibrationRepeat == null) c.CalRep.NoDataText = "No Calibration Repeatability of this recipe yet.";
        c.HasLots = false; c.LotText = "Lots: " + onFirst; c.LotLines = new(); c.LotMore = ""; c.LotSummary = ""; c.LotTags = ""; c.LotNow = ""; c.LotUpdated = "";
        return c;
    }

    /// <summary>
    /// Buuin ang pahina ng isang machine para sa shift na shiftKey. Malinis sa bagong shift: ang Master (reading, chart, Excel),
    /// Calibration, Trend (latest run) at DONE na lots ay kasama lang kung nasa shift na ito; ang master trend (lahat ng Data source 1)
    /// at ang ONGOING na lots ay laging kasama.
    /// </summary>
    private EndorsementCard BuildCard(EndorsementMachine m, Dictionary<string, ImageSource?> images, Dictionary<string, string> errors,
        ShiftTimes shifts, string shiftKey, bool showActions)
    {
        bool InShift(DateTime? t) => t.HasValue && ShiftClock.KeyAt(t.Value, shifts) == shiftKey;

        var card = new EndorsementCard
        {
            Title = $"{m.Pc}  -  {m.Sender}",
            Key = m.Pc + "|" + m.Sender,
            ShowActions = showActions,
            ShiftLabel = ShiftLabelOf(shiftKey),
            GeneratedText = "Generated " + Time(DateTime.Now)
        };
        if (showActions) card.AutoImages = EndorsementAutoImages.Load(EndorsementReport.ServerRoot(_settings), shiftKey, m.Pc);     // Images tab (screen lang)

        // 11.1 status
        if (m.Status == null)
        {
            card.StatusText = "NO DATA";
            card.StatusBrush = Res("MutedBrush");
            card.StatusDetail = "No machine status file on the server yet.";
        }
        else
        {
            bool under = m.Status.State == MachineStatusRules.UnderMaint;
            card.StatusText = m.Status.State;
            card.StatusBrush = Res(under ? "BadBrush" : "OkBrush");
            var detail = new List<string>();
            if (under && !string.IsNullOrWhiteSpace(m.Status.Reason)) detail.Add(m.Status.Reason);
            if (m.Status.Manual) detail.Add("set manually");
            detail.Add("updated " + Time(m.Status.UpdatedAt));
            card.StatusDetail = string.Join("   |   ", detail);
        }

        // 11.2 master (ng shift na ito lang)
        bool masterDateIn = m.Status != null && InShift(m.Status.LastMasterDate);
        bool masterIn = InShift(m.MasterImageTime);
        var master = new List<string>();
        if (masterDateIn)
            master.Add($"Last Master: {m.Status!.LastMasterStatus} on {Time(m.Status.LastMasterDate)}");
        if (masterIn && m.StandardReading.HasValue)
            master.Add("Master unit standard reading: " + m.StandardReading.Value.ToString("0.0000", CultureInfo.InvariantCulture));
        card.MasterText = master.Count > 0 ? string.Join("   |   ", master) : "No Master yet in this shift.";
        if (masterIn)
        {
            card.MasterLines = BuildMasterLines(m);
            card.MasterRecord = string.IsNullOrWhiteSpace(m.MasterRecord) ? "" : "Record: " + m.MasterRecord;
            if (m.MasterImage != null && images.TryGetValue(m.MasterImage, out var mi))
            {
                card.MasterImage = mi;
                if (mi == null) card.MasterImageNote = $"The Master chart image cannot be loaded ({Why(errors, m.MasterImage)}): {m.MasterImage}";
            }
            if (m.MasterFile != null) { card.MasterFile = m.MasterFile; card.MasterFileName = Path.GetFileName(m.MasterFile) + "   (updated " + Time(File.GetLastWriteTime(m.MasterFile)) + ")"; }
        }

        // 11.3 trend: master_trend.png (lahat ng Data source 1, laging kasama), trend_latest.png (latest run, ng shift na ito lang) at ang master_trend.xlsx
        bool latestIn = m.TrendLatestImage != null && InShift(m.TrendLatestTime);
        card.TrendText = m.TrendImage == null && !latestIn && m.TrendFile == null ? "No data" : "";
        if (m.TrendImage != null)
        {
            card.TrendImageCaption = "master_trend.png  -  all Data source 1, updated " + Time(m.TrendTime);
            if (images.TryGetValue(m.TrendImage, out var ti)) card.TrendImage = ti;
        }
        if (latestIn)
        {
            card.TrendLatestCaption = "trend_latest.png  -  latest run, updated " + Time(m.TrendLatestTime);
            if (images.TryGetValue(m.TrendLatestImage!, out var tl)) card.TrendLatestImage = tl;
        }
        // isang png kada parameter: Trend (ng shift na ito lang) at Master trend (laging kasama)
        var trendFiles = m.TrendMetricFiles.Where(f => InShift(f.Time)).ToList();
        card.TrendMetrics = MetricImages(trendFiles, images, errors);
        if (trendFiles.Count > 0)
            card.TrendMetricsCaption = "One chart per parameter  -  latest run, updated " + Time(trendFiles.Max(f => f.Time));
        card.MasterTrendMetrics = MetricImages(m.MasterTrendMetricFiles, images, errors);
        if (m.MasterTrendMetricFiles.Count > 0)
            card.MasterTrendMetricsCaption = "One chart per parameter  -  all Data source 1, updated " + Time(m.MasterTrendMetricFiles.Max(f => f.Time));
        if (card.HasTrendMetrics || card.HasMasterTrendMetrics) card.TrendText = "";

        var trendNotes = new List<string>();
        if (m.TrendImage != null && card.TrendImage == null) trendNotes.Add($"master_trend.png cannot be loaded ({Why(errors, m.TrendImage)}).");
        if (latestIn && card.TrendLatestImage == null) trendNotes.Add($"trend_latest.png cannot be loaded ({Why(errors, m.TrendLatestImage!)}).");
        card.TrendImageNote = string.Join("  ", trendNotes);
        if (latestIn && card.TrendLatestImage == null) card.TrendLatestNote = $"trend_latest.png cannot be loaded ({Why(errors, m.TrendLatestImage!)}).";
        if (m.TrendImage != null && card.TrendImage == null) card.MasterTrendNote = $"master_trend.png cannot be loaded ({Why(errors, m.TrendImage)}).";
        {
            var openFile = m.TrendLatestImage ?? m.TrendMetricFiles.Select(f => f.Path).FirstOrDefault();
            if (!string.IsNullOrEmpty(openFile)) { card.TrendOpenFile = openFile; card.TrendOpenName = Path.GetFileName(openFile); }
        }
        if (m.TrendFile != null) { card.TrendFile = m.TrendFile; card.TrendFileName = Path.GetFileName(m.TrendFile) + "   (updated " + Time(File.GetLastWriteTime(m.TrendFile)) + ")"; }

        // 11.4 lots: ONGOING na lahat, ang DONE na natapos sa shift na ito, at sa NS: ang lot na nagsimula sa DS ng parehong araw
        var lotRows = m.Lots == null
            ? new List<LotRow>()
            : m.Lots.Rows.Where(r => r.Status == LotConfig.Ongoing || InShift(r.End ?? r.Start)
                || EndorsementLotScope.IsCombinedDayLot(r.Start, shifts, shiftKey)).ToList();
        bool combinedDayLots = lotRows.Any(r => EndorsementLotScope.IsCombinedDayLot(r.Start, shifts, shiftKey));
        if (m.Lots == null)
        {
            card.LotText = "No data";
        }
        else if (lotRows.Count == 0)
        {
            card.LotText = "No lots in this shift.";
            card.LotUpdated = "Updated " + Time(m.Lots.UpdatedAt);
        }
        else
        {
            card.HasLots = true;
            card.LotOngoing = lotRows.Count(r => r.Status == LotConfig.Ongoing);
            card.LotDone = lotRows.Count(r => r.Status == LotConfig.Done);
            card.LotUnknown = lotRows.Count(r => r.Unknown);
            card.LotTags = string.Join(",  ", lotRows.Where(r => !string.IsNullOrEmpty(r.Tag)).GroupBy(r => r.Tag)
                .Select(g => $"{g.Key}: {g.Count()}"));
            var summary = $"ONGOING {card.LotOngoing}   |   DONE {card.LotDone}   |   WITHOUT BARCODE {card.LotUnknown}";
            if (combinedDayLots) summary += "   |   includes Morning (DS) lots";
            card.LotSummary = card.HasLotTags ? summary + "   |   Tags - " + card.LotTags : summary;
            int maxLines = showActions ? int.MaxValue : 10;      // screen: lahat ng lot (may scroll); report: 10 lang para kasya sa pahina
            var ordered = lotRows.OrderByDescending(r => r.Status == LotConfig.Ongoing).ThenByDescending(r => r.Start).ToList();
            card.LotLines = ordered.Take(maxLines).Select(r => new LotLine
            {
                Barcode = r.BarcodeText, Wafer = r.Wafer, Rowbar = r.RowbarNo, Block = r.Block, BarType = r.SliderText,
                Start = r.Start.ToString("MM-dd hh:mm tt", CultureInfo.InvariantCulture),
                End = r.End.HasValue ? r.End.Value.ToString("MM-dd hh:mm tt", CultureInfo.InvariantCulture) : "",
                Status = r.Status, Tag = r.Tag,
                StatusBrush = Res(r.Status == LotConfig.Ongoing ? "WarnBrush" : "OkBrush")
            }).ToList();
            if (ordered.Count > maxLines) card.LotMore = $"+ {ordered.Count - maxLines} more lot(s). See the Lot Tracking tab for all of them.";
            card.LotUpdated = "Updated " + Time(m.Lots.UpdatedAt);
        }

        // Master / Calibration Repeatability
        card.MasterRep = BuildRepeat("MASTER REPEATABILITY", "Master", m.MasterRepeat, images, errors, InShift);
        card.CalRep = BuildRepeat("CALIBRATION REPEATABILITY", "Calibration", m.CalibrationRepeat, images, errors, InShift);

        // KPI strip: Last Master, Last Calibration, Worst Slider, Lots Now
        var kMaster = new EndorsementKpi { Label = "LAST MASTER", Brush = Res("MutedBrush"), Sub = "No Master in this shift" };
        if (masterDateIn)
        {
            kMaster.Value = m.Status!.LastMasterStatus.Length > 0 ? m.Status.LastMasterStatus : "-";
            kMaster.Brush = StatusWordBrush(m.Status.LastMasterStatus);
            kMaster.Sub = ShortTime(m.Status.LastMasterDate);
        }

        var kCal = new EndorsementKpi { Label = "LAST CALIBRATION", Brush = Res("MutedBrush"), Sub = "No Calibration in this shift" };
        if (m.Status != null && InShift(m.Status.LastCalibrationDate))
        {
            kCal.Value = m.Status.LastCalibrationPass ? "PASS" : "FAIL";
            kCal.Brush = Res(m.Status.LastCalibrationPass ? "OkBrush" : "BadBrush");
            kCal.Sub = ShortTime(m.Status.LastCalibrationDate);
        }

        // 2+ recipe: pinagsamang status (kapareho ng Excel); isang recipe: Repeatability ng recipe na iyon
        foreach (var (kpi, isMaster) in new[] { (kMaster, true), (kCal, false) })
        {
            var all = EndorsementXlsx.RecipeStatus(m, InShift, isMaster);
            if (all == null) continue;
            int cut = all.IndexOf(' ');
            kpi.Value = all.StartsWith("NOT RATED") ? "NOT RATED" : cut < 0 ? all : all[..cut];
            kpi.Brush = StatusWordBrush(kpi.Value);
            kpi.Sub = all.StartsWith("NOT RATED") ? all[9..].Trim() : cut < 0 ? "" : all[cut..].Trim();
            if (kpi.Value != "FAIL") continue;
            if (isMaster) card.FailDetailMaster = " " + kpi.Sub; else card.FailDetailCalibration = " " + kpi.Sub;
        }
        card.MissingCalibration = string.Join(", ", EndorsementXlsx.MissingCalibration(m, InShift));
        kMaster.Sub += EndorsementXlsx.EarlierNote(m, InShift, true);
        kCal.Sub += EndorsementXlsx.EarlierNote(m, InShift, false);
        var single = EndorsementXlsx.SingleRecipe(m, InShift);
        if (single != null)
        {
            card.MasterRep = BuildRepeat("MASTER REPEATABILITY", "Master", single.MasterRepeat, images, errors, InShift);
            card.CalRep = BuildRepeat("CALIBRATION REPEATABILITY", "Calibration", single.CalibrationRepeat, images, errors, InShift);
        }

        var kWorst = new EndorsementKpi { Label = "WORST SLIDER", Brush = Res("MutedBrush"), Sub = "No Master reading" };
        if (masterIn)
        {
            var worst = m.MasterRows.Where(r => r.Diff.HasValue).OrderByDescending(r => Math.Abs(r.Diff!.Value)).FirstOrDefault();
            if (worst != null)
            {
                kWorst.Value = worst.Barcode;
                kWorst.Brush = LevelWordBrush(worst.Level ?? "");
                kWorst.Sub = "diff " + Num(worst.Diff);
            }
        }

        var kLots = new EndorsementKpi { Label = "LOTS NOW", Brush = Res("MutedBrush"), Sub = m.Lots == null ? "No data" : "No lots in this shift" };
        if (card.HasLots)
        {
            kLots.Value = card.LotOngoing + " ONGOING";
            kLots.Brush = Res(card.LotOngoing > 0 ? "WarnBrush" : "InkBrush");
            kLots.Sub = card.LotDone + " DONE this shift";
        }

        card.Kpis = new List<EndorsementKpi> { kMaster, kCal, kWorst, kLots };
        return card;
    }
}
