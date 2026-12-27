using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>
/// Sec 11 - Endorsement tab. Read-only; ang lahat ng data ay galing sa SERVER PATH lang:
///   [Server path]\sender\[PC]\[Sender]\machine_status\machine_status.json      (11.1 status ng machine)
///   [Server path]\sender\[PC]\[Sender]\Correlation\Master\[petsa]-[Shift]-[Sender].png   (11.2 chart ng huling Master)
///   [Server path]\sender\[PC]\[Sender]\master_unit\master_unit.json            (11.2 standard reading)
///   [Server path]\sender\[PC]\[Sender]\trend\trend\trend_[Parameter].png, trend\master_trend\master_trend_[Parameter].png   (11.3 isang png kada parameter;
///                                                                          kung wala pa, ang pinagsamang master_trend.png / trend_latest.png)
///   [Server path]\sender\[PC]\[Sender]\lot_tracking\lot_tracking.json          (11.4 lot monitoring)
/// Walang file = "No data" sa bahaging iyon.
/// </summary>
/// <summary>Isang slider sa table ng huling Master: Barcode, Actual, Master, Diff at Level (galing sa .xlsx sa server).</summary>
public class MasterReadingRow
{
    public string Barcode { get; set; } = "";
    public double? Actual { get; set; }
    public double? Master { get; set; }
    public double? Diff { get; set; }
    public string Level { get; set; } = "";
}

/// <summary>Isang png ng isang parameter (hal. Mean Offset) sa trend folder ng server.</summary>
public class TrendMetricFile
{
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";
    public DateTime Time { get; set; }
}

/// <summary>Pinakabagong Repeatability (Master o Calibration) ng machine: summary lines, table kada slider at chart (.png).</summary>
public class RepeatFileData
{
    public string File { get; set; } = "";
    public string? Png { get; set; }
    public DateTime Time { get; set; }
    public List<(string Label, string Value)> Lines { get; set; } = new();
    public string[] Heads { get; set; } = Array.Empty<string>();
    public List<EndorsementXlsx.RepeatTableRow> Rows { get; set; } = new();
}

/// <summary>
/// Sheet5 #189-192: pinakabagong Master at Calibration ng isang recipe (ayon sa [pangalan]@[recipe] ng file sa server).
/// Recipe = "" ay lumang file na walang recipe. Ginagamit ng Endorsement Excel para hindi magkahalo ang magkaibang recipe.
/// </summary>
public class RecipeRun
{
    public string Recipe { get; set; } = "";

    public string? MasterImage { get; set; }
    public DateTime? MasterTime { get; set; }
    public string? MasterFile { get; set; }
    public string MasterRecord { get; set; } = "";
    public string MasterStatus { get; set; } = "";
    public int MasterEarlierFails { get; set; }
    public List<MasterReadingRow> MasterRows { get; set; } = new();

    public string? CalImage { get; set; }
    public DateTime? CalTime { get; set; }
    public string? CalFile { get; set; }
    public string CalRecord { get; set; } = "";
    public string CalStatus { get; set; } = "";
    public int CalEarlierFails { get; set; }
    public List<MasterReadingRow> CalRows { get; set; } = new();

    // Sheet5 #177: Trend, Master trend at Repeatability ng recipe na ito (galing sa subfolder / file na may @recipe)
    public string? TrendLatestImage { get; set; }
    public DateTime? TrendLatestTime { get; set; }
    public List<TrendMetricFile> TrendMetricFiles { get; set; } = new();
    public List<TrendMetricFile> MasterTrendMetricFiles { get; set; } = new();
    public RepeatFileData? MasterRepeat { get; set; }
    public RepeatFileData? CalibrationRepeat { get; set; }
}

public class EndorsementMachine
{
    public string Pc { get; set; } = "";
    public string Sender { get; set; } = "";

    public MachineStatusData? Status { get; set; }
    public string? MasterImage { get; set; }
    public DateTime? MasterImageTime { get; set; }
    public double? StandardReading { get; set; }
    public string? MasterRecord { get; set; }                       // petsa/oras ng record sa loob ng .xlsx
    public List<MasterReadingRow> MasterRows { get; set; } = new(); // barcode, actual, master ng huling Master
    public string? MasterFile { get; set; }                         // .xlsx ng huling Master (para sa Open Path Directory)
    public string? TrendImage { get; set; }                         // master_trend.png
    public DateTime? TrendTime { get; set; }
    public string? TrendLatestImage { get; set; }                   // trend_latest.png
    public DateTime? TrendLatestTime { get; set; }
    public string? TrendFile { get; set; }                          // master_trend.xlsx
    public List<TrendMetricFile> TrendMetricFiles { get; set; } = new();        // trend_<Parameter>.png (latest run)
    public List<TrendMetricFile> MasterTrendMetricFiles { get; set; } = new();  // master_trend_<Parameter>.png
    public LotState? Lots { get; set; }
    public RepeatFileData? MasterRepeat { get; set; }               // [Server]\...\Repeatability\Master
    public RepeatFileData? CalibrationRepeat { get; set; }          // [Server]\...\Repeatability\Calibration
    public List<RecipeRun> Runs { get; set; } = new();              // Sheet5: huling Master / Calibration kada recipe (mga file ng huling ilang araw)

    /// <summary>Pinagsamang pangalan + oras ng mga file; kapag nagbago, nagbago ang laman sa server.</summary>
    public string Signature { get; set; } = "";
}

public static class EndorsementLoader
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    public static string? Root(AppSettings s)
    {
        var server = (s.ServerPath ?? "").Trim();
        return server.Length == 0 ? null : Path.Combine(server, SettingsRules.SenderFolderName);
    }

    /// <summary>Basahin ang lahat ng sender folder sa server. Tinatawag sa background thread. reachable = false kung hindi maabot ang server.</summary>
    public static List<EndorsementMachine> Load(AppSettings s, out bool reachable)
    {
        var list = new List<EndorsementMachine>();
        reachable = false;
        var root = Root(s);
        if (root == null) return list;

        try
        {
            if (!Directory.Exists(root)) return list;
            reachable = true;

            foreach (var pcDir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                foreach (var senderDir in Directory.EnumerateDirectories(pcDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    try { list.Add(LoadOne(pcDir, senderDir)); }
                    catch (Exception ex) { ErrorTrap.Log("Endorsement " + senderDir, ex); }
                }
        }
        catch (Exception ex)
        {
            reachable = false;
            ErrorTrap.Log("Endorsement load", ex);
        }
        return list;
    }

    private static EndorsementMachine LoadOne(string pcDir, string senderDir)
    {
        var m = new EndorsementMachine { Pc = Path.GetFileName(pcDir), Sender = Path.GetFileName(senderDir) };
        var sig = new StringBuilder();

        // 11.1 status
        var statusPath = Path.Combine(senderDir, MachineStatusStore.Folder, MachineStatusStore.File_);
        m.Status = ReadJson<MachineStatusData>(statusPath, sig);

        // 11.2 huling Master (pinakabagong .png na hindi -compare) at standard reading ng master unit
        var masterDir = Path.Combine(senderDir, ExportService.CorrelFolder, "Master");
        if (Directory.Exists(masterDir))
        {
            var newest = new DirectoryInfo(masterDir).EnumerateFiles("*.png", SearchOption.AllDirectories)
                .Where(f => !f.Name.EndsWith("-compare.png", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (newest != null)
            {
                m.MasterImage = newest.FullName;
                m.MasterImageTime = newest.LastWriteTime;
                sig.Append(newest.FullName).Append('|').Append(newest.LastWriteTimeUtc.Ticks).Append(';');

                // barcode, actual at master reading: nasa .xlsx na katabi ng png (iisang pangalan)
                var xlsx = new FileInfo(Path.ChangeExtension(newest.FullName, ".xlsx"));
                if (xlsx.Exists)
                {
                    m.MasterFile = xlsx.FullName;
                    sig.Append(xlsx.FullName).Append('|').Append(xlsx.LastWriteTimeUtc.Ticks).Append(';');
                    ReadMasterWorkbook(xlsx.FullName, m);
                }
            }
        }
        LoadRuns(senderDir, m, sig);                                     // Sheet5: Master / Calibration kada recipe
        var unit = ReadJson<MasterUnitData>(Path.Combine(senderDir, MasterUnitConfig.Folder, MasterUnitConfig.JsonFile), sig);
        m.StandardReading = unit?.StandardReading;

        // 11.3 trend: DALAWANG larawan, master_trend.png (lahat ng Data source 1) at trend_latest.png, at ang master_trend.xlsx
        var trendDir = Path.Combine(senderDir, "trend");
        var trend = new FileInfo(TrendPath(trendDir, TrendExport.MasterTrendSubFolder, TrendExport.MasterPictureName));
        if (trend.Exists)
        {
            m.TrendImage = trend.FullName;
            m.TrendTime = trend.LastWriteTime;
            sig.Append(trend.FullName).Append('|').Append(trend.LastWriteTimeUtc.Ticks).Append(';');
        }
        var latest = new FileInfo(TrendPath(trendDir, TrendExport.TrendSubFolder, TrendExport.PictureName));
        if (latest.Exists)
        {
            m.TrendLatestImage = latest.FullName;
            m.TrendLatestTime = latest.LastWriteTime;
            sig.Append(latest.FullName).Append('|').Append(latest.LastWriteTimeUtc.Ticks).Append(';');
        }
        // isang png kada parameter (trend_MeanOffset.png, master_trend_MeanOffset.png, ...); ayon sa ayos ng TrendMetrics
        for (int i = 0; i < TrendMetrics.List.Count; i++)
        {
            AddMetricFile(trendDir, "trend", i, m.TrendMetricFiles, sig);
            AddMetricFile(trendDir, "master_trend", i, m.MasterTrendMetricFiles, sig);
        }
        var trendXlsx = new FileInfo(TrendPath(trendDir, TrendExport.MasterTrendSubFolder, TrendExport.MasterTrendName));
        if (trendXlsx.Exists)
        {
            m.TrendFile = trendXlsx.FullName;
            sig.Append(trendXlsx.FullName).Append('|').Append(trendXlsx.LastWriteTimeUtc.Ticks).Append(';');
        }

        // 11.4 lot monitoring
        m.Lots = ReadJson<LotState>(Path.Combine(senderDir, LotConfig.Folder, LotConfig.JsonFile), sig);

        // Master / Calibration Repeatability (pinakabagong .xlsx + .png na katabi)
        m.MasterRepeat = ReadRepeat(senderDir, "Master", sig);
        m.CalibrationRepeat = ReadRepeat(senderDir, "Calibration", sig);

        m.Signature = m.Pc + "/" + m.Sender + "=" + sig;
        return m;
    }

    /// <summary>Mga file na mas luma kaysa rito ay hindi na isinasama sa Runs (sapat para sa isang shift, may palugit).</summary>
    private const int RunDays = 4;

    /// <summary>
    /// Sheet5: hanapin ang pinakabagong Master at pinakabagong Calibration KADA RECIPE (recipe = nasa pangalan ng file pagkatapos ng "@").
    /// Binabasa lang ang pinakabago kada (uri, recipe), kaya kakaunti ang bubuksan. Lumang file na walang recipe = Recipe "".
    /// Hindi nagta-throw: kung may mali, walang Runs at ang dating (isang Master / Calibration kada machine) ang ginagamit.
    /// </summary>
    private static void LoadRuns(string senderDir, EndorsementMachine m, StringBuilder sig)
    {
        try
        {
            var since = DateTime.Now.AddDays(-RunDays);
            var best = new Dictionary<(string Kind, string Recipe), FileInfo>();
            foreach (var kind in new[] { "Master", "Calibration" })
            {
                var dir = Path.Combine(senderDir, ExportService.CorrelFolder, kind);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png", SearchOption.AllDirectories))
                {
                    if (f.Name.EndsWith("-compare.png", StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.LastWriteTime < since) continue;
                    var key = (kind, ExportService.RecipeOfFile(f.Name));
                    if (!best.TryGetValue(key, out var cur) || f.LastWriteTimeUtc > cur.LastWriteTimeUtc) best[key] = f;
                }
            }

            foreach (var group in best.GroupBy(kv => kv.Key.Recipe, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var run = new RecipeRun { Recipe = group.Key };
                foreach (var kv in group)
                {
                    var png = kv.Value;
                    sig.Append(png.FullName).Append('|').Append(png.LastWriteTimeUtc.Ticks).Append(';');
                    var xlsx = Path.ChangeExtension(png.FullName, ".xlsx");
                    string record = "", status = "";
                    var rows = new List<MasterReadingRow>();
                    if (File.Exists(xlsx))
                    {
                        sig.Append(xlsx).Append('|').Append(new FileInfo(xlsx).LastWriteTimeUtc.Ticks).Append(';');
                        EndorsementXlsx.ReadCorrelFull(xlsx, out record, out status, rows);
                    }
                    int earlier = 0;                 // naunang FAIL na napatungan ng sukat na ito
                    var fails = Path.ChangeExtension(png.FullName, ".fails");
                    if (File.Exists(fails))
                    {
                        sig.Append(fails).Append('|').Append(new FileInfo(fails).LastWriteTimeUtc.Ticks).Append(';');
                        earlier = Math.Max(0, File.ReadAllLines(fails).Count(l => l.Trim().Length > 0) - (status.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ? 1 : 0));
                    }
                    if (kv.Key.Kind == "Master")
                    {
                        run.MasterEarlierFails = earlier;
                        run.MasterImage = png.FullName; run.MasterTime = png.LastWriteTime;
                        run.MasterFile = File.Exists(xlsx) ? xlsx : null;
                        run.MasterRecord = record; run.MasterStatus = status; run.MasterRows = rows;
                    }
                    else
                    {
                        run.CalEarlierFails = earlier;
                        run.CalImage = png.FullName; run.CalTime = png.LastWriteTime;
                        run.CalFile = File.Exists(xlsx) ? xlsx : null;
                        run.CalRecord = record; run.CalStatus = status; run.CalRows = rows;
                    }
                }
                LoadRunExtras(senderDir, run, sig);                              // Sheet5 #177: Trend / Repeatability ng recipe
                m.Runs.Add(run);
            }
        }
        catch (Exception ex)
        {
            m.Runs.Clear();
            ErrorTrap.Log("Endorsement recipe runs", ex);
        }
    }

    /// <summary>
    /// Sheet5 #177: Trend (trend\[recipe]\), Master trend (master_trend\[recipe]\) at Repeatability (file na may @recipe) ng isang recipe.
    /// Walang makita = walang laman ang bahaging iyon (hindi hinahalo ang ibang recipe). Hindi nagta-throw. Walang recipe = walang ginagawa.
    /// </summary>
    private static void LoadRunExtras(string senderDir, RecipeRun run, StringBuilder sig)
    {
        if (run.Recipe.Length == 0) return;
        try
        {
            var trendDir = Path.Combine(senderDir, "trend");
            var rk = ExportService.RecipeKey(run.Recipe);
            var tdir = Path.Combine(trendDir, TrendExport.TrendSubFolder, rk);
            var mdir = Path.Combine(trendDir, TrendExport.MasterTrendSubFolder, rk);

            var latest = new FileInfo(Path.Combine(tdir, TrendExport.PictureName));
            if (latest.Exists)
            {
                run.TrendLatestImage = latest.FullName;
                run.TrendLatestTime = latest.LastWriteTime;
                sig.Append(latest.FullName).Append('|').Append(latest.LastWriteTimeUtc.Ticks).Append(';');
            }
            for (int i = 0; i < TrendMetrics.List.Count; i++)
            {
                AddMetricFileIn(tdir, "trend", i, run.TrendMetricFiles, sig);
                AddMetricFileIn(mdir, "master_trend", i, run.MasterTrendMetricFiles, sig);
            }
            run.MasterRepeat = ReadRepeat(senderDir, "Master", sig, run.Recipe);
            run.CalibrationRepeat = ReadRepeat(senderDir, "Calibration", sig, run.Recipe);
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement recipe trend / repeatability", ex); }
    }

    /// <summary>Pinakabagong Repeatability xlsx ng kind (Master / Calibration). recipe != null = file na may @recipe na iyon lang. Walang file o hindi mabasa = null (No data).</summary>
    private static RepeatFileData? ReadRepeat(string senderDir, string kind, StringBuilder sig, string? recipe = null)
    {
        try
        {
            var dir = Path.Combine(senderDir, ExportService.RepeatFolder, kind);
            if (!Directory.Exists(dir)) return null;
            var newest = new DirectoryInfo(dir).EnumerateFiles("*.xlsx")
                .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))
                .Where(f => recipe == null || string.Equals(ExportService.RecipeOfFile(f.Name), recipe, StringComparison.Ordinal))
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (newest == null) return null;
            sig.Append(newest.FullName).Append('|').Append(newest.LastWriteTimeUtc.Ticks).Append(';');

            var d = new RepeatFileData { File = newest.FullName, Time = newest.LastWriteTime };
            var png = Path.ChangeExtension(newest.FullName, ".png");
            if (File.Exists(png))
            {
                d.Png = png;
                sig.Append(png).Append('|').Append(new FileInfo(png).LastWriteTimeUtc.Ticks).Append(';');
            }
            d.Lines = EndorsementXlsx.ReadRepeatLines(newest.FullName);
            var (heads, rows) = EndorsementXlsx.ReadRepeatTable(newest.FullName);
            d.Heads = heads; d.Rows = rows;
            return d;
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement repeatability " + kind, ex); return null; }
    }

    /// <summary>
    /// Trend at Master trend ay may sariling subfolder (trend\trend, trend\master_trend). Kung wala pa roon (lumang server na hindi pa
    /// nalilipat ang files), ang dating lugar (trend\) ang gagamitin.
    /// </summary>
    private static string TrendPath(string trendDir, string subFolder, string fileName)
    {
        var p = Path.Combine(trendDir, subFolder, fileName);
        return File.Exists(p) ? p : Path.Combine(trendDir, fileName);
    }

    /// <summary>Gaya ng AddMetricFile pero sa tinukoy na folder (subfolder ng recipe). Walang file = hindi isinasama.</summary>
    private static void AddMetricFileIn(string dir, string prefix, int metric, List<TrendMetricFile> target, StringBuilder sig)
    {
        var f = new FileInfo(Path.Combine(dir, TrendExport.MetricPictureName(prefix, metric)));
        if (!f.Exists) return;
        target.Add(new TrendMetricFile { Label = TrendMetrics.List[metric].Label, Path = f.FullName, Time = f.LastWriteTime });
        sig.Append(f.FullName).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
    }

    /// <summary>Idagdag ang png ng parameter kung umiiral (prefix: trend o master_trend). Walang file = hindi isinasama.</summary>
    private static void AddMetricFile(string trendDir, string prefix, int metric, List<TrendMetricFile> target, StringBuilder sig)
    {
        var f = new FileInfo(TrendPath(trendDir, prefix, TrendExport.MetricPictureName(prefix, metric)));   // subfolder = prefix (trend / master_trend)
        if (!f.Exists) return;
        target.Add(new TrendMetricFile { Label = TrendMetrics.List[metric].Label, Path = f.FullName, Time = f.LastWriteTime });
        sig.Append(f.FullName).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
    }

    /// <summary>
    /// Basahin ang sheet "Correlation" ng Master .xlsx (read-only, kinokopya muna sa memory para hindi makandado ang file):
    /// "Record" na linya sa itaas at ang table na may header Barcode | Actual | Master | Diff | Level.
    /// Kapag naka-lock o iba ang anyo, blangko lang ang bahaging ito (hindi nito sinisira ang card).
    /// </summary>
    private static void ReadMasterWorkbook(string path, EndorsementMachine m)
    {
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;

            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Correlation", out var ws)) return;

            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int header = 0;
            for (int r = 1; r <= last; r++)
            {
                var a = ws.Cell(r, 1).GetString().Trim();
                if (a == "Record" && m.MasterRecord == null) m.MasterRecord = ws.Cell(r, 2).GetString().Trim();
                if (a == "Barcode" && ws.Cell(r, 2).GetString().Trim() == "Actual") { header = r; break; }
            }
            if (header == 0) return;

            for (int r = header + 1; r <= last; r++)
            {
                var barcode = ws.Cell(r, 1).GetString().Trim();
                if (barcode.Length == 0) break;
                m.MasterRows.Add(new MasterReadingRow
                {
                    Barcode = barcode,
                    Actual = CellNumber(ws.Cell(r, 2)),
                    Master = CellNumber(ws.Cell(r, 3)),
                    Diff = CellNumber(ws.Cell(r, 4)),
                    Level = ws.Cell(r, 5).GetString().Trim()
                });
            }
        }
        catch (Exception ex)
        {
            m.MasterRows.Clear();
            ErrorTrap.Log("Endorsement master xlsx " + path, ex);
        }
    }

    private static double? CellNumber(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        if (cell.TryGetValue<double>(out var d)) return d;
        return double.TryParse(cell.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : null;
    }

    private static T? ReadJson<T>(string path, StringBuilder sig) where T : class
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists) return null;
            sig.Append(path).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(fs, Opt);
        }
        catch { return null; }      // naka-lock o sira ang file: "No data" muna, susubukan ulit
    }
}
