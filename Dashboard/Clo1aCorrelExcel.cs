// FILE:    Dashboard\Clo1aCorrelExcel.cs
// PURPOSE: Sine-save ang resulta ng CLO1A MASTER correlation bilang Excel sa [Saving path]\correlation\[yyyy-MM-dd]\[yyyy-MM-dd]_[DS|NS]_master_correlation.xlsx
//          (isang file kada araw AT shift, isang sheet kada machine: Barcode | Actual reading | Standard reading | Difference, buod ng R2, at tatlong tunay na Excel chart: Correlation, Cycle curve overlay, Deviation).
// DEPENDS: ClosedXML, Clo1aMaster.Pt, Clo1aShift, DashShift (DashEndorsement.cs), ShiftFolder, DashLog
// VERSION: v3 | 2026-12-10 | CM-6: date_shift_master_correlation; ang petsa at shift ay galing sa MASTER file (Clo1aShift), pareho para sa auto at manual
//          v2 | 2026-12-10 | CM-3d: isang file kada araw (datetoday_master_correlation), isang sheet kada machine
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text.Json;
using System.Text;
using System.Xml.Linq;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>
/// Excel ng araw at shift (isang file kada araw at shift, isang sheet kada machine; ang pangalan ng sheet ay ang machine). Bawat sheet: buod (R2, Slope, Intercept, Sigma, Status) sa taas, table sa ibaba
/// (A Barcode, B Actual reading, C Standard reading, D Difference = Actual - Standard; E hanggang G ay data lang ng chart),
/// at sa kanan ang tatlong chart: (1) Correlation: scatter Standard vs Actual na may trendline, R2 at equation (ang trendline ay sa mga point na
/// ginamit lang sa regression, kaya tugma ang R2 sa Dashboard); (2) Cycle curve overlay: curve ng Actual at ng Standard kada SLIDER NO, magkapatong; (3) Deviation (Difference) kada slider.
/// ClosedXML ay walang chart, kaya ang chart XML ay isinusulat diretso sa .xlsx (zip) pagkatapos mag-save.
/// Ang Barcode ay [pangalan ng MASTER file]-[SLIDER NO na 3 digit].
/// </summary>
public static class Clo1aCorrelExcel
{
    public const string FolderName = "correlation";
    private const string DataFolder = "_data";

    /// <summary>Pangalan ng sheet = pangalan ng machine (walang bawal na letra ng Excel, hanggang 31 character).</summary>
    private static string SheetOf(Data d)
    {
        var name = string.IsNullOrWhiteSpace(d.Machine) ? "Machine" : d.Machine.Trim();
        foreach (var c in new[] { '\\', '/', '?', '*', '[', ']', ':' }) name = name.Replace(c, '_');
        name = name.Trim('\'');
        if (name.Length == 0) name = "Machine";
        return name.Length > 31 ? name.Substring(0, 31) : name;
    }
    private const int HeaderRow = 13;
    private const int FirstDataRow = HeaderRow + 1;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    /// <summary>Datos na kailangan para sa Excel (hiwalay sa UI ng Clo1aMaster).</summary>
    public sealed class Data
    {
        public string Machine = "", FileBarcode = "", MasterFileDate = "", StandardName = "", Status = "";
        public double R2, Slope, Intercept, Sigma;
        public int Used, Saturated, Spikes, Missing;
        public DateTime FolderDate;                 // petsa ng date folder
        public DateTime MasterWriteUtc, StandardWriteUtc;
        public List<Clo1aMaster.Pt> Points = new();
        public CompareData? Compare;                // Compare vs previous (sariling sheet); null = hindi pa nakukuwenta
    }

    /// <summary>Compare vs previous ng isang machine: ang kasalukuyang MASTER laban sa naunang MASTER ng parehong machine (kada SLIDER NO).</summary>
    public sealed class CompareData
    {
        public bool HasPrevious;
        public string Note = "";                    // hal. walang naunang record
        public string PrevFileBarcode = "", PrevDate = "", PrevStatus = "";
        public double PrevR2;
        public List<CompareRow> Rows = new();
    }

    public sealed class CompareRow
    {
        public int Pos;                             // 0-based; Barcode = [file]-[Pos + 1, 3 digit]
        public double? PrevActual, CurActual, Standard, PrevDiff, CurDiff, Change;
        public string PrevLevel = "", CurLevel = "", Trend = "";     // Trend: Worse | Better | Same | Unknown
    }

    /// <summary>
    /// I-save ang Excel ng araw at shift ng MASTER file: [Saving path]\correlation\[yyyy-MM-dd]\[yyyy-MM-dd]_[DS|NS]_master_correlation.xlsx, isang sheet kada machine.
    /// CM-6: ang pangalan ng file ang nagsasabi kung alin ang i-uupdate (auto man o manual): kung may Excel na para sa petsa at shift na iyon, ina-update;
    /// kung wala pa, ginagawa. Ang petsa at shift ay galing sa oras ng MASTER file (Clo1aShift; ang Night pagkatapos ng hatinggabi ay sa petsa ng araw na nagsimula), hindi sa oras ngayon.
    /// Ang huling correl ng bawat machine ay itinatago sa correlation\[petsa]\_data\[DS|NS]\[machine].json; mula roon binubuo ulit ang buong workbook
    /// (hindi binubuksan ang lumang xlsx, dahil nawawala ang chart kapag ni-load ng ClosedXML).
    /// Mas lumang MASTER kaysa sa nakatago na ng machine ay hindi isinusulat (hal. tinitingnan lang ng user ang lumang file).
    /// Hindi nagtatapon ng exception: nasa Error ang problema (hal. bukas ang file sa Excel).
    /// </summary>
    public static (string Path, bool Written, string Error, bool Created) Save(string savingPath, Data d, bool force = false)
    {
        string target = "";
        try
        {
            var (day, shift) = DayAndShift(d);                         // CM-6: petsa at shift ng MASTER file
            var stamp = day + "_" + shift;                             // hal. 2026-12-10_DS
            var dir = Path.Combine(savingPath, FolderName, day);
            target = Path.Combine(dir, stamp + "_master_correlation.xlsx");
            var dataDir = Path.Combine(dir, DataFolder, shift);        // hiwalay na tago kada shift, para hindi maghalo ang DS at NS
            var sidecar = Path.Combine(dataDir, SheetOf(d) + ".json");

            var stored = LoadData(sidecar);
            if (stored != null && !force)                              // force = pinindot ng user ang MASTER CORREL: laging i-update ang Excel
            {
                if (d.MasterWriteUtc < stored.MasterWriteUtc) return (target, false, "", false);
                bool same = stored.FileBarcode == d.FileBarcode && stored.MasterWriteUtc == d.MasterWriteUtc && stored.StandardWriteUtc >= d.StandardWriteUtc;
                if (same && File.Exists(target)) return (target, false, "", false);
            }

            // lahat ng machine ngayong araw; ang kasalukuyan ay galing sa memory
            var all = new List<Data>();
            if (Directory.Exists(dataDir))
                foreach (var f in Directory.EnumerateFiles(dataDir, "*.json"))
                {
                    if (string.Equals(f, sidecar, StringComparison.OrdinalIgnoreCase)) continue;
                    var other = LoadData(f);
                    if (other != null) all.Add(other);
                }
            all.Add(d);
            all = all.OrderBy(x => SheetOf(x), StringComparer.OrdinalIgnoreCase).ToList();

            bool created = !File.Exists(target);            // CM-4: wala pang Excel ngayong araw = CREATED; meron na = UPDATED
            Directory.CreateDirectory(dir);
            // dapat nagtatapos sa .xlsx ang temp: tinatanggihan ng ClosedXML (SaveAs) ang ibang extension
            var temp = Path.Combine(dir, stamp + "_master_correlation." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp.xlsx");
            try
            {
                BuildWorkbook(temp, all);
                foreach (var x in all) AddCharts(temp, x);
                File.Move(temp, target, true);
            }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { /* iiwan */ } }

            // isusulat lang ang tago pagkatapos magtagumpay ang xlsx, para ma-retry kung bukas ang file
            Directory.CreateDirectory(dataDir);
            var tmpJson = sidecar + ".tmp";
            File.WriteAllText(tmpJson, JsonSerializer.Serialize(d, JsonOpts), Utf8);
            File.Move(tmpJson, sidecar, true);
            QueueSuccess(target, SheetOf(d), created, stored == null);
            return (target, true, "", created);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DashLog.Error("CLO1A correlation Excel", ex);
            RaiseError("Correlation Excel is open in Excel or not reachable. Close it; it will be updated automatically.");
            return (target, false, "Cannot save the correlation Excel (is it open in Excel?): " + ex.Message, false);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A correlation Excel", ex);
            RaiseError("Correlation Excel could not be created. See the Dashboard log.");
            return (target, false, "Cannot create the correlation Excel: " + ex.Message, false);
        }
    }

    /// <summary>Daan ng Excel para sa MASTER na ito (hindi sinusulat; para sa OPEN FILE / OPEN FOLDER).</summary>
    public static string TargetPath(string savingPath, Data d)
    {
        var (day, shift) = DayAndShift(d);
        return Path.Combine(savingPath, FolderName, day, day + "_" + shift + "_master_correlation.xlsx");
    }

    // ---------- CM-6: petsa at shift ng MASTER file ----------

    /// <summary>
    /// Petsa (yyyy-MM-dd) at shift (DS | NS) ng MASTER file, ayon sa Shift sa CLO1A Settings (Clo1aShift) at sa oras ng pagbabago ng file
    /// (pinapanatili ng CLO1A reader ang orihinal na oras kapag kinokopya). Kapareho ng BMWW: ang Night pagkatapos ng hatinggabi ay sa petsa ng araw na nagsimula ang shift,
    /// at sa gap sa pagitan ng dalawang shift, ang huling natapos na shift (DashShift.KeyAt).
    /// </summary>
    private static (string Day, string Shift) DayAndShift(Data d)
    {
        var when = d.MasterWriteUtc > DateTime.MinValue.AddDays(2) ? d.MasterWriteUtc.ToLocalTime() : DateTime.Now;
        var key = DashShift.KeyAt(when, Clo1aShift.Load()).Split('|');       // "yyyy-MM-dd|Morning" / "yyyy-MM-dd|Night"
        if (key.Length == 2 && key[0].Length > 0) return (key[0], ShiftFolder.Abbrev(key[1]));
        return (when.ToString("yyyy-MM-dd", Inv), "DS");                      // hindi dapat mangyari; ligtas na default
    }

    // ---------- CM-4: abiso (toast sa Dashboard) kung NAGAWA (CREATED) o NA-UPDATE (UPDATED) ang Excel ----------

    /// <summary>Abiso sa user: (message, level). level = "ok" | "warn". Maaaring tawagin sa background thread; ang MainWindow ang nagpapakita (toast).</summary>
    public static event Action<string, string>? Notice;

    private static readonly object NoticeGate = new();
    private static readonly List<(string Sheet, string Note)> NoticeItems = new();
    private static bool _noticeCreated;
    private static string _noticeFile = "", _lastError = "";
    private static System.Threading.Timer? _noticeTimer;

    private static void Raise(string level, string message)
    {
        try { Notice?.Invoke(message, level); } catch { /* UI lang; hindi dapat makasira sa pagsulat ng Excel */ }
    }

    /// <summary>
    /// Iniipon ng 0.8 segundo ang mga machine na sabay na na-save (isang toast lang, hindi nag-uunahan):
    /// "CREATED" kung nagawa ang file sa batch na ito, kung hindi ay "UPDATED" (may idinagdag na sheet o in-refresh ang sheet ng machine).
    /// </summary>
    private static void QueueSuccess(string target, string sheet, bool created, bool sheetAdded)
    {
        lock (NoticeGate)
        {
            _lastError = "";
            _noticeFile = Path.GetFileName(target);
            _noticeCreated |= created;
            NoticeItems.Add((sheet, sheetAdded ? "added" : "refreshed"));
            _noticeTimer?.Dispose();
            _noticeTimer = new System.Threading.Timer(_ => FlushNotice(), null, 800, System.Threading.Timeout.Infinite);
        }
    }

    private static void FlushNotice()
    {
        string msg;
        lock (NoticeGate)
        {
            if (NoticeItems.Count == 0) return;
            var sheets = string.Join(", ", NoticeItems.Select(i => _noticeCreated ? i.Sheet : i.Sheet + " " + i.Note));
            msg = "Correlation Excel " + (_noticeCreated ? "CREATED" : "UPDATED") + ": " + _noticeFile + "  -  sheet " + sheets;
            NoticeItems.Clear();
            _noticeCreated = false;
        }
        Raise("ok", msg);
    }

    /// <summary>Isang beses lang ipinapakita ang parehong problema (umuulit ang auto-save kada refresh) hanggang magtagumpay.</summary>
    private static void RaiseError(string text)
    {
        lock (NoticeGate)
        {
            if (_lastError == text) return;
            _lastError = text;
        }
        Raise("warn", text);
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { IncludeFields = true };

    /// <summary>SRV-03: basahin ang naka-save na resulta (correlation\[petsa]\_data\[DS|NS]\[machine].json), hal. sa kopya sa Server. null kung wala o hindi mabasa.</summary>
    public static Data? ReadStored(string file) => LoadData(file);

    private static Data? LoadData(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Data>(File.ReadAllText(file, Utf8), JsonOpts) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            DashLog.Error("CLO1A correlation data", ex);
            return null;
        }
    }

    // ---------- workbook ----------

    private static void BuildWorkbook(string path, IList<Data> all)
    {
        using var wb = new XLWorkbook();
        foreach (var d in all) FillSheet(wb.AddWorksheet(SheetOf(d)), d);
        foreach (var d in all)                                  // Compare vs previous: hiwalay na sheet, nasa dulo (hindi nagagalaw ang mga sheet ng machine at ang chart nila)
            if (d.Compare != null) FillCompareSheet(wb.AddWorksheet(CompareSheetOf(d)), d);
        wb.SaveAs(path);
    }

    private static void FillSheet(IXLWorksheet ws, Data d)
    {

        // CM-4: format ayon sa XlStyle (puting background, naka-center, colored header, merged cell naka-wrap)
        var title = ws.Range(1, 1, 1, 4);
        title.Merge();
        ws.Cell(1, 1).Value = "CLO1A MASTER CORRELATION - " + d.Machine;
        XlStyle.Header(title);
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Row(1).Height = 28;

        void Row(int r, string label, XLCellValue value, string? format = null)
        {
            ws.Cell(r, 1).Value = label;
            XlStyle.Header(ws.Range(r, 1, r, 1));
            var box = ws.Range(r, 2, r, 4);             // ang value ay naka-merge sa B:D para hindi maputol ang mahabang text
            box.Merge();
            ws.Cell(r, 2).Value = value;
            if (format != null) ws.Cell(r, 2).Style.NumberFormat.Format = format;
            XlStyle.CenterWrap(box);
            box.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            box.Style.Border.OutsideBorderColor = XLColor.FromHtml("#8EA2BD");
        }
        Row(2, "Machine", d.Machine);
        Row(3, "Master file", d.FileBarcode);
        Row(4, "Date", d.MasterFileDate.Length > 0 ? d.MasterFileDate : d.FolderDate.ToString("yyyy-MM-dd", Inv));
        Row(5, "Master standard", d.StandardName);
        Row(6, "R2", d.R2, "0.0000");
        Row(7, "Slope", d.Slope, "0.0000");
        Row(8, "Intercept", d.Intercept, "0.00");
        Row(9, "Sigma", d.Sigma, "0.00");
        Row(10, "Status", d.Status);
        Row(11, "Points", $"{d.Used} used, {d.Saturated} saturated, {d.Spikes} spike, {d.Missing} no reading ({d.Points.Count} listed)");
        ws.Cell(12, 6).Value = "Chart data (auto-generated)";          // CM-4: paliwanag sa F:H, para hindi mapagkamalang kasama sa table
        var note = ws.Range(12, 6, 12, 8);
        note.Merge();
        note.Style.Font.Italic = true;
        note.Style.Font.FontColor = XLColor.FromHtml("#5A6572");
        XlStyle.CenterWrap(note);
        var statusColor = d.Status == "PASS" ? "1B7F3A" : d.Status == "FAIL" ? "C62828" : "B26A00";
        ws.Cell(10, 2).Style.Font.Bold = true;
        ws.Cell(10, 2).Style.Font.FontColor = XLColor.FromHtml("#" + statusColor);

        string[] heads = { "Barcode", "Actual reading", "Standard reading", "Difference", "", "Chart: used", "Chart: excluded", "Chart: slider no" };
        for (int c = 0; c < heads.Length; c++)
        {
            if (heads[c].Length == 0) continue;
            var cell = ws.Cell(HeaderRow, c + 1);
            cell.Value = heads[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = c < 4 ? XLColor.FromHtml("#1F3A5F") : XLColor.FromHtml("#D9DEE5");
            cell.Style.Font.FontColor = c < 4 ? XLColor.White : XLColor.FromHtml("#5A6572");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        int row = FirstDataRow;
        foreach (var p in d.Points)
        {
            ws.Cell(row, 1).Value = Barcode(d, p);
            ws.Cell(row, 2).Value = p.Actual;
            ws.Cell(row, 3).Value = p.Master;
            ws.Cell(row, 4).Value = p.Actual - p.Master;
            bool excluded = p.Level == "Red";
            ws.Cell(row, excluded ? 7 : 6).Value = p.Actual;
            ws.Cell(row, 8).Value = p.Pos + 1;
            var fill = p.Level == "Red" ? "#FDE2E2" : p.Level == "Yellow" ? "#FEF3C7" : "#E7F6EC";
            ws.Cell(row, 4).Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
            row++;
        }
        int last = Math.Max(row - 1, FirstDataRow);
        ws.Range(FirstDataRow, 2, last, 3).Style.NumberFormat.Format = "0.###";
        ws.Range(FirstDataRow, 4, last, 4).Style.NumberFormat.Format = "0.00";
        // R2 / Slope / Intercept = formula, para kusang magbago kapag nag-delete ng row ang user sa Excel
        string y = $"F{FirstDataRow}:F{last}", x = $"C{FirstDataRow}:C{last}";
        ws.Cell(6, 2).FormulaA1 = $"RSQ({y},{x})";
        ws.Cell(7, 2).FormulaA1 = $"SLOPE({y},{x})";
        ws.Cell(8, 2).FormulaA1 = $"INTERCEPT({y},{x})";
        ws.Range(FirstDataRow, 6, last, 7).Style.NumberFormat.Format = "0.###";
        ws.Range(FirstDataRow, 6, last, 8).Style.Font.FontColor = XLColor.FromHtml("#8A94A0");
        XlStyle.CenterWrap(ws.Range(HeaderRow, 6, last, 8));

        // CM-4: Table Style Dark 10 (totoong Excel Table) sa Barcode | Actual | Standard | Difference; center at colored header
        XlStyle.Table(ws, HeaderRow, last, 1, 4, "Correl");

        // auto fit ng mga column ng table (may minimum na lapad para hindi sumikip)
        int[] minWidth = { 24, 16, 17, 13 };
        for (int c = 1; c <= 4; c++)
        {
            var col = ws.Column(c);
            col.AdjustToContents(HeaderRow, last);
            col.Width = Math.Max(minWidth[c - 1], Math.Min(XlStyle.MaxColWidth, col.Width + 2));
        }
        ws.Column(5).Width = 3;
        ws.Column(6).Width = 12;
        ws.Column(7).Width = 15;
        ws.Column(8).Width = 16;
        // walang freeze: dati naka-freeze ang unang 13 row (title + buod) kaya naputol ang unang chart; ang header ng Excel Table ay
        // lumalabas naman sa taas habang nag-i-scroll.
        XlStyle.Finish(ws);                                   // puting background (walang gridlines) at taas ng merged cell
    }

    private static string CompareSheetOf(Data d)
    {
        var b = SheetOf(d);
        return (b.Length > 22 ? b.Substring(0, 22) : b) + " compare";
    }

    private static void FillCompareSheet(IXLWorksheet ws, Data d)
    {
        var c = d.Compare!;
        var title = ws.Range(1, 1, 1, 9);
        title.Merge();
        ws.Cell(1, 1).Value = "CLO1A COMPARE VS PREVIOUS - " + d.Machine;
        XlStyle.Header(title);
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Row(1).Height = 28;

        void Row(int r, string label, XLCellValue value, string? format = null)
        {
            ws.Cell(r, 1).Value = label;
            XlStyle.Header(ws.Range(r, 1, r, 1));
            var box = ws.Range(r, 2, r, 5);
            box.Merge();
            ws.Cell(r, 2).Value = value;
            if (format != null) ws.Cell(r, 2).Style.NumberFormat.Format = format;
            XlStyle.CenterWrap(box);
            box.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            box.Style.Border.OutsideBorderColor = XLColor.FromHtml("#8EA2BD");
        }
        Row(2, "Machine", d.Machine);
        Row(3, "Current master", d.FileBarcode + (d.MasterFileDate.Length > 0 ? "   " + d.MasterFileDate : ""));
        if (!c.HasPrevious)
        {
            Row(4, "Previous master", c.Note.Length > 0 ? c.Note : "No earlier MASTER record was found for this machine.");
            XlStyle.Finish(ws);
            return;
        }
        Row(4, "Previous master", c.PrevFileBarcode + (c.PrevDate.Length > 0 ? "   " + c.PrevDate : ""));
        Row(5, "R2 (previous > current)", c.PrevR2.ToString("0.0000", Inv) + "  >  " + d.R2.ToString("0.0000", Inv) + "   (change " + (d.R2 - c.PrevR2).ToString("+0.0000;-0.0000;0.0000", Inv) + ")");
        Row(6, "Status (previous > current)", (c.PrevStatus.Length > 0 ? c.PrevStatus : "-") + "  >  " + d.Status);
        int worse = c.Rows.Count(r => r.Trend == "Worse"), better = c.Rows.Count(r => r.Trend == "Better");
        int same = c.Rows.Count(r => r.Trend == "Same"), unk = c.Rows.Count(r => r.Trend == "Unknown");
        Row(7, "Sliders", $"{worse} worse, {better} better, {same} same, {unk} no previous reading ({c.Rows.Count} compared)");
        var bigger = c.Rows.Where(r => r.Change.HasValue && r.Change.Value > 0).OrderByDescending(r => r.Change!.Value).FirstOrDefault();
        Row(8, "Biggest increase", bigger == null ? "None" : d.FileBarcode + "-" + (bigger.Pos + 1).ToString("000", Inv) + "  (+" + bigger.Change!.Value.ToString("0.00", Inv) + ")");
        Row(9, "How to read", "Difference = Actual - Standard. Change = current difference - previous difference. Trend: level (Green < Yellow < Red) first, then a change of 0.5 sigma or more.");

        const int hr = 11;
        string[] heads = { "Barcode", "Previous actual", "Current actual", "Standard reading", "Previous difference", "Current difference", "Change", "Level (previous > current)", "Trend" };
        for (int i = 0; i < heads.Length; i++)
        {
            var cell = ws.Cell(hr, i + 1);
            cell.Value = heads[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F3A5F");
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.WrapText = true;
        }
        int row = hr + 1;
        foreach (var r in c.Rows)
        {
            ws.Cell(row, 1).Value = d.FileBarcode + "-" + (r.Pos + 1).ToString("000", Inv);
            if (r.PrevActual.HasValue) ws.Cell(row, 2).Value = r.PrevActual.Value;
            if (r.CurActual.HasValue) ws.Cell(row, 3).Value = r.CurActual.Value;
            if (r.Standard.HasValue) ws.Cell(row, 4).Value = r.Standard.Value;
            if (r.PrevDiff.HasValue) ws.Cell(row, 5).Value = r.PrevDiff.Value;
            if (r.CurDiff.HasValue) ws.Cell(row, 6).Value = r.CurDiff.Value;
            if (r.Change.HasValue) ws.Cell(row, 7).Value = r.Change.Value;
            ws.Cell(row, 8).Value = (r.PrevLevel.Length > 0 ? r.PrevLevel : "-") + "  >  " + (r.CurLevel.Length > 0 ? r.CurLevel : "-");
            ws.Cell(row, 9).Value = r.Trend;
            var fill = r.Trend == "Worse" ? "#FDE2E2" : r.Trend == "Better" ? "#E7F6EC" : r.Trend == "Same" ? "#F1F3F6" : "#FFFFFF";
            ws.Cell(row, 9).Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
            row++;
        }
        int last = Math.Max(row - 1, hr + 1);
        ws.Range(hr + 1, 2, last, 4).Style.NumberFormat.Format = "0.###";
        ws.Range(hr + 1, 5, last, 7).Style.NumberFormat.Format = "0.00";
        XlStyle.CenterWrap(ws.Range(hr, 1, last, 9));
        var tbl = ws.Range(hr, 1, last, 9);
        tbl.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tbl.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tbl.Style.Border.OutsideBorderColor = XLColor.FromHtml("#8EA2BD");
        tbl.Style.Border.InsideBorderColor = XLColor.FromHtml("#C9D2DE");
        int[] w = { 24, 16, 16, 17, 19, 19, 12, 26, 12 };
        for (int i = 0; i < w.Length; i++) ws.Column(i + 1).Width = w[i];
        ws.SheetView.FreezeRows(hr);
        XlStyle.Finish(ws);
    }

    private static string Barcode(Data d, Clo1aMaster.Pt p) => d.FileBarcode + "-" + (p.Pos + 1).ToString("000", Inv);

    // ---------- charts ----------

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelDrawing = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
    private const string RelChart = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart";
    private const string TypeDrawing = "application/vnd.openxmlformats-officedocument.drawing+xml";
    private const string TypeChart = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";

    private static string Esc(string t) => SecurityElement.Escape(t) ?? "";
    private static string Fill(string hex) => $"<a:solidFill><a:srgbClr val=\"{hex}\"/></a:solidFill>";
    private static string Rng(Data d, string col, int a, int b)
    {
        var sheet = SheetOf(d).Replace("'", "''");
        return "'" + sheet + "'!$" + col + "$" + a + ":$" + col + "$" + b;
    }

    private static void AddCharts(string xlsxPath, Data d)
    {
        if (d.Points.Count < 2) return;
        int last = FirstDataRow + d.Points.Count - 1;

        using var zip = ZipFile.Open(xlsxPath, ZipArchiveMode.Update);
        var sheetPath = FindSheetPath(zip, SheetOf(d));
        var slash = sheetPath.LastIndexOf('/');
        var sheetRelsPath = sheetPath.Substring(0, slash) + "/_rels/" + sheetPath.Substring(slash + 1) + ".rels";
        var sheetDoc = ReadXml(zip, sheetPath) ?? throw new InvalidOperationException("Cannot read " + sheetPath);
        var sheetRels = ReadXml(zip, sheetRelsPath) ?? new XDocument(new XElement(PkgRel + "Relationships"));
        var types = ReadXml(zip, "[Content_Types].xml") ?? throw new InvalidOperationException("Cannot read [Content_Types].xml");

        int drawingNo = 1;
        while (zip.GetEntry($"xl/drawings/drawing{drawingNo}.xml") != null) drawingNo++;
        int chartNo = 1;
        while (zip.GetEntry($"xl/charts/chart{chartNo}.xml") != null) chartNo++;

        var charts = new[] { ScatterXml(d, last), CycleXml(d, last), DeviationXml(d, last) };
        // anchor: (col0, row0, col1, row1) 0-based; nasa kanan ng table
        var anchors = new[] { (8, 0, 22, 24), (8, 25, 22, 49), (8, 50, 22, 74) };

        var drawing = new StringBuilder();
        drawing.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        drawing.Append("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">");
        var drels = new StringBuilder();
        drels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 0; i < charts.Length; i++)
        {
            string chartPath = $"xl/charts/chart{chartNo + i}.xml";
            WriteText(zip, chartPath, charts[i]);
            AddOverride(types, "/" + chartPath, TypeChart);
            string rid = "rId" + (i + 1);
            drels.Append($"<Relationship Id=\"{rid}\" Type=\"{RelChart}\" Target=\"../charts/chart{chartNo + i}.xml\"/>");
            var (c0, r0, c1, r1) = anchors[i];
            drawing.Append("<xdr:twoCellAnchor>");
            drawing.Append($"<xdr:from><xdr:col>{c0}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{r0}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>");
            drawing.Append($"<xdr:to><xdr:col>{c1}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{r1}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>");
            drawing.Append("<xdr:graphicFrame macro=\"\">");
            drawing.Append($"<xdr:nvGraphicFramePr><xdr:cNvPr id=\"{i + 2}\" name=\"Chart {i + 1}\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>");
            drawing.Append("<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>");
            drawing.Append($"<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart r:id=\"{rid}\"/></a:graphicData></a:graphic>");
            drawing.Append("</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
        }
        drawing.Append("</xdr:wsDr>");
        drels.Append("</Relationships>");

        string drawingPath = $"xl/drawings/drawing{drawingNo}.xml";
        WriteText(zip, drawingPath, drawing.ToString());
        WriteText(zip, $"xl/drawings/_rels/drawing{drawingNo}.xml.rels", drels.ToString());
        AddOverride(types, "/" + drawingPath, TypeDrawing);

        var relRoot = sheetRels.Root!;
        int n = relRoot.Elements().Count() + 1;
        string sheetRid;
        while (relRoot.Elements().Any(e => (string?)e.Attribute("Id") == (sheetRid = "rId" + n))) n++;
        sheetRid = "rId" + n;
        relRoot.Add(new XElement(PkgRel + "Relationship", new XAttribute("Id", sheetRid), new XAttribute("Type", RelDrawing),
            new XAttribute("Target", $"../drawings/drawing{drawingNo}.xml")));

        var root = sheetDoc.Root!;
        root.Elements(Main + "drawing").Remove();
        var drawingEl = new XElement(Main + "drawing", new XAttribute(XNamespace.Xmlns + "r", Rel.NamespaceName), new XAttribute(Rel + "id", sheetRid));
        string[] after = { "legacyDrawing", "legacyDrawingHF", "drawingHF", "picture", "oleObjects", "controls", "webPublishItems", "tableParts", "extLst" };
        var next = root.Elements().FirstOrDefault(e => e.Name.Namespace == Main && after.Contains(e.Name.LocalName));
        if (next != null) next.AddBeforeSelf(drawingEl); else root.Add(drawingEl);

        WriteXml(zip, sheetPath, sheetDoc);
        WriteXml(zip, sheetRelsPath, sheetRels);
        WriteXml(zip, "[Content_Types].xml", types);
    }

    private static string Head(string title)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append("<c:roundedCorners val=\"0\"/><c:chart>");
        sb.Append($"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"1400\" b=\"1\"/><a:t>{Esc(title)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>");
        sb.Append("<c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>");
        return sb.ToString();
    }

    private const string Tail = "<c:legend><c:legendPos val=\"b\"/><c:overlay val=\"0\"/></c:legend><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>";

    private static string AxisTitle(string text) =>
        $"<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"1000\" b=\"0\"/><a:t>{Esc(text)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";

    private static string NumCache(IEnumerable<double?> values, int n)
    {
        var sb = new StringBuilder($"<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"{n}\"/>");
        int i = 0;
        foreach (var v in values)
        {
            if (v.HasValue) sb.Append($"<c:pt idx=\"{i}\"><c:v>{v.Value.ToString("R", Inv)}</c:v></c:pt>");
            i++;
        }
        return sb.Append("</c:numCache>").ToString();
    }

    private static (string Min, string Max) Bounds(IEnumerable<double> v)
    {
        var list = v.ToList();
        double lo = list.Min(), hi = list.Max();
        double pad = Math.Max((hi - lo) * 0.05, 1e-6);
        return ((lo - pad).ToString("R", Inv), (hi + pad).ToString("R", Inv));
    }

    private static string ScatterXml(Data d, int last)
    {
        int n = d.Points.Count;
        var xs = d.Points.Select(p => (double?)p.Master).ToList();
        var used = d.Points.Select(p => p.Level == "Red" ? (double?)null : p.Actual).ToList();
        var excl = d.Points.Select(p => p.Level == "Red" ? (double?)p.Actual : null).ToList();
        var (xmin, xmax) = Bounds(d.Points.Select(p => p.Master));
        var (ymin, ymax) = Bounds(d.Points.Select(p => p.Actual));

        var sb = new StringBuilder(Head($"{d.FileBarcode} Correl   R2 = {d.R2.ToString("0.0000", Inv)}   {d.Status}"));
        sb.Append("<c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/>");

        // used: may trendline (R2 at equation)
        sb.Append("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>Used in regression</c:v></c:tx>");
        sb.Append("<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr>");
        sb.Append($"<c:marker><c:symbol val=\"circle\"/><c:size val=\"6\"/><c:spPr>{Fill("2563EB")}<a:ln w=\"9525\">{Fill("1E40AF")}</a:ln></c:spPr></c:marker>");
        sb.Append($"<c:trendline><c:name>Linear fit</c:name><c:spPr><a:ln w=\"22225\" cap=\"rnd\">{Fill("111827")}<a:prstDash val=\"dash\"/></a:ln></c:spPr>");
        sb.Append("<c:trendlineType val=\"linear\"/><c:dispRSqr val=\"1\"/><c:dispEq val=\"1\"/>");
        sb.Append("<c:trendlineLbl><c:layout/><c:numFmt formatCode=\"0.0000\" sourceLinked=\"0\"/></c:trendlineLbl></c:trendline>");
        sb.Append($"<c:xVal><c:numRef><c:f>{Esc(Rng(d, "C", FirstDataRow, last))}</c:f>{NumCache(xs, n)}</c:numRef></c:xVal>");
        sb.Append($"<c:yVal><c:numRef><c:f>{Esc(Rng(d, "F", FirstDataRow, last))}</c:f>{NumCache(used, n)}</c:numRef></c:yVal><c:smooth val=\"0\"/></c:ser>");

        // excluded: saturated / spike (pula, walang trendline)
        sb.Append("<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:tx><c:v>Excluded (saturated / spike)</c:v></c:tx>");
        sb.Append("<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr>");
        sb.Append($"<c:marker><c:symbol val=\"diamond\"/><c:size val=\"8\"/><c:spPr>{Fill("DC2626")}<a:ln w=\"9525\">{Fill("991B1B")}</a:ln></c:spPr></c:marker>");
        sb.Append($"<c:xVal><c:numRef><c:f>{Esc(Rng(d, "C", FirstDataRow, last))}</c:f>{NumCache(xs, n)}</c:numRef></c:xVal>");
        sb.Append($"<c:yVal><c:numRef><c:f>{Esc(Rng(d, "G", FirstDataRow, last))}</c:f>{NumCache(excl, n)}</c:numRef></c:yVal><c:smooth val=\"0\"/></c:ser>");
        sb.Append("<c:axId val=\"111111111\"/><c:axId val=\"222222222\"/></c:scatterChart>");

        sb.Append("<c:valAx><c:axId val=\"111111111\"/>");
        sb.Append($"<c:scaling><c:orientation val=\"minMax\"/><c:max val=\"{xmax}\"/><c:min val=\"{xmin}\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>");
        sb.Append(AxisTitle("Standard reading (master standard)"));
        sb.Append("<c:numFmt formatCode=\"0\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:crossAx val=\"222222222\"/><c:crosses val=\"min\"/><c:crossBetween val=\"midCat\"/></c:valAx>");

        sb.Append("<c:valAx><c:axId val=\"222222222\"/>");
        sb.Append($"<c:scaling><c:orientation val=\"minMax\"/><c:max val=\"{ymax}\"/><c:min val=\"{ymin}\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/>");
        sb.Append(AxisTitle("Actual reading (RES)"));
        sb.Append("<c:numFmt formatCode=\"0\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:crossAx val=\"111111111\"/><c:crosses val=\"min\"/><c:crossBetween val=\"midCat\"/></c:valAx>");
        sb.Append("</c:plotArea>");
        sb.Append(Tail);
        return sb.ToString();
    }

    /// <summary>Cycle curve overlay: ang curve ng Actual at ng Standard kada SLIDER NO, magkapatong sa iisang chart (pula = hindi kasama sa regression).</summary>
    private static string CycleXml(Data d, int last)
    {
        int n = d.Points.Count;
        var xs = d.Points.Select(p => (double?)(p.Pos + 1)).ToList();
        var std = d.Points.Select(p => (double?)p.Master).ToList();
        var act = d.Points.Select(p => (double?)p.Actual).ToList();
        var excl = d.Points.Select(p => p.Level == "Red" ? (double?)p.Actual : null).ToList();
        var (xmin, xmax) = Bounds(d.Points.Select(p => (double)(p.Pos + 1)));
        var (ymin, ymax) = Bounds(d.Points.Select(p => p.Master).Concat(d.Points.Select(p => p.Actual)));

        string XRef() => $"<c:xVal><c:numRef><c:f>{Esc(Rng(d, "H", FirstDataRow, last))}</c:f>{NumCache(xs, n)}</c:numRef></c:xVal>";
        string YRef(string col, List<double?> v) => $"<c:yVal><c:numRef><c:f>{Esc(Rng(d, col, FirstDataRow, last))}</c:f>{NumCache(v, n)}</c:numRef></c:yVal><c:smooth val=\"0\"/></c:ser>";

        var sb = new StringBuilder(Head("Cycle curve overlay - Actual vs Standard"));
        sb.Append("<c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/>");

        // Standard: guhit lang, madilim na dashed
        sb.Append("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>Standard</c:v></c:tx>");
        sb.Append($"<c:spPr><a:ln w=\"28575\" cap=\"rnd\">{Fill("111827")}<a:prstDash val=\"dash\"/><a:round/></a:ln></c:spPr><c:marker><c:symbol val=\"none\"/></c:marker>");
        sb.Append(XRef()).Append(YRef("C", std));

        // Actual: asul na guhit na may maliit na marker
        sb.Append("<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:tx><c:v>Actual</c:v></c:tx>");
        sb.Append($"<c:spPr><a:ln w=\"19050\" cap=\"rnd\">{Fill("2563EB")}<a:round/></a:ln></c:spPr>");
        sb.Append($"<c:marker><c:symbol val=\"circle\"/><c:size val=\"4\"/><c:spPr>{Fill("2563EB")}<a:ln w=\"9525\">{Fill("1E40AF")}</a:ln></c:spPr></c:marker>");
        sb.Append(XRef()).Append(YRef("B", act));

        // Excluded (saturated / spike): pulang diamond lang
        sb.Append("<c:ser><c:idx val=\"2\"/><c:order val=\"2\"/><c:tx><c:v>Excluded (saturated / spike)</c:v></c:tx>");
        sb.Append("<c:spPr><a:ln w=\"19050\"><a:noFill/></a:ln></c:spPr>");
        sb.Append($"<c:marker><c:symbol val=\"diamond\"/><c:size val=\"8\"/><c:spPr>{Fill("DC2626")}<a:ln w=\"9525\">{Fill("991B1B")}</a:ln></c:spPr></c:marker>");
        sb.Append(XRef()).Append(YRef("G", excl));
        sb.Append("<c:axId val=\"555555555\"/><c:axId val=\"666666666\"/></c:scatterChart>");

        sb.Append("<c:valAx><c:axId val=\"555555555\"/>");
        sb.Append($"<c:scaling><c:orientation val=\"minMax\"/><c:max val=\"{xmax}\"/><c:min val=\"{xmin}\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>");
        sb.Append(AxisTitle("Slider no"));
        sb.Append("<c:numFmt formatCode=\"0\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:crossAx val=\"666666666\"/><c:crosses val=\"min\"/><c:crossBetween val=\"midCat\"/></c:valAx>");

        sb.Append("<c:valAx><c:axId val=\"666666666\"/>");
        sb.Append($"<c:scaling><c:orientation val=\"minMax\"/><c:max val=\"{ymax}\"/><c:min val=\"{ymin}\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/>");
        sb.Append(AxisTitle("Reading (ELG-RESISTANCE)"));
        sb.Append("<c:numFmt formatCode=\"0\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:crossAx val=\"555555555\"/><c:crosses val=\"min\"/><c:crossBetween val=\"midCat\"/></c:valAx>");
        sb.Append("</c:plotArea>");
        sb.Append(Tail);
        return sb.ToString();
    }

    private static string DeviationXml(Data d, int last)
    {
        int n = d.Points.Count;
        var sb = new StringBuilder(Head("Deviation (Actual - Standard) per slider"));
        sb.Append("<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>");
        sb.Append("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>Deviation</c:v></c:tx>");
        sb.Append($"<c:spPr>{Fill("2563EB")}</c:spPr><c:invertIfNegative val=\"0\"/>");
        for (int i = 0; i < n; i++)           // kulay ayon sa Level (Green / Yellow / Red) kapareho ng Dashboard
        {
            var lvl = d.Points[i].Level;
            var color = lvl == "Red" ? "DC2626" : lvl == "Yellow" ? "F59E0B" : "2EA043";
            sb.Append($"<c:dPt><c:idx val=\"{i}\"/><c:invertIfNegative val=\"0\"/><c:bubble3D val=\"0\"/><c:spPr>{Fill(color)}</c:spPr></c:dPt>");
        }
        sb.Append($"<c:cat><c:numRef><c:f>{Esc(Rng(d, "H", FirstDataRow, last))}</c:f>{NumCache(d.Points.Select(p => (double?)(p.Pos + 1)), n)}</c:numRef></c:cat>");
        sb.Append($"<c:val><c:numRef><c:f>{Esc(Rng(d, "D", FirstDataRow, last))}</c:f>{NumCache(d.Points.Select(p => (double?)(p.Actual - p.Master)), n)}</c:numRef></c:val></c:ser>");
        sb.Append("<c:gapWidth val=\"30\"/><c:axId val=\"333333333\"/><c:axId val=\"444444444\"/></c:barChart>");

        sb.Append("<c:catAx><c:axId val=\"333333333\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>");
        sb.Append(AxisTitle("Slider no"));
        sb.Append("<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"800\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>");
        sb.Append("<c:crossAx val=\"444444444\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/>");
        sb.Append($"<c:tickLblSkip val=\"{Math.Max(1, n / 15)}\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>");

        sb.Append("<c:valAx><c:axId val=\"444444444\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/>");
        sb.Append(AxisTitle("Deviation (Actual - Standard)"));
        sb.Append("<c:numFmt formatCode=\"0.0\" sourceLinked=\"0\"/><c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>");
        sb.Append("<c:crossAx val=\"333333333\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"between\"/></c:valAx>");
        sb.Append("</c:plotArea>");
        sb.Append("<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>");
        return sb.ToString();
    }

    // ---------- zip / xml helpers ----------

    private static string FindSheetPath(ZipArchive zip, string sheetName)
    {
        var wb = ReadXml(zip, "xl/workbook.xml") ?? throw new InvalidOperationException("The workbook has no workbook part.");
        var sheet = wb.Root!.Element(Main + "sheets")!.Elements(Main + "sheet").FirstOrDefault(x => (string?)x.Attribute("name") == sheetName)
            ?? throw new InvalidOperationException("Sheet '" + sheetName + "' was not found.");
        var rid = (string?)sheet.Attribute(Rel + "id");
        var rels = ReadXml(zip, "xl/_rels/workbook.xml.rels") ?? throw new InvalidOperationException("The workbook has no relationships.");
        var target = rels.Root!.Elements(PkgRel + "Relationship").FirstOrDefault(x => (string?)x.Attribute("Id") == rid)?.Attribute("Target")?.Value
            ?? throw new InvalidOperationException("Sheet has no file.");
        target = target.Replace('\\', '/');
        return target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
    }

    private static XDocument? ReadXml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry == null) return null;
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    private static void WriteText(ZipArchive zip, string path, string text)
    {
        zip.GetEntry(path)?.Delete();
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), Utf8);
        w.Write(text);
    }

    private static void WriteXml(ZipArchive zip, string path, XDocument doc)
    {
        zip.GetEntry(path)?.Delete();
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), Utf8);
        doc.Save(w);
    }

    private static void AddOverride(XDocument types, string partName, string contentType)
    {
        var root = types.Root!;
        if (root.Elements(Ct + "Override").Any(e => (string?)e.Attribute("PartName") == partName)) return;
        root.Add(new XElement(Ct + "Override", new XAttribute("PartName", partName), new XAttribute("ContentType", contentType)));
    }
}
