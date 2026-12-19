using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>S4-11: isang point ng Trend / Master trend (isang shift ng isang petsa), galing sa Data sheet ng xlsx.</summary>
public class DashTrendPoint
{
    public string Day { get; set; } = "";               // yyyy-MM-dd ng simula ng shift
    public string Shift { get; set; } = "";             // "Day" / "Night"
    public string Time { get; set; } = "";
    public string Cantilever { get; set; } = "";
    public string Recipe { get; set; } = "";            // All recipes (combined): recipe folder ng point; blangko kapag isang recipe lang ang chart
    public bool IsSet { get; set; }                     // Set by user
    public double?[] Values { get; set; } = new double?[DashTrendReader.MetricCount];

    /// <summary>"MM/dd Day" o "MM/dd Night" (kapareho ng BMWW).</summary>
    public string Label => (Day.Length >= 10 ? Day.Substring(5).Replace('-', '/') : Day) + " " + Shift;
}

public class DashTrendLimit
{
    public double? Ucl { get; set; }
    public double? Cl { get; set; }
    public double? Lcl { get; set; }
}

/// <summary>Lahat ng point ng isang xlsx + ang limit ng bawat parameter (galing sa pinakabagong row na may limit).</summary>
public class DashTrendSeries
{
    public List<DashTrendPoint> Points { get; set; } = new();
    public DashTrendLimit[] Limits { get; set; } = Enumerable.Range(0, DashTrendReader.MetricCount).Select(_ => new DashTrendLimit()).ToArray();
    public DateTime Updated { get; set; }               // date modified ng file
    public int TotalPoints { get; set; }                // bago putulin (MaxPoints)
}

/// <summary>
/// Binabasa ang Data sheet ng trend_latest.xlsx at master_trend.xlsx (read-only; galing sa Server path).
/// Ang layout ng column ay kapareho ng TrendExport.WriteWorkbook ng BMWW:
/// Point | Shift day | Shift | Record time | Cantilever | Cantilever change | File | Set by user | 6 value | (UCL, CL, LCL) x 6.
/// </summary>
public static class DashTrendReader
{
    public const int MetricCount = 6;
    /// <summary>Pinakabagong bilang ng point na iguguhit (libo-libong point = sobrang bigat ng canvas). Ang dati ay nasa xlsx pa rin.</summary>
    public const int MaxPoints = 300;

    private const int ColShiftDay = 2, ColShift = 3, ColTime = 4, ColCantilever = 5, ColSet = 8, ColValue = 9;
    private static int ColLimit(int metric, int kind) => ColValue + MetricCount + metric * 3 + kind;   // kind: 0 UCL, 1 CL, 2 LCL
    private const string DataSheet = "Data";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>null kung walang file o hindi mabasa (nasa dashboard.log ang dahilan).</summary>
    public static DashTrendSeries? Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            // kopya muna sa memory: hindi nakakandado ang file sa server habang binabasa
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                bytes = ms.ToArray();
            }

            var rows = new List<Row>();
            try { rows = ReadClosedXml(bytes); }
            catch { rows = ReadRaw(bytes); }          // sirang ibang sheet (hal. Charts): basahin ang Data nang direkta

            var series = Build(rows);
            series.Updated = File.GetLastWriteTime(path);
            return series;
        }
        catch (Exception ex)
        {
            DashLog.Error("Trend xlsx " + path, ex);
            return null;
        }
    }

    /// <summary>
    /// All recipes (combined): pinagsasama ang master_trend.xlsx ng bawat recipe folder (kasama ang (no recipe)) ayon sa petsa at shift. Ang bawat point ay may Recipe
    /// kaya may patayong linya ang chart sa bawat pagpalit. Ang UCL / CL / LCL ay ang sa recipe ng pinakabagong point. null kung walang mabasa.
    /// </summary>
    public static DashTrendSeries? ReadCombined(IEnumerable<(string Recipe, string Path)> files)
    {
        var parts = new List<(string Recipe, DashTrendSeries Series)>();
        foreach (var (recipe, path) in files)
            if (Read(path) is { Points.Count: > 0 } s) parts.Add((recipe, s));
        if (parts.Count == 0) return null;

        var points = new List<DashTrendPoint>();
        foreach (var (recipe, s) in parts)
            foreach (var p in s.Points) { p.Recipe = recipe; points.Add(p); }
        points = points
            .OrderBy(p => p.Day, StringComparer.Ordinal)
            .ThenBy(p => p.Shift == "Day" ? 0 : 1)
            .ToList();

        int total = points.Count;
        if (points.Count > MaxPoints) points = points.Skip(points.Count - MaxPoints).ToList();
        var lastRecipe = points[points.Count - 1].Recipe;
        var limitsFrom = parts.First(x => string.Equals(x.Recipe, lastRecipe, StringComparison.Ordinal)).Series;
        return new DashTrendSeries { Points = points, Limits = limitsFrom.Limits, Updated = parts.Max(x => x.Series.Updated), TotalPoints = total };
    }

    private class Row
    {
        public string Day = "", Shift = "", Time = "", Cantilever = "", Set = "";
        public double?[] Values = new double?[MetricCount];
        public double?[] Limit = new double?[MetricCount * 3];
    }

    private static DashTrendSeries Build(List<Row> rows)
    {
        var ordered = rows
            .Where(r => r.Day.Length > 0 && r.Shift.Length > 0)
            .OrderBy(r => r.Day, StringComparer.Ordinal)
            .ThenBy(r => r.Shift == "Day" || r.Shift == "Morning" ? 0 : 1)
            .ToList();

        var series = new DashTrendSeries { TotalPoints = ordered.Count };
        if (ordered.Count > MaxPoints) ordered = ordered.Skip(ordered.Count - MaxPoints).ToList();

        foreach (var r in ordered)
            series.Points.Add(new DashTrendPoint
            {
                Day = r.Day, Shift = r.Shift == "Morning" ? "Day" : r.Shift, Time = r.Time, Cantilever = r.Cantilever,
                IsSet = r.Set == "Yes", Values = r.Values
            });

        // limit ng bawat parameter: ang pinakabagong row na may nakasulat
        for (int m = 0; m < MetricCount; m++)
        {
            double? Last(int kind) => rows.Select(r => r.Limit[m * 3 + kind]).LastOrDefault(v => v.HasValue);
            series.Limits[m] = new DashTrendLimit { Ucl = Last(0), Cl = Last(1), Lcl = Last(2) };
        }
        return series;
    }

    private static List<Row> ReadClosedXml(byte[] bytes)
    {
        var list = new List<Row>();
        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);
        if (!wb.TryGetWorksheet(DataSheet, out var ws)) return list;

        int last = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= last; r++)
        {
            var row = new Row
            {
                Day = ws.Cell(r, ColShiftDay).GetString().Trim(), Shift = ws.Cell(r, ColShift).GetString().Trim(),
                Time = ws.Cell(r, ColTime).GetString().Trim(), Cantilever = ws.Cell(r, ColCantilever).GetString().Trim(),
                Set = ws.Cell(r, ColSet).GetString().Trim()
            };
            for (int m = 0; m < MetricCount; m++) row.Values[m] = Num(ws, r, ColValue + m);
            for (int m = 0; m < MetricCount; m++)
                for (int k = 0; k < 3; k++) row.Limit[m * 3 + k] = Num(ws, r, ColLimit(m, k));
            list.Add(row);
        }
        return list;
    }

    private static double? Num(IXLWorksheet ws, int r, int c)
    {
        var cell = ws.Cell(r, c);
        if (cell.IsEmpty()) return null;
        return cell.TryGetValue<double>(out var d) ? d : null;
    }

    // ---- pambasa na hindi dumadaan sa ClosedXML ----

    private static readonly XNamespace SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static int ColumnOf(string cellRef)
    {
        int col = 0;
        foreach (var ch in cellRef)
        {
            if (ch < 'A' || ch > 'Z') break;
            col = col * 26 + (ch - 'A' + 1);
        }
        return col;
    }

    /// <summary>Hinahanap ang daan ng sheet na "Data" sa xl/workbook.xml at sa rels nito.</summary>
    private static string? FindDataSheetPath(ZipArchive zip)
    {
        var wbEntry = zip.GetEntry("xl/workbook.xml");
        var relEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (wbEntry == null || relEntry == null) return null;

        XDocument wbDoc, relDoc;
        using (var s = wbEntry.Open()) wbDoc = XDocument.Load(s);
        using (var s = relEntry.Open()) relDoc = XDocument.Load(s);

        var sheet = wbDoc.Descendants(SheetNs + "sheet").FirstOrDefault(x => (string?)x.Attribute("name") == DataSheet);
        var id = (string?)sheet?.Attribute(RelNs + "id");
        if (id == null) return null;
        var target = relDoc.Descendants(PkgRelNs + "Relationship").FirstOrDefault(x => (string?)x.Attribute("Id") == id)?.Attribute("Target")?.Value;
        if (target == null) return null;
        return target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
    }

    private static List<Row> ReadRaw(byte[] bytes)
    {
        var list = new List<Row>();
        using var ms = new MemoryStream(bytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

        var shared = new List<string>();
        var sst = zip.GetEntry("xl/sharedStrings.xml");
        if (sst != null)
        {
            using var s = sst.Open();
            var d = XDocument.Load(s);
            foreach (var si in d.Root!.Elements(SheetNs + "si"))
                shared.Add(string.Concat(si.Elements(SheetNs + "t").Concat(si.Elements(SheetNs + "r").Elements(SheetNs + "t")).Select(x => x.Value)));
        }

        var sheetPath = FindDataSheetPath(zip);
        var entry = sheetPath == null ? null : zip.GetEntry(sheetPath);
        if (entry == null) return list;
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);

        foreach (var row in doc.Descendants(SheetNs + "row"))
        {
            if ((int?)row.Attribute("r") is int rn && rn < 2) continue;

            var cells = new Dictionary<int, string>();
            foreach (var c in row.Elements(SheetNs + "c"))
            {
                var reference = (string?)c.Attribute("r");
                if (reference == null) continue;
                var type = (string?)c.Attribute("t") ?? "";
                string v;
                if (type == "inlineStr") v = string.Concat(c.Descendants(SheetNs + "t").Select(x => x.Value));
                else
                {
                    v = c.Element(SheetNs + "v")?.Value ?? "";
                    if (type == "s" && int.TryParse(v, out var idx) && idx >= 0 && idx < shared.Count) v = shared[idx];
                }
                cells[ColumnOf(reference)] = v;
            }
            string Get(int col) => cells.TryGetValue(col, out var x) ? x : "";
            double? D(int col) => double.TryParse(Get(col), NumberStyles.Float, Inv, out var d) ? d : null;

            var r = new Row
            {
                Day = Get(ColShiftDay).Trim(), Shift = Get(ColShift).Trim(), Time = Get(ColTime).Trim(),
                Cantilever = Get(ColCantilever).Trim(), Set = Get(ColSet).Trim()
            };
            for (int m = 0; m < MetricCount; m++) r.Values[m] = D(ColValue + m);
            for (int m = 0; m < MetricCount; m++)
                for (int k = 0; k < 3; k++) r.Limit[m * 3 + k] = D(ColLimit(m, k));
            list.Add(r);
        }
        return list;
    }
}
