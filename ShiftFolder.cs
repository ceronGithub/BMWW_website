using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

/// <summary>
/// Subfolder ng petsa at shift para sa Correlation (Master / Calibration) at group_lot_monitoring:
///   [folder]\[yyyy-MM-dd]\[DS | NS]\[file]      DS = Day shift (Morning), NS = Night shift
/// Global namespace at naka-link sa Dashboard (isang code para sa dalawang app). Ang dating flat na file (walang petsa / shift) ay nababasa pa rin.
/// </summary>
internal static class ShiftFolder
{
    /// <summary>"Morning" / "Day" = DS; "Night" = NS; ibang pangalan = ang pangalan mismo (ligtas sa folder).</summary>
    public static string Abbrev(string? shiftName)
    {
        var n = (shiftName ?? "").Trim();
        if (n.StartsWith("N", StringComparison.OrdinalIgnoreCase)) return "NS";
        if (n.Length == 0 || n.StartsWith("M", StringComparison.OrdinalIgnoreCase) || n.StartsWith("D", StringComparison.OrdinalIgnoreCase)) return "DS";
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '-');
        return n;
    }

    /// <summary>[date]\[DS|NS]</summary>
    public static string Rel(string date, string? shiftName)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) date = date.Replace(c, '-');
        return Path.Combine(date, Abbrev(shiftName));
    }

    /// <summary>
    /// Path ng group Excel: [dir]\[date]\[DS|NS]\[key].xlsx, kung saan ang key ay "yyyy-MM-dd_Shift_LotUnit_Machine".
    /// Kung wala pa ang file doon pero nasa dating flat na lugar ([dir]\[key].xlsx), iyon ang ibabalik.
    /// </summary>
    public static string Locate(string dir, string key)
    {
        var flat = Path.Combine(dir, key + ".xlsx");
        var parts = key.Split('_');
        if (parts.Length < 3) return flat;
        var dated = Path.Combine(dir, Rel(parts[0], parts[1]), key + ".xlsx");
        return !File.Exists(dated) && File.Exists(flat) ? flat : dated;
    }
}
