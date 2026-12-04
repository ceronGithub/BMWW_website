using System.Globalization;
using System.IO;
using System.Text;
using ClosedXML.Excel;

namespace Slider_lapping;

/// <summary>
/// T14 - Lot Monitoring bilang sariling subfolder (hiwalay sa lot_tracking, na binabasa ng Dashboard at Endorsement; hindi ginagalaw):
///   Saving: [Saving path]\lot_monitoring\[PC]\lot_monitoring.xlsx / .csv
///   Server: [Server path]\sender\[PC]\[Sender]\lot_monitoring\lot_monitoring.xlsx / .csv
/// Columns: DATE | LOT UNIT | WAFER | ROWBAR NO. | BLOCK | MACHINE NAME | RECEIVE TIME | END TIME | BARCODE | OPERATOR | BAR TYPE | REMARKS | STATUS | TAG.
/// xlsx: naka-merge ang DATE, WAFER, BARCODE at OPERATOR (kapareho ng tab). csv: buo ang bawat row (para sa ibang program).
/// Tinatawag pagkatapos ng bawat save ng lot tracking. Hindi nagta-throw; ang error ay nasa error.log.
/// </summary>
public static class LotMonitoringExport
{
    public const string Folder = "lot_monitoring";
    public const string XlsxFile = "lot_monitoring.xlsx";
    public const string CsvFile = "lot_monitoring.csv";

    public static readonly string[] Headers =
    {
        "DATE", "LOT UNIT", "WAFER", "ROWBAR NO.", "BLOCK", "MACHINE NAME", "RECEIVE TIME", "END TIME",
        "BARCODE", "OPERATOR", "BAR TYPE", "REMARKS", "STATUS", "TAG",
    };

    private static string[] Values(LotRow r) => new[]
    {
        r.DateText, r.LotUnit, r.Wafer, r.RowbarNo, r.Block, r.MachineText, r.StartText, r.EndText,
        r.BarcodeText, r.Operator, r.BarTypeText, r.Note, r.StatusText, r.TagText,
    };

    /// <summary>Isulat sa Saving path at Server path. Ang rows ay kopya (snapshot) na galing sa UI thread.</summary>
    public static void Save(AppSettings s, IReadOnlyList<LotRow> rows)
    {
        try
        {
            var ordered = rows.OrderByDescending(r => r.Start).ToList();
            byte[] xlsx = BuildXlsx(ordered);
            byte[] csv = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(BuildCsv(ordered))).ToArray();

            foreach (var dir in new[] { Mirror.SavingDir(s, Folder), Mirror.ServerDir(s, Folder) })
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    Directory.CreateDirectory(dir);
                    WriteFile(Path.Combine(dir, XlsxFile), xlsx);
                    WriteFile(Path.Combine(dir, CsvFile), csv);
                }
                catch (Exception ex) { ErrorTrap.Log("Lot monitoring save " + dir, ex); }     // hal. nakabukas ang file sa Excel: susubukan ulit sa susunod na save
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Lot monitoring export", ex); }
    }

    /// <summary>Isulat sa temp muna, saka palitan ang file (hindi makakakita ang Excel o ibang program ng kalahating file).</summary>
    private static void WriteFile(string path, byte[] bytes)
    {
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, true);
    }

    private static string BuildCsv(List<LotRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Headers.Select(Csv)));
        foreach (var r in rows) sb.AppendLine(string.Join(",", Values(r).Select(Csv)));
        return sb.ToString();
    }

    private static string Csv(string v) =>
        v.Contains(',') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

    private static byte[] BuildXlsx(List<LotRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Lot Monitoring");

        for (int c = 0; c < Headers.Length; c++) ws.Cell(1, c + 1).Value = Headers[c];
        var head = ws.Range(1, 1, 1, Headers.Length);
        head.Style.Font.Bold = true;
        head.Style.Fill.BackgroundColor = XLColor.FromHtml("#E4E8EE");
        head.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        for (int i = 0; i < rows.Count; i++)
        {
            var vals = Values(rows[i]);
            for (int c = 0; c < vals.Length; c++) ws.Cell(i + 2, c + 1).Value = vals[c];
            var status = rows[i].IsOngoing;
            ws.Cell(i + 2, 13).Style.Font.FontColor = status ? XLColor.FromHtml("#B7791F") : XLColor.FromHtml("#2E7D4F");
            ws.Cell(i + 2, 13).Style.Font.Bold = true;
        }

        // Merge (kapareho ng LotFormat.ApplyMerge): DATE, WAFER, BARCODE, OPERATOR; magkakasunod na pareho lang
        MergeRuns(ws, rows, 1, (a, b) => a.DateText == b.DateText);
        MergeRuns(ws, rows, 3, (a, b) => a.DateText == b.DateText && a.Wafer.Length > 0 && a.Wafer == b.Wafer);
        MergeRuns(ws, rows, 9, (a, b) => string.Equals(a.Barcode, b.Barcode, StringComparison.OrdinalIgnoreCase));
        MergeRuns(ws, rows, 10, (a, b) => string.Equals(a.Barcode, b.Barcode, StringComparison.OrdinalIgnoreCase) && a.Operator == b.Operator);

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents();
        foreach (var col in ws.ColumnsUsed()) if (col.Width > 40) col.Width = 40;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void MergeRuns(IXLWorksheet ws, List<LotRow> rows, int col, Func<LotRow, LotRow, bool> same)
    {
        int start = 0;
        for (int i = 1; i <= rows.Count; i++)
        {
            if (i < rows.Count && same(rows[i - 1], rows[i])) continue;
            if (i - start > 1)
            {
                var rg = ws.Range(start + 2, col, i + 1, col);
                rg.Merge();
                rg.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }
            start = i;
        }
    }
}
