using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Slider_lapping;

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

        // naghihintay na mga run sa Data source 4
        var ds4 = (s.DataSource4 ?? "").Trim();
        if (ds4.Length == 0) snap.Ds4Message = "Data source 4 is not set in Settings.";
        else if (!Directory.Exists(ds4)) snap.Ds4Message = "Data source 4 cannot be found: " + ds4;
        else
        {
            var used = new HashSet<string>(MasterUnitProcessor.LoadState(s).UsedRuns, StringComparer.OrdinalIgnoreCase);
            var waiting = MasterUnitProcessor.Scan(ds4).Where(r => r.Complete && !used.Contains(r.Key)).ToList();
            snap.PendingRuns = waiting.Count;
            foreach (var g in waiting.GroupBy(r => r.Barcode, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                int n = g.Count();
                int missing = MasterUnitConfig.RunsNeeded - n;
                snap.Pending.Add(new MasterUnitPendingRow
                {
                    Barcode = g.Key,
                    RunsText = n + " / " + MasterUnitConfig.RunsNeeded,
                    LatestText = g.Max(r => r.Time).ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture),
                    Note = missing > 0 ? $"{missing} more complete run(s) needed" : "Ready; computes after a PASS Calibration",
                });
            }
            snap.Signature += "ds4:" + waiting.Count + ":" + string.Join(",", waiting.Select(r => r.Key)) + ";";
        }
        return snap;
    }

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
            ? "No master unit result yet. It is created automatically once 5 complete runs of a master slider are read after a PASS Calibration."
            : "Result file - " + snap.Source;
        StatusText.Text = snap.Ds4Message;
    }
}
