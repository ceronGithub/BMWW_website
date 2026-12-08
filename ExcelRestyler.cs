using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using ClosedXML.Excel;

/// <summary>
/// "--restyle-excel": ina-update ang mga UMIIRAL NANG Excel (ginawa bago ang bagong style) para pareho ng mga bagong gawa
/// (XlStyle: puting background, header may kulay, center + wrap, Table Style Dark 10 / Dark 10 look kapag may merge).
/// Kinakausap lang ng excel_restyle.bat (TDK-TPC) at dashboard_excel_restyle.bat (Dashboard). Walang window.
///
/// Mga file na inaayos (ayon sa folder / pangalan):
///   group_lot_monitoring\[key].xlsx   (TDK-TPC at Dashboard)
///   lot_monitoring.xlsx                (TDK-TPC lang)
///   Correlation\...\*.xlsx, Repeatability\...\*.xlsx   (TDK-TPC lang; may larawan ng chart sa loob)
/// Hindi ginagalaw: Endorsement_*.xlsx at trend*.xlsx / master_trend.xlsx (may totoong chart; ang app mismo ang gumagawa ulit ng mga ito
/// sa susunod na update / Run Trend), at ANUMANG file na may chart sa loob (para hindi masira).
/// Ligtas ulitin: ang inayos na file ay may marka (custom property), kaya nilalaktawan na. Ang file na bukas sa Excel ay nilalaktawan
/// at susubukan ulit sa susunod na takbo. Sine-save sa temp file muna at sinisigurong buo pa ang mga larawan bago palitan ang original.
/// </summary>
internal static class XlRestyle
{
    public sealed record Result(int Restyled, int AlreadyDone, int Skipped, int Failed);

    private const int GroupHeaderRow = 8;

    /// <param name="roots">Mga folder na hahanapan (hal. Saving path at [Server path]\sender).</param>
    /// <param name="groupOnly">True = group_lot_monitoring lang (Dashboard).</param>
    /// <param name="logFile">Log file (idinadagdag; pinaliliit kapag malaki na).</param>
    public static Result Run(IEnumerable<string> roots, bool groupOnly, string logFile)
    {
        int restyled = 0, done = 0, skipped = 0, failed = 0;
        void Log(string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
                File.AppendAllText(logFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine, Encoding.UTF8);
            }
            catch { /* hindi dapat pumigil sa trabaho */ }
        }

        try
        {
            if (File.Exists(logFile) && new FileInfo(logFile).Length > 512 * 1024) File.Delete(logFile);
        }
        catch { /* ignore */ }

        Log("Started" + (groupOnly ? " (group files only)." : "."));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            if (!Directory.Exists(root)) { Log("Skipped folder (not reachable): " + root); continue; }
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.xlsx", new EnumerationOptions
                    { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System }).ToList();
            }
            catch (Exception ex) { Log("Cannot read " + root + ": " + ex.Message); failed++; continue; }

            foreach (var file in files)
            {
                if (!seen.Add(file)) continue;
                var kind = Classify(file, groupOnly);
                if (kind == Kind.None) continue;
                try
                {
                    switch (Restyle(file, kind))
                    {
                        case Outcome.Done: restyled++; Log("Restyled: " + file); break;
                        case Outcome.AlreadyDone: done++; break;
                        default: skipped++; break;
                    }
                }
                catch (IOException ex) { skipped++; Log("In use / not reachable, will try next time: " + file + " (" + ex.Message + ")"); }
                catch (UnauthorizedAccessException ex) { skipped++; Log("No access, will try next time: " + file + " (" + ex.Message + ")"); }
                catch (Exception ex) { failed++; Log("FAILED: " + file + " (" + ex.Message + ")"); }
            }
        }
        Log($"Finished. Restyled {restyled}, already done {done}, skipped {skipped}, failed {failed}.");
        return new Result(restyled, done, skipped, failed);
    }

    // ------------------------------------------------------------------ alin ang uri ng file

    private enum Kind { None, Group, Lot, Export }
    private enum Outcome { Done, AlreadyDone, Skipped }

    private static Kind Classify(string path, bool groupOnly)
    {
        var name = Path.GetFileName(path);
        if (name.StartsWith("~$", StringComparison.Ordinal) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) return Kind.None;
        if (name.StartsWith("Endorsement_", StringComparison.OrdinalIgnoreCase)) return Kind.None;
        if (name.StartsWith("trend", StringComparison.OrdinalIgnoreCase) || name.StartsWith("master_trend", StringComparison.OrdinalIgnoreCase)) return Kind.None;

        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        bool Has(string seg) => parts.Any(p => p.Equals(seg, StringComparison.OrdinalIgnoreCase));

        if (Has("group_lot_monitoring")) return Kind.Group;
        if (groupOnly) return Kind.None;
        if (name.Equals("lot_monitoring.xlsx", StringComparison.OrdinalIgnoreCase)) return Kind.Lot;
        if (Has("Correlation") || Has("Repeatability")) return Kind.Export;
        return Kind.None;
    }

    // ------------------------------------------------------------------ pag-aayos ng isang file

    private static Outcome Restyle(string path, Kind kind)
    {
        byte[] bytes;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var ms0 = new MemoryStream()) { fs.CopyTo(ms0); bytes = ms0.ToArray(); }

        if (HasChart(bytes)) return Outcome.Skipped;                  // ClosedXML ay nagbubura ng chart: huwag galawin

        using var wb = new XLWorkbook(new MemoryStream(bytes));
        if (XlStyle.IsMarked(wb)) return Outcome.AlreadyDone;

        int picturesBefore = wb.Worksheets.Sum(w => w.Pictures.Count);
        bool any = false;

        foreach (var ws in wb.Worksheets)
        {
            switch (kind)
            {
                case Kind.Group:
                    if (!ws.Cell(GroupHeaderRow, 1).GetString().Trim().Equals("DATE", StringComparison.OrdinalIgnoreCase)) break;
                    XlStyle.GroupSheet(ws, GroupHeaderRow, ColsOf(ws, GroupHeaderRow, 13), ws.LastRowUsed()?.RowNumber() ?? GroupHeaderRow);
                    any = true;
                    break;

                case Kind.Lot:
                    if (!ws.Cell(1, 1).GetString().Trim().Equals("DATE", StringComparison.OrdinalIgnoreCase)) break;
                    XlStyle.TableDark7(ws, 1, ws.LastRowUsed()?.RowNumber() ?? 1, 1, ColsOf(ws, 1, 13), "LotMonitoring");
                    any = true;
                    break;

                case Kind.Export:
                    any |= RestyleExportSheet(ws);
                    break;
            }
            if (any) XlStyle.Finish(ws);
        }
        if (!any) return Outcome.Skipped;
        XlStyle.Mark(wb);

        var tmp = path + ".restyle.tmp";
        try
        {
            wb.SaveAs(tmp);

            // ligtas: buo pa ba ang mga larawan at ang laman? (kung hindi, huwag palitan ang original)
            using (var check = new XLWorkbook(tmp))
            {
                if (check.Worksheets.Sum(w => w.Pictures.Count) != picturesBefore) { File.Delete(tmp); return Outcome.Skipped; }
                if (check.Worksheets.Count != wb.Worksheets.Count) { File.Delete(tmp); return Outcome.Skipped; }
            }
            File.Move(tmp, path, true);
            return Outcome.Done;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    /// <summary>Sheet ng Correlation / Repeatability / Compare: hanapin ang header row ("Barcode" sa column A) at gawing table ang data sa ilalim.</summary>
    private static bool RestyleExportSheet(IXLWorksheet ws)
    {
        int last = ws.LastRowUsed()?.RowNumber() ?? 0;
        for (int r = 1; r <= Math.Min(last, 80); r++)
        {
            if (!ws.Cell(r, 1).GetString().Trim().Equals("Barcode", StringComparison.OrdinalIgnoreCase)) continue;
            if (ws.Cell(r, 2).IsEmpty()) continue;

            int cols = ColsOf(ws, r, 5);
            int end = r;
            while (end + 1 <= last && !ws.Cell(end + 1, 1).IsEmpty()) end++;
            XlStyle.Table(ws, r, end, 1, cols, "Data");
            return true;
        }
        return false;
    }

    private static int ColsOf(IXLWorksheet ws, int row, int fallback) =>
        ws.Row(row).LastCellUsed()?.Address.ColumnNumber ?? fallback;

    private static bool HasChart(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            return zip.Entries.Any(e => e.FullName.StartsWith("xl/charts/", StringComparison.OrdinalIgnoreCase));
        }
        catch { return true; }                                       // hindi mabasa bilang zip: huwag galawin
    }
}
