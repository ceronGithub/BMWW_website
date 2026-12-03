using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Slider_lapping;

/// <summary>Validation rules (kapareho ng BMWW_website: trend-limits.js at shift-times.js).</summary>
public static class SettingsRules
{
    public const int LimitMaxLength = 20;

    private static readonly Regex NumberPattern =
        new(@"^[+-]?([0-9]+\.?[0-9]*|\.[0-9]+)([eE][+-]?[0-9]+)?$");
    private static readonly Regex TimePattern =
        new(@"^([01][0-9]|2[0-3]):([0-5][0-9])$");

    /// <summary>Blangko = ok na null (walang limit). Hindi numero = false.</summary>
    public static bool TryParseLimit(string? text, out double? value)
    {
        value = null;
        var t = (text ?? "").Trim();
        if (t.Length == 0) return true;
        if (!NumberPattern.IsMatch(t)) return false;
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
        {
            value = d;
            return true;
        }
        return false;
    }

    /// <summary>UCL >= CL >= LCL (ang mga naka-set lang ang sinusuri).</summary>
    public static bool IsOrdered(TrendLimit limit)
    {
        var list = new List<double>();
        if (limit.Ucl is { } u) list.Add(u);
        if (limit.Cl is { } c) list.Add(c);
        if (limit.Lcl is { } l) list.Add(l);
        for (int i = 1; i < list.Count; i++)
            if (list[i - 1] < list[i]) return false;
        return true;
    }

    /// <summary>'HH:MM' -> minuto ng araw. Null kung mali ang anyo.</summary>
    public static int? ParseTime(string? text)
    {
        var m = TimePattern.Match(text ?? "");
        return m.Success ? int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) : null;
    }

    /// <summary>Day start &lt; Day end &lt; Night start, at Night end &lt; Day start (tumatawid ng hatinggabi ang Night).</summary>
    public static bool ValidateShift(ShiftTimes t, out string error)
    {
        var ds = ParseTime(t.DayStart);
        var de = ParseTime(t.DayEnd);
        var ns = ParseTime(t.NightStart);
        var ne = ParseTime(t.NightEnd);

        if (ds is null || de is null || ns is null || ne is null)
        {
            error = "Shift: ilagay ang oras (HH:MM) sa lahat ng field.";
            return false;
        }
        if (!(ds < de && de < ns && ne < ds))
        {
            error = "Shift: Day simula < Day wakas < Night simula, at Night wakas < Day simula.";
            return false;
        }
        error = "";
        return true;
    }

    // ---------- sender name ----------

    public const int SenderNameMaxLength = 60;
    public const string SenderFolderName = "sender";
    /// <summary>Pangalan ng PC na ito (Windows computer name); ito ang gitnang folder.</summary>
    public static string MachineFolderName => Environment.MachineName;

    private static readonly string[] ReservedNames =
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Ang Sender name ay magiging pangalan ng folder, kaya dapat valid na pangalan ng folder.</summary>
    public static bool ValidateSenderName(string? name, out string error)
    {
        var t = (name ?? "").Trim();
        error = "";

        if (t.Length == 0) { error = "Sender name: ilagay ang pangalan."; return false; }
        if (t.Length > SenderNameMaxLength)
        {
            error = $"Sender name: hanggang {SenderNameMaxLength} letra lang.";
            return false;
        }
        if (t.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "Sender name: bawal ang  \\ / : * ? \" < > |  dahil gagawing folder ang pangalan.";
            return false;
        }
        if (t.EndsWith('.'))
        {
            error = "Sender name: hindi puwedeng nagtatapos sa tuldok.";
            return false;
        }
        if (ReservedNames.Contains(t.Split('.')[0], StringComparer.OrdinalIgnoreCase))
        {
            error = "Sender name: nakareserba ang pangalang ito ng Windows. Pumili ng iba.";
            return false;
        }
        return true;
    }

    /// <summary>[Server path]\sender\[PC machine name]\[Sender name]. Null kung kulang ang Server path o mali ang Sender name.</summary>
    public static string? BuildSenderFolder(string? serverPath, string? senderName)
    {
        if (string.IsNullOrWhiteSpace(serverPath)) return null;
        if (!ValidateSenderName(senderName, out _)) return null;
        return Path.Combine(serverPath.Trim(), SenderFolderName, MachineFolderName, senderName!.Trim());
    }
}
