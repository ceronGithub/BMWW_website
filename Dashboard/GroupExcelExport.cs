using System.Globalization;
using System.IO;
using System.Windows;
using ClosedXML.Excel;
using Microsoft.Win32;

namespace Dashboard;

/// <summary>
/// S5-03e: EXPORT TO EXCEL sa Lot tracking > Per shift &amp; groups (shift card at group card). Ang Dashboard mismo ang gumagawa ng Excel ng group
/// mula sa laman ng screen (kasama ang mga edit na Operator / Bar type / Tag at ang PREVIOUS ng wafer mula sa LAHAT ng machine), kaya hindi umaasa
/// sa BMWW. Kapareho ng layout ng group Excel ng BMWW (GroupLotMonitoringExport): row 1-4 SHIFT / LOT UNIT / MACHINE / DATE,
/// row 5 NAME, row 6 LAST UPDATED, header sa row 8, ascending ayon sa START.
/// Hindi isinusulat sa group_lot_monitoring folder ng server (iyon ay sa BMWW lang, para walang banggaan): ang user ang pipili ng lugar (Save As).
/// </summary>
public static class GroupExcelExport
{
    private static readonly string[] Headers =
    {
        "DATE", "WAFER", "BAR CODE", "ROWBAR", "BLOCK", "BAR TYPE", "START", "END", "MACHINE", "OPERATOR", "STATUS", "TAG", "REMARKS", "MASTER UNIT",
    };

    public static void Export(LotGroupsView.Grp g, Window owner)
    {
        try
        {
            g = g with { Rows = g.Rows.Where(r => !r.NeedsBarcode).ToList() };       // BARCODE-01: NO BARCODE (walang override) = hindi isinasama
            if (g.Rows.Count == 0)
            {
                MessageBox.Show(owner, "This group has only lots with NO BARCODE. Enter the barcode (or an override reason) in BMWW first.", "Export to Excel", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            LotGroupsView.ReadNames(g.SenderDir).TryGetValue(g.Key, out var display);
            var dlg = new SaveFileDialog
            {
                Title = "Export group to Excel",
                Filter = "Excel workbook (*.xlsx)|*.xlsx",
                DefaultExt = ".xlsx",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = g.Key + ".xlsx",
                InitialDirectory = Directory.Exists(DashSaving.Load().Saving) ? DashSaving.Load().Saving : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            };
            if (dlg.ShowDialog(owner) != true) return;

            var bytes = Build(g, display);
            var tmp = dlg.FileName + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, dlg.FileName, true);
            DashSaving.Copy(dlg.FileName);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{dlg.FileName}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Group Excel export", ex);
            MessageBox.Show(owner, "Could not export the Excel file:\n" + ex.Message + "\n\n(If the file is open in Excel, close it first.)", "Export to Excel", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static byte[] Build(LotGroupsView.Grp g, string? display)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Group");

        var head = new[] { ("SHIFT", g.Shift), ("LOT UNIT", g.LotUnit), ("MACHINE", g.Machine), ("DATE", g.Date) };
        for (int i = 0; i < head.Length; i++)
        {
            ws.Cell(i + 1, 1).Value = head[i].Item1;
            ws.Cell(i + 1, 1).Style.Font.Bold = true;
            ws.Cell(i + 1, 2).Value = head[i].Item2;
        }
        if (!string.IsNullOrWhiteSpace(display)) { ws.Cell(5, 1).Value = "NAME"; ws.Cell(5, 1).Style.Font.Bold = true; ws.Cell(5, 2).Value = display; }
        ws.Cell(6, 1).Value = "LAST UPDATED"; ws.Cell(6, 1).Style.Font.Bold = true;
        ws.Cell(6, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        const int top = 8;
        for (int c = 0; c < Headers.Length; c++) ws.Cell(top, c + 1).Value = Headers[c];
        var hr = ws.Range(top, 1, top, Headers.Length);
        hr.Style.Font.Bold = true;
        hr.Style.Fill.BackgroundColor = XLColor.FromHtml("#E4E8EE");

        var list = g.Rows.OrderBy(r => r.StartTime).ThenBy(r => r.Machine, StringComparer.OrdinalIgnoreCase).ToList();
        int n = list.Count, first = top + 1;
        string DateOf(LotRowVm r) => r.StartTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string TagOf(LotRowVm r) => string.IsNullOrWhiteSpace(r.Tag) ? "NO TAG" : r.Tag;

        void MergeCol(int col, Func<LotRowVm, string> key, Func<LotRowVm, string> val)
        {
            int i = 0;
            while (i < n)
            {
                var k = key(list[i]);
                int j = i + 1;
                if (k.Length > 0) while (j < n && key(list[j]) == k) j++;
                ws.Cell(first + i, col).Value = val(list[i]);
                if (j - i > 1) ws.Range(first + i, col, first + j - 1, col).Merge();
                i = j;
            }
        }
        MergeCol(1, DateOf, DateOf);
        MergeCol(2, r => r.Wafer, r => r.Wafer);
        MergeCol(9, r => r.Machine, r => r.Machine);
        MergeCol(10, r => r.Operator.Length == 0 ? "" : DateOf(r) + "|" + r.Machine + "|" + r.Operator, r => r.Operator);

        for (int i = 0; i < n; i++)
        {
            var r = list[i];
            int row = first + i;
            ws.Cell(row, 3).Value = r.Barcode;
            ws.Cell(row, 4).Value = r.RowbarNo;
            ws.Cell(row, 5).Value = r.Block;
            ws.Cell(row, 6).Value = r.BarType;
            ws.Cell(row, 7).Value = r.Start;
            ws.Cell(row, 8).Value = r.End;
            ws.Cell(row, 11).Value = r.Status == "ONGOING" ? "ONGOING MEASURE" : r.Status;
            ws.Cell(row, 11).Style.Font.FontColor = r.Status == "ONGOING" ? XLColor.FromHtml("#B7791F") : XLColor.FromHtml("#2E7D4F");
            ws.Cell(row, 11).Style.Font.Bold = true;
            ws.Cell(row, 12).Value = TagOf(r);
            ws.Cell(row, 13).Value = r.OverrideReason.Length > 0 ? (r.Note.Length > 0 ? r.Note + " | " : "") + "OVERRIDE: " + r.OverrideReason : r.Note;      // BARCODE-01
            ws.Cell(row, 14).Value = r.MuText;
            if (r.MuText == "PASS") { ws.Cell(row, 14).Style.Font.FontColor = XLColor.FromHtml("#2E7D4F"); ws.Cell(row, 14).Style.Font.Bold = true; }
            else if (r.MuText == "FAIL") { ws.Cell(row, 14).Style.Font.FontColor = XLColor.FromHtml("#C0392B"); ws.Cell(row, 14).Style.Font.Bold = true; }
        }

        var all = ws.Range(top, 1, Math.Max(top, first + n - 1), Headers.Length);
        all.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        all.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        // kulay ng header, text center + wrap, Dark 10 look (may merge), puting background (kapareho ng BMWW)
        XlStyle.GroupSheet(ws, top, Headers.Length, first + n - 1);

        ws.SheetView.FreezeRows(top);
        ws.Columns().AdjustToContents();
        foreach (var col in ws.ColumnsUsed()) if (col.Width > 40) col.Width = 40;
        XlStyle.Finish(ws);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
