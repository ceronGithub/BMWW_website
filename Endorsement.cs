using System.IO;
using System.Text;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Sec 11 - Endorsement tab. Read-only; ang lahat ng data ay galing sa SERVER PATH lang:
///   [Server path]\sender\[PC]\[Sender]\machine_status\machine_status.json      (11.1 status ng machine)
///   [Server path]\sender\[PC]\[Sender]\Correlation\Master\[petsa]-[Shift]-[Sender].png   (11.2 chart ng huling Master)
///   [Server path]\sender\[PC]\[Sender]\master_unit\master_unit.json            (11.2 standard reading)
///   [Server path]\sender\[PC]\[Sender]\trend\master_trend.png                  (11.3 trend chart)
///   [Server path]\sender\[PC]\[Sender]\lot_tracking\lot_tracking.json          (11.4 lot monitoring)
/// Walang file = "No data" sa bahaging iyon.
/// </summary>
public class EndorsementMachine
{
    public string Pc { get; set; } = "";
    public string Sender { get; set; } = "";

    public MachineStatusData? Status { get; set; }
    public string? MasterImage { get; set; }
    public DateTime? MasterImageTime { get; set; }
    public double? StandardReading { get; set; }
    public string? TrendImage { get; set; }
    public DateTime? TrendTime { get; set; }
    public LotState? Lots { get; set; }

    /// <summary>Pinagsamang pangalan + oras ng mga file; kapag nagbago, nagbago ang laman sa server.</summary>
    public string Signature { get; set; } = "";
}

public static class EndorsementLoader
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    public static string? Root(AppSettings s)
    {
        var server = (s.ServerPath ?? "").Trim();
        return server.Length == 0 ? null : Path.Combine(server, SettingsRules.SenderFolderName);
    }

    /// <summary>Basahin ang lahat ng sender folder sa server. Tinatawag sa background thread. reachable = false kung hindi maabot ang server.</summary>
    public static List<EndorsementMachine> Load(AppSettings s, out bool reachable)
    {
        var list = new List<EndorsementMachine>();
        reachable = false;
        var root = Root(s);
        if (root == null) return list;

        try
        {
            if (!Directory.Exists(root)) return list;
            reachable = true;

            foreach (var pcDir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                foreach (var senderDir in Directory.EnumerateDirectories(pcDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    try { list.Add(LoadOne(pcDir, senderDir)); }
                    catch (Exception ex) { ErrorTrap.Log("Endorsement " + senderDir, ex); }
                }
        }
        catch (Exception ex)
        {
            reachable = false;
            ErrorTrap.Log("Endorsement load", ex);
        }
        return list;
    }

    private static EndorsementMachine LoadOne(string pcDir, string senderDir)
    {
        var m = new EndorsementMachine { Pc = Path.GetFileName(pcDir), Sender = Path.GetFileName(senderDir) };
        var sig = new StringBuilder();

        // 11.1 status
        var statusPath = Path.Combine(senderDir, MachineStatusStore.Folder, MachineStatusStore.File_);
        m.Status = ReadJson<MachineStatusData>(statusPath, sig);

        // 11.2 huling Master (pinakabagong .png na hindi -compare) at standard reading ng master unit
        var masterDir = Path.Combine(senderDir, ExportService.CorrelFolder, "Master");
        if (Directory.Exists(masterDir))
        {
            var newest = new DirectoryInfo(masterDir).EnumerateFiles("*.png")
                .Where(f => !f.Name.EndsWith("-compare.png", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (newest != null)
            {
                m.MasterImage = newest.FullName;
                m.MasterImageTime = newest.LastWriteTime;
                sig.Append(newest.FullName).Append('|').Append(newest.LastWriteTimeUtc.Ticks).Append(';');
            }
        }
        var unit = ReadJson<MasterUnitData>(Path.Combine(senderDir, MasterUnitConfig.Folder, MasterUnitConfig.JsonFile), sig);
        m.StandardReading = unit?.StandardReading;

        // 11.3 trend chart
        var trend = new FileInfo(Path.Combine(senderDir, "trend", TrendExport.MasterPictureName));
        if (!trend.Exists) trend = new FileInfo(Path.Combine(senderDir, "trend", TrendExport.PictureName));
        if (trend.Exists)
        {
            m.TrendImage = trend.FullName;
            m.TrendTime = trend.LastWriteTime;
            sig.Append(trend.FullName).Append('|').Append(trend.LastWriteTimeUtc.Ticks).Append(';');
        }

        // 11.4 lot monitoring
        m.Lots = ReadJson<LotState>(Path.Combine(senderDir, LotConfig.Folder, LotConfig.JsonFile), sig);

        m.Signature = m.Pc + "/" + m.Sender + "=" + sig;
        return m;
    }

    private static T? ReadJson<T>(string path, StringBuilder sig) where T : class
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists) return null;
            sig.Append(path).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(fs, Opt);
        }
        catch { return null; }      // naka-lock o sira ang file: "No data" muna, susubukan ulit
    }
}
