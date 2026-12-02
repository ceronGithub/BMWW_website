using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Slider_lapping;

/// <summary>Isang machine card sa Endorsement tab (mga text at larawan na handa nang ipakita).</summary>
public class EndorsementCard
{
    public string Title { get; set; } = "";
    public string StatusText { get; set; } = "NO DATA";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string StatusDetail { get; set; } = "";
    public string MasterText { get; set; } = "";
    public bool HasMasterText => MasterText.Length > 0;
    public string MasterRecord { get; set; } = "";
    public bool HasMasterRecord => MasterRecord.Length > 0;
    public List<MasterLine> MasterLines { get; set; } = new();
    public bool HasMasterLines => MasterLines.Count > 0;
    public bool NoMaster => !HasMasterText && !HasMasterLines;
    public ImageSource? MasterImage { get; set; }
    public bool HasMasterImage => MasterImage != null;
    public string TrendText { get; set; } = "";
    public ImageSource? TrendImage { get; set; }
    public bool HasTrendImage => TrendImage != null;
    public string LotText { get; set; } = "";
    public bool HasLots { get; set; }
    public bool NoLots => !HasLots;
    public int LotOngoing { get; set; }
    public int LotDone { get; set; }
    public int LotUnknown { get; set; }
    public string LotTags { get; set; } = "";
    public bool HasLotTags => LotTags.Length > 0;
    public string LotNow { get; set; } = "";
    public bool HasLotNow => LotNow.Length > 0;
    public string LotUpdated { get; set; } = "";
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
/// </summary>
public partial class EndorsementView : UserControl
{
    private AppSettings _settings = new();
    private bool _started;
    private int _busy;
    private string _signature = "\u0001";       // hindi kailanman tumutugma sa unang beses
    private DispatcherTimer? _timer;

    public EndorsementView()
    {
        InitializeComponent();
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
                MachineList.ItemsSource = null;
                _signature = "\u0001";
                return;
            }

            var result = await Task.Run(() =>
            {
                var machines = EndorsementLoader.Load(s, out var reachable);
                var sig = string.Join("\n", machines.Select(m => m.Signature));
                // ihanda na ang mga larawan sa background (naka-freeze, hindi nakakandado ang file)
                var images = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
                if (sig != _signature)
                    foreach (var m in machines)
                    {
                        if (m.MasterImage != null) images[m.MasterImage] = LoadImage(m.MasterImage);
                        if (m.TrendImage != null) images[m.TrendImage] = LoadImage(m.TrendImage);
                    }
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
                : $"{result.machines.Count} machine(s)   |   checked {time}   |   refreshes by itself when the server changes.";

            if (result.sig == _signature) return;
            _signature = result.sig;
            Motion.Reload(MachineList, result.machines.Select(m => BuildCard(m, result.images)).ToList());   // pumapasok isa-isa (fade + slide)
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

    private static ImageSource? LoadImage(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.StreamSource = fs;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    private static string Time(DateTime? t) =>
        t.HasValue ? t.Value.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture) : "-";

    private Brush Res(string key) => (Brush)FindResource(key);

    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "-";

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

    private EndorsementCard BuildCard(EndorsementMachine m, Dictionary<string, ImageSource?> images)
    {
        var card = new EndorsementCard { Title = $"{m.Pc}  -  {m.Sender}" };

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

        // 11.2 master
        var master = new List<string>();
        if (m.Status != null && m.Status.LastMasterDate.HasValue)
            master.Add($"Last Master: {m.Status.LastMasterStatus} on {Time(m.Status.LastMasterDate)}");
        if (m.StandardReading.HasValue)
            master.Add("Master unit standard reading: " + m.StandardReading.Value.ToString("0.0000", CultureInfo.InvariantCulture));
        card.MasterText = string.Join("   |   ", master);
        card.MasterLines = BuildMasterLines(m);
        card.MasterRecord = string.IsNullOrWhiteSpace(m.MasterRecord) ? "" : "Record: " + m.MasterRecord;
        if (m.MasterImage != null && images.TryGetValue(m.MasterImage, out var mi)) card.MasterImage = mi;

        // 11.3 trend
        card.TrendText = m.TrendImage == null ? "No data" : "Updated " + Time(m.TrendTime);
        if (m.TrendImage != null && images.TryGetValue(m.TrendImage, out var ti)) card.TrendImage = ti;

        // 11.4 lots
        if (m.Lots == null || m.Lots.Rows.Count == 0)
        {
            card.LotText = "No data";
        }
        else
        {
            var rows = m.Lots.Rows;
            card.HasLots = true;
            card.LotOngoing = rows.Count(r => r.Status == LotConfig.Ongoing);
            card.LotDone = rows.Count(r => r.Status == LotConfig.Done);
            card.LotUnknown = rows.Count(r => r.Unknown);
            card.LotTags = string.Join(",  ", rows.Where(r => !string.IsNullOrEmpty(r.Tag)).GroupBy(r => r.Tag)
                .Select(g => $"{g.Key}: {g.Count()}"));
            card.LotNow = string.Join(",  ", rows.Where(r => r.Status == LotConfig.Ongoing).OrderByDescending(r => r.Start)
                .Select(r => $"{r.Barcode} ({r.Source})"));
            card.LotUpdated = "Updated " + Time(m.Lots.UpdatedAt);
        }
        return card;
    }
}
