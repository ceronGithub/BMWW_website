using System.Diagnostics;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Slider_lapping;

/// <summary>
/// Export ng Trend (kapareho ng Export to Excel ng Trend page sa website):
///   Excel (sheet "Data" at sheet "Charts")  -> [Saving path]\trend\[petsa ng export]\  LANG (walang Excel sa Server path)
///   Picture ng 6 chart (trend_latest.png)   -> [Saving path]\trend\  at  [Server path]\trend\[Machine name]\
/// </summary>
public static class TrendExport
{
    public const string TopFolder = "trend";
    public const string PictureName = "trend_latest.png";

    private const double ChartsWidthPixels = 760;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Clean(string text)
    {
        var t = (text ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length == 0 ? "_" : t;
    }

    public static string ExcelFolder(AppSettings s, DateTime exportDate) =>
        Path.Combine(s.SavingPath.Trim(), TopFolder, exportDate.ToString("yyyy-MM-dd"));

    public static ExportResult Export(AppSettings s, TrendRun run, IList<TrendPoint> points, IList<TrendChange> changes, byte[]? chartsPng)
    {
        var result = new ExportResult();
        var saving = (s.SavingPath ?? "").Trim();
        var server = (s.ServerPath ?? "").Trim();
        if (saving.Length == 0 && server.Length == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var today = DateTime.Today;
        var machine = Clean(SettingsRules.MachineFolderName);

        // 1) Excel: Saving path lang
        if (saving.Length > 0)
        {
            try
            {
                var dir = ExcelFolder(s, today);
                Directory.CreateDirectory(dir);
                var name = $"trend-{machine}-{run.Start:yyyyMMdd}-{run.End:yyyyMMdd}.xlsx";
                var path = Path.Combine(dir, name);
                using (var wb = Build(s, run, points, changes, chartsPng)) wb.SaveAs(path);
                result.Files.Add(path);
            }
            catch (Exception ex) { result.Errors.Add($"{saving}: {ex.Message}"); }
        }

        // 2) Picture: Saving path (sariling Dashboard) at Server path (para sa LEAD PC)
        if (chartsPng != null)
        {
            if (saving.Length > 0)
            {
                try
                {
                    var dir = Path.Combine(saving, TopFolder);
                    Directory.CreateDirectory(dir);
                    var p = Path.Combine(dir, PictureName);
                    File.WriteAllBytes(p, chartsPng);
                    result.Files.Add(p);
                }
                catch (Exception ex) { result.Errors.Add($"{saving}: {ex.Message}"); }
            }
            if (server.Length > 0)
            {
                try
                {
                    var dir = Path.Combine(server, TopFolder, machine);
                    Directory.CreateDirectory(dir);
                    var p = Path.Combine(dir, PictureName);
                    File.WriteAllBytes(p, chartsPng);
                    result.Files.Add(p);
                }
                catch (Exception ex) { result.Errors.Add($"{server}: {ex.Message}"); }
            }
        }
        return result;
    }

    /// <summary>Buksan sa Explorer ang folder ng Excel (Saving path) at ng picture (Server path).</summary>
    public static ExportResult OpenLocations(AppSettings s)
    {
        var result = new ExportResult();
        var saving = (s.SavingPath ?? "").Trim();
        var server = (s.ServerPath ?? "").Trim();
        var candidates = new List<string>();
        if (saving.Length > 0) candidates.Add(ExcelFolder(s, DateTime.Today));
        if (server.Length > 0) candidates.Add(Path.Combine(server, TopFolder, Clean(SettingsRules.MachineFolderName)));
        if (candidates.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        foreach (var dir in candidates)
        {
            try
            {
                if (!Directory.Exists(dir)) { result.Errors.Add($"{dir}: nothing exported here yet. Press EXPORT TO EXCEL first."); continue; }
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                result.Files.Add(dir);
            }
            catch (Exception ex) { result.Errors.Add($"{dir}: {ex.Message}"); }
        }
        return result;
    }

    // ---------- workbook ----------

    private static XLWorkbook Build(AppSettings s, TrendRun run, IList<TrendPoint> points, IList<TrendChange> changes, byte[]? chartsPng)
    {
        var wb = new XLWorkbook();

        // Sheet 1: Data (pababa: isang point kada row) + limits
        var ws = wb.Worksheets.Add("Data");
        int row = 1;
        ws.Cell(row, 1).Value = "Trend";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row++;
        ws.Cell(row, 1).Value = "Machine";   ws.Cell(row, 2).Value = SettingsRules.MachineFolderName; row++;
        ws.Cell(row, 1).Value = "Sender";    ws.Cell(row, 2).Value = s.SenderName ?? ""; row++;
        ws.Cell(row, 1).Value = "Date range"; ws.Cell(row, 2).Value = $"{run.Start:yyyy-MM-dd} to {run.End:yyyy-MM-dd}"; row++;
        ws.Cell(row, 1).Value = "Points";    ws.Cell(row, 2).Value = points.Count; row++;
        ws.Cell(row, 1).Value = "Cantilever changes"; ws.Cell(row, 2).Value = changes.Count; row++;
        row++;

        // limits
        ws.Cell(row, 1).Value = "Limits";
        ws.Cell(row, 1).Style.Font.Bold = true;
        row++;
        ws.Cell(row, 1).Value = "Value"; ws.Cell(row, 2).Value = "UCL"; ws.Cell(row, 3).Value = "CL"; ws.Cell(row, 4).Value = "LCL";
        Header(ws.Range(row, 1, row, 4));
        row++;
        foreach (var (key, label) in TrendMetrics.List)
        {
            var l = s.TrendLimits.TryGetValue(key, out var lim) ? lim : new TrendLimit();
            ws.Cell(row, 1).Value = label;
            if (l.Ucl.HasValue) ws.Cell(row, 2).Value = l.Ucl.Value;
            if (l.Cl.HasValue) ws.Cell(row, 3).Value = l.Cl.Value;
            if (l.Lcl.HasValue) ws.Cell(row, 4).Value = l.Lcl.Value;
            row++;
        }
        row++;

        // data
        var headers = new List<string> { "Point", "Shift day", "Shift", "Record time", "Cantilever", "File", "Set by user" };
        headers.AddRange(TrendMetrics.List.Select(m => m.Label));
        int headerRow = row;
        for (int i = 0; i < headers.Count; i++) ws.Cell(row, i + 1).Value = headers[i];
        Header(ws.Range(row, 1, row, headers.Count));
        row++;

        int firstData = row;
        foreach (var p in points)
        {
            int col = 1;
            ws.Cell(row, col++).Value = p.Label;
            ws.Cell(row, col++).Value = p.ShiftDay;
            ws.Cell(row, col++).Value = TrendConfig.ShiftDisplay(p.Shift);
            ws.Cell(row, col++).Value = p.Record.Time.ToString("yyyy-MM-dd HH:mm", Inv);
            ws.Cell(row, col++).Value = p.Record.Cantilever;
            ws.Cell(row, col++).Value = p.Record.FileName;
            ws.Cell(row, col++).Value = p.IsOverride ? "Yes" : "";
            for (int m = 0; m < TrendMetrics.List.Count; m++)
            {
                var v = p.Record.Values[m];
                var cell = ws.Cell(row, col++);
                if (v.HasValue)
                {
                    cell.Value = Math.Round(v.Value, TrendConfig.Digits[m] + 2);
                    var limit = s.TrendLimits.TryGetValue(TrendMetrics.List[m].Key, out var lim) ? lim : new TrendLimit();
                    if (TrendAnalysis.StateOf(v, limit) != LimitState.Ok)
                    {
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F5C6C0");
                        cell.Style.Font.Bold = true;
                    }
                }
            }
            row++;
        }
        ws.Columns(1, headers.Count).AdjustToContents(headerRow, Math.Max(row - 1, headerRow));
        foreach (var c in ws.ColumnsUsed()) if (c.Width > 40) c.Width = 40;

        // Sheet 2: Charts (lahat ng 6 chart, isang column, puting background)
        var cs = wb.Worksheets.Add("Charts");
        if (chartsPng != null)
        {
            var (pw, ph) = PngSize(chartsPng);
            if (pw > 0 && ph > 0)
            {
                int w = (int)ChartsWidthPixels;
                int h = (int)Math.Round(ph * ChartsWidthPixels / pw);
                cs.AddPicture(new MemoryStream(chartsPng)).MoveTo(cs.Cell(1, 1)).WithSize(w, h);
            }
        }
        else cs.Cell(1, 1).Value = "The chart picture could not be created.";

        return wb;
    }

    private static void Header(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F5");
    }

    private static (int Width, int Height) PngSize(byte[] png)
    {
        if (png.Length < 24 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47) return (0, 0);
        int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return (width, height);
    }
}
