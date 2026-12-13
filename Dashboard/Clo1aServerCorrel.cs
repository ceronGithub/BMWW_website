// FILE:    Dashboard\Clo1aServerCorrel.cs
// PURPOSE: SRV-03: VIEWER PC ng CLO1A (Server path lang, walang CLO1A Saving path): binabasa ang correlation na nasa Server ([Server]\CLO1A\_saving\[PC]\correlation\...)
//          sa halip na mag-correlate. Read-only; walang sinusulat sa Server.
// DEPENDS: Clo1aSaving, Clo1aServerSaving, Clo1aCorrelExcel (ReadStored), DashLog
// VERSION: v1 | 2026-12-13 | bago (SRV-03: viewer Dashboard CLO1A, basa lang mula sa Server)
using System.Globalization;
using System.IO;

namespace Dashboard;

/// <summary>
/// Viewer PC = may Server path pero WALANG CLO1A Saving path (ang main PC lang ng CLO1A ang may Saving path at master standard).
/// Ang main PC ang nagko-correlate at kumokopya (SRV-01) sa
///   [Server]\CLO1A\_saving\[PC]\correlation\[petsa]\_data\[DS|NS]\[machine].json   (resulta ng correlation, kasama ang mga point ng chart)
///   [Server]\CLO1A\_saving\[PC]\correlation\[petsa]\[petsa]_[DS|NS]_master_correlation.xlsx
/// Binabasa ng viewer ang JSON at ginagamit ang parehong 3 chart ng Dashboard. Walang sariling correlation, kaya walang dobleng Excel at walang lock na pinaghahatian.
/// </summary>
public static class Clo1aServerCorrel
{
    private const string DataFolder = "_data";
    private const int RefreshDays = 14;                      // ilang pinakabagong petsa (kada PC) ang sinusuri sa awtomatikong refresh; ang pagpili ng petsa ay direkta

    /// <summary>Isang resulta ng correlation (isang machine, isang petsa at shift) sa Server.</summary>
    public sealed class Entry
    {
        public string Pc = "", Day = "", Shift = "", Machine = "", JsonPath = "", ExcelPath = "";
        public DateTime WriteUtc;
        /// <summary>Nagbabago kapag may bagong bersyon ng resulta (para malaman kung ire-refresh ang display).</summary>
        public string Signature => JsonPath + "|" + WriteUtc.Ticks.ToString(CultureInfo.InvariantCulture);
        public string Label => Machine + "   " + Day + " " + Shift + "   " + WriteUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + "   (" + Pc + ")";
    }

    /// <summary>Viewer = may Server path at walang CLO1A Saving path sa PC na ito.</summary>
    public static bool IsViewer(string server) => !string.IsNullOrWhiteSpace(server) && Clo1aSaving.Load().Length == 0;

    /// <summary>Ang pinakabagong mga resulta (huling 14 na petsa kada PC), pinakabago muna. Background thread. Walang itinatapon na exception.</summary>
    public static List<Entry> ListRecent(string server) => Scan(server, null);

    /// <summary>Lahat ng resulta ng isang petsa (yyyy-MM-dd), pinakabago muna. Background thread.</summary>
    public static List<Entry> ListDay(string server, string day) => Scan(server, day);

    /// <summary>Basahin ang resulta (JSON). null kung wala o hindi mabasa.</summary>
    public static Clo1aCorrelExcel.Data? Load(Entry e) => Clo1aCorrelExcel.ReadStored(e.JsonPath);

    private static List<Entry> Scan(string server, string? onlyDay)
    {
        var list = new List<Entry>();
        try
        {
            if (string.IsNullOrWhiteSpace(server)) return list;
            var root = Path.Combine(server, "CLO1A", Clo1aServerSaving.FolderName);
            if (!Directory.Exists(root)) return list;
            foreach (var pcDir in Directory.EnumerateDirectories(root))
            {
                var pc = Path.GetFileName(pcDir);
                var corr = Path.Combine(pcDir, Clo1aCorrelExcel.FolderName);
                if (!Directory.Exists(corr)) continue;
                IEnumerable<string> days = Directory.EnumerateDirectories(corr)
                    .Where(d => DateTime.TryParseExact(Path.GetFileName(d), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
                days = onlyDay != null
                    ? days.Where(d => string.Equals(Path.GetFileName(d), onlyDay, StringComparison.Ordinal))
                    : days.OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal).Take(RefreshDays);
                foreach (var dayDir in days)
                {
                    var day = Path.GetFileName(dayDir);
                    var data = Path.Combine(dayDir, DataFolder);
                    if (!Directory.Exists(data)) continue;
                    foreach (var shiftDir in Directory.EnumerateDirectories(data))
                    {
                        var shift = Path.GetFileName(shiftDir);
                        foreach (var f in Directory.EnumerateFiles(shiftDir, "*.json"))
                        {
                            var name = Path.GetFileName(f);
                            if (name.Contains(".tmp", StringComparison.OrdinalIgnoreCase) || name.Contains(".part", StringComparison.OrdinalIgnoreCase)) continue;
                            list.Add(new Entry
                            {
                                Pc = pc, Day = day, Shift = shift,
                                Machine = Path.GetFileNameWithoutExtension(f),
                                JsonPath = f,
                                ExcelPath = Path.Combine(dayDir, day + "_" + shift + "_master_correlation.xlsx"),
                                WriteUtc = SafeWriteUtc(f)
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DashLog.Error("CLO1A server correlation (list)", ex);      // hindi maabot ang Server: ulitin sa susunod na refresh
        }
        return list.OrderByDescending(x => x.Day, StringComparer.Ordinal).ThenByDescending(x => x.WriteUtc).ToList();
    }

    private static DateTime SafeWriteUtc(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); } catch { return DateTime.MinValue; }
    }

    /// <summary>
    /// Para sa OPEN FILE sa viewer: kopya sa %TEMP% ang bubuksan (hindi ang mismong file sa Server), para hindi mai-lock ng Excel ng viewer
    /// ang file na papalitan ng kopya ng main PC. Ang mga kopyang mahigit 1 araw ay binubura (sa %TEMP% lang).
    /// </summary>
    public static string LocalViewCopy(string serverExcel)
    {
        var dir = Path.Combine(Path.GetTempPath(), "Dashboard", "clo1a_view");
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var old in Directory.EnumerateFiles(dir, "*.xlsx"))
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(old) > TimeSpan.FromDays(1)) { try { File.Delete(old); } catch { /* bukas pa: iiwan */ } }
        }
        catch (IOException) { /* paglilinis lang */ }
        var pc = new DirectoryInfo(Path.GetDirectoryName(serverExcel)!).Parent?.Parent?.Name ?? "PC";     // ...\[PC]\correlation\[petsa]\file.xlsx
        var local = Path.Combine(dir, pc + "_" + Path.GetFileNameWithoutExtension(serverExcel) + "_" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) + ".xlsx");
        File.Copy(serverExcel, local, true);
        return local;
    }
}
