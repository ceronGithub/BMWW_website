using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace BMWW;

/// <summary>Isang master slider sa table ng Master Unit tab.</summary>
public class MasterUnitRow
{
    public string Barcode { get; set; } = "";
    public string AverageText { get; set; } = "";
    public int ValueCount { get; set; }
    public string ComputedText { get; set; } = "";
    public string FilesText { get; set; } = "";
}

/// <summary>Barcode na may mga kumpletong run na hindi pa nagagamit (naghihintay ng 5).</summary>
public class MasterUnitPendingRow
{
    public string Barcode { get; set; } = "";
    public string RunsText { get; set; } = "";
    public string LatestText { get; set; } = "";
    public string Note { get; set; } = "";
}

/// <summary>
/// Master Unit tab. Walang pindutan para mag-compute: awtomatiko ito (MachineStatusDetector -> MasterUnitProcessor.Process) at ang
/// resulta ay isinusulat sa Saving path at Server path (master_unit folder). Ang tab na ito ay binabasa lang ang resulta
/// (Saving path muna; kung wala, ang Server path) at kusang nag-a-update kapag may nabago.
/// </summary>
public partial class MasterUnitView : UserControl
{
    private AppSettings _settings = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private string _lastSignature = "";
    private int _loading;

    public MasterUnitView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };   // S4-29: icon, lalim, fade-in
        ChartAnimator.Attach(this);                    // S4-10b: replay ng draw animation kada 60 segundo
        _timer.Tick += async (_, _) => { if (IsVisible) await LoadAsync(false); };
    }

    public void Start(AppSettings s)
    {
        _settings = s;
        _timer.Start();
        _ = LoadAsync(true);
    }

    public void UpdateSettings(AppSettings s)
    {
        _settings = s;
        _lastSignature = "";
        _ = LoadAsync(true);
    }

    /// <summary>Binuksan ang tab.</summary>
    public void ShowTab() => _ = LoadAsync(true);

    /// <summary>Kakatapos lang mag-compute ang detector.</summary>
    public void NotifyUpdated() => _ = LoadAsync(true);

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync(true);

    private void OpenSaving_Click(object sender, RoutedEventArgs e) => OpenFolder(Mirror.SavingDir(_settings, MasterUnitConfig.Folder), "Saving path");
    private void OpenServer_Click(object sender, RoutedEventArgs e) => OpenFolder(Mirror.ServerDir(_settings, MasterUnitConfig.Folder), "Server path");

    private void OpenFolder(string? dir, string label)
    {
        if (string.IsNullOrWhiteSpace(dir)) { StatusText.Text = label + " is not set in Settings."; return; }
        try
        {
            if (!Directory.Exists(dir)) { StatusText.Text = "Nothing saved yet in the " + label + ": " + dir; return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { StatusText.Text = "Cannot open the folder: " + ex.Message; }
    }

    private class Snapshot
    {
        public MasterUnitData? Data;
        public string Source = "";
        public List<MasterUnitPendingRow> Pending = new();
        public int PendingRuns;
        public string Ds4Message = "";
        public string Signature = "";
        public MasterUnitHistory History = new();
    }

    private async Task LoadAsync(bool force)
    {
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        try
        {
            var s = _settings;
            var snap = await Task.Run(() => Read(s));
            if (!force && snap.Signature == _lastSignature) return;
            _lastSignature = snap.Signature;
            Show(snap);
        }
        catch (Exception ex) { ErrorTrap.Log("Master unit tab", ex); StatusText.Text = "Cannot read the Master unit: " + ex.Message; }
        finally { Interlocked.Exchange(ref _loading, 0); }
    }

    private static Snapshot Read(AppSettings s)
    {
        var snap = new Snapshot();

        // resulta: Saving path muna, kung wala ay ang Server path
        foreach (var (dir, label) in new[] { (Mirror.SavingDir(s, MasterUnitConfig.Folder), "Saving path"), (Mirror.ServerDir(s, MasterUnitConfig.Folder), "Server path") })
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var p = Path.Combine(dir, MasterUnitConfig.JsonFile);
            if (!File.Exists(p)) continue;
            try
            {
                snap.Data = JsonSerializer.Deserialize<MasterUnitData>(File.ReadAllText(p));
                snap.Source = label + ": " + p;
                snap.Signature += p + "|" + File.GetLastWriteTimeUtc(p).Ticks + ";";
                break;
            }
            catch { /* sira o ginagamit pa: subukan ang susunod */ }
        }

        try
        {
            snap.History = MasterUnitProcessor.LoadHistory(s);
            snap.Signature += "hist:" + snap.History.Entries.Count + ":" + (snap.History.Entries.Count > 0 ? snap.History.Entries[^1].At.Ticks : 0) + ";";
        }
        catch { /* walang history: ang chart ay gagamit ng kasalukuyang average */ }

        // naghihintay na mga run sa Data source 4
        var ds4 = (s.DataSource4 ?? "").Trim();
        if (ds4.Length == 0) snap.Ds4Message = "Data source 4 is not set in Settings.";
        else if (!Directory.Exists(ds4)) snap.Ds4Message = "Data source 4 cannot be found: " + ds4;
        else
        {
            var used = new HashSet<string>(MasterUnitProcessor.LoadState(s).UsedRuns, StringComparer.OrdinalIgnoreCase);
            var waiting = MasterUnitProcessor.Scan(ds4).Where(r => !used.Contains(r.Key)).ToList();
            snap.PendingRuns = waiting.Count(r => r.Complete);
            bool passed = MachineStatusStore.Load(s).CalibrationAllowsMasterUnit;
            var sessions = MasterUnitProcessor.Sessions(waiting, DateTime.Now);
            foreach (var x in sessions.OrderByDescending(x => x.Latest))
                snap.Pending.Add(new MasterUnitPendingRow
                {
                    Barcode = x.Barcode,
                    RunsText = x.Good.Count + " / " + MasterUnitConfig.RunsNeeded,
                    LatestText = Stamp(x.Latest),
                    Note = Reason(x, passed),
                });
        }

        // naka-record na INCOMPLETE na wala na sa mga naghihintay
        var shown = new HashSet<string>(snap.Pending.Select(p => p.Barcode + p.LatestText), StringComparer.OrdinalIgnoreCase);
        foreach (var x in (snap.Data?.Incomplete ?? new()).OrderByDescending(x => x.Latest).Take(10))
            if (!shown.Contains(x.Barcode + Stamp(x.Latest)))
                snap.Pending.Add(new MasterUnitPendingRow
                {
                    Barcode = x.Barcode,
                    RunsText = x.Runs + " / " + MasterUnitConfig.RunsNeeded,
                    LatestText = Stamp(x.Latest),
                    Note = "INCOMPLETE (not used in the standard reading)" + NoValueText(x.Runs, x.NoValueRuns),
                });

        foreach (var p in snap.Pending) snap.Signature += p.Barcode + p.RunsText + p.LatestText + p.Note + ";";
        snap.Signature += "ds4:" + snap.PendingRuns + snap.Ds4Message + ";";
        return snap;
    }

    private static string Stamp(DateTime t) => t.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);

    /// <summary>Bakit wala pang record ang test session na ito.</summary>
    private static string Reason(MasterUnitSession x, bool calibrationPassed)
    {
        int missing = MasterUnitConfig.RunsNeeded - x.Good.Count;
        string text =
            x.Unreadable ? "A file could not be read; will retry" :
            !calibrationPassed ? "Waiting for a PASS Calibration" :
            x.Ongoing ? "Run ongoing" :
            missing <= 0 ? "Ready; computing" :
            x.Idle ? $"INCOMPLETE; {missing} more complete run(s) needed" :
            $"{missing} more complete run(s) needed";
        return text + NoValueText(x.Good.Count, x.NoValue.Count);
    }

    private static string NoValueText(int good, int noValue) =>
        noValue == 0 ? "" :
        $"; {noValue} run(s) with no value (failed)" + (good == 0 && noValue >= MasterUnitConfig.ShiftErrorRuns ? " - possible shift error" : "");

    private void Show(Snapshot snap)
    {
        var d = snap.Data;
        var inv = CultureInfo.InvariantCulture;

        StandardText.Text = d?.StandardReading?.ToString("0.####", inv) ?? "-";
        UpdatedText.Text = d == null || d.UpdatedAt == default ? "-" : d.UpdatedAt.ToString("yyyy-MM-dd hh:mm:ss tt", inv);
        CountText.Text = (d?.Items.Count ?? 0).ToString(inv);
        WaitingText.Text = snap.PendingRuns.ToString(inv);

        ItemGrid.ItemsSource = (d?.Items ?? new()).OrderBy(i => i.Barcode, StringComparer.OrdinalIgnoreCase).Select(i => new MasterUnitRow
        {
            Barcode = i.Barcode,
            AverageText = i.Average.ToString("0.####", inv),
            ValueCount = i.ValueCount,
            ComputedText = i.ComputedAt.ToString("yyyy-MM-dd hh:mm:ss tt", inv),
            FilesText = string.Join(" | ", i.Files),
        }).ToList();
        PendingGrid.ItemsSource = snap.Pending;

        InfoText.Text = snap.Data == null
            ? "No master unit result yet. It is created automatically once a complete run with values is read after a PASS Calibration."
            : "Result file - " + snap.Source;
        StatusText.Text = snap.Ds4Message;
        _chartData = snap.Data; _chartHistory = snap.History;
        FillBarcodes();
    }

    // ---- S4-10b: chart ----
    private MasterUnitData? _chartData;
    private MasterUnitHistory _chartHistory = new();
    private bool _fillingCombo;

    private void FillBarcodes()
    {
        var codes = (_chartData?.Items.Select(i => i.Barcode) ?? Enumerable.Empty<string>())
            .Concat(_chartHistory.Entries.Select(e => e.Barcode))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(b => b, StringComparer.OrdinalIgnoreCase).ToList();
        var keep = BarcodeCombo.SelectedItem as string;
        _fillingCombo = true;
        BarcodeCombo.ItemsSource = codes;
        BarcodeCombo.SelectedItem = keep != null && codes.Contains(keep, StringComparer.OrdinalIgnoreCase)
            ? codes.First(c => string.Equals(c, keep, StringComparison.OrdinalIgnoreCase))
            : codes.FirstOrDefault();
        _fillingCombo = false;
        RenderChart();
    }

    private void BarcodeCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_fillingCombo) RenderChart();
    }

    private void RenderChart()
    {
        var code = BarcodeCombo.SelectedItem as string;
        if (code == null)
        {
            ChartHost.Content = null;
            ChartNote.Text = "No master unit result yet, so there is nothing to chart.";
            return;
        }
        var pts = _chartHistory.Entries.Where(e => string.Equals(e.Barcode, code, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.At).Select(e => (e.At, e.Average)).ToList();
        var item = _chartData?.Items.FirstOrDefault(i => string.Equals(i.Barcode, code, StringComparison.OrdinalIgnoreCase));
        if (pts.Count == 0 && item != null) pts.Add((item.ComputedAt, item.Average));      // wala pang history: ang kasalukuyang average lang
        ChartNote.Text = pts.Count <= 1
            ? "One point so far. A new point is added every time this master slider is computed (every 5 complete runs)."
            : pts.Count + " computes. Dashed green line = STANDARD READING (CL). Red band = LCL to UCL; a red point is FAIL.";
        ChartHost.Content = MasterUnitChart.Build(code, pts, _chartData?.StandardReading, _settings.MasterUnitLimits);   // CL = standard reading ng BMWW (kapareho ng Lot tracking)
        Dispatcher.BeginInvoke(new Action(() => ChartAnimator.Replay(ChartHost)), DispatcherPriority.Loaded);
    }
}
