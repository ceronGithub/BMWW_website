using System.Globalization;
using System.IO;
using System.Text.Json;

namespace BMWW;

/// <summary>
/// Isang EXTENDED: ang shift (Name + DayKey) ay tuloy mula sa takdang wakas (From) hanggang Until.
/// Set = kailan itinakda / kinansela (UTC); sa pagsasama ng PC at Server ang pinakabagong Set ang nananalo. Ang nakanselang extension ay Until = From (walang sakop).
/// </summary>
public record ShiftExtension(string Name, string DayKey, DateTime From, DateTime Until, DateTime Set = default);

/// <summary>
/// improvement #6: EXTENDED na shift, itinatakda ng operator (EXTEND SHIFT sa Lot tracking). Naka-save sa %AppData%\BMWW\shift_extensions.json.
/// Habang sakop ng extension, ang oras ay bilang pa rin sa in-extend na shift (MasterAnalysis.GetShiftOf).
/// </summary>
public static class ShiftExtensions
{
    private const int Keep = 200;
    public const int MaxHours = 4;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "shift_extensions.json");

    private static volatile ShiftExtension[] _items = Load();

    private static ShiftExtension[] Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<ShiftExtension[]>(File.ReadAllText(FilePath)) ?? Array.Empty<ShiftExtension>()
                : Array.Empty<ShiftExtension>();
        }
        catch (Exception ex) { ErrorTrap.Log("Shift extension load", ex); return Array.Empty<ShiftExtension>(); }
    }

    public static ShiftExtension? Find(DateTime t) => _items.FirstOrDefault(x => t > x.From && t < x.Until);

    private static readonly object Gate = new();

    /// <summary>Teksto ng error ng huling Sync sa Server path (null = ok o walang Server path).</summary>
    public static string? LastSyncError { get; private set; }

    public const string ServerFolder = "settings";
    public const string ServerFileName = "shift_extensions.json";

    public static string? ServerFilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), ServerFolder, ServerFileName);

    /// <summary>
    /// I-extend ng ilang oras ang shift: ang katatapos na (kung natapos sa loob ng huling MaxHours at hindi pa nagsisimula ang susunod na shift),
    /// kung wala, ang kasalukuyan. Sheet 4 #6 (2): hindi lalampas ang Until sa simula ng susunod na shift (walang overlap).
    /// Sheet 4 #6 (1): pagkatapos ma-save sa PC, isinusulat din sa [Server path]\settings\shift_extensions.json para mabasa ng Dashboard.
    /// Ibabalik ang extension, o null kung hindi ma-save sa PC.
    /// </summary>
    public static ShiftExtension? Start(ShiftTimes t, int hours, DateTime now, string? serverPath = null)
    {
        int dayStart = SettingsRules.ParseTime(t.DayStart) ?? 24600, dayEnd = SettingsRules.ParseTime(t.DayEnd) ?? 66600;
        int nightStart = SettingsRules.ParseTime(t.NightStart) ?? 67800, nightEnd = SettingsRules.ParseTime(t.NightEnd) ?? 23400;

        // simula ng SUSUNOD na shift pagkatapos ng wakas na ito (Morning -> Night ng parehong araw; Night -> Morning ng parehong petsa ng wakas)
        static DateTime NextStart(string name, DateTime end, int dayStartSec, int nightStartSec) =>
            end.Date.AddSeconds(name == "Morning" ? nightStartSec : dayStartSec);

        var ends = new List<(string Name, string DayKey, DateTime End)>();
        for (int d = -1; d <= 1; d++)
        {
            var day = now.Date.AddDays(d);
            ends.Add(("Morning", day.ToString("yyyy-MM-dd"), day.AddSeconds(dayEnd)));
            ends.Add(("Night", day.AddDays(-1).ToString("yyyy-MM-dd"), day.AddSeconds(nightEnd)));
        }
        var past = ends.Where(e => e.End <= now && now - e.End <= TimeSpan.FromHours(MaxHours)
                                   && now < NextStart(e.Name, e.End, dayStart, nightStart)).OrderByDescending(e => e.End).ToList();
        var pick = past.Count > 0 ? past[0] : ends.Where(e => e.End > now).OrderBy(e => e.End).First();

        var until = pick.End.AddHours(hours);
        var next = NextStart(pick.Name, pick.End, dayStart, nightStart);
        if (next > pick.End && next < until) until = next;

        var item = new ShiftExtension(pick.Name, pick.DayKey, pick.End, until, DateTime.UtcNow);
        lock (Gate)
        {
            var list = _items.Where(x => !(x.Name == item.Name && x.DayKey == item.DayKey)).Append(item).TakeLast(Keep).ToArray();
            if (!SaveLocal(list)) return null;
            _items = list;
        }
        Sync(serverPath);
        return item;
    }

    /// <summary>
    /// Sheet 4 #6 (4): kanselahin ang aktibong extension (From &lt; oras &lt; Until). Ginagawang Until = From (walang sakop) na may bagong Set,
    /// kaya ang pagkansela ay kumakalat din sa Server at sa ibang PC. Ibabalik ang nakanselang extension; null kung walang aktibo o hindi ma-save.
    /// </summary>
    public static ShiftExtension? Cancel(DateTime now, string? serverPath = null)
    {
        ShiftExtension? cur;
        lock (Gate)
        {
            cur = _items.FirstOrDefault(x => now > x.From && now < x.Until);
            if (cur == null) return null;
            var cancelled = cur with { Until = cur.From, Set = DateTime.UtcNow };
            var list = _items.Where(x => !(x.Name == cur.Name && x.DayKey == cur.DayKey)).Append(cancelled).TakeLast(Keep).ToArray();
            if (!SaveLocal(list)) return null;
            _items = list;
        }
        Sync(serverPath);
        return cur;
    }

    /// <summary>Sheet 4 #6 (5): ang extension (hindi nakansela) ng shift na may key na "yyyy-MM-dd|Morning" o "yyyy-MM-dd|Night"; null kung wala.</summary>
    public static ShiftExtension? ForShift(string shiftKey)
    {
        var p = (shiftKey ?? "").Split('|');
        if (p.Length != 2) return null;
        return _items.Where(x => x.DayKey == p[0] && x.Name == p[1] && x.Until > x.From).OrderByDescending(x => x.Until).FirstOrDefault();
    }

    /// <summary>Sheet 4 #6 (5): idinadagdag sa label ng shift sa Endorsement (screen, PDF, Excel): "  |  EXTENDED until 07:20 PM". Blangko kung hindi na-extend.</summary>
    public static string LabelSuffix(string shiftKey)
    {
        var x = ForShift(shiftKey);
        return x == null ? "" : "  |  EXTENDED until " + x.Until.ToString("hh:mm tt", CultureInfo.InvariantCulture);
    }

    private static bool SaveLocal(ShiftExtension[] list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list));
            return true;
        }
        catch (Exception ex) { ErrorTrap.Log("Shift extension save", ex); return false; }
    }

    /// <summary>
    /// Pagsasama ng extension ng PC na ito at ng nasa Server path (isang file para sa lahat, kapareho ng shift_times.json): sa bawat shift,
    /// ang pinakabagong Set ang nananalo (kapag pareho, ang mas mahabang Until). Ang kulang sa Server ay isusulat doon; ang kulang dito ay kukunin mula sa Server.
    /// Walang isusulat kung pareho na. Ibabalik ang null kung ok (o walang Server path); text ng error kung pumalpak (susubukan ulit).
    /// </summary>
    public static string? Sync(string? serverPath)
    {
        var path = ServerFilePath(serverPath);
        if (path == null) { LastSyncError = null; return null; }
        try
        {
            lock (Gate)
            {
                var remote = ReadServer(path);
                var merged = remote.Concat(_items)
                    .GroupBy(x => x.Name + "|" + x.DayKey)
                    .Select(g => g.OrderByDescending(x => x.Set.ToUniversalTime()).ThenByDescending(x => x.Until).First())
                    .OrderBy(x => x.From).TakeLast(Keep).ToArray();

                if (!SameSet(merged, _items)) { if (SaveLocal(merged)) _items = merged; }
                if (!SameSet(merged, remote))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var temp = path + ".tmp";
                    File.WriteAllText(temp, JsonSerializer.Serialize(merged, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
                    File.Move(temp, path, true);
                }
            }
            LastSyncError = null;
            return null;
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Shift extension server sync", ex);
            LastSyncError = ex.Message;
            return ex.Message;
        }
    }

    /// <summary>Basahin ang file sa Server. Walang file = walang laman. Sirang JSON = walang laman (papalitan). Ibang error (naka-lock, hindi maabot) ay itatapon para hindi mabura ang laman ng iba.</summary>
    private static ShiftExtension[] ReadServer(string path)
    {
        if (!File.Exists(path)) return Array.Empty<ShiftExtension>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<ShiftExtension[]>(fs) ?? Array.Empty<ShiftExtension>();
        }
        catch (JsonException) { return Array.Empty<ShiftExtension>(); }
    }

    private static bool SameSet(ShiftExtension[] a, ShiftExtension[] b)
    {
        static string[] Keys(ShiftExtension[] x) => x.Select(i => $"{i.Name}|{i.DayKey}|{i.Until:O}|{i.Set.ToUniversalTime():O}").OrderBy(k => k, StringComparer.Ordinal).ToArray();
        return Keys(a).SequenceEqual(Keys(b));
    }
}
