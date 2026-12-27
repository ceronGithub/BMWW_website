using System.Globalization;
using System.IO;
using System.Text;
using ClosedXML.Excel;

namespace BMWW;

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
        "BARCODE", "OPERATOR", "BAR TYPE", "REMARKS", "STATUS", "TAG", "MASTER UNIT", "PROJECT", "PROJECT MODEL", "PROJECT NAME", "TYPE",
    };

    /// <summary>True kapag may lot_monitoring file na hindi naisulat sa huling Save (hal. nakabukas sa Excel): uulitin ng LotView.</summary>
    public static volatile bool Pending;

    /// <summary>PASS = berde, FAIL = pula (kapareho ng Lot tracking); ang iba ay hindi kinukulayan.</summary>
    internal static void MuColor(IXLCell cell, string text)
    {
        if (text == "PASS") { cell.Style.Font.FontColor = XLColor.FromHtml("#2E7D4F"); cell.Style.Font.Bold = true; }
        else if (text == "FAIL") { cell.Style.Font.FontColor = XLColor.FromHtml("#C0392B"); cell.Style.Font.Bold = true; }
    }

    private static string[] Values(LotRow r) => new[]
    {
        r.DateText, r.LotUnit, r.Wafer, r.RowbarNo, r.Block, r.MachineText, r.StartText, r.EndText,
        r.BarcodeText, r.Operator, r.BarTypeText, r.Note, r.StatusText, r.TagText, r.MuText, r.Project, r.ProjectModel, r.ProjectName, r.Type,
    };

    /// <summary>Isulat sa Saving path at Server path. Ang rows ay kopya (snapshot) na galing sa UI thread.</summary>
    public static void Save(AppSettings s, IReadOnlyList<LotRow> rows)
    {
        Pending = false;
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
                    LotFileSync.Wrote(Path.Combine(dir, XlsxFile), ordered);        // para makita kung manu-manong binago ng user
                    WriteFile(Path.Combine(dir, CsvFile), csv);
                    LotFileSync.Wrote(Path.Combine(dir, CsvFile), ordered);
                }
                catch (Exception ex) { Pending = true; ErrorTrap.Log("Lot monitoring save " + dir, ex); }     // hal. nakabukas ang file sa Excel: uulitin ng LotView
            }
        }
        catch (Exception ex) { Pending = true; ErrorTrap.Log("Lot monitoring export", ex); }

        GroupLotMonitoringExport.Save(s, rows);         // Sheet 3: isang table / Excel file kada group (hiwalay; hindi ginagalaw ang nasa itaas)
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
            MuColor(ws.Cell(i + 2, 15), rows[i].MuText);
        }

        // Merge (kapareho ng LotFormat.ApplyMerge): DATE, WAFER, BARCODE, OPERATOR; magkakasunod na pareho lang
        // Merge (kapareho ng LotFormat.ApplyMerge): DATE, WAFER, BARCODE, OPERATOR; magkakasunod na pareho lang
        MergeRuns(ws, rows, 1, (a, b) => a.DateText == b.DateText);
        MergeRuns(ws, rows, 3, (a, b) => a.DateText == b.DateText && a.Wafer.Length > 0 && a.Wafer == b.Wafer);
        MergeRuns(ws, rows, 9, (a, b) => string.Equals(a.Barcode, b.Barcode, StringComparison.OrdinalIgnoreCase));
        MergeRuns(ws, rows, 10, (a, b) => string.Equals(a.Barcode, b.Barcode, StringComparison.OrdinalIgnoreCase) && a.Operator == b.Operator);

        // Table Style Dark 7, center, fit to word, font black. May merge = bawal ang totoong Excel Table, kaya ginagaya ang Dark 7 look (EmulateDark7)
        XlStyle.TableDark7(ws, 1, rows.Count + 1, 1, Headers.Length, "LotMonitoring");

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents();
        foreach (var col in ws.ColumnsUsed()) if (col.Width > 40) col.Width = 40;
        XlStyle.Finish(ws);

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

/// <summary>
/// Sheet 3 (BA682): isang Excel file kada GROUP, awtomatiko. Ang group ay ang apat na header (SHIFT | LOT UNIT | MACHINE | DATE):
///   SHIFT = shift ng Receive Time ng unang lot sa group (Settings shift times, ShiftAssigner; read-only, hindi hinahawakan ng user)
///   LOT UNIT = wafer (hal. 5B144); DATE = araw ng shift (ang Night na lumampas ng hatinggabi ay nasa araw ng pagsisimula)
/// Kapag nagbago ang isa sa apat (hal. nagpalit ang shift), bagong group at bagong file agad.
///   Saving: [Saving path]\group_lot_monitoring\[PC]\[key].xlsx
///   Server: [Server path]\sender\[PC]\[Sender]\group_lot_monitoring\[key].xlsx   (kasama ang names.json ng Dashboard)
/// S5-03: ang table ay kapareho ng COMBINE LOT MEASUREMENT ng Endorsement (DATE | WAFER | BAR CODE | ROWBAR | BLOCK | BAR TYPE | START | END | MACHINE | OPERATOR | STATUS | TAG | REMARKS),
/// ascending ayon sa START, kasama ang PREVIOUS ng wafer (mas naunang row ng parehong wafer sa machine na ito; hindi pa kasama ang ibang machine). Hindi nagbabago ang key ng file.
/// Ang Excel ay ina-update lang kapag may nagbago sa laman ng group (hindi ire-recreate kung pareho). Hindi nagta-throw.
/// names.json = { "[key]": "[display name]" } mula sa Dashboard (rename); ang key ay hindi nagbabago kapag pinalitan ang pangalan.
/// </summary>
public static class GroupLotMonitoringExport
{
    public const string Folder = "group_lot_monitoring";
    public const string NamesFile = "names.json";

    public static readonly string[] Headers =
    {
        "DATE", "WAFER", "BAR CODE", "ROWBAR", "BLOCK", "BAR TYPE", "START", "END", "MACHINE", "OPERATOR", "STATUS", "TAG", "REMARKS", "MASTER UNIT", "PROJECT", "PROJECT MODEL", "PROJECT NAME", "TYPE",
    };

    private static readonly Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// S5-03c: true kapag may group Excel na hindi naisulat (hal. nakabukas sa Excel kaya naka-lock). Susubukan ulit ng LotView sa bawat tick
    /// hanggang maisulat; dati, walang nag-uulit hangga't walang bagong pagbabago sa lot, kaya hindi na umuupdate ang Excel.
    /// </summary>
    public static volatile bool Pending;

    /// <summary>S5-03h: mga group Excel na naisulat sa huling Save (para sa indication sa Lot tracking). Palitan ng bago sa bawat Save.</summary>
    public static volatile string[] Written = Array.Empty<string>();

    /// <summary>Text para sa SaveStatus: "Group Excel updated: a.xlsx, b.xlsx (+n more)" o "" kung wala.</summary>
    public static string WrittenText()
    {
        var w = Written;
        if (w.Length == 0) return "";
        return "Group Excel updated: " + (w.Length <= 2 ? string.Join(", ", w) : w[0] + ", " + w[1] + " (+" + (w.Length - 2) + " more)") + ".";
    }

    private static DateTime? _namesStamp;

    /// <summary>
    /// S5-03c: true kapag nagbago ang names.json (RENAME sa Dashboard) mula noong huling tingin. Ang RENAME ay hindi nagbabago ng lot row,
    /// kaya dati hindi ito nagti-trigger ng pag-save ng Excel. Ang unang tingin ay nagtatala lang (false).
    /// </summary>
    public static bool NamesChanged(AppSettings s)
    {
        try
        {
            var dir = Mirror.ServerDir(s, Folder);
            if (string.IsNullOrWhiteSpace(dir)) return false;
            var path = Path.Combine(dir, NamesFile);
            DateTime? stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;
            if (!_everSeen) { _everSeen = true; _namesStamp = stamp; return false; }
            if (_namesStamp == stamp) return false;
            _namesStamp = stamp;
            return true;
        }
        catch { return false; }
    }
    private static bool _everSeen;

    private static string[] Values(LotRow r) => new[]
    {
        r.DateText, r.Wafer, r.BarcodeText, r.RowbarNo, r.Block, r.BarTypeText, r.StartText, r.EndText, r.MachineText, r.Operator, r.StatusText, r.TagText, r.Note ?? "", r.MuText, r.Project, r.ProjectModel, r.ProjectName, r.Type,
    };

    /// <summary>Key ng group: "yyyy-MM-dd_Shift_LotUnit_Machine" (ligtas sa filename).</summary>
    public static string KeyOf(string date, string shift, string lotUnit, string machine) =>
        Clean(date + "_" + shift + "_" + (lotUnit.Length == 0 ? "UNKNOWN" : lotUnit) + "_" + machine);

    private static string Clean(string t)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '-');
        return t.Replace(' ', '_').Replace('/', '-').Trim('_', '-');
    }

    private sealed record Grp(string Key, string Shift, string LotUnit, string Machine, string Date, List<LotRow> Rows, List<LotRow> Previous);

    private static List<Grp> BuildGroups(AppSettings s, IReadOnlyList<LotRow> rows)
    {
        var map = new Dictionary<string, Grp>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows.OrderBy(x => x.Start))
        {
            var a = ShiftAssigner.Assign(r.Start, s.Shifts);
            var lot = r.Wafer;                                         // UNKNOWN-n: walang wafer, sama-sama sa "UNKNOWN"
            var key = KeyOf(a.DayKey, a.Name, lot, r.MachineText);
            if (!map.TryGetValue(key, out var g))
                map[key] = g = new Grp(key, a.Name, lot.Length == 0 ? "UNKNOWN" : lot, r.MachineText, a.DayKey, new List<LotRow>(), new List<LotRow>());
            g.Rows.Add(r);
        }
        // S5-03: PREVIOUS = mas naunang row ng parehong wafer (anumang shift o araw) sa machine na ito; ang UNKNOWN ay walang previous
        foreach (var g in map.Values)
        {
            if (g.LotUnit == "UNKNOWN") continue;
            var first = g.Rows.Min(x => x.Start);
            g.Previous.AddRange(rows.Where(x => x.Wafer.Equals(g.LotUnit, StringComparison.OrdinalIgnoreCase) && x.Start < first));
        }
        return map.Values.ToList();
    }

    public static void Save(AppSettings s, IReadOnlyList<LotRow> rows)
    {
        try
        {
            Pending = false;
            var written = new List<string>();
            var groups = BuildGroups(s, rows);
            var dirs = new[] { Mirror.SavingDir(s, Folder), Mirror.ServerDir(s, Folder) };
            foreach (var g in groups)
            {
                var names = ReadNames(Mirror.ServerDir(s, Folder));
                names.TryGetValue(g.Key, out var display);
                var sig = (display ?? "") + "#" + string.Join("\n", g.Rows.Concat(g.Previous).OrderBy(r => r.Start).Select(r => string.Join("|", Values(r))));
                foreach (var dir in dirs)
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    var cacheKey = dir + "|" + g.Key;
                    lock (_cache) { if (_cache.TryGetValue(cacheKey, out var old) && old == sig) continue; }
                    var sub = Path.Combine(dir, ShiftFolder.Rel(g.Date, g.Shift));          // [date]\[DS|NS]
                    try
                    {
                        Directory.CreateDirectory(sub);
                        var path = Path.Combine(sub, g.Key + ".xlsx");
                        var tmp = path + ".tmp";
                        File.WriteAllBytes(tmp, BuildXlsx(g, display));
                        File.Move(tmp, path, true);
                        try { var flat = Path.Combine(dir, g.Key + ".xlsx"); if (File.Exists(flat)) File.Delete(flat); } catch { /* dating flat na kopya: iiwan kung naka-lock */ }
                        lock (_cache) _cache[cacheKey] = sig;
                        var fname = g.Key + ".xlsx";
                        if (!written.Contains(fname)) written.Add(fname);
                    }
                    catch (Exception ex)
                    {
                        Pending = true;                                                              // naka-bukas sa Excel / hindi maabot ang server: uulitin ng LotView
                        try { File.Delete(Path.Combine(sub, g.Key + ".xlsx.tmp")); } catch { /* ignore */ }
                        ErrorTrap.Log("Group lot monitoring " + g.Key, ex);
                    }
                }
            }
            Written = written.ToArray();
        }
        catch (Exception ex) { Pending = true; ErrorTrap.Log("Group lot monitoring export", ex); }
    }
    // (Written ay itinatakda sa dulo ng try sa Save)

    private static Dictionary<string, string> ReadNames(string? dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) return new(StringComparer.OrdinalIgnoreCase);
            var path = Path.Combine(dir, NamesFile);
            if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var d = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(fs);
            return d == null ? new(StringComparer.OrdinalIgnoreCase) : new(d, StringComparer.OrdinalIgnoreCase);
        }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    private static byte[] BuildXlsx(Grp g, string? display)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Group");

        // apat na header sa itaas
        var head = new[] { ("SHIFT", g.Shift), ("LOT UNIT", g.LotUnit), ("MACHINE", g.Machine), ("DATE", g.Date) };
        for (int i = 0; i < head.Length; i++)
        {
            ws.Cell(i + 1, 1).Value = head[i].Item1;
            ws.Cell(i + 1, 1).Style.Font.Bold = true;
            ws.Cell(i + 1, 2).Value = head[i].Item2;
        }
        if (!string.IsNullOrWhiteSpace(display)) { ws.Cell(5, 1).Value = "NAME"; ws.Cell(5, 1).Style.Font.Bold = true; ws.Cell(5, 2).Value = display; }

        // S5-03b: indication na na-update ang file (oras ng huling pagbabago ng laman ng group)
        ws.Cell(6, 1).Value = "LAST UPDATED"; ws.Cell(6, 1).Style.Font.Bold = true;
        ws.Cell(6, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        const int top = 8;
        for (int c = 0; c < Headers.Length; c++) ws.Cell(top, c + 1).Value = Headers[c];
        var hr = ws.Range(top, 1, top, Headers.Length);
        hr.Style.Font.Bold = true;
        hr.Style.Fill.BackgroundColor = XLColor.FromHtml("#E4E8EE");

        // S5-03: ascending ayon sa START (totoong oras); kasama ang previous ng wafer
        var list = g.Rows.Concat(g.Previous).OrderBy(r => r.Start).ThenBy(r => r.MachineText, StringComparer.OrdinalIgnoreCase).ToList();
        int n = list.Count, first = top + 1;

        // Naka-merge na column: nasa unang row ng magkakasunod na pareho ang halaga (key blangko = walang merge); kapareho ng Endorsement
        void MergeCol(int col, Func<LotRow, string> key, Func<LotRow, string> val)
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
        MergeCol(1, r => r.DateText, r => r.DateText);
        MergeCol(2, r => r.Wafer, r => r.Wafer);
        MergeCol(9, r => r.MachineText, r => r.MachineText);
        MergeCol(10, r => r.Operator.Length == 0 ? "" : r.DateText + "|" + r.MachineText + "|" + r.Operator, r => r.Operator);

        for (int i = 0; i < n; i++)
        {
            var r = list[i];
            int row = first + i;
            ws.Cell(row, 3).Value = r.BarcodeText;
            ws.Cell(row, 4).Value = r.RowbarNo;
            ws.Cell(row, 5).Value = r.Block;
            ws.Cell(row, 6).Value = r.BarTypeText;
            ws.Cell(row, 7).Value = r.StartText;
            ws.Cell(row, 8).Value = r.EndText;
            ws.Cell(row, 11).Value = r.StatusText;
            ws.Cell(row, 11).Style.Font.FontColor = r.IsOngoing ? XLColor.FromHtml("#B7791F") : XLColor.FromHtml("#2E7D4F");      // kahel = ongoing, berde = done
            ws.Cell(row, 11).Style.Font.Bold = true;
            ws.Cell(row, 12).Value = r.TagText;
            ws.Cell(row, 13).Value = r.Note ?? "";
            ws.Cell(row, 14).Value = r.MuText;
            LotMonitoringExport.MuColor(ws.Cell(row, 14), r.MuText);
            ws.Cell(row, 15).Value = r.Project;
            ws.Cell(row, 16).Value = r.ProjectModel;
            ws.Cell(row, 17).Value = r.ProjectName;
            ws.Cell(row, 18).Value = r.Type;
        }

        var all = ws.Range(top, 1, Math.Max(top, first + n - 1), Headers.Length);
        all.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        all.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        // S5-05: kulay ng header, text center + wrap, Dark 10 look (may merge), puting background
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
