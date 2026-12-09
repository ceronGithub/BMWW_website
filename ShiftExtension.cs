using System.IO;
using System.Text.Json;

namespace BMWW;

/// <summary>Isang EXTENDED: ang shift (Name + DayKey) ay tuloy mula sa takdang wakas (From) hanggang Until.</summary>
public record ShiftExtension(string Name, string DayKey, DateTime From, DateTime Until);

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

    public static ShiftExtension? Find(DateTime t) => _items.FirstOrDefault(x => t > x.From && t <= x.Until);

    /// <summary>
    /// I-extend ng ilang oras ang shift: ang katatapos na (kung natapos sa loob ng huling MaxHours), kung wala, ang kasalukuyan.
    /// Ibabalik ang extension, o null kung hindi ma-save.
    /// </summary>
    public static ShiftExtension? Start(ShiftTimes t, int hours, DateTime now)
    {
        var ends = new List<(string Name, string DayKey, DateTime End)>();
        int dayEnd = SettingsRules.ParseTime(t.DayEnd) ?? 66600, nightEnd = SettingsRules.ParseTime(t.NightEnd) ?? 23400;
        for (int d = -1; d <= 1; d++)
        {
            var day = now.Date.AddDays(d);
            ends.Add(("Morning", day.ToString("yyyy-MM-dd"), day.AddSeconds(dayEnd)));
            ends.Add(("Night", day.AddDays(-1).ToString("yyyy-MM-dd"), day.AddSeconds(nightEnd)));
        }
        var past = ends.Where(e => e.End <= now && now - e.End <= TimeSpan.FromHours(MaxHours)).OrderByDescending(e => e.End).ToList();
        var pick = past.Count > 0 ? past[0] : ends.Where(e => e.End > now).OrderBy(e => e.End).First();

        var item = new ShiftExtension(pick.Name, pick.DayKey, pick.End, pick.End.AddHours(hours));
        var list = _items.Where(x => !(x.Name == item.Name && x.DayKey == item.DayKey)).Append(item).TakeLast(Keep).ToArray();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list));
        }
        catch (Exception ex) { ErrorTrap.Log("Shift extension save", ex); return null; }
        _items = list;
        return item;
    }
}
