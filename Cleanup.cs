using System.IO;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>Resulta ng isang cleanup.</summary>
public class CleanupResult
{
    public int SavingDeleted { get; set; }
    public int ServerDeleted { get; set; }
    public long Bytes { get; set; }
    public List<string> Errors { get; } = new();
    public bool ServerSkipped { get; set; }     // hindi naabot ang Server: huwag pang markahang tapos
    public int Total => SavingDeleted + ServerDeleted;
}

/// <summary>
/// Sec 10 - Cleanup (built-in sa app, walang bat). Binubura lang ang LUMANG export files:
///   [root]\Correlation\..., [root]\Repeatability\..., [root]\trend\[petsa na folder]\...
/// kung mas luma sa retention ng Settings (Saving at Server ay hiwalay). root = Saving path o ang sender folder sa Server path.
/// HINDI ginagalaw: Data sources, settings, machine_status, master_unit, state, master_trend.*, trend_latest.png,
/// at anumang file na mas bago sa retention (hindi bababa sa 35 araw, kaya laging buo ang 1 month + today ng Trend).
/// Lot tracking: ang lot_tracking.json/.csv ay HINDI binubura; ang DONE na rows lang na mas luma sa "Keep lot rows (days)" ang
/// inaalis (LotView.PruneAsync, para sabay ang memory, Saving at Server). Hindi ginagalaw ang ONGOING. Naka-log din ito.
/// Bawat binura ay nakalog sa [root]\cleanup\cleanup_log.csv ng kaukulang root.
/// </summary>
public static class CleanupService
{
    public const string LogFolder = "cleanup";
    public const string LogFile = "cleanup_log.csv";
    private const string StateFolder = "state";
    private const string StateFile = "cleanup_state.json";

    private static readonly string[] TopFolders = { ExportService.CorrelFolder, ExportService.RepeatFolder, "trend" };
    private static readonly HashSet<string> Exempt = new(StringComparer.OrdinalIgnoreCase)
    {
        TrendExport.MasterTrendName, TrendExport.MasterPictureName, TrendExport.PictureName,
    };

    // PNG kada parameter (trend_MeanOffset.png, master_trend_MeanOffset.png, ...): hindi rin binubura
    private static bool IsMetricPicture(string name)
    {
        for (int m = 0; m < TrendMetrics.List.Count; m++)
            if (string.Equals(name, TrendExport.MetricPictureName("trend", m), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, TrendExport.MetricPictureName("master_trend", m), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private class State { public DateTime LastRun { get; set; } }

    private static string? StatePath(AppSettings s)
    {
        var dir = Mirror.SavingDir(s, StateFolder);
        return dir == null ? null : Path.Combine(dir, StateFile);
    }

    /// <summary>True kung naka-on, may Saving path, at lumipas na ang "run every" mula sa huling takbo.</summary>
    public static bool IsDue(AppSettings s, DateTime now)
    {
        var c = s.Cleanup;
        if (c == null || !c.Enabled || string.IsNullOrWhiteSpace(s.SavingPath)) return false;
        try
        {
            var p = StatePath(s);
            if (p != null && File.Exists(p))
            {
                var st = JsonSerializer.Deserialize<State>(File.ReadAllText(p));
                if (st != null && now < c.AddInterval(st.LastRun)) return false;
            }
        }
        catch { /* sira ang state: ituring na due */ }
        return true;
    }

    /// <summary>Kailan ang susunod na takbo (huling takbo + "Run every"). Null kung naka-off, walang Saving path, o wala pang unang takbo.</summary>
    public static DateTime? NextRun(AppSettings s)
    {
        var c = s.Cleanup;
        if (c == null || !c.Enabled || string.IsNullOrWhiteSpace(s.SavingPath)) return null;
        try
        {
            var p = StatePath(s);
            if (p == null || !File.Exists(p)) return null;
            var st = JsonSerializer.Deserialize<State>(File.ReadAllText(p));
            return st == null ? null : c.AddInterval(st.LastRun);
        }
        catch { return null; }
    }

    /// <summary>
    /// S4-10 (d): babala 2 araw bago ang takdang cleanup. Walang babala kung naka-off, wala pang unang takbo, o ang "Run every"
    /// ay 2 araw o mas maikli (laging may babala sana). Null = walang ipapakita.
    /// </summary>
    public static string? WarningText(AppSettings s, DateTime now)
    {
        var c = s.Cleanup;
        var next = NextRun(s);
        if (c == null || next == null || (c.AddInterval(now) - now).TotalDays <= CleanupBanner.WarnDays) return null;
        return CleanupBanner.TextFor(next.Value, now, c.SavingDays, c.ServerDays, c.LotDays, null);
    }

    private class NextInfo
    {
        public bool Enabled { get; set; }
        public DateTime? NextRun { get; set; }
        public int SavingDays { get; set; }
        public int ServerDays { get; set; }
        public int LotDays { get; set; }
    }

    /// <summary>
    /// Isulat sa Server ([sender folder]\machine_status\cleanup_next.json) ang susunod na cleanup para mabasa ng Dashboard (read-only doon).
    /// Hindi isinusulat kung pareho pa ang laman. Walang gagawin kung walang Server path o hindi maabot.
    /// </summary>
    public static void WriteNext(AppSettings s)
    {
        try
        {
            var sender = s.SenderFolder;
            var c = s.Cleanup;
            if (string.IsNullOrWhiteSpace(sender) || c == null) return;
            var next = NextRun(s);
            var now = DateTime.Now;
            var info = new NextInfo
            {
                Enabled = next != null && (c.AddInterval(now) - now).TotalDays > CleanupBanner.WarnDays,
                NextRun = next, SavingDays = c.SavingDays, ServerDays = c.ServerDays, LotDays = c.LotDays,
            };
            var body = JsonSerializer.Serialize(info);
            var dir = Path.Combine(sender, "machine_status");
            var path = Path.Combine(dir, "cleanup_next.json");
            if (File.Exists(path))
            {
                try { if (File.ReadAllText(path) == body) return; } catch { /* palitan */ }
            }
            else if (!Directory.Exists(sender)) return;
            Directory.CreateDirectory(dir);
            var temp = path + ".tmp";
            File.WriteAllText(temp, body);
            File.Move(temp, path, true);
        }
        catch (Exception ex) { ErrorTrap.Log("Cleanup next", ex); }
    }

    public static void MarkRun(AppSettings s, DateTime now)
    {
        try
        {
            var p = StatePath(s);
            if (p == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, JsonSerializer.Serialize(new State { LastRun = now }));
        }
        catch { /* susubukan ulit sa susunod */ }
    }

    /// <summary>Patakbuhin ang cleanup (sa background thread). Hiwalay ang Saving at Server.</summary>
    public static CleanupResult Run(AppSettings s, DateTime now)
    {
        var result = new CleanupResult();
        var c = s.Cleanup ?? new CleanupSettings();

        var saving = (s.SavingPath ?? "").Trim();
        if (saving.Length > 0)
            result.SavingDeleted = CleanRoot(saving, "Saving", c.SavingDays, now, result);

        var sender = s.SenderFolder;
        if (!string.IsNullOrWhiteSpace(sender) && !string.Equals(saving, (s.ServerPath ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(sender))
                result.ServerDeleted = CleanRoot(sender, "Server", c.ServerDays, now, result);
            else
            {
                result.ServerSkipped = true;
                result.Errors.Add("Server: not reachable, will try again");
            }
        }

        return result;      // ang tumatawag ang magma-MarkRun, pagkatapos ng lot rows
    }

    private static int CleanRoot(string root, string label, int days, DateTime now, CleanupResult result)
    {
        if (days < CleanupSettings.MinDays) days = CleanupSettings.MinDays;     // proteksyon
        var cutoff = now.AddDays(-days);
        int deleted = 0;

        try
        {
            if (!Directory.Exists(root)) return 0;
            foreach (var top in TopFolders)
            {
                var dir = Path.Combine(root, top);
                if (!Directory.Exists(dir)) continue;

                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var name = Path.GetFileName(file);
                        if (Exempt.Contains(name) || IsMetricPicture(name) || name.StartsWith('~')) continue;

                        var info = new FileInfo(file);
                        if (info.LastWriteTime >= cutoff) continue;

                        var size = info.Length;
                        info.Delete();
                        deleted++;
                        result.Bytes += size;
                        Log(root, now, label, file, (int)(now - info.LastWriteTime).TotalDays);
                    }
                    catch (Exception ex) { result.Errors.Add($"{label}: {file}: {ex.Message}"); }
                }

                RemoveEmptyFolders(dir);
            }
        }
        catch (Exception ex)
        {
            result.Errors.Add($"{label}: {ex.Message}");
            ErrorTrap.Log("Cleanup " + label, ex);
        }
        return deleted;
    }

    /// <summary>Alisin ang mga walang laman na subfolder (hindi ang top folder mismo).</summary>
    private static void RemoveEmptyFolders(string top)
    {
        try
        {
            foreach (var d in Directory.EnumerateDirectories(top, "*", SearchOption.AllDirectories)
                         .OrderByDescending(x => x.Length).ToList())
            {
                if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            }
        }
        catch { /* ok lang; susunod na takbo */ }
    }

    /// <summary>I-log ang mga lot row na inalis (sa Saving at sa Server na sender folder).</summary>
    public static void LogLotRows(AppSettings s, DateTime now, IEnumerable<LotRow> rows)
    {
        var roots = new List<(string Root, string Label)>();
        var saving = (s.SavingPath ?? "").Trim();
        if (saving.Length > 0) roots.Add((saving, "Saving"));
        var sender = s.SenderFolder;
        if (!string.IsNullOrWhiteSpace(sender) && !string.Equals(saving, (s.ServerPath ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
            roots.Add((sender, "Server"));

        foreach (var r in rows)
            foreach (var (root, label) in roots)
                Log(root, now, label, $"lot_tracking row: {r.Barcode} ({r.Id})", (int)(now - r.Start).TotalDays);
    }

    private static void Log(string root, DateTime now, string label, string file, int ageDays)
    {
        try
        {
            var dir = Path.Combine(root, LogFolder);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, LogFile);
            var line = $"{now:yyyy-MM-dd hh:mm:ss tt},{label},\"{file.Replace("\"", "\"\"")}\",{ageDays}";
            if (!File.Exists(path)) File.AppendAllText(path, "Time,Root,File,AgeDays" + Environment.NewLine);
            File.AppendAllText(path, line + Environment.NewLine);
        }
        catch { /* hindi mapipigilan ang cleanup ng log */ }
    }
}
