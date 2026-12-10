// FILE:    Dashboard\Clo1aShift.cs
// PURPOSE: Shift times ng CLO1A Dashboard (Settings > Shift): imbakan, pag-parse ng hh:mm:ss AM/PM, at validation.
// DEPENDS: DashLog, DashUninstaller, ShiftTimesJson (DashEndorsement.cs)
// VERSION: v2 | 2026-12-10 | CM-5b: ang Shift card ay nasa SettingsWindow (CLO1A mode), hindi na sa _c1SettingsHost (hindi iyon ipinapakita)
//          v1 | 2026-12-10 | bago (CM-5: Shift sa CLO1A Settings, kinopya mula sa BMWW Settings > Shift)
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dashboard;

/// <summary>
/// Shift times na para lang sa CLO1A view. Nasa %APPDATA%\Dashboard\clo1a_shift.json (24-hour "HH:mm:ss", kapareho ng format ng BMWW).
/// Kapareho ng Settings > Shift ng BMWW: Day start/end at Night start/end, ang start ay gamit kahit saan, ang end ay para sa Master lang.
/// Ang mga rule (SettingsRules.ParseTime / FormatClock12 / ToStored24 / ValidateShift ng BMWW) ay kinopya rito dahil hindi naka-link
/// ang SettingsRules sa Dashboard (hihilahin nito ang buong AppSettings). Hindi ginagalaw ang shift ng BMWW at ang shift_times.json sa Server path.
/// Para gamitin ng ibang bahagi ng CLO1A: Clo1aShift.Load() ay ShiftTimesJson na puwedeng ipasa sa DashShift.ShiftOf / KeyAt.
/// </summary>
public static class Clo1aShift
{
    private static readonly Regex TimePattern =
        new(@"^([01][0-9]|2[0-3]):([0-5][0-9])(?::([0-5][0-9]))?$");
    private static readonly Regex Time12Pattern =
        new(@"^(0?[1-9]|1[0-2]):([0-5][0-9])(?::([0-5][0-9]))?\s*([AaPp][Mm])$");

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static string ConfigFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "clo1a_shift.json");

    /// <summary>Ang naka-save na shift ng CLO1A. Default (Morning 06:50 AM-06:30 PM, Night 06:50 PM-06:30 AM) kung wala pa o sira ang file.</summary>
    public static ShiftTimesJson Load()
    {
        try
        {
            if (File.Exists(ConfigFile))
            {
                var t = JsonSerializer.Deserialize<ShiftTimesJson>(File.ReadAllText(ConfigFile), Opt);
                if (t != null && Validate(t, out _)) return t;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            DashLog.Error("Read CLO1A shift times", ex);
        }
        return new ShiftTimesJson();
    }

    /// <summary>I-save ang shift (temp muna, saka rename).</summary>
    /// <exception cref="IOException">Hindi masulatan ang %APPDATA%\Dashboard.</exception>
    public static void Save(ShiftTimesJson t)
    {
        if (DashUninstaller.Finished) return;     // S4-26: tapos na ang uninstall, wala nang isusulat
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
        var temp = ConfigFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new { t.DayStart, t.DayEnd, t.NightStart, t.NightEnd }, Opt));
        File.Move(temp, ConfigFile, true);
    }

    /// <summary>
    /// 'hh:mm:ss AM/PM' (12-hour) o 'HH:MM' / 'HH:MM:SS' (24-hour) -> segundo ng araw. Null kung mali ang anyo.
    /// </summary>
    public static int? ParseTime(string? text)
    {
        var s = (text ?? "").Trim();

        var m12 = Time12Pattern.Match(s);
        if (m12.Success)
        {
            int hour = int.Parse(m12.Groups[1].Value, CultureInfo.InvariantCulture) % 12;
            if (char.ToUpperInvariant(m12.Groups[4].Value[0]) == 'P') hour += 12;
            int sec12 = m12.Groups[3].Success ? int.Parse(m12.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
            return hour * 3600 + int.Parse(m12.Groups[2].Value, CultureInfo.InvariantCulture) * 60 + sec12;
        }

        var m = TimePattern.Match(s);
        if (!m.Success) return null;
        int seconds = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60 + seconds;
    }

    /// <summary>Oras para sa display sa Settings: 12-hour 'hh:mm:ss AM/PM'. Kapag mali ang anyo, ibabalik ang orihinal.</summary>
    public static string FormatClock12(string? text)
    {
        var seconds = ParseTime(text);
        return seconds is null
            ? (text ?? "")
            : new DateTime(2000, 1, 1).AddSeconds(seconds.Value).ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
    }

    /// <summary>Oras para sa pag-save: 24-hour 'HH:mm:ss'.</summary>
    public static string ToStored24(string? text)
    {
        var seconds = ParseTime(text);
        return seconds is null
            ? (text ?? "").Trim()
            : new DateTime(2000, 1, 1).AddSeconds(seconds.Value).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>Day start &lt; Day end &lt; Night start, at Night end &lt; Day start (tumatawid ng hatinggabi ang Night).</summary>
    public static bool Validate(ShiftTimesJson t, out string error)
    {
        var ds = ParseTime(t.DayStart);
        var de = ParseTime(t.DayEnd);
        var ns = ParseTime(t.NightStart);
        var ne = ParseTime(t.NightEnd);

        if (ds is null || de is null || ns is null || ne is null)
        {
            error = "Shift: enter the time (hh:mm:ss AM/PM) in every field.";
            return false;
        }
        if (!(ds < de && de < ns && ne < ds))
        {
            error = "Shift: Day start must be before Day end, Day end before Night start, and Night end before Day start.";
            return false;
        }
        error = "";
        return true;
    }

    /// <summary>
    /// Basahin ang apat na box (Day start, Day end, Night start, Night end) at suriin. Kung mali, <paramref name="bad"/> ang mga box na dapat pulahan:
    /// mali ang anyo -> ang mga box na iyon lang; tama ang anyo pero mali ang ayos -> lahat (kapareho ng BMWW).
    /// </summary>
    public static bool Check(IReadOnlyList<string> texts, out ShiftTimesJson shifts, out List<int> bad, out string error)
    {
        shifts = new ShiftTimesJson
        {
            DayStart = ToStored24(texts[0]),
            DayEnd = ToStored24(texts[1]),
            NightStart = ToStored24(texts[2]),
            NightEnd = ToStored24(texts[3]),
        };
        bad = new List<int>();
        if (Validate(shifts, out error)) return true;

        for (int i = 0; i < 4; i++)
            if (ParseTime(texts[i].Trim()) is null) bad.Add(i);
        if (bad.Count == 0) bad = new List<int> { 0, 1, 2, 3 };
        return false;
    }
}
