using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Xml.Linq;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>
/// Export ng Trend. Ginagawa sa Saving path AT sa Server path (kung nakalagay ang dalawa):
/// Saving path:  [Saving path]\trend\[Machine name]\[petsa ng export]\trend-[Machine]-[start]-[end].xlsx   (ang saklaw na pinili sa Run Trend; sa Saving path lang)
///               [Saving path]\trend\[Machine name]\master_trend.xlsx, master_trend.png, trend_latest.png
/// Server path:  [Server path]\sender\[PC name]\[Sender name]\trend\master_trend.xlsx   (pang-lahatan: lahat ng nasa Data source 1; inuupdate lang)
///               [Server path]\sender\[PC name]\[Sender name]\trend\master_trend.png    (picture ng 6 chart ng master_trend; pinapalitan lang kada update)
///               [Server path]\sender\[PC name]\[Sender name]\trend\trend_latest.png    (picture ng 6 chart)
/// Ang mga chart sa loob ng Excel ay totoong Excel chart (hindi picture).
/// </summary>
/// <summary>Resulta ng UPDATE MASTER_TREND: kasama ang pinagsamang mga point bawat root (para maipakita ang chart).</summary>
public class MasterTrendResult : ExportResult
{
    public Dictionary<string, List<TrendPoint>> Merged { get; } = new();
}

public static class TrendExport
{
    public const string TopFolder = "trend";
    public const string PictureName = "trend_latest.png";
    public const string LatestDataName = "trend_latest.xlsx";      // S4-11: data ng huling Run Trend (server lang), binabasa ng Dashboard
    public const string MasterTrendName = "master_trend.xlsx";
    public const string MasterPictureName = "master_trend.png";

    /// <summary>PNG ng isang parameter: trend_MeanOffset.png / master_trend_MeanOffset.png (iisang file kada parameter, pinapalitan lang).</summary>
    public static string MetricPictureName(string prefix, int metric) =>
        $"{prefix}_{TrendMetrics.List[metric].Label.Replace(" ", "")}.png";

    private static void WritePicture(string dir, string name, byte[] png, ExportResult result)
    {
        var path = Path.Combine(dir, name);
        var temp = Path.Combine(dir, "~" + name);
        File.WriteAllBytes(temp, png);
        File.Move(temp, path, true);
        result.Files.Add(path);
    }

    // layout ng Data sheet (1-based na column)
    private const int ColPoint = 1, ColShiftDay = 2, ColShift = 3, ColTime = 4, ColCantilever = 5, ColChange = 6,
                      ColFile = 7, ColSet = 8, ColValue = 9;                    // ColValue + m = value ng metric m
    private static int ColLimit(int metric, int kind) => ColValue + TrendMetrics.List.Count + metric * 3 + kind;   // kind: 0 UCL, 1 CL, 2 LCL
    private const string DataSheet = "Data";
    private const string ChartSheet = "Charts";
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Clean(string text)
    {
        var t = (text ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length == 0 ? "_" : t;
    }

    /// <summary>Folder ng trend: sa Saving path may [Machine name]; sa sender folder ng server wala na (nasa path na ang PC name).</summary>
    public static string MachineFolder(ExportTarget t) =>
        t.IsServer ? Path.Combine(t.Base, TopFolder) : Path.Combine(t.Base, TopFolder, Clean(SettingsRules.MachineFolderName));

    // Sariling subfolder ang Trend at ang Master trend (Saving path at Server path), para hindi magkahalo-halo ang files:
    //   [trend folder]\trend\         trend_latest.png, trend_<Parameter>.png, at ang [petsa]\trend-....xlsx (Saving path lang)
    //   [trend folder]\master_trend\  master_trend.xlsx, master_trend.png, master_trend_<Parameter>.png
    public const string TrendSubFolder = "trend";
    public const string MasterTrendSubFolder = "master_trend";

    public static string TrendFolder(ExportTarget t) => Path.Combine(MachineFolder(t), TrendSubFolder);
    public static string MasterTrendFolder(ExportTarget t) => Path.Combine(MachineFolder(t), MasterTrendSubFolder);

    /// <summary>
    /// Mga lumang file na nasa dating (flat) na lugar ng [trend folder]: ilipat sa tamang subfolder para hindi makalat.
    /// Hindi ginagalaw ang file kung may kapareho na sa bagong lugar. Ligtas: kapag may hindi mailipat (hal. nakabukas), laktawan lang.
    /// </summary>
    private static void MigrateLegacy(string machineFolder)
    {
        try
        {
            if (!Directory.Exists(machineFolder)) return;
            var trendDir = Path.Combine(machineFolder, TrendSubFolder);
            var masterDir = Path.Combine(machineFolder, MasterTrendSubFolder);

            foreach (var file in Directory.EnumerateFiles(machineFolder).ToList())
            {
                var name = Path.GetFileName(file);
                string? dest = null;
                if (name.StartsWith("master_trend", StringComparison.OrdinalIgnoreCase)) dest = masterDir;
                else if (name.StartsWith("trend_", StringComparison.OrdinalIgnoreCase)) dest = trendDir;
                if (dest == null) continue;
                MoveIfFree(file, Path.Combine(dest, name));
            }

            // mga folder ng petsa (yyyy-MM-dd) ng Excel ng saklaw -> trend\trend\
            foreach (var d in Directory.EnumerateDirectories(machineFolder).ToList())
            {
                var name = Path.GetFileName(d);
                if (!DateTime.TryParseExact(name, "yyyy-MM-dd", Inv, DateTimeStyles.None, out _)) continue;
                var target = Path.Combine(trendDir, name);
                if (Directory.Exists(target)) continue;
                Directory.CreateDirectory(trendDir);
                Directory.Move(d, target);
            }
        }
        catch { /* hindi mahalaga: susunod na export */ }
    }

    private static void MoveIfFree(string from, string to)
    {
        try
        {
            if (File.Exists(to)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to);
        }
        catch { /* nakabukas o naka-lock: laktawan */ }
    }

    // =====================================================================
    //  EXPORT (saklaw ng Run Trend)
    // =====================================================================

    public static ExportResult Export(AppSettings s, TrendRun run, IList<TrendPoint> points, IList<TrendChange> changes, byte[]? chartsPng,
        IList<byte[]?>? metricPngs = null, string recipe = "")
    {
        var result = new ExportResult();
        var targets = ExportService.Targets(s, result);
        if (targets.Count == 0)
        {
            if (result.Errors.Count == 0) result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var name = $"trend-{Clean(SettingsRules.MachineFolderName)}-{run.Start:yyyyMMdd}-{run.End:yyyyMMdd}.xlsx";
        var rk = ExportService.RecipeKey(recipe);
        var title = $"Trend {run.Start:yyyy-MM-dd} to {run.End:yyyy-MM-dd}" + (rk.Length > 0 ? $" (recipe {recipe.Trim()})" : "");
        foreach (var target in targets)
        {
            try
            {
                MigrateLegacy(MachineFolder(target));

                // Sheet5 #182: kada RECIPE ang trend. Ang dating lugar ay nananatiling kopya ng pinakabagong recipe (binabasa ng Dashboard / Endorsement),
                // at may sarili ring subfolder [trend]\[recipe]\ ang recipe para hindi mapalitan ng ibang recipe.
                // (ang dating lugar ay para sa recipe na ginagamit ngayon lang, para hindi mapalitan ng mas lumang recipe na piniling i-export)
                var folders = new List<string>();
                if (rk.Length == 0 || rk == ExportService.RecipeKey(RecipeHistory.At(s, DateTime.Now))) folders.Add(TrendFolder(target));
                if (rk.Length > 0) folders.Add(Path.Combine(TrendFolder(target), rk));

                foreach (var tf in folders)
                {
                    // S4-31: ang Excel ng saklaw (may bagong folder kada petsa) ay sa Saving path AT sa Server path na (dating Saving lang)
                    {
                        var dir = Path.Combine(tf, DateTime.Today.ToString("yyyy-MM-dd"));
                        Directory.CreateDirectory(dir);
                        var path = Path.Combine(dir, name);
                        WriteWorkbook(path, s, points.ToList(), title, false);
                        result.Files.Add(path);
                    }
                    if (target.IsServer && points.Count > 0)
                    {
                        // S4-11: ang data ng huling Run Trend, para ang Dashboard ay makaguhit ng native chart (hindi png). Pinapalitan lang ang iisang file.
                        try
                        {
                            Directory.CreateDirectory(tf);
                            var latest = Path.Combine(tf, LatestDataName);
                            var temp = Path.Combine(tf, "~trend_latest_tmp.xlsx");
                            WriteWorkbook(temp, s, points.ToList(), title, false);
                            File.Move(temp, latest, true);
                            result.Files.Add(latest);
                        }
                        catch (Exception ex) { result.Errors.Add($"{target.Base}: {LatestDataName}: {ex.Message}"); }
                    }

                    if (chartsPng != null)
                    {
                        Directory.CreateDirectory(tf);
                        var p = Path.Combine(tf, PictureName);
                        File.WriteAllBytes(p, chartsPng);
                        result.Files.Add(p);
                    }

                    // isang PNG kada parameter (trend_MeanOffset.png, ...)
                    if (metricPngs != null)
                    {
                        Directory.CreateDirectory(tf);
                        for (int m = 0; m < metricPngs.Count && m < TrendMetrics.List.Count; m++)
                            if (metricPngs[m] != null) WritePicture(tf, MetricPictureName("trend", m), metricPngs[m]!, result);
                    }
                }
            }
            catch (Exception ex) { result.Errors.Add($"{target.Base}: {ex.Message}"); }
        }
        return result;
    }

    // =====================================================================
    //  master_trend (pang-lahatan, inuupdate lang)
    // =====================================================================

    /// <summary>Folder (sa loob ng master_trend) ng mga point na nasukat BAGO nagkaroon ng recipe (Data source 5). Dati ay natatanggal ang mga ito kapag may recipe na.</summary>
    public const string LegacyFolder = "(no recipe)";

    /// <summary>
    /// Isama ang lahat ng nabasa sa Data source 1 (allPoints) sa umiiral na master_trend.xlsx ng bawat root.
    /// Ang slot (petsa + shift) na nasa Data source ay napapalitan ng bago; ang mga slot na wala na sa Data source ay nananatili.
    /// Ang master_trend.xlsx at master_trend.png ay inuupdate lang (iisang pangalan; pinapalitan ang laman, hindi nadadagdagan ng bagong file).
    /// </summary>
    /// <param name="renderPicture">gumagawa ng PNG ng 6 chart mula sa pinagsamang mga point (tinatawag sa UI thread ng tumatawag); null = walang PNG</param>
    public static MasterTrendResult UpdateMasterTrend(AppSettings s, IList<TrendPoint> allPoints, Func<IList<TrendPoint>, byte[]?>? renderPicture = null,
        Func<IList<TrendPoint>, IList<byte[]?>>? renderMetricPictures = null)
    {
        var result = new MasterTrendResult();
        var targets = ExportService.Targets(s, result);
        if (targets.Count == 0)
        {
            if (result.Errors.Count == 0) result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        // Sheet5 #182: hiwalay na master_trend kada RECIPE ([master_trend]\[recipe]\). Ang dating lugar ([master_trend]\master_trend.xlsx / .png)
        // ay nananatiling kopya ng pinakabagong recipe, kaya gumagana pa rin ang Dashboard at Endorsement. Walang recipe (walang Data source 5) = dating daloy.
        var groups = allPoints.GroupBy(p => ExportService.RecipeKey(RecipeHistory.At(s, p.Record.Time))).Where(g => g.Key.Length > 0).ToList();
        if (groups.Count == 0)
        {
            foreach (var target in targets)
            {
                var list = WriteMasterTrendDir(s, target, MasterTrendFolder(target), allPoints.ToList(), true, renderPicture, renderMetricPictures, null, result);
                if (list != null) result.Merged[target.Base] = list;
            }
            return result;
        }

        // Mga point na walang recipe (nasukat bago ang Data source 5): sariling folder [master_trend]\\(no recipe)\\, hindi na tinatanggal.
        var legacyPoints = allPoints.Where(p => ExportService.RecipeKey(RecipeHistory.At(s, p.Record.Time)).Length == 0).ToList();

        var primary = groups.OrderBy(g => g.Max(p => p.Record.Time)).Last();
        foreach (var target in targets)
        {
            string? primaryDir = null;
            List<TrendPoint>? primaryList = null;
            foreach (var g in groups)
            {
                var dir = Path.Combine(MasterTrendFolder(target), g.Key);
                var list = WriteMasterTrendDir(s, target, dir, g.ToList(), true, renderPicture, renderMetricPictures, null, result);
                if (ReferenceEquals(g, primary)) { primaryDir = dir; primaryList = list; }
            }
            WriteLegacyMasterTrend(s, target, legacyPoints, renderPicture, renderMetricPictures, result);      // bago mapalitan ang dating lugar sa ibaba
            if (primaryList != null && primaryDir != null)
            {
                // kopya ng pinakabagong recipe sa dating lugar (hindi na hinahalo sa lumang laman; kinokopya ang png, hindi ginuguhit ulit)
                var legacy = WriteMasterTrendDir(s, target, MasterTrendFolder(target), primaryList, false, null, null, primaryDir, result);
                result.Merged[target.Base] = legacy ?? primaryList;
            }
        }
        return result;
    }

    /// <summary>
    /// Ang mga point na walang recipe (nasukat bago ang Data source 5) ay isinusulat sa [master_trend]\\(no recipe)\\master_trend.xlsx. Bago mapalitan ng kopya ng
    /// pinakabagong recipe ang dating master_trend.xlsx, ang mga point doon na walang recipe ay isinasama rin (baka wala na sa Data source 1), at may
    /// isang beses na backup na before_recipe_master_trend.xlsx. Walang binubura sa Data source 1.
    /// </summary>
    private static void WriteLegacyMasterTrend(AppSettings s, ExportTarget target, List<TrendPoint> legacyPoints,
        Func<IList<TrendPoint>, byte[]?>? renderPicture, Func<IList<TrendPoint>, IList<byte[]?>>? renderMetricPictures, MasterTrendResult result)
    {
        try
        {
            var rootDir = MasterTrendFolder(target);
            var rootFile = Path.Combine(rootDir, MasterTrendName);
            var points = new List<TrendPoint>();
            if (File.Exists(rootFile))
            {
                try
                {
                    var backup = Path.Combine(rootDir, "before_recipe_master_trend.xlsx");
                    if (!File.Exists(backup)) File.Copy(rootFile, backup, false);
                }
                catch { /* hindi hadlang */ }
                foreach (var p in ReadExisting(rootFile))
                    if (ExportService.RecipeKey(RecipeHistory.At(s, p.Record.Time)).Length == 0) points.Add(p);
            }
            points.AddRange(legacyPoints);          // mas bago ang galing sa Data source 1: ito ang nananaig sa parehong slot
            if (points.Count == 0) return;
            WriteMasterTrendDir(s, target, Path.Combine(rootDir, LegacyFolder), points, true, renderPicture, renderMetricPictures, null, result);
        }
        catch (Exception ex) { result.Errors.Add($"{target.Base}: master_trend (no recipe): {ex.Message}"); }
    }

    /// <summary>
    /// Isulat ang master_trend.xlsx (at png) sa isang folder. mergeExisting = isama ang umiiral na file sa folder na iyon.
    /// copyPicturesFrom = kopyahin ang mga png mula sa ibang folder sa halip na iguhit ulit. Ibinabalik ang pinal na listahan (null kung nabigo).
    /// </summary>
    private static List<TrendPoint>? WriteMasterTrendDir(AppSettings s, ExportTarget target, string dir, List<TrendPoint> points, bool mergeExisting,
        Func<IList<TrendPoint>, byte[]?>? renderPicture, Func<IList<TrendPoint>, IList<byte[]?>>? renderMetricPictures,
        string? copyPicturesFrom, MasterTrendResult result)
    {
        var root = target.Base;
        try
        {
            MigrateLegacy(MachineFolder(target));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, MasterTrendName);

            // hindi na-overwrite kung hindi mabasa ang lumang file (hal. nakabukas sa Excel)
            var merged = new Dictionary<string, TrendPoint>();
            if (mergeExisting && File.Exists(path))
                foreach (var p in ReadExisting(path)) merged[p.SlotKey] = p;
            foreach (var p in points) merged[p.SlotKey] = p;

            var list = merged.Values
                .OrderBy(p => p.ShiftDay, StringComparer.Ordinal)
                .ThenBy(p => p.Shift == "Morning" ? 0 : 1)
                .ToList();

            var temp = Path.Combine(dir, "~master_trend_tmp.xlsx");
            WriteWorkbook(temp, s, list, "master_trend (all data of Data source 1, updated on every export)", true);
            File.Move(temp, path, true);
            result.Files.Add($"{path}  ({list.Count} points)");

            if (copyPicturesFrom != null)
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(copyPicturesFrom, "master_trend*.png"))
                    {
                        var dest = Path.Combine(dir, Path.GetFileName(f));
                        var tmp = Path.Combine(dir, "~" + Path.GetFileName(f));
                        File.Copy(f, tmp, true);
                        File.Move(tmp, dest, true);
                        result.Files.Add(dest);
                    }
                }
                catch (Exception ex) { result.Errors.Add($"{root}: master_trend pictures copy: {ex.Message}"); }
                return list;
            }

            // picture ng mga chart (iisang file, pinapalitan lang)
            if (renderPicture != null && list.Count > 0)
            {
                try
                {
                    var png = renderPicture(list);
                    if (png != null)
                    {
                        var pngPath = Path.Combine(dir, MasterPictureName);
                        var pngTemp = Path.Combine(dir, "~master_trend_tmp.png");
                        File.WriteAllBytes(pngTemp, png);
                        File.Move(pngTemp, pngPath, true);
                        result.Files.Add(pngPath);
                    }
                }
                catch (Exception ex) { result.Errors.Add($"{root}: master_trend.png: {ex.Message}"); }
            }

            // isang PNG kada parameter (master_trend_MeanOffset.png, ...)
            if (renderMetricPictures != null && list.Count > 0)
            {
                try
                {
                    var pngs = renderMetricPictures(list);
                    for (int m = 0; m < pngs.Count && m < TrendMetrics.List.Count; m++)
                        if (pngs[m] != null) WritePicture(dir, MetricPictureName("master_trend", m), pngs[m]!, result);
                }
                catch (Exception ex) { result.Errors.Add($"{root}: master_trend parameter pictures: {ex.Message}"); }
            }
            return list;
        }
        catch (Exception ex) { result.Errors.Add($"{root}: master_trend: {ex.Message}"); return null; }
    }

    /// <summary>
    /// Sec 6.3 - checker: kung may umiiral nang master_trend.xlsx (una ang Saving path, saka ang Server path), basahin ito
    /// para maipakita sa result. Walang sinusulat. Walang file = walang laman ang Merged.
    /// </summary>
    public static MasterTrendResult LoadMasterTrend(AppSettings s, string? recipe = null)
    {
        var result = new MasterTrendResult();
        var scratch = new MasterTrendResult();      // ang error ng Targets ay hindi mahalaga dito
        foreach (var target in ExportService.Targets(s, scratch))
        {
            try
            {
                var path = Path.Combine(MasterTrendFolder(target), MasterTrendName);
                // Sheet5 #182: ang master_trend ng recipe na ginagamit ngayon (kung meron na), kung wala ang dating lugar
                var rk = recipe == null ? ExportService.RecipeKey(RecipeHistory.At(s, DateTime.Now)) : ExportService.RecipeKey(recipe);
                if (rk.Length > 0)
                {
                    var byRecipe = Path.Combine(MasterTrendFolder(target), rk, MasterTrendName);
                    if (File.Exists(byRecipe)) path = byRecipe;
                }
                if (!File.Exists(path)) path = Path.Combine(MachineFolder(target), MasterTrendName);   // lumang lugar (hindi pa nalilipat)
                if (!File.Exists(path)) continue;

                var list = ReadExisting(path)
                    .OrderBy(p => p.ShiftDay, StringComparer.Ordinal)
                    .ThenBy(p => p.Shift == "Morning" ? 0 : 1)
                    .ToList();
                if (list.Count == 0) continue;

                result.Merged[target.Base] = list;
                result.Files.Add(path);
                break;
            }
            catch { /* hindi mabasa (hal. nakabukas sa Excel): subukan ang susunod */ }
        }
        return result;
    }

    private static List<TrendPoint> ReadExisting(string path)
    {
        try { return ReadExistingClosedXml(path); }
        catch
        {
            // sirang file (hal. lumang master_trend na may sirang sheet Charts): basahin ang sheet Data nang direkta
            return ReadExistingRaw(path);
        }
    }

    private static TrendPoint? ToPoint(string day, string shiftText, string timeText, string cantilever, string file, bool isSet, double?[] values)
    {
        day = day.Trim(); shiftText = shiftText.Trim();
        if (day.Length == 0 || shiftText.Length == 0) return null;

        var shift = shiftText == "Day" ? "Morning" : shiftText;
        if (!DateTime.TryParseExact(timeText.Trim(), TimeFormat, Inv, DateTimeStyles.None, out var time)) return null;

        cantilever = cantilever.Trim();
        return new TrendPoint
        {
            SlotKey = day + "|" + shift, Shift = shift, ShiftDay = day, IsOverride = isSet,
            Record = new TrendRecord
            {
                Id = time.Ticks + "|" + cantilever, Time = time, FileName = file,
                Cantilever = cantilever, Values = values, Shift = shift, ShiftDay = day
            }
        };
    }

    private static List<TrendPoint> ReadExistingClosedXml(string path)
    {
        var list = new List<TrendPoint>();
        using var wb = new XLWorkbook(path);
        if (!wb.TryGetWorksheet(DataSheet, out var ws)) return list;

        int last = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= last; r++)
        {
            var values = new double?[TrendMetrics.List.Count];
            for (int m = 0; m < values.Length; m++)
            {
                var cell = ws.Cell(r, ColValue + m);
                if (!cell.IsEmpty() && cell.TryGetValue<double>(out var d)) values[m] = d;
            }

            var p = ToPoint(ws.Cell(r, ColShiftDay).GetString(), ws.Cell(r, ColShift).GetString(), ws.Cell(r, ColTime).GetString(),
                ws.Cell(r, ColCantilever).GetString(), ws.Cell(r, ColFile).GetString(), ws.Cell(r, ColSet).GetString().Trim() == "Yes", values);
            if (p != null) list.Add(p);
        }
        return list;
    }

    // ---- pambasa na hindi dumadaan sa ClosedXML (para sa file na may sirang ibang sheet) ----

    private static readonly XNamespace SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static int ColumnOf(string cellRef)
    {
        int col = 0;
        foreach (var ch in cellRef)
        {
            if (ch < 'A' || ch > 'Z') break;
            col = col * 26 + (ch - 'A' + 1);
        }
        return col;
    }

    private static List<TrendPoint> ReadExistingRaw(string path)
    {
        var list = new List<TrendPoint>();
        using var zip = ZipFile.OpenRead(path);

        var shared = new List<string>();
        var sst = zip.GetEntry("xl/sharedStrings.xml");
        if (sst != null)
        {
            using var s = sst.Open();
            var d = XDocument.Load(s);
            foreach (var si in d.Root!.Elements(SheetNs + "si"))
                shared.Add(string.Concat(si.Elements(SheetNs + "t").Concat(si.Elements(SheetNs + "r").Elements(SheetNs + "t")).Select(x => x.Value)));
        }

        var sheetPath = ExcelCharts.FindSheetPath(zip, DataSheet);
        var entry = zip.GetEntry(sheetPath);
        if (entry == null) return list;
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);

        foreach (var row in doc.Descendants(SheetNs + "row"))
        {
            if ((int?)row.Attribute("r") is int rn && rn < 2) continue;

            var cells = new Dictionary<int, string>();
            foreach (var c in row.Elements(SheetNs + "c"))
            {
                var reference = (string?)c.Attribute("r");
                if (reference == null) continue;
                var type = (string?)c.Attribute("t") ?? "";
                string v;
                if (type == "inlineStr") v = string.Concat(c.Descendants(SheetNs + "t").Select(x => x.Value));
                else
                {
                    v = c.Element(SheetNs + "v")?.Value ?? "";
                    if (type == "s" && int.TryParse(v, out var idx) && idx >= 0 && idx < shared.Count) v = shared[idx];
                }
                cells[ColumnOf(reference)] = v;
            }
            string Get(int col) => cells.TryGetValue(col, out var x) ? x : "";

            var values = new double?[TrendMetrics.List.Count];
            for (int m = 0; m < values.Length; m++)
                if (double.TryParse(Get(ColValue + m), NumberStyles.Float, Inv, out var d)) values[m] = d;

            var p = ToPoint(Get(ColShiftDay), Get(ColShift), Get(ColTime), Get(ColCantilever), Get(ColFile), Get(ColSet).Trim() == "Yes", values);
            if (p != null) list.Add(p);
        }
        return list;
    }

    // =====================================================================
    //  OPEN FILE LOCATION
    // =====================================================================

    /// <summary>Buksan sa Explorer ang folder ng Trend sa Saving path AT Server path (naka-select ang master_trend kung nandoon na).</summary>
    public static ExportResult OpenLocations(AppSettings s)
    {
        var result = new ExportResult();
        var targets = ExportService.Targets(s, result);
        if (targets.Count == 0)
        {
            if (result.Errors.Count == 0) result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        foreach (var target in targets)
        {
            var dir = Directory.Exists(MasterTrendFolder(target)) ? MasterTrendFolder(target) : MachineFolder(target);
            try
            {
                var master = Path.Combine(dir, MasterTrendName);
                if (File.Exists(master))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{master}\"") { UseShellExecute = true });
                else if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                else
                {
                    result.Errors.Add($"{dir}: nothing exported here yet. Press EXPORT TO EXCEL first.");
                    continue;
                }
                result.Files.Add(dir);
            }
            catch (Exception ex) { result.Errors.Add($"{dir}: {ex.Message}"); }
        }
        return result;
    }

    // =====================================================================
    //  workbook (Data sheet + Info sheet + Charts sheet na may totoong chart)
    // =====================================================================

    private static void WriteWorkbook(string path, AppSettings s, List<TrendPoint> points, string title, bool fullDate)
    {
        var changes = TrendAnalysis.FindCantileverChanges(points);
        var changeAt = changes.ToDictionary(c => c.Index);

        using (var wb = new XLWorkbook())
        {
            // ---- Data ----
            var ws = wb.Worksheets.Add(DataSheet);
            var headers = new List<string> { "Point", "Shift day", "Shift", "Record time", "Cantilever", "Cantilever change", "File", "Set by user" };
            headers.AddRange(TrendMetrics.List.Select(m => m.Label));
            foreach (var (_, label) in TrendMetrics.List) { headers.Add(label + " UCL"); headers.Add(label + " CL"); headers.Add(label + " LCL"); }
            for (int i = 0; i < headers.Count; i++) ws.Cell(1, i + 1).Value = headers[i];
            var head = ws.Range(1, 1, 1, headers.Count);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F5");

            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                int r = i + 2;
                ws.Cell(r, ColPoint).Value = fullDate ? p.ShiftDay + " " + TrendConfig.ShiftDisplay(p.Shift) : p.Label;
                ws.Cell(r, ColShiftDay).Value = p.ShiftDay;
                ws.Cell(r, ColShift).Value = TrendConfig.ShiftDisplay(p.Shift);
                ws.Cell(r, ColTime).Value = p.Record.Time.ToString(TimeFormat, Inv);
                ws.Cell(r, ColCantilever).Value = p.Record.Cantilever;
                if (changeAt.TryGetValue(i, out var ch))
                {
                    ws.Cell(r, ColChange).Value = $"{ch.From} → {ch.To}";
                    ws.Range(r, 1, r, ColSet).Style.Fill.BackgroundColor = XLColor.FromHtml("#E9DDFB");
                }
                ws.Cell(r, ColFile).Value = p.Record.FileName;
                ws.Cell(r, ColSet).Value = p.IsOverride ? "Yes" : "";

                for (int m = 0; m < TrendMetrics.List.Count; m++)
                {
                    var limit = LimitOf(s, m, fullDate);
                    var v = p.Record.Values[m];
                    if (v.HasValue)
                    {
                        var cell = ws.Cell(r, ColValue + m);
                        cell.Value = Math.Round(v.Value, TrendConfig.Digits[m] + 2);
                        if (TrendAnalysis.StateOf(v, limit) != LimitState.Ok)
                        {
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F5C6C0");
                            cell.Style.Font.Bold = true;
                        }
                    }
                    if (limit.Ucl.HasValue) ws.Cell(r, ColLimit(m, 0)).Value = limit.Ucl.Value;
                    if (limit.Cl.HasValue) ws.Cell(r, ColLimit(m, 1)).Value = limit.Cl.Value;
                    if (limit.Lcl.HasValue) ws.Cell(r, ColLimit(m, 2)).Value = limit.Lcl.Value;
                }
            }
            // header may kulay, text center + wrap, Table Style Dark 10 (walang merge dito kaya totoong Excel Table)
            XlStyle.TableDark7(ws, 1, points.Count + 1, 1, headers.Count, "TrendData");      // Table Style Dark 7, center, fit to word, font black
            for (int c = 1; c <= headers.Count; c++)
            {
                ws.Column(c).AdjustToContents(1, Math.Min(points.Count + 1, 200));
                if (ws.Column(c).Width > 40) ws.Column(c).Width = 40;
            }
            ws.SheetView.FreezeRows(1);
            XlStyle.Finish(ws);

            // ---- Info ----
            var info = wb.Worksheets.Add("Info");
            int row = 1;
            info.Cell(row, 1).Value = title; info.Cell(row, 1).Style.Font.Bold = true; info.Cell(row, 1).Style.Font.FontSize = 14; row++;
            info.Cell(row, 1).Value = "Machine"; info.Cell(row, 2).Value = SettingsRules.MachineFolderName; row++;
            info.Cell(row, 1).Value = "Sender"; info.Cell(row, 2).Value = s.SenderName ?? ""; row++;
            info.Cell(row, 1).Value = "Updated"; info.Cell(row, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv); row++;
            info.Cell(row, 1).Value = "Points"; info.Cell(row, 2).Value = points.Count; row++;
            info.Cell(row, 1).Value = "Cantilever changes"; info.Cell(row, 2).Value = changes.Count; row++;
            row++;
            info.Cell(row, 1).Value = "Value"; info.Cell(row, 2).Value = "UCL"; info.Cell(row, 3).Value = "CL"; info.Cell(row, 4).Value = "LCL";
            info.Range(row, 1, row, 4).Style.Font.Bold = true;
            int limitHead = row;
            row++;
            for (int m = 0; m < TrendMetrics.List.Count; m++)
            {
                var l = LimitOf(s, m, fullDate);
                info.Cell(row, 1).Value = TrendMetrics.List[m].Label;
                if (l.Ucl.HasValue) info.Cell(row, 2).Value = l.Ucl.Value;
                if (l.Cl.HasValue) info.Cell(row, 3).Value = l.Cl.Value;
                if (l.Lcl.HasValue) info.Cell(row, 4).Value = l.Lcl.Value;
                row++;
            }
            XlStyle.TableDark7(info, limitHead, row - 1, 1, 4, "TrendLimits");      // Table Style Dark 10 + header may kulay
            info.Columns().AdjustToContents();
            XlStyle.Finish(info);

            // ---- Charts (lalagyan ng mga chart; idinadagdag sa ibaba) ----
            var cs = wb.Worksheets.Add(ChartSheet);
            cs.Cell(1, 1).Value = "Blue line = value.  Red dashed = UCL / LCL.  Green dashed = CL.  Red dot = out of limit.  Purple diamond = cantilever changed at this point.";
            cs.Cell(1, 1).Style.Font.Bold = true;
            XlStyle.Finish(cs);

            wb.SaveAs(path);
        }

        // totoong Excel chart (hindi picture)
        if (points.Count == 0) return;
        int first = 2, last = points.Count + 1;
        var categories = Enumerable.Range(0, points.Count)
            .Select(i => fullDate ? points[i].ShiftDay + " " + TrendConfig.ShiftDisplay(points[i].Shift) : points[i].Label).ToList();

        var specs = new List<ExcelChartSpec>();
        for (int m = 0; m < TrendMetrics.List.Count; m++)
        {
            var limit = LimitOf(s, m, fullDate);
            var main = new ExcelSeriesSpec
            {
                Name = TrendMetrics.List[m].Label, Column = ColValue + m, ColorHex = "2563EB", ShowMarkers = true,
                Values = points.Select(p => p.Record.Values[m]).ToArray()
            };
            for (int i = 0; i < points.Count; i++)
            {
                if (TrendAnalysis.StateOf(points[i].Record.Values[m], limit) != LimitState.Ok) main.OutIndexes.Add(i);
                if (changeAt.ContainsKey(i)) main.ChangeIndexes.Add(i);
            }

            var spec = new ExcelChartSpec { Title = SettingsRules.MachineFolderName + " - " + TrendMetrics.List[m].Label + (fullDate ? " (master trend chart)" : " (trend chart)") };
            spec.Series.Add(main);
            void Limit(double? value, int kind, string name, string color)
            {
                if (!value.HasValue) return;
                spec.Series.Add(new ExcelSeriesSpec
                {
                    Name = name, Column = ColLimit(m, kind), ColorHex = color, Dashed = true,
                    Values = points.Select(_ => (double?)value.Value).ToArray()
                });
            }
            Limit(limit.Ucl, 0, "UCL", "DC2626");
            Limit(limit.Cl, 1, "CL", "16A34A");
            Limit(limit.Lcl, 2, "LCL", "DC2626");
            specs.Add(spec);
        }

        ExcelCharts.AddLineCharts(path, ChartSheet, DataSheet, first, last, ColPoint, categories, specs);
    }

    // MASTER-TREND-LIMIT: master = true (master_trend) ay gumagamit ng Master trend limits; blangko = Trend limits
    private static TrendLimit LimitOf(AppSettings s, int metric, bool master) =>
        s.LimitFor(TrendMetrics.List[metric].Key, master);
}
