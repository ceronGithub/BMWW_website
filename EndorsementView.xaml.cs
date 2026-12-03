using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Slider_lapping;

/// <summary>Isang KPI sa itaas ng pahina (Last Master, Last Calibration, Worst Slider, Lots Now).</summary>
public class EndorsementKpi
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "-";
    public string Sub { get; set; } = "";
    public Brush Brush { get; set; } = Brushes.Black;
}

/// <summary>Isang png ng isang parameter (Mean Offset, Stdev, ...) sa Trend o Master trend ng card.</summary>
public class EndorsementMetricImage
{
    public string Label { get; set; } = "";
    public ImageSource? Source { get; set; }
    public string Note { get; set; } = "";
    public bool HasSource => Source != null;
    public bool HasNote => Note.Length > 0;
}

/// <summary>Isang machine card sa Endorsement tab (mga text at larawan na handa nang ipakita).</summary>
public class EndorsementCard
{
    public string Title { get; set; } = "";
    public string Key { get; set; } = "";                       // PC|Sender (para manatili ang napiling tab)
    public string ShiftLabel { get; set; } = "";                // hal. "Morning shift  |  2026-12-03"
    public string GeneratedText { get; set; } = "";
    public List<EndorsementKpi> Kpis { get; set; } = new();
    public string StatusText { get; set; } = "NO DATA";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string StatusDetail { get; set; } = "";

    /// <summary>True sa tab (may Open Path Directory); false sa report na PDF / print.</summary>
    public bool ShowActions { get; set; } = true;

    public string MasterText { get; set; } = "";
    public bool HasMasterText => MasterText.Length > 0;
    public string MasterRecord { get; set; } = "";
    public bool HasMasterRecord => MasterRecord.Length > 0;
    public List<MasterLine> MasterLines { get; set; } = new();
    public bool HasMasterLines => MasterLines.Count > 0;
    public bool NoMaster => !HasMasterText && !HasMasterLines && !HasMasterImage && !HasMasterFile;
    public string MasterFile { get; set; } = "";
    public string MasterFileName { get; set; } = "";
    public bool HasMasterFile => MasterFile.Length > 0;
    public bool HasMasterFileUi => ShowActions && HasMasterFile;
    public string MasterImageNote { get; set; } = "";
    public bool HasMasterImageNote => MasterImageNote.Length > 0;
    public ImageSource? MasterImage { get; set; }
    public bool HasMasterImage => MasterImage != null;
    public bool NoMasterImage => MasterImage == null && !HasMasterImageNote;
    public string TrendText { get; set; } = "";
    public bool HasTrendText => TrendText.Length > 0;
    public ImageSource? TrendImage { get; set; }
    public bool HasTrendImage => TrendImage != null;
    public string TrendImageCaption { get; set; } = "";
    public ImageSource? TrendLatestImage { get; set; }
    public bool HasTrendLatestImage => TrendLatestImage != null;
    public string TrendLatestCaption { get; set; } = "";
    public string TrendFile { get; set; } = "";
    public string TrendFileName { get; set; } = "";
    public bool HasTrendFile => TrendFile.Length > 0;
    public bool HasTrendFileUi => ShowActions && HasTrendFile;
    public string TrendImageNote { get; set; } = "";
    public bool HasTrendImageNote => TrendImageNote.Length > 0;
    public string TrendLatestNote { get; set; } = "";
    public bool HasTrendLatestNote => TrendLatestNote.Length > 0;
    // Trend: isang png kada parameter; kapag wala pa ang mga iyon, ang pinagsamang trend_latest.png
    public List<EndorsementMetricImage> TrendMetrics { get; set; } = new();
    public bool HasTrendMetrics => TrendMetrics.Count > 0;
    public string TrendMetricsCaption { get; set; } = "";
    public bool ShowTrendLatestImage => !HasTrendMetrics && HasTrendLatestImage;
    public bool NoTrendLatest => !HasTrendMetrics && TrendLatestImage == null && !HasTrendLatestNote;
    public string MasterTrendNote { get; set; } = "";
    public bool HasMasterTrendNote => MasterTrendNote.Length > 0;
    // Master trend: isang png kada parameter; kapag wala pa ang mga iyon, ang pinagsamang master_trend.png
    public List<EndorsementMetricImage> MasterTrendMetrics { get; set; } = new();
    public bool HasMasterTrendMetrics => MasterTrendMetrics.Count > 0;
    public string MasterTrendMetricsCaption { get; set; } = "";
    public bool ShowMasterTrendImage => !HasMasterTrendMetrics && HasTrendImage;
    public bool NoMasterTrend => !HasMasterTrendMetrics && TrendImage == null && !HasTrendFile && !HasMasterTrendNote;
    public string LotText { get; set; } = "";
    public bool HasLots { get; set; }
    public bool NoLots => !HasLots;
    public int LotOngoing { get; set; }
    public int LotDone { get; set; }
    public int LotUnknown { get; set; }
    public string LotTags { get; set; } = "";
    public bool HasLotTags => LotTags.Length > 0;
    public string LotSummary { get; set; } = "";
    public string LotNow { get; set; } = "";
    public bool HasLotNow => LotNow.Length > 0;
    public string LotUpdated { get; set; } = "";
    public List<LotLine> LotLines { get; set; } = new();
    public bool HasLotLines => LotLines.Count > 0;
    public string LotMore { get; set; } = "";
    public bool HasLotMore => LotMore.Length > 0;
}

/// <summary>Isang linya sa lot table ng footer (parehong column ng Lot Tracking tab).</summary>
public class LotLine
{
    public string Barcode { get; set; } = "";
    public string Wafer { get; set; } = "";
    public string Rowbar { get; set; } = "";
    public string Block { get; set; } = "";
    public string BarType { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public string Status { get; set; } = "";
    public string Tag { get; set; } = "";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
}

/// <summary>Isang linya sa Master table ng card (may kulay ang Level).</summary>
public class MasterLine
{
    public string Barcode { get; set; } = "";
    public string ActualText { get; set; } = "";
    public string MasterText { get; set; } = "";
    public string DiffText { get; set; } = "";
    public string Level { get; set; } = "";
    public Brush LevelBack { get; set; } = Brushes.Transparent;
    public Brush LevelFore { get; set; } = Brushes.Gray;
}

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
                var sig = shiftKey + "\n" + string.Join("\n", machines.Select(m => m.Signature));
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
            // i-decode ang mga larawan dito sa UI thread; kung pumalpak, itatabi ang dahilan
            DecodeImages(result.images, out var imgs, out var errs);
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

    private static Dictionary<string, (byte[]? Data, string Error)> ReadImages(List<EndorsementMachine> machines)
    {
        var images = new Dictionary<string, (byte[]? Data, string Error)>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in machines)
        {
            if (m.MasterImage != null) images[m.MasterImage] = ImageLoader.ReadBytes(m.MasterImage);
            if (m.TrendImage != null) images[m.TrendImage] = ImageLoader.ReadBytes(m.TrendImage);
            if (m.TrendLatestImage != null) images[m.TrendLatestImage] = ImageLoader.ReadBytes(m.TrendLatestImage);
            foreach (var f in m.TrendMetricFiles.Concat(m.MasterTrendMetricFiles)) images[f.Path] = ImageLoader.ReadBytes(f.Path);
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
            var pages = EndorsementReport.RenderPages(cards);
            var saved = await Task.Run(() => EndorsementReport.SavePdf(s, shiftKey, pages));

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
        var pages = EndorsementReport.RenderPages(_cards);
        var saved = EndorsementReport.SavePdf(_settings, key, pages);
        var file = saved.SavingFile ?? saved.ServerFile;
        if (file == null)
            ShowAction("The report could not be saved: " + (saved.Error ?? "set the Saving path or Server path in Settings."), true);
        else
            ShowAction($"Saved: {file}" + (saved.Error != null ? "   (" + saved.Error + ")" : ""), saved.Error != null);
        UpdateActions();
        return file;
    }

    private void SavePdf_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        try { SaveLiveReport(); }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement save pdf", ex);
            ShowAction("The report could not be saved: " + ex.Message, true);
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_cards.Count == 0) return;
        try
        {
            var pages = EndorsementReport.RenderPages(_cards);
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
                       "Attached: " + Path.GetFileName(pdf) + " (one page per machine)." + Environment.NewLine + Environment.NewLine +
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
            var latest = EndorsementReport.LatestPdf(_settings);
            if (latest != null) { EndorsementReport.Reveal(latest); return; }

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
    private List<MasterLine> BuildMasterLines(EndorsementMachine m)
    {
        var list = new List<MasterLine>();
        foreach (var r in m.MasterRows)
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
        if (m.TrendFile != null) { card.TrendFile = m.TrendFile; card.TrendFileName = Path.GetFileName(m.TrendFile) + "   (updated " + Time(File.GetLastWriteTime(m.TrendFile)) + ")"; }

        // 11.4 lots: ONGOING na lahat, at ang DONE na natapos sa shift na ito
        var lotRows = m.Lots == null
            ? new List<LotRow>()
            : m.Lots.Rows.Where(r => r.Status == LotConfig.Ongoing || InShift(r.End ?? r.Start)).ToList();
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
            card.LotSummary = card.HasLotTags ? summary + "   |   Tags - " + card.LotTags : summary;
            const int maxLines = 10;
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
