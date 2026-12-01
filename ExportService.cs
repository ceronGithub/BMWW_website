using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Slider_lapping;

/// <summary>Resulta ng export: mga file na nagawa at mga error (bawat root ay hiwalay, kaya puwedeng may isang pumalya).</summary>
public class ExportResult
{
    public List<string> Files { get; } = new();
    public List<string> Errors { get; } = new();
    public bool Ok => Files.Count > 0 && Errors.Count == 0;
}

/// <summary>
/// Export to Excel (CSV). Ginagawa sa Saving path AT sa Server path (kung nakalagay ang dalawa):
///   [root]\Correlation\[Master o Calibration]\[Machine name]\[yyyy-MM-dd]-[Shift]-[Sender name].csv
///   [root]\Repeatability\[Master o Calibration]\[Machine name]\[yyyy-MM-dd]-[Shift]-[Sender name].csv
/// Kapag may Compare sliders, gagawa ng kasamang file na [parehong pangalan]-compare.csv sa parehong folder
/// (ang CSV ay iisang sheet lang, kaya hiwalay na file ang Compare).
/// Ang chart ay sine-save bilang larawan (PNG) na kapareho ng pangalan ng CSV (walang chart sa loob ng CSV):
/// [pangalan].png at [pangalan]-compare.png.
/// Ang CSV ay may UTF-8 BOM para tama ang buksan sa Excel.
/// </summary>
public static class ExportService
{
    public const string CorrelFolder = "Correlation";
    public const string RepeatFolder = "Repeatability";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------- public ----------

    public static ExportResult ExportCorrel(AppSettings s, string kind, DateTime date, string shiftName,
        LatestResult current, CompareResult? compare, byte[]? chartPng = null, byte[]? comparePng = null)
    {
        var main = BuildCorrelCsv(s, kind, current);
        var cmp = compare == null ? null : BuildCompareCsv(s, kind, compare);
        return Write(s, CorrelFolder, kind, date, shiftName, main, cmp, chartPng, comparePng);
    }

    public static ExportResult ExportRepeat(AppSettings s, string kind, DateTime endDate, string shiftName, RangeResult r, byte[]? chartPng = null)
    {
        return Write(s, RepeatFolder, kind, endDate, shiftName, BuildRepeatCsv(s, kind, r), null, chartPng, null);
    }

    /// <summary>
    /// Buksan sa Explorer ang file location sa Saving path AT Server path.
    /// Kung nandoon na ang file na ie-export (parehong pangalan), naka-select ito; kung wala, ang folder lang.
    /// Kung wala pang folder (wala pang export), sasabihin sa Errors.
    /// </summary>
    public static ExportResult OpenLocations(AppSettings s, bool repeatability, string kind, DateTime date, string shiftName)
    {
        var result = new ExportResult();
        var roots = Roots(s);
        if (roots.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var top = repeatability ? RepeatFolder : CorrelFolder;
        var file = BaseName(s, date, shiftName) + ".csv";

        foreach (var root in roots)
        {
            var dir = Path.Combine(root, top, Clean(kind), Clean(SettingsRules.MachineFolderName));
            try
            {
                var path = Path.Combine(dir, file);
                if (File.Exists(path))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                else if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                else
                {
                    result.Errors.Add($"{dir}: nothing exported here yet. Press EXPORT TO EXCEL first.");
                    continue;
                }
                result.Files.Add(dir);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{dir}: {ex.Message}");
            }
        }
        return result;
    }

    /// <summary>Mga folder na paglalagyan: Saving path at Server path (walang doble, walang blangko).</summary>
    public static List<string> Roots(AppSettings s)
    {
        var roots = new List<string>();
        foreach (var p in new[] { s.SavingPath, s.ServerPath })
        {
            var t = (p ?? "").Trim();
            if (t.Length > 0 && !roots.Contains(t, StringComparer.OrdinalIgnoreCase)) roots.Add(t);
        }
        return roots;
    }

    /// <summary>[yyyy-MM-dd]-[Shift]-[Sender name] (walang extension).</summary>
    public static string BaseName(AppSettings s, DateTime date, string shiftName)
    {
        var name = Clean(string.IsNullOrWhiteSpace(s.SenderName) ? "unknown" : s.SenderName);
        return $"{date:yyyy-MM-dd}-{Clean(shiftName)}-{name}";
    }

    // ---------- writing ----------

    private static ExportResult Write(AppSettings s, string topFolder, string kind, DateTime date, string shiftName,
        string mainCsv, string? compareCsv, byte[]? mainPng, byte[]? comparePng)
    {
        var result = new ExportResult();
        var roots = Roots(s);
        if (roots.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var baseName = BaseName(s, date, shiftName);
        var utf8 = new UTF8Encoding(true);

        foreach (var root in roots)
        {
            try
            {
                var dir = Path.Combine(root, topFolder, Clean(kind), Clean(SettingsRules.MachineFolderName));
                Directory.CreateDirectory(dir);

                var path = Path.Combine(dir, baseName + ".csv");
                File.WriteAllText(path, mainCsv, utf8);
                result.Files.Add(path);

                if (compareCsv != null)
                {
                    var cpath = Path.Combine(dir, baseName + "-compare.csv");
                    File.WriteAllText(cpath, compareCsv, utf8);
                    result.Files.Add(cpath);
                }

                // larawan ng chart katabi ng CSV
                if (mainPng != null)
                {
                    var ipath = Path.Combine(dir, baseName + ".png");
                    File.WriteAllBytes(ipath, mainPng);
                    result.Files.Add(ipath);
                }
                if (comparePng != null && compareCsv != null)
                {
                    var icpath = Path.Combine(dir, baseName + "-compare.png");
                    File.WriteAllBytes(icpath, comparePng);
                    result.Files.Add(icpath);
                }
            }
            catch (Exception ex)
            {
                // halimbawa: nakabukas ang file sa Excel, walang access, o hindi maabot ang server
                result.Errors.Add($"{root}: {ex.Message}");
            }
        }
        return result;
    }

    // ---------- CSV builders ----------

    private static string BuildCorrelCsv(AppSettings s, string kind, LatestResult r)
    {
        var sb = new StringBuilder();
        Line(sb, $"{kind} Correl");
        Line(sb, "Machine", SettingsRules.MachineFolderName);
        Line(sb, "Sender", s.SenderName ?? "");
        Line(sb, "Record", MasterCsv.FormatDateTime(r.RecordDate, true));
        Line(sb, "Shift", MasterAnalysis.GetShiftOf(r.RecordDate, s.Shifts ?? new ShiftTimes())?.Name ?? "Outside shift");
        Line(sb, "File", r.FileName);
        Line(sb, "Status", r.Status);
        Line(sb, "R Square", Num(r.Regression.RSquared, 6));
        Line(sb, "Slope", Num(r.Regression.Slope, 6));
        Line(sb, "Intercept", Num(r.Regression.Intercept, 6));
        Line(sb, "Actual AVG", Num(r.ActualAverage, 6));
        Line(sb, "Master AVG", Num(r.MasterAverage, 6));
        Line(sb);
        Line(sb, "Barcode", "Actual", "Master", "Diff", "Level");
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            double? diff = r.Actual[i].HasValue && r.Master[i].HasValue ? Math.Abs(r.Actual[i]!.Value - r.Master[i]!.Value) : null;
            Line(sb, r.Barcodes[i], Num(r.Actual[i]), Num(r.Master[i]), Num(diff),
                MasterAnalysis.ClassifyDeviation(r.Actual[i], r.Master[i]).ToString());
        }
        return sb.ToString();
    }

    private static string BuildCompareCsv(AppSettings s, string kind, CompareResult c)
    {
        var sb = new StringBuilder();
        Line(sb, $"{kind} Compare sliders");
        Line(sb, "Machine", SettingsRules.MachineFolderName);
        Line(sb, "Sender", s.SenderName ?? "");
        Line(sb, "Previous record", MasterCsv.FormatDateTime(c.Previous.RecordDate, true), c.Previous.FileName);
        Line(sb, "Today record", MasterCsv.FormatDateTime(c.Current.RecordDate, true), c.Current.FileName);
        Line(sb, "R Square", $"{Num(c.Previous.Regression.RSquared, 4)} -> {Num(c.Current.Regression.RSquared, 4)}");
        Line(sb, "Status", $"{c.Previous.Status} -> {c.Current.Status}");
        Line(sb, "Worse / Better / Same", $"{c.Summary.WorseCount} / {c.Summary.BetterCount} / {c.Summary.SameCount}");
        Line(sb);
        Line(sb, "Barcode", "Prev Actual", "Prev Master", "Prev Diff", "Today Actual", "Today Master", "Today Diff", "Change", "Trend");
        foreach (var x in c.Sliders)
        {
            Line(sb, x.MasterChanged ? x.Barcode + " *" : x.Barcode,
                Num(x.PreviousActual), Num(x.PreviousMaster), Num(x.PreviousDifference),
                Num(x.CurrentActual), Num(x.CurrentMaster), Num(x.CurrentDifference),
                Num(x.Change), x.Trend.ToString());
        }
        if (c.Sliders.Any(x => x.MasterChanged))
        {
            Line(sb);
            Line(sb, "* The Master changed from the previous record, so the Diff is against its own Master.");
        }
        return sb.ToString();
    }

    private static string BuildRepeatCsv(AppSettings s, string kind, RangeResult r)
    {
        var st = r.Stats;
        var sb = new StringBuilder();
        Line(sb, $"{kind} Repeatability");
        Line(sb, "Machine", SettingsRules.MachineFolderName);
        Line(sb, "Sender", s.SenderName ?? "");
        Line(sb, "Range", $"{r.StartDate:yyyy-MM-dd} to {r.EndDate:yyyy-MM-dd}");
        Line(sb, "Mode", r.ByShift ? "Latest per shift" : "All data points");
        Line(sb, "Records", r.RecordCount.ToString(Inv));
        Line(sb, "Status", st.Status);
        Line(sb, "Repeatability %", Num(st.Score, 2));
        Line(sb, "Avg diff", Num(st.AverageDifference, 6));
        Line(sb, "Max diff", Num(st.MaxDifference, 6));
        Line(sb, "Worst slider", st.WorstBarcode);
        Line(sb, "Actual AVG", Num(st.ActualAverage, 6));
        Line(sb, "Master AVG", Num(st.MasterAverage, 6));
        Line(sb, "Difference", Num(st.Difference, 6));
        Line(sb);

        // isang column kada record, para makita lahat ng data sa Excel
        var header = new List<string> { "Barcode", "Master" };
        header.AddRange(r.Columns.Select(c => c.Shift != null
            ? $"{c.Time:yyyy-MM-dd HH:mm} {c.Shift}"
            : $"{c.Time:yyyy-MM-dd HH:mm}"));
        header.AddRange(new[] { "Actual Avg", "Avg Diff", "Max Diff" });
        Line(sb, header.ToArray());

        var stats = st.PerBarcode.GroupBy(b => b.Barcode).ToDictionary(g => g.Key, g => g.First());
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            var row = new List<string> { r.Barcodes[i], Num(i < r.Master.Count ? r.Master[i] : null) };
            row.AddRange(r.Columns.Select(c => Num(i < c.Values.Count ? c.Values[i] : null)));
            stats.TryGetValue(r.Barcodes[i], out var b);
            row.Add(Num(b?.ActualAverage));
            row.Add(Num(b?.AverageDifference));
            row.Add(Num(b?.MaxDifference));
            Line(sb, row.ToArray());
        }
        return sb.ToString();
    }

    // ---------- helpers ----------

    private static string Num(double? v, int digits = 6) =>
        v.HasValue ? v.Value.ToString("0." + new string('#', digits), Inv) : "";

    private static void Line(StringBuilder sb, params string[] cells)
    {
        sb.Append(string.Join(",", cells.Select(Escape)));
        sb.Append("\r\n");
    }

    private static string Escape(string? value)
    {
        var t = value ?? "";
        return t.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + t.Replace("\"", "\"\"") + "\"" : t;
    }

    /// <summary>Gawing ligtas na pangalan ng folder / file.</summary>
    private static string Clean(string text)
    {
        var t = (text ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length == 0 ? "_" : t;
    }
}
