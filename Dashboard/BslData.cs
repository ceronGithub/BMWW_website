using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace Dashboard;

// BSL: CSV upload, oven TraceData, at saving ([path]\BSL\yyyy\MM\yyyy-MM-dd\DS|NS).
public sealed class BslRow
{
    public string Key { get; set; } = "";
    public string Folder { get; set; } = "";          // yyyy-MM-dd|DS
    public string Date { get; set; } = "";
    public DateTime InTime { get; set; }
    public string Wafer { get; set; } = "";
    public string Blk { get; set; } = "";
    public string LayerCode { get; set; } = "";
    public string Layer { get; set; } = "";
    public string Barcode { get; set; } = "";
    public string ReceivedBy { get; set; } = "";
    public string BhgBox { get; set; } = "";
    public string Qty { get; set; } = "";
    public string QtyRemarks { get; set; } = "";
    public string Degree { get; set; } = "";
    public string Operator { get; set; } = "";
    public DateTime? Load { get; set; }
    public DateTime? Peak { get; set; }
    public DateTime? Unload { get; set; }
    public string OvenTray { get; set; } = "";
    public string Note { get; set; } = "";
    public string Remarks { get; set; } = "";

    public static string T(DateTime? t) => t?.ToString("h:mm tt", CultureInfo.InvariantCulture) ?? "";
    public string Received => T(InTime);
    public string LoadText => T(Load);
    public string PeakText => T(Peak);
    public string UnloadText => T(Unload);
    public string Status => Unload != null ? (BhgBox.Trim().Length > 0 ? "COMPLETE" : "FOR ABB") : Load != null ? "ONGOING OVEN ON" : "FOR OVEN";
}

public sealed record OvenRec(string Wafer, string Tray, string Holder, DateTime Start, DateTime? Auto, DateTime? End);

public static class BslData
{
    public static readonly (string Head, string Prop, bool Edit)[] Columns =
    {
        ("DATE", "Date", false), ("TIME RECEIVING", "Received", false), ("FOR OVEN", "Received", false), ("RECEIVED BY", "ReceivedBy", true),
        ("WAFER NO", "Wafer", false), ("BLK", "Blk", false), ("LAYER", "Layer", false), ("V-TRAY BARCODE", "Barcode", false),
        ("BHG-BOX", "BhgBox", true), ("QTY", "Qty", true), ("QTY REMARKS", "QtyRemarks", true), ("TIME LOAD", "LoadText", false),
        ("OVEN-LOAD DEGREE", "Degree", true), ("PEAK TIME", "PeakText", false), ("TIME UNLOAD", "UnloadText", false),
        ("OPERATOR", "Operator", true), ("OVEN TRAY", "OvenTray", false), ("STATUS", "Status", false), ("NOTE", "Note", true), ("REMARKS", "Remarks", true),
    };

    private static string[] Split(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; } else quoted = !quoted; }
            else if (c == ',' && !quoted) { cells.Add(cell.ToString().Trim()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString().Trim());
        return cells.ToArray();
    }

    private static List<Dictionary<string, string>> Csv(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        var rows = new List<Dictionary<string, string>>();
        string[]? head = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0) continue;
            var cells = Split(line);
            if (head == null) { head = cells.Select(h => h.Replace("_", "").ToUpperInvariant()).ToArray(); continue; }
            var row = new Dictionary<string, string>();
            for (int i = 0; i < head.Length && i < cells.Length; i++) row[head[i]] = cells[i];
            rows.Add(row);
        }
        return rows;
    }

    private static DateTime? Time(string? text) =>
        DateTime.TryParseExact(text ?? "", new[] { "d/M/yyyy H:mm", "d/M/yyyy H:mm:ss", "d/M/yyyy h:mm tt", "d/M/yyyy h:mm:ss tt", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss" },
            CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var t) ? t : null;

    // H3AC52EA1-001 = wafer H3AC52, blk E, layer 1 (o A1 kung nasa Settings). Ibinabalik ang bilang ng bagong row, na-update, at nilaktawan.
    public static (int Added, int Updated, int Skipped) Import(string file, List<BslRow> rows, Dictionary<string, string> layers, ShiftTimesJson shifts, HashSet<string> changed)
    {
        var now = DateTime.Now;
        var key = DashShift.KeyAt(now, shifts).Split('|');
        var day = key.Length == 2 ? key[0] : now.ToString("yyyy-MM-dd");
        var folder = day + "|" + (key.Length == 2 && key[1] == "Night" ? "NS" : "DS");
        var added = new HashSet<string>(); var updated = new HashSet<string>(); int skipped = 0;
        foreach (var line in Csv(file))
        {
            var no = line.GetValueOrDefault("WAFERNO", "").ToUpperInvariant();
            var barcode = line.GetValueOrDefault("BARCODE", "").ToUpperInvariant();
            var time = Time(line.GetValueOrDefault("INTIME"));
            if (no.Length < 9 || no[8] == '-' || barcode.Length == 0 || time == null) { skipped++; continue; }
            string wafer = no[..6], blk = no.Substring(6, 1), suffix = no[7..].Split('-')[0];
            // Code sa Settings: subukan muna mula ika-8 character (AC=PRE TEST), kung wala, mula ika-9 (1=P1).
            var code = layers.ContainsKey(suffix) ? suffix : suffix[1..];
            var id = $"{wafer}|{suffix}|{barcode}|{time:yyyyMMddHHmm}";
            var same = rows.Where(r => r.Key == id || r.Key.StartsWith(id + "#")).ToList();
            if (same.Any(r => r.Blk.Split(',').Contains(blk))) continue;          // dati nang na-upload
            var row = same.FirstOrDefault(r => r.Load == null);                    // nasa oven na = hiwalay na FOR OVEN row
            if (row == null)
            {
                row = new BslRow
                {
                    Key = same.Count == 0 ? id : id + "#" + same.Count, Folder = folder, Date = now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), InTime = time.Value,
                    Wafer = wafer, Blk = blk, LayerCode = code, Layer = layers.GetValueOrDefault(code, code), Barcode = barcode,
                    Operator = folder.EndsWith("NS") ? "NS-OPERATOR" : "DS-OPERATOR",
                };
                rows.Add(row); added.Add(row.Key); changed.Add(row.Folder);
            }
            else
            {
                row.Blk += "," + blk; changed.Add(row.Folder);
                if (!added.Contains(row.Key)) updated.Add(row.Key);
            }
        }
        return (added.Count, updated.Count, skipped);
    }

    // [oven]\yyyy-MM\yyyy-MM-dd\MACHINE\COMx_hh_mm_ss\*.csv
    public static List<OvenRec> ReadOven(string root, DateTime from)
    {
        var list = new List<OvenRec>();
        if (!Directory.Exists(root)) return list;
        foreach (var month in Directory.GetDirectories(root))
        {
            if (string.CompareOrdinal(Path.GetFileName(month), from.ToString("yyyy-MM")) < 0) continue;
            foreach (var day in Directory.GetDirectories(month))
            {
                if (string.CompareOrdinal(Path.GetFileName(day), from.ToString("yyyy-MM-dd")) < 0) continue;
                foreach (var file in Directory.EnumerateFiles(day, "*.csv", SearchOption.AllDirectories))
                {
                    try
                    {
                        foreach (var r in Csv(file))
                            if (Time(r.GetValueOrDefault("STARTTIME")) is { } start)
                                list.Add(new OvenRec(r.GetValueOrDefault("WAFERNO", "").ToUpperInvariant(), r.GetValueOrDefault("TRAYNO", "").ToUpperInvariant(),
                                    r.GetValueOrDefault("HOLDERNO", ""), start, Time(r.GetValueOrDefault("AUTOTIME")), Time(r.GetValueOrDefault("ENDTIME"))));
                    }
                    catch (IOException) { /* sinusulat pa ng oven: susunod na ikot */ }
                }
            }
        }
        return list;
    }

    // Tugma: WAFER_NO ng oven = wafer + blk, at na-load pagkatapos ma-receive. Inuuna ang kapareho ang TRAY_NO sa barcode.
    public static void ApplyOven(List<BslRow> rows, List<OvenRec> oven, HashSet<string> changed)
    {
        foreach (var row in rows.Where(r => r.Unload == null))
        {
            var names = row.Blk.Split(',').Select(b => row.Wafer + b).ToHashSet();
            var hits = oven.Where(o => names.Contains(o.Wafer) && o.Start >= row.InTime).ToList();
            var hit = hits.OrderBy(o => o.Tray == row.Barcode ? 0 : 1).ThenBy(o => o.Start).FirstOrDefault();
            if (hit == null || (row.Load == hit.Start && row.Unload == hit.End && row.Peak == hit.Auto)) continue;
            row.Load = hit.Start; row.Peak = hit.Auto; row.Unload = hit.End; row.OvenTray = hit.Holder;
            changed.Add(row.Folder);
        }
    }

    private static string Dir(string root, string folder)
    {
        var p = folder.Split('|');
        return Path.Combine(root, "BSL", p[0][..4], p[0].Substring(5, 2), p[0], p[1]);
    }

    public static List<BslRow> Load(string root)
    {
        var rows = new List<BslRow>();
        var top = Path.Combine(root, "BSL");
        if (Directory.Exists(top))
            foreach (var f in Directory.EnumerateFiles(top, "bsl_data.json", SearchOption.AllDirectories))
                rows.AddRange(JsonSerializer.Deserialize<List<BslRow>>(File.ReadAllText(f)) ?? new());
        return rows;
    }

    public static void Save(string root, List<BslRow> rows, IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            var dir = Dir(root, folder);
            Directory.CreateDirectory(dir);
            var part = rows.Where(r => r.Folder == folder).OrderBy(r => r.InTime).ToList();
            var json = Path.Combine(dir, "bsl_data.json");
            File.WriteAllText(json + ".tmp", JsonSerializer.Serialize(part));
            File.Move(json + ".tmp", json, true);
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("BSL");
            for (int c = 0; c < Columns.Length; c++)
            {
                sheet.Cell(1, c + 1).Value = Columns[c].Head;
                for (int r = 0; r < part.Count; r++)
                    sheet.Cell(r + 2, c + 1).Value = typeof(BslRow).GetProperty(Columns[c].Prop)!.GetValue(part[r]) as string ?? "";
            }
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#FF99CC");
            sheet.Columns().AdjustToContents();
            var p = folder.Split('|');
            book.SaveAs(Path.Combine(dir, $"BSL_incoming_{p[0]}_{p[1]}.xlsx"));
        }
    }

    // Kung ano ang nasa Saving, dapat nasa Server din: kopyahin ang kulang o mas luma.
    public static void Mirror(string saving, string server)
    {
        var top = Path.Combine(saving, "BSL");
        if (!Directory.Exists(top)) return;
        foreach (var f in Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories))
        {
            if (f.EndsWith(".tmp")) continue;
            var to = Path.Combine(server, Path.GetRelativePath(saving, f));
            if (File.Exists(to) && File.GetLastWriteTimeUtc(to) >= File.GetLastWriteTimeUtc(f)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to, true);
        }
    }
}
