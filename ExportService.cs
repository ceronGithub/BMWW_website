using System.Diagnostics;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>Resulta ng export: mga file na nagawa at mga error (bawat root ay hiwalay, kaya puwedeng may isang pumalya).</summary>
public class ExportResult
{
    public List<string> Files { get; } = new();
    public List<string> Errors { get; } = new();
    public bool Ok => Files.Count > 0 && Errors.Count == 0;
}

/// <summary>Isang paglalagyan ng export. Base = Saving path, o ang sender folder ng Server path.</summary>
public record ExportTarget(string Base, bool IsServer);

/// <summary>
/// Export to Excel (.xlsx). Ginagawa sa Saving path AT sa Server path (kung nakalagay ang dalawa):
///   Saving path: [Saving path]\Correlation\[Master o Calibration]\[Machine name]\[yyyy-MM-dd]-[Shift]-[Sender name].xlsx
///                [Saving path]\Repeatability\[Master o Calibration]\[Machine name]\[yyyy-MM-dd]-[Shift]-[Sender name].xlsx
///   Server path: ang lahat (Master, Calibration at Trend) ay nasa iisang sender folder:
///                [Server path]\sender\[PC name]\[Sender name]\Correlation\[Master o Calibration]\[yyyy-MM-dd]-[Shift]-[Sender name].xlsx
///                [Server path]\sender\[PC name]\[Sender name]\Repeatability\...   at   ...\trend\
/// Ang chart ay nasa LOOB mismo ng .xlsx (larawan ng chart na kapareho ng nasa screen), nasa pagitan ng
/// summary at ng table. Kapag may Compare sliders, may hiwalay na sheet na "Compare sliders" sa parehong file
/// (may sarili ring chart).
/// Bukod doon, sine-save pa rin ang chart bilang larawan katabi ng file:
/// [pangalan].png at [pangalan]-compare.png.
/// </summary>
public static class ExportService
{
    public const string CorrelFolder = "Correlation";
    public const string RepeatFolder = "Repeatability";

    private const string FileExtension = ".xlsx";
    private const double ChartWidthPixels = 700;   // lapad ng chart sa loob ng sheet
    private const double RowPixels = 20;           // taas ng default na row (15 pt)
    private const int MaxColumnWidth = 40;
    private const int MinColumnWidth = 10;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------- public ----------

    public static ExportResult ExportCorrel(AppSettings s, string kind, DateTime date, string shiftName,
        LatestResult current, CompareResult? compare, byte[]? chartPng = null, byte[]? comparePng = null)
    {
        XLWorkbook workbook;
        // Sheet5 #192: recipe na ginagamit nang nasukat ang record na ito (RecipeHistory, galing sa Data source 5)
        var recipe = RecipeHistory.At(s, current.RecordDate);
        try
        {
            workbook = new XLWorkbook();
            BuildCorrelSheet(workbook, s, kind, current, chartPng, recipe);
            if (compare != null) BuildCompareSheet(workbook, s, kind, compare, comparePng);
        }
        catch (Exception ex)
        {
            return Failed("Could not build the Excel file: " + ex.Message);
        }

        using (workbook)
        {
            return Write(s, CorrelFolder, kind, date, shiftName, workbook, chartPng, compare != null ? comparePng : null, recipe);
        }
    }

    public static ExportResult ExportRepeat(AppSettings s, string kind, DateTime endDate, string shiftName, RangeResult r, byte[]? chartPng = null)
    {
        XLWorkbook workbook;
        try
        {
            workbook = new XLWorkbook();
            BuildRepeatSheet(workbook, s, kind, r, chartPng);
        }
        catch (Exception ex)
        {
            return Failed("Could not build the Excel file: " + ex.Message);
        }

        using (workbook)
        {
            return Write(s, RepeatFolder, kind, endDate, shiftName, workbook, chartPng, null, r.Recipe);      // Sheet5 #182: kada recipe, hiwalay na file
        }
    }

    /// <summary>
    /// Buksan sa Explorer ang file location sa Saving path AT Server path.
    /// Kung nandoon na ang file na ie-export (parehong pangalan), naka-select ito; kung wala, ang folder lang.
    /// Kung wala pang folder (wala pang export), sasabihin sa Errors.
    /// </summary>
    public static ExportResult OpenLocations(AppSettings s, bool repeatability, string kind, DateTime date, string shiftName)
    {
        var result = new ExportResult();
        var targets = Targets(s, result);
        if (targets.Count == 0)
        {
            if (result.Errors.Count == 0) result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var top = repeatability ? RepeatFolder : CorrelFolder;
        var file = BaseName(s, date, shiftName) + FileExtension;

        foreach (var target in targets)
        {
            var dir = KindFolder(target, top, kind);
            try
            {
                var path = Path.Combine(dir, file);
                if (!File.Exists(path) && Directory.Exists(dir))
                {
                    // Sheet5 #192: may recipe sa pangalan ng file ([pangalan]@[recipe].xlsx); kunin ang pinakabago
                    var alt = new DirectoryInfo(dir).EnumerateFiles(BaseName(s, date, shiftName) + RecipeMarker + "*" + FileExtension)
                        .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                    if (alt != null) path = alt.FullName;
                }
                if (File.Exists(path))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                else if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                else
                {
                    result.Errors.Add($"{dir}: nothing exported here yet. Press EXPORT TO EXCEL first.");
                    continue;
                }
                result.Files.Add(dir);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"{dir}: {ex.Message}");
            }
        }
        return result;
    }

    /// <summary>Mga folder na paglalagyan: Saving path at Server path (walang doble, walang blangko).</summary>
    public static List<string> Roots(AppSettings s)
    {
        var roots = new List<string>();
        foreach (var p in new[] { s.SavingPath, s.ServerPath })
        {
            var t = (p ?? "").Trim();
            if (t.Length > 0 && !roots.Contains(t, StringComparer.OrdinalIgnoreCase)) roots.Add(t);
        }
        return roots;
    }

    /// <summary>
    /// Mga paglalagyan ng export: ang Saving path (kapareho ng dati) at ang sender folder ng Server path:
    /// [Server path]\sender\[PC name]\[Sender name]. Kapag kulang ang Sender name o mali, hindi mase-save sa server at
    /// may error na idinadagdag sa result (para hindi mapunta sa maling folder).
    /// </summary>
    public static List<ExportTarget> Targets(AppSettings s, ExportResult result)
    {
        var list = new List<ExportTarget>();
        var saving = (s.SavingPath ?? "").Trim();
        var server = (s.ServerPath ?? "").Trim();

        if (saving.Length > 0) list.Add(new ExportTarget(saving, false));
        if (server.Length > 0 && !string.Equals(saving, server, StringComparison.OrdinalIgnoreCase))
        {
            var sender = s.SenderFolder;
            if (sender != null) list.Add(new ExportTarget(sender, true));
            else result.Errors.Add("Server path: set a valid Sender name in Settings. The files are saved in [Server path]\\sender\\[PC name]\\[Sender name].");
        }
        return list;
    }

    /// <summary>Folder ng Master/Calibration: sa Saving path may [Machine name]; sa sender folder wala na (nasa path na ang PC name).</summary>
    public static string KindFolder(ExportTarget t, string topFolder, string kind) =>
        t.IsServer
            ? Path.Combine(t.Base, topFolder, Clean(kind))
            : Path.Combine(t.Base, topFolder, Clean(kind), Clean(SettingsRules.MachineFolderName));

    /// <summary>[yyyy-MM-dd]-[Shift]-[Sender name] (walang extension).</summary>
    public static string BaseName(AppSettings s, DateTime date, string shiftName)
    {
        var name = Clean(string.IsNullOrWhiteSpace(s.SenderName) ? "unknown" : s.SenderName);
        return $"{date:yyyy-MM-dd}-{Clean(shiftName)}-{name}";
    }

    /// <summary>Panghati ng recipe sa pangalan ng file: [yyyy-MM-dd]-[Shift]-[Sender]@[Recipe].xlsx (Sheet5 #192).</summary>
    public const string RecipeMarker = "@";

    /// <summary>"@[Recipe]" para sa dulo ng pangalan ng file; blangko kung walang recipe (hindi nagbabago ang dating pangalan).</summary>
    public static string RecipeTag(string? recipe)
    {
        var r = (recipe ?? "").Trim();
        return r.Length == 0 ? "" : RecipeMarker + Clean(r.Replace(RecipeMarker, "_"));
    }

    /// <summary>Ang recipe sa pangalan ng file ng Master / Calibration (png o xlsx, pati -compare). Blangko = lumang file na walang recipe.</summary>
    public static string RecipeOfFile(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName ?? "");
        if (stem.EndsWith("-compare", StringComparison.OrdinalIgnoreCase)) stem = stem[..^"-compare".Length];
        int i = stem.LastIndexOf(RecipeMarker, StringComparison.Ordinal);
        return i >= 0 ? stem[(i + 1)..] : "";
    }

    /// <summary>Ang recipe sa anyo ng pangalan ng file (para maikumpara ang recipe ng lot sa recipe ng Master / Calibration).</summary>
    public static string RecipeKey(string? recipe) => (recipe ?? "").Trim().Length == 0 ? "" : Clean(recipe!.Trim().Replace(RecipeMarker, "_"));

    // ---------- writing ----------

    private static ExportResult Failed(string message)
    {
        var result = new ExportResult();
        result.Errors.Add(message);
        return result;
    }

    /// <summary>Iisa ang file kada araw / shift / recipe, kaya itinatala ang Record ng bawat FAIL (isang linya, walang doble). Hindi nagta-throw.</summary>
    private static void KeepFail(XLWorkbook workbook, string failPath)
    {
        try
        {
            if (!workbook.TryGetWorksheet("Correlation", out var ws)) return;
            string record = "", status = "";
            for (int r = 1; r <= 20; r++)
            {
                var label = ws.Cell(r, 1).GetString().Trim();
                if (label == "Record") record = ws.Cell(r, 2).GetString().Trim();
                if (label == "Status") status = ws.Cell(r, 2).GetString().Trim();
            }
            if (record.Length == 0 || !status.Contains("FAIL", StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(failPath) && File.ReadAllLines(failPath).Contains(record)) return;
            File.AppendAllLines(failPath, new[] { record });
        }
        catch (Exception ex) { ErrorTrap.Log("Keep FAIL history", ex); }
    }

    private static ExportResult Write(AppSettings s, string topFolder, string kind, DateTime date, string shiftName,
        XLWorkbook workbook, byte[]? mainPng, byte[]? comparePng, string recipe = "")
    {
        var result = new ExportResult();
        var targets = Targets(s, result);
        if (targets.Count == 0)
        {
            if (result.Errors.Count == 0) result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var baseName = BaseName(s, date, shiftName) + RecipeTag(recipe);      // Sheet5 #192: magkaibang recipe = magkaibang file (hindi nag-o-overwrite)

        foreach (var target in targets)
        {
            var root = target.Base;
            try
            {
                var dir = KindFolder(target, topFolder, kind);
                if (topFolder == CorrelFolder) dir = Path.Combine(dir, ShiftFolder.Rel(date.ToString("yyyy-MM-dd"), shiftName));   // Correlation\[Master|Calibration]\[date]\[DS|NS]
                Directory.CreateDirectory(dir);

                var path = Path.Combine(dir, baseName + FileExtension);
                if (topFolder == CorrelFolder) KeepFail(workbook, Path.Combine(dir, baseName + ".fails"));   // bago mapatungan ang file
                workbook.SaveAs(path);
                result.Files.Add(path);

                // larawan ng chart katabi ng file
                if (mainPng != null)
                {
                    var ipath = Path.Combine(dir, baseName + ".png");
                    File.WriteAllBytes(ipath, mainPng);
                    result.Files.Add(ipath);
                }
                if (comparePng != null)
                {
                    var icpath = Path.Combine(dir, baseName + "-compare.png");
                    File.WriteAllBytes(icpath, comparePng);
                    result.Files.Add(icpath);
                }
            }
            catch (Exception ex)
            {
                // halimbawa: nakabukas ang file sa Excel, walang access, o hindi maabot ang server
                result.Errors.Add($"{root}: {ex.Message}");
            }
        }
        return result;
    }

    // ---------- sheet builders ----------

    // mga label sa Correlation sheet (ang Slope / Intercept / R Square ng correlation ay may sariling linya na)
    private static readonly string[] TrendXlsxLabels = { "Mean Offset", "Stdev", "CV", "Trend Slope", "Trend Intercept", "Trend R2" };

    private static void BuildCorrelSheet(XLWorkbook workbook, AppSettings s, string kind, LatestResult r, byte[]? chartPng, string recipe = "")
    {
        var sheet = new Sheet(workbook, "Correlation");
        sheet.Title($"{kind} Correl");
        sheet.Line("Machine", SettingsRules.MachineFolderName);
        sheet.Line("Sender", s.SenderName ?? "");
        sheet.Line("Record", MasterCsv.FormatDateTime(r.RecordDate, true));
        sheet.Line("Shift", MasterAnalysis.GetShiftOf(r.RecordDate, s.Shifts ?? new ShiftTimes())?.Name ?? "Outside shift");
        sheet.Line("File", r.FileName);
        sheet.Line("Status", r.Status);
        sheet.Line("R Square", Num(r.Regression.RSquared, 6));
        sheet.Line("Slope", Num(r.Regression.Slope, 6));
        sheet.Line("Intercept", Num(r.Regression.Intercept, 6));
        sheet.Line("Actual AVG", Num(r.ActualAverage, 6));
        sheet.Line("Master AVG", Num(r.MasterAverage, 6));
        // 6 na value ng Trend (galing sa Master file); binabasa ng Dashboard > Master & Calibration. Walang value (hal. Calibration) = walang linya.
        if (r.TrendValues.Any(v => v.HasValue))
            for (int m = 0; m < TrendMetrics.List.Count; m++)
                sheet.Line(TrendXlsxLabels[m], Num(r.TrendValues[m], TrendConfig.Digits[m] + 2));
        if (recipe.Length > 0) sheet.Line("Recipe", recipe);       // Sheet5 #192 (sa dulo ng mga linya; binabasa ng Dashboard / Endorsement ayon sa label)
        sheet.Blank();

        sheet.Chart(chartPng);

        sheet.Header("Barcode", "Actual", "Master", "Diff", "Level");
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            double? diff = r.Actual[i].HasValue && r.Master[i].HasValue ? Math.Abs(r.Actual[i]!.Value - r.Master[i]!.Value) : null;
            sheet.Line(r.Barcodes[i], Num(r.Actual[i]), Num(r.Master[i]), Num(diff),
                MasterAnalysis.ClassifyDeviation(r.Actual[i], r.Master[i]).ToString());
        }
        sheet.Finish();
    }

    private static void BuildCompareSheet(XLWorkbook workbook, AppSettings s, string kind, CompareResult c, byte[]? comparePng)
    {
        var sheet = new Sheet(workbook, "Compare sliders");
        sheet.Title($"{kind} Compare sliders");
        sheet.Line("Machine", SettingsRules.MachineFolderName);
        sheet.Line("Sender", s.SenderName ?? "");
        sheet.Line("Previous record", MasterCsv.FormatDateTime(c.Previous.RecordDate, true), c.Previous.FileName);
        sheet.Line("Today record", MasterCsv.FormatDateTime(c.Current.RecordDate, true), c.Current.FileName);
        sheet.Line("R Square", $"{Text(c.Previous.Regression.RSquared, 4)} -> {Text(c.Current.Regression.RSquared, 4)}");
        sheet.Line("Status", $"{c.Previous.Status} -> {c.Current.Status}");
        sheet.Line("Worse / Better / Same", $"{c.Summary.WorseCount} / {c.Summary.BetterCount} / {c.Summary.SameCount}");
        sheet.Blank();

        sheet.Chart(comparePng);

        sheet.Header("Barcode", "Prev Actual", "Prev Master", "Prev Diff", "Today Actual", "Today Master", "Today Diff", "Change", "Trend");
        foreach (var x in c.Sliders)
        {
            sheet.Line(x.MasterChanged ? x.Barcode + " *" : x.Barcode,
                Num(x.PreviousActual), Num(x.PreviousMaster), Num(x.PreviousDifference),
                Num(x.CurrentActual), Num(x.CurrentMaster), Num(x.CurrentDifference),
                Num(x.Change), x.Trend.ToString());
        }
        if (c.Sliders.Any(x => x.MasterChanged))
        {
            sheet.Blank();
            sheet.Note("* The Master changed from the previous record, so the Diff is against its own Master.");
        }
        sheet.Finish();
    }

    private static void BuildRepeatSheet(XLWorkbook workbook, AppSettings s, string kind, RangeResult r, byte[]? chartPng)
    {
        var st = r.Stats;
        var sheet = new Sheet(workbook, "Repeatability");
        sheet.Title($"{kind} Repeatability");
        sheet.Line("Machine", SettingsRules.MachineFolderName);
        sheet.Line("Sender", s.SenderName ?? "");
        sheet.Line("Range", $"{r.StartDate:yyyy-MM-dd} to {r.EndDate:yyyy-MM-dd}");
        sheet.Line("Mode", r.ByShift ? "Latest per shift" : "All data points");
        if (r.Recipe.Length > 0) sheet.Line("Recipe", r.Recipe);       // Sheet5 #182
        sheet.Line("Records", r.RecordCount);
        sheet.Line("Status", st.Status);
        sheet.Line("Repeatability %", Num(st.Score, 2));
        sheet.Line("Avg diff", Num(st.AverageDifference, 6));
        sheet.Line("Max diff", Num(st.MaxDifference, 6));
        sheet.Line("Worst slider", st.WorstBarcode);
        sheet.Line("Actual AVG", Num(st.ActualAverage, 6));
        sheet.Line("Master AVG", Num(st.MasterAverage, 6));
        sheet.Line("Difference", Num(st.Difference, 6));
        sheet.Blank();

        sheet.Chart(chartPng);

        // isang column kada record, para makita lahat ng data sa Excel
        var header = new List<object?> { "Barcode", "Master" };
        header.AddRange(r.Columns.Select(c => (object?)(c.Shift != null
            ? $"{c.Time:yyyy-MM-dd HH:mm} {c.Shift}"
            : $"{c.Time:yyyy-MM-dd HH:mm}")));
        header.AddRange(new object?[] { "Actual Avg", "Avg Diff", "Max Diff" });
        sheet.Header(header.ToArray());

        var stats = st.PerBarcode.GroupBy(b => b.Barcode).ToDictionary(g => g.Key, g => g.First());
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            var row = new List<object?> { r.Barcodes[i], Num(i < r.Master.Count ? r.Master[i] : null) };
            row.AddRange(r.Columns.Select(c => Num(i < c.Values.Count ? c.Values[i] : null)));
            stats.TryGetValue(r.Barcodes[i], out var b);
            row.Add(Num(b?.ActualAverage));
            row.Add(Num(b?.AverageDifference));
            row.Add(Num(b?.MaxDifference));
            sheet.Line(row.ToArray());
        }
        sheet.Finish();
    }

    // ---------- helpers ----------

    /// <summary>Numero na may bilang ng decimal (blangko kung walang halaga).</summary>
    private sealed record NumCell(double Value, int Digits);

    private static object? Num(double? v, int digits = 6) => v.HasValue ? new NumCell(v.Value, digits) : null;

    private static string Text(double v, int digits) => v.ToString("0." + new string('#', digits), Inv);

    /// <summary>
    /// Isang worksheet na sinusulatan nang pababa (row counter). Sinusubaybayan ang haba ng text
    /// para ma-set ang lapad ng column pagkatapos (Finish).
    /// </summary>
    private sealed class Sheet
    {
        private readonly IXLWorksheet _ws;
        private readonly List<int> _widths = new();
        private int _row = 1;
        private int _headerRow, _headerCols, _lastDataRow;   // para sa table (Dark 10) ng pangunahing data
        private bool _tableClosed;

        public Sheet(XLWorkbook workbook, string name)
        {
            _ws = workbook.Worksheets.Add(name);
        }

        public void Title(string text)
        {
            var cell = _ws.Cell(_row, 1);
            cell.Value = text;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 14;
            _row++;
        }

        public void Line(params object?[] cells) => WriteRow(cells, false);

        public void Header(params object?[] cells) => WriteRow(cells, true);

        public void Blank()
        {
            if (_headerRow > 0) _tableClosed = true;
            _row++;
        }

        /// <summary>Mahabang paalala sa isang cell (hindi isinasama sa lapad ng column).</summary>
        public void Note(string text)
        {
            if (_headerRow > 0) _tableClosed = true;
            _ws.Cell(_row, 1).Value = text;
            _row++;
        }

        /// <summary>
        /// Ilagay ang larawan ng chart sa kasalukuyang row at laktawan ang mga row na sakop nito.
        /// Walang gagawin kung walang larawan.
        /// </summary>
        public void Chart(byte[]? png)
        {
            if (png == null) return;
            var (pixelWidth, pixelHeight) = PngSize(png);
            if (pixelWidth <= 0 || pixelHeight <= 0) return;

            int width = (int)ChartWidthPixels;
            int height = (int)Math.Round(pixelHeight * ChartWidthPixels / pixelWidth);
            _ws.AddPicture(new MemoryStream(png)).MoveTo(_ws.Cell(_row, 1)).WithSize(width, height);
            _row += (int)Math.Ceiling(height / RowPixels) + 1;
        }

        /// <summary>Itakda ang lapad ng mga column ayon sa laman.</summary>
        public void Finish()
        {
            // header may kulay, text center + wrap, Table Style Dark 10 sa data (walang merge dito kaya totoong Excel Table)
            if (_headerRow > 0) XlStyle.Table(_ws, _headerRow, _lastDataRow, 1, _headerCols, "Data");

            for (int i = 0; i < _widths.Count; i++)
                _ws.Column(i + 1).Width = Math.Min(Math.Max(_widths[i] + 2, MinColumnWidth), MaxColumnWidth);
            XlStyle.Finish(_ws);
        }

        private void WriteRow(object?[] cells, bool header)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                var text = SetCell(_ws.Cell(_row, i + 1), cells[i]);
                while (_widths.Count <= i) _widths.Add(0);
                if (text.Length > _widths[i]) _widths[i] = text.Length;
            }
            if (header && cells.Length > 0)
            {
                XlStyle.Header(_ws.Range(_row, 1, _row, cells.Length));
                if (_headerRow == 0) { _headerRow = _row; _headerCols = cells.Length; _lastDataRow = _row; }
            }
            else if (_headerRow > 0 && !_tableClosed) _lastDataRow = _row;
            _row++;
        }

        /// <summary>Isulat ang halaga sa cell (numero bilang totoong numero, hindi text). Ibinabalik ang text na nakikita.</summary>
        private static string SetCell(IXLCell cell, object? value)
        {
            switch (value)
            {
                case null:
                    return "";
                case NumCell number:
                    cell.Value = Math.Round(number.Value, number.Digits);
                    return Text(number.Value, number.Digits);
                case int whole:
                    cell.Value = (double)whole;
                    return whole.ToString(Inv);
                default:
                    var text = value.ToString() ?? "";
                    cell.Value = text;
                    return text;
            }
        }

        /// <summary>Lapad at taas (pixel) ng PNG, galing sa IHDR. (0, 0) kung hindi PNG.</summary>
        private static (int Width, int Height) PngSize(byte[] png)
        {
            if (png.Length < 24 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47) return (0, 0);
            int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            return (width, height);
        }
    }

    /// <summary>Gawing ligtas na pangalan ng folder / file.</summary>
    private static string Clean(string text)
    {
        var t = (text ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length == 0 ? "_" : t;
    }
}
