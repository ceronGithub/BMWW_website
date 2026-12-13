using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>
/// S5-03d (auto-update): ang Dashboard ay awtomatikong nag-uupdate ng group Excel na UMIIRAL NA (group_lot_monitoring\[key].xlsx) sa bawat pagbabago sa
/// Lot tracking > Per shift &amp; groups (RENAME, Operator, Bar type, Tag), para hindi na hintayin ang BMWW ng machine (maaaring sarado o ibang PC).
/// Cell lang ang pinapalitan; hindi gumagawa ng bagong file (ang BMWW ang gumagawa at nagre-rewrite ng buong Excel kapag nailapat na ang edit).
/// AUTO-RETRY: kapag naka-lock ang Excel (nakabukas sa Excel) o hindi maabot ang server, hindi ito sinusukuan: inuulit tuwing 5 segundo (hanggang 10 minuto)
/// hanggang maisulat; ang sunod na edit sa parehong row / group ay isinasama sa naghihintay (hindi nadodoble). Nasa DashLog ang mga error.
/// Layout (kapareho ng GroupLotMonitoringExport): row 5 = NAME, row 6 = LAST UPDATED, row 8 = header, data mula row 9;
/// column 3 BAR CODE, 6 BAR TYPE, 7 START, 10 OPERATOR, 12 TAG.
/// </summary>
public static class GroupExcelPatch
{
    private const string Folder = "group_lot_monitoring";
    private const int HeaderRow = 8;
    private const int MaxTries = 120;                 // 120 x 5 s = 10 minuto

    private sealed class RenameJob { public string SenderDir = ""; public string Key = ""; public string Name = ""; public int Tries; public bool Warned; }
    private sealed class RowJob { public string SenderDir = ""; public string Barcode = ""; public string Start = ""; public string? Op, BarType, Tag; public int Tries; public bool Warned; }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, RenameJob> Renames = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, RowJob> Rows = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Threading.Timer Timer = new(_ => Pump(), null, 5000, 5000);
    private static int _pumping;

    /// <summary>S5-03h: abiso sa user (toast sa Dashboard). level = "ok" | "warn" | "bad". Maaaring tawagin sa background thread.</summary>
    public static event Action<string, string>? Notice;

    private static void Say(string level, string message)
    {
        try { Notice?.Invoke(message, level); } catch { /* UI lang; hindi dapat makasira sa pagsulat */ }
    }

    private static string Names(IReadOnlyList<string> files) =>
        files.Count <= 2 ? string.Join(", ", files) : files[0] + ", " + files[1] + " (+" + (files.Count - 2) + " more)";

    /// <summary>NAME row ng group Excel (blangko = alisin). Walang Excel pa = walang gagawin.</summary>
    public static void RenameAsync(string senderDir, string key, string name)
    {
        if (ViewerMode.BmwwViewer) return;                  // VW-02: viewer PC = walang sinusulat sa group Excel sa Server
        if (string.IsNullOrWhiteSpace(senderDir)) return;
        lock (Gate) Renames[senderDir + "|" + key] = new RenameJob { SenderDir = senderDir, Key = key, Name = name };
        _ = Task.Run(Pump);
    }

    /// <summary>I-patch ang row (kilala sa BAR CODE + START) sa lahat ng group Excel ng machine na iyon (kasama ang PREVIOUS). null = walang pagbabago sa field.</summary>
    public static void PatchRowAsync(string senderDir, string barcode, string start, string? op, string? barType, string? tag)
    {
        if (ViewerMode.BmwwViewer) return;                  // VW-02: viewer PC = walang sinusulat sa group Excel sa Server
        if (string.IsNullOrWhiteSpace(senderDir) || string.IsNullOrWhiteSpace(barcode)) return;
        lock (Gate)
        {
            var k = senderDir + "|" + barcode + "|" + start;
            if (!Rows.TryGetValue(k, out var j)) Rows[k] = j = new RowJob { SenderDir = senderDir, Barcode = barcode, Start = start };
            if (op != null) j.Op = op;                 // isinasama ang magkakasunod na edit ng iisang row
            if (barType != null) j.BarType = barType;
            if (tag != null) j.Tag = tag;
            j.Tries = 0;
        }
        _ = Task.Run(Pump);
    }

    private static void Pump()
    {
        if (ViewerMode.BmwwViewer)                          // VW-02: naging viewer ang PC habang may nakabinbin: itapon ang pila, walang isusulat
        {
            lock (Gate) { Renames.Clear(); Rows.Clear(); }
            return;
        }
        if (System.Threading.Interlocked.Exchange(ref _pumping, 1) == 1) return;
        try
        {
            List<RenameJob> renames; List<RowJob> rows;
            lock (Gate) { renames = Renames.Values.ToList(); rows = Rows.Values.ToList(); }
            foreach (var j in renames)
            {
                bool done = RunRename(j);
                bool giveUp = false;
                lock (Gate)
                {
                    var k = j.SenderDir + "|" + j.Key;
                    if (Renames.TryGetValue(k, out var cur) && ReferenceEquals(cur, j) && (done || (giveUp = ++j.Tries >= MaxTries))) Renames.Remove(k);
                }
                if (!done && !giveUp && !j.Warned) { j.Warned = true; Say("warn", "Excel " + j.Key + ".xlsx is open or not reachable. The new name will be written automatically."); }
                if (giveUp) Say("bad", "Could not update " + j.Key + ".xlsx (still locked after 10 minutes). Close it in Excel and rename again.");
            }
            foreach (var j in rows)
            {
                bool done, giveUp = false;
                string? op, bar, tag;
                lock (Gate) { op = j.Op; bar = j.BarType; tag = j.Tag; }
                done = RunRow(j, op, bar, tag);
                lock (Gate)
                {
                    var k = j.SenderDir + "|" + j.Barcode + "|" + j.Start;
                    if (!Rows.TryGetValue(k, out var cur) || !ReferenceEquals(cur, j)) continue;
                    // may bagong edit habang nagsusulat: ulitin
                    if (done && j.Op == op && j.BarType == bar && j.Tag == tag) Rows.Remove(k);
                    else if (!done && ++j.Tries >= MaxTries) { Rows.Remove(k); giveUp = true; }
                }
                if (!done && !giveUp && !j.Warned) { j.Warned = true; Say("warn", "A group Excel is open or not reachable. Your change will be written automatically."); }
                if (giveUp) Say("bad", "Could not update the group Excel (still locked after 10 minutes). Close it in Excel and edit again.");
            }
        }
        catch (Exception ex) { DashLog.Error("Group Excel auto-update", ex); }
        finally { System.Threading.Interlocked.Exchange(ref _pumping, 0); }
    }

    /// <summary>true = tapos na (naisulat, o walang gagawin); false = subukan ulit (naka-lock / hindi maabot).</summary>
    private static bool RunRename(RenameJob j)
    {
        var path = ShiftFolder.Locate(Path.Combine(j.SenderDir, Folder), j.Key);
        if (!File.Exists(path)) return true;           // wala pang Excel: ang BMWW ang gagawa (kasama na ang bagong pangalan)
        bool ok = Mutate(path, ws =>
        {
            if (string.IsNullOrWhiteSpace(j.Name)) { ws.Cell(5, 1).Clear(); ws.Cell(5, 2).Clear(); }
            else { ws.Cell(5, 1).Value = "NAME"; ws.Cell(5, 1).Style.Font.Bold = true; ws.Cell(5, 2).Value = j.Name; }
            return true;
        }, out bool wrote);
        if (ok && wrote) Say("ok", "Excel updated: " + j.Key + ".xlsx (name)");
        return ok;
    }

    private static bool RunRow(RowJob j, string? op, string? barType, string? tag)
    {
        var dir = Path.Combine(j.SenderDir, Folder);
        if (!Directory.Exists(dir)) return true;
        bool allOk = true;
        var updated = new List<string>();
        foreach (var file in Directory.GetFiles(dir, "*.xlsx", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).StartsWith("~$", StringComparison.Ordinal)) continue;
            allOk &= Mutate(file, ws =>
            {
                int last = ws.LastRowUsed()?.RowNumber() ?? HeaderRow;
                var hits = new List<int>();
                for (int r = HeaderRow + 1; r <= last; r++)
                    if (ws.Cell(r, 3).GetString() == j.Barcode) hits.Add(r);
                if (hits.Count > 1) hits = hits.Where(r => ws.Cell(r, 7).GetString() == j.Start).ToList();
                if (hits.Count != 1) return false;       // wala sa group na ito (o hindi matukoy): walang gagawin
                int row = hits[0];

                void Put(int col, string v)
                {
                    var c = ws.Cell(row, col);
                    if (c.IsMerged()) c = c.MergedRange().FirstCell();     // Operator ay naka-merge kapag magkakasunod na pareho
                    c.Value = v;
                }
                if (op != null) Put(10, op);
                if (barType != null) Put(6, barType);
                if (tag != null) Put(12, tag.Length == 0 ? "NO TAG" : tag);
                return true;
            }, out bool wrote);
            if (wrote) updated.Add(Path.GetFileName(file));
        }
        if (updated.Count > 0) Say("ok", "Excel updated: " + Names(updated));
        return allOk;
    }

    /// <summary>true = ok (naisulat o walang binago); false = nabigo (naka-lock / hindi maabot) kaya uulitin.</summary>
    private static bool Mutate(string path, Func<IXLWorksheet, bool> change, out bool wrote)
    {
        wrote = false;
        try
        {
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms0 = new MemoryStream()) { fs.CopyTo(ms0); bytes = ms0.ToArray(); }

            using var wb = new XLWorkbook(new MemoryStream(bytes));
            var ws = wb.Worksheets.FirstOrDefault();
            if (ws == null || !change(ws)) return true;
            ws.Cell(6, 1).Value = "LAST UPDATED"; ws.Cell(6, 1).Style.Font.Bold = true;
            ws.Cell(6, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            // parehong itsura kapag ina-update (kasama ang mga file na ginawa bago ang bagong style): header may kulay, center + wrap, puting background
            const int top = 8;
            int cols = ws.Row(top).LastCellUsed()?.Address.ColumnNumber ?? 13;
            XlStyle.GroupSheet(ws, top, cols, ws.LastRowUsed()?.RowNumber() ?? top);
            XlStyle.Finish(ws);

            var tmp = path + ".dash.tmp";
            wb.SaveAs(tmp);
            File.Move(tmp, path, true);
            DashSaving.Copy(path);
            wrote = true;
            return true;
        }
        catch (FileNotFoundException) { return true; }       // nabura / ni-rewrite na ng BMWW
        catch (Exception ex)
        {
            try { File.Delete(path + ".dash.tmp"); } catch { /* ignore */ }
            DashLog.Error("Group Excel patch " + Path.GetFileName(path), ex);
            return false;
        }
    }
}
