using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>
/// Excel ng lot group (kasama ng CSV): [Saving path]\lot_groups\[wafer]\[PC]\[wafer].xlsx at
/// [Server path]\sender\[PC]\[Sender]\lot_groups\[wafer]\[wafer].xlsx. Table Style Dark 7, center, fit to word, font black.
/// Kapag blangko ang Operator, napupunan ito ng operator ng shift.
/// </summary>
public static class LotGroupsExcel
{
    /// <summary>Operator ng row; kung blangko = operator ng shift (shiftOperators ng row_edits.json; kung wala, ang pinakabagong operator ng parehong machine at shift).</summary>
    public static Func<LotRow, string> OperatorOf(AppSettings s, IReadOnlyList<LotRow> all)
    {
        var shiftOps = LotTracker.ReadShiftOperators(s);
        var latest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in all.GroupBy(r => r.MachineText + "\n" + ShiftAssigner.Assign(r.Start, s.Shifts).Key))
        {
            var op = g.Where(r => r.Operator.Length > 0).OrderByDescending(r => r.Start).Select(r => r.Operator).FirstOrDefault();
            if (op != null) latest[g.Key] = op;
        }
        return r =>
        {
            if (r.Operator.Length > 0) return r.Operator;
            var key = ShiftAssigner.Assign(r.Start, s.Shifts).Key;
            if (shiftOps.TryGetValue(key, out var o)) return o;
            return latest.TryGetValue(r.MachineText + "\n" + key, out var p) ? p : "";
        };
    }

    public static byte[] Build(IEnumerable<LotRow> rows, Func<LotRow, string> operatorOf)
    {
        var list = rows.ToList();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Lot Group");
        var headers = LotMonitoringExport.Headers;
        for (int c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            var vals = new[]
            {
                r.DateText, r.LotUnit, r.Wafer, r.RowbarNo, r.Block, r.MachineText, r.StartText, r.EndText,
                r.BarcodeText, operatorOf(r), r.BarTypeText, r.Note ?? "", r.StatusText, r.TagText, r.MuText, r.Project, r.ProjectModel, r.ProjectName,
            };
            for (int c = 0; c < vals.Length; c++) ws.Cell(i + 2, c + 1).Value = vals[c];
        }
        XlStyle.TableDark7(ws, 1, list.Count + 1, 1, headers.Length, "LotGroup");
        ws.SheetView.FreezeRows(1);
        XlStyle.Finish(ws);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
