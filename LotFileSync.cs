using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>
/// Manual na edit sa Excel / CSV = awtomatikong update ng BMWW (at ng Dashboard, na bumabasa ng lot_tracking.json sa server).
/// Sinusubaybayan ang mga file na isinulat ng app mismo ngayong session: lot_monitoring (.xlsx, .csv), lot_tracking.csv, lot_groups\[wafer] (.xlsx, .csv),
/// sa Saving path at sa Server path. Kapag nagbago ang file (ibang oras ng sulat kaysa sa naitala ng app), babasahin ito at ihahambing sa
/// laman na isinulat ng app (baseline ng MISMONG file na iyon), kaya ang mga cell lang na tunay mong binago ang kukunin (hindi mababawi ang
/// pagbabago ng Dashboard dahil lang lumang kopya ang file). Ang row ay natutukoy sa BARCODE + START + MACHINE.
/// Binabasa pabalik: OPERATOR, BAR TYPE, REMARKS, TAG, STATUS. Ang START, END, WAFER, BARCODE at MACHINE ay galing sa data file ng machine
/// kaya inuulit ng scan; hindi sila binabasa pabalik. Gumagana habang nakabukas ang BMWW.
/// </summary>
public static class LotFileSync
{
    private sealed record Vals(string Operator, string BarType, string Tag, string Remarks, string Status);
    private sealed class FileState { public DateTime Stamp; public Dictionary<string, Vals> Base = new(StringComparer.Ordinal); }

    /// <summary>Mga pagbabagong ginawa ng user sa isang row (null = walang pagbabago sa field na iyon).</summary>
    public sealed record Change(string? Operator, string? BarType, string? Tag, string? Remarks, string? Status);

    private static readonly Dictionary<string, FileState> _files = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _gate = new();

    // ------------------------------------------------------------------ key ng row

    private static string NormBarcode(string? b)
    {
        b = (b ?? "").Trim();
        foreach (var sfx in new[] { "(no barcode)", "(override)" })          // BARCODE-01: parehong suffix ng BarcodeText
            if (b.EndsWith(sfx, StringComparison.OrdinalIgnoreCase)) b = b[..^sfx.Length].Trim();
        return b;
    }

    /// <summary>Ang Excel ay minsang ginagawang petsa ang text (iba ang format): gawing iisang format para magtugma pa rin.</summary>
    private static string NormStart(string? t)
    {
        t = (t ?? "").Trim();
        if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ||
            DateTime.TryParse(t, CultureInfo.CurrentCulture, DateTimeStyles.None, out d))
            return d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return t;
    }

    private static string KeyOf(string? barcode, string? start, string? machine) =>
        NormBarcode(barcode) + "|" + NormStart(start) + "|" + (machine ?? "").Trim();

    private static string KeyOf(LotRow r) => KeyOf(r.Barcode, r.StartText, r.MachineText);

    private static Vals ValsOf(LotRow r, Func<LotRow, string>? op) =>
        new((op?.Invoke(r) ?? r.Operator ?? "").Trim(), (r.BarTypeText ?? "").Trim(), (r.Tag ?? "").Trim(), (r.Note ?? "").Trim(), (r.Status ?? "").Trim());

    // ------------------------------------------------------------------ itala ang isinulat ng app

    /// <summary>Tawagin pagkatapos isulat ng app ang file: itinatala ang oras ng sulat at ang laman (baseline) ng file na iyon.</summary>
    public static void Wrote(string path, IEnumerable<LotRow> rows, Func<LotRow, string>? operatorOf = null)
    {
        try
        {
            if (!File.Exists(path)) return;
            var map = new Dictionary<string, Vals>(StringComparer.Ordinal);
            foreach (var r in rows) map[KeyOf(r)] = ValsOf(r, operatorOf);
            lock (_gate) _files[path] = new FileState { Stamp = File.GetLastWriteTimeUtc(path), Base = map };
        }
        catch (Exception ex) { ErrorTrap.Log("Lot file sync mark", ex); }
    }

    /// <summary>Gaya ng Wrote, para sa file na isinulat ng Mirror (Saving path at Server path); itinatala lang ang matagumpay na sulat.</summary>
    public static void WroteMirror(AppSettings s, string folder, string fileName, IEnumerable<LotRow> rows, MirrorResult res, Func<LotRow, string>? operatorOf = null)
    {
        var list = rows as IReadOnlyList<LotRow> ?? rows.ToList();
        if (res.SavingOk && Mirror.SavingDir(s, folder) is { } a) Wrote(Path.Combine(a, fileName), list, operatorOf);
        if (res.ServerOk && Mirror.ServerDir(s, folder) is { } b) Wrote(Path.Combine(b, fileName), list, operatorOf);
    }

    // ------------------------------------------------------------------ basahin ang mga file na binago ng user (background thread)

    public static Dictionary<string, Change> ReadChanges()
    {
        var result = new Dictionary<string, Change>(StringComparer.Ordinal);
        List<KeyValuePair<string, FileState>> snap;
        lock (_gate) snap = _files.ToList();

        foreach (var (path, st) in snap)
        {
            try
            {
                if (!File.Exists(path)) continue;
                var stamp = File.GetLastWriteTimeUtc(path);
                if (stamp == st.Stamp) continue;                        // hindi nagalaw mula nang isulat ng app

                var parsed = Read(path);
                if (parsed == null) continue;                           // hindi mabasa ngayon (hal. kasusulat pa lang): uulitin sa susunod na tick

                lock (_gate) st.Stamp = stamp;
                foreach (var (key, v) in parsed)
                {
                    if (!st.Base.TryGetValue(key, out var b)) { continue; }     // hindi kilalang row: huwag galawin
                    var c = new Change(
                        Diff(b.Operator, v.Operator, false), Diff(b.BarType, v.BarType, false), Diff(b.Tag, v.Tag, false),
                        Diff(b.Remarks, v.Remarks, false), Diff(b.Status, v.Status, true));
                    st.Base[key] = v;                                    // para hindi maulit ang parehong pagbabago sa susunod na basa
                    if (c.Operator == null && c.BarType == null && c.Tag == null && c.Remarks == null && c.Status == null) continue;
                    result[key] = result.TryGetValue(key, out var old)
                        ? new Change(c.Operator ?? old.Operator, c.BarType ?? old.BarType, c.Tag ?? old.Tag, c.Remarks ?? old.Remarks, c.Status ?? old.Status)
                        : c;
                }
            }
            catch (Exception ex) { ErrorTrap.Log("Lot file sync " + path, ex); }
        }
        return result;
    }

    private static string? Diff(string before, string after, bool ignoreCase) =>
        string.Equals(before, after, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ? null : after;

    // ------------------------------------------------------------------ ilapat sa state (UI thread)

    /// <summary>Ilapat ang mga binago ng user sa Excel / CSV. Ibinabalik kung may nagbago (kailangang i-save ulit: lalabas sa lahat ng file at sa Dashboard).</summary>
    public static bool Apply(LotState st, Dictionary<string, Change>? changes)
    {
        if (changes == null || changes.Count == 0) return false;
        var edits = new Dictionary<string, LotTracker.RowEdit>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in st.Rows)
            if (changes.TryGetValue(KeyOf(r), out var c))
                edits[r.Id] = new LotTracker.RowEdit { Operator = c.Operator, BarType = c.BarType, Tag = c.Tag, Remarks = c.Remarks, Status = c.Status };
        if (edits.Count == 0) return false;
        return LotTracker.ApplyRowEdits(st, edits, new List<string>());
    }

    // ------------------------------------------------------------------ pagbasa ng file

    private static readonly string[] BarcodeH = { "BARCODE", "BAR CODE" };
    private static readonly string[] StartH = { "RECEIVE TIME", "START" };
    private static readonly string[] MachineH = { "MACHINE NAME", "MACHINE" };
    private static readonly string[] OperatorH = { "OPERATOR" };
    private static readonly string[] BarTypeH = { "BAR TYPE", "BARTYPE" };
    private static readonly string[] RemarksH = { "REMARKS", "NOTE" };
    private static readonly string[] StatusH = { "STATUS" };
    private static readonly string[] TagH = { "TAG" };

    private static int Col(IReadOnlyList<string> heads, string[] names)
    {
        for (int i = 0; i < heads.Count; i++)
            if (names.Contains(heads[i].Trim().ToUpperInvariant())) return i;
        return -1;
    }

    private static Dictionary<string, Vals>? Read(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        List<List<string>>? table = ext switch { ".csv" => ReadCsvTable(path), ".xlsx" => ReadXlsxTable(path), _ => null };
        if (table == null || table.Count == 0) return null;

        var heads = table[0];
        int cB = Col(heads, BarcodeH), cS = Col(heads, StartH), cM = Col(heads, MachineH);
        int cO = Col(heads, OperatorH), cT = Col(heads, BarTypeH), cR = Col(heads, RemarksH), cSt = Col(heads, StatusH), cTg = Col(heads, TagH);
        if (cB < 0 || cS < 0 || cM < 0) return null;

        string G(List<string> row, int c) => c >= 0 && c < row.Count ? (row[c] ?? "").Trim() : "";
        var map = new Dictionary<string, Vals>(StringComparer.Ordinal);
        for (int i = 1; i < table.Count; i++)
        {
            var row = table[i];
            var key = KeyOf(G(row, cB), G(row, cS), G(row, cM));
            var status = G(row, cSt).ToUpperInvariant();
            if (status == "ONGOING MEASURE") status = LotConfig.Ongoing;
            var tag = G(row, cTg);
            if (tag.Equals("NO TAG", StringComparison.OrdinalIgnoreCase)) tag = "";
            map[key] = new Vals(G(row, cO), G(row, cT), tag, G(row, cR), status);
        }
        return map;
    }

    private static List<List<string>>? ReadCsvTable(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, new UTF8Encoding(false), true);
            return ParseCsv(sr.ReadToEnd());
        }
        catch (IOException) { return null; }
    }

    private static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quoted)
            {
                if (ch == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; } else quoted = false; }
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { row.Add(sb.ToString()); sb.Clear(); }
            else if (ch == '\r') { }
            else if (ch == '\n') { row.Add(sb.ToString()); sb.Clear(); rows.Add(row); row = new List<string>(); }
            else sb.Append(ch);
        }
        if (sb.Length > 0 || row.Count > 0) { row.Add(sb.ToString()); rows.Add(row); }
        return rows;
    }

    private static List<List<string>>? ReadXlsxTable(string path)
    {
        try
        {
            using var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) fs.CopyTo(ms);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            var ws = wb.Worksheets.FirstOrDefault();
            if (ws == null) return null;
            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int cols = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (last < 1 || cols < 1) return null;

            var table = new List<List<string>>();
            for (int r = 1; r <= last; r++)
            {
                var row = new List<string>(cols);
                for (int c = 1; c <= cols; c++) row.Add(CellText(ws.Cell(r, c)));
                table.Add(row);
            }
            return table;
        }
        catch (IOException) { return null; }
    }

    /// <summary>Text ng cell; ang merged cell (DATE, WAFER, BARCODE, OPERATOR) ay kinukuha sa unang cell ng merge.</summary>
    private static string CellText(IXLCell cell)
    {
        if (cell.IsMerged()) cell = cell.MergedRange().FirstCell();
        if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return cell.GetString();
    }
}
