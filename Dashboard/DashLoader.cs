using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>
/// Binabasa ang lahat ng machine sa SERVER PATH (read-only; walang sinusulat o binabago sa server):
///   [Server]\sender\[PC]\[Sender]\machine_status\machine_status.json
///   [Server]\sender\[PC]\[Sender]\Correlation\Master\*.xlsx        (pinakabago)
///   [Server]\sender\[PC]\[Sender]\Correlation\Calibration\*.xlsx   (pinakabago)
///   [Server]\sender\[PC]\[Sender]\lot_tracking\lot_tracking.json
/// Walang file = walang data sa bahaging iyon (hindi nagka-crash). Tinatawag sa background thread.
/// Ang mga machine na walang nabago (parehong signature) ay hindi binabasa ulit, para magaan ang auto-refresh.
/// </summary>
public class DashLoader
{
    private const string SenderFolder = "sender";
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Dictionary<string, DashMachine> _cache = new(StringComparer.OrdinalIgnoreCase);
    // All recipes: nabasa nang Master / Calibration xlsx (path -> oras ng file + result), para hindi binabasa ulit ang hindi nagbago
    private readonly Dictionary<string, (long Ticks, DashResult Result)> _results = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _slowAt = new(StringComparer.OrdinalIgnoreCase);   // kailan huling sinuri ang mabibigat na file

    // Status / ongoing / lot ay sinusuri kada refresh (mabilis lumabas sa Dashboard);
    // ang Master / Calibration xlsx, trend at larawan ay kada ilang segundo lang (mas mabigat sa network).
    private const double SlowEverySeconds = 6;

    /// <summary>
    /// readFrom = lokal na kopya ng BMWW_server_reader.bat (ServerCache, kapareho ng laman ng server); doon binabasa ang mga file.
    /// Ang SenderDir ng bawat machine ay nananatiling ang totoong folder sa server (doon sumusulat ang Dashboard at doon binubuksan ang folder).
    /// Walang readFrom = direktang binabasa ang server (kapag hindi tumatakbo ang reader).
    /// </summary>
    public DashSnapshot Load(string serverPath, string? readFrom = null)
    {
        var snap = new DashSnapshot { Root = Path.Combine(serverPath.Trim(), SenderFolder), FromCache = readFrom != null };
        var readRoot = readFrom != null ? Path.Combine(readFrom, SenderFolder) : snap.Root;
        try
        {
            if (!Directory.Exists(readRoot)) return snap;
            snap.Reachable = true;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pcDir in Directory.EnumerateDirectories(readRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                foreach (var senderDir in Directory.EnumerateDirectories(pcDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var realSenderDir = Path.Combine(snap.Root, Path.GetFileName(pcDir), Path.GetFileName(senderDir));
                        snap.Machines.Add(LoadOne(pcDir, senderDir, realSenderDir));
                        seen.Add(senderDir);
                    }
                    catch (Exception ex) { DashLog.Error("Load " + senderDir, ex); }
                }

            foreach (var key in _cache.Keys.Where(k => !seen.Contains(k)).ToList()) _cache.Remove(key);
        }
        catch (Exception ex)
        {
            snap.Reachable = false;
            DashLog.Error("Load server", ex);
        }

        snap.Signature = string.Join("\n", snap.Machines.Select(m => m.Signature + "|" + m.OngoingKind + (m.NeedsUser ? "|!" : "")));     // nagbabago rin kapag nag-stale ang ongoing
        return snap;
    }

    private DashMachine LoadOne(string pcDir, string senderDir, string realSenderDir)
    {
        var statusFile = new FileInfo(Path.Combine(senderDir, "machine_status", "machine_status.json"));
        var ongoingFile = new FileInfo(Path.Combine(senderDir, "machine_status", "ongoing.json"));
        var lotFile = new FileInfo(Path.Combine(senderDir, "lot_tracking", "lot_tracking.json"));
        var unitFile = new FileInfo(Path.Combine(senderDir, "master_unit", "master_unit.json"));
        var unitProgressFile = new FileInfo(Path.Combine(senderDir, "master_unit", "master_unit_progress.json"));
        var cleanupFile = new FileInfo(Path.Combine(senderDir, "machine_status", "cleanup_next.json"));

        // mabilis na bahagi: 4 maliliit na file lang
        var head = Path.GetFileName(pcDir) + "/" + Path.GetFileName(senderDir) + "@" + DashRecipe.Chosen + "=";      // Sheet5 #182: nagbabago ang signature kapag nagpalit ng recipe
        var fastSb = new StringBuilder(head);
        foreach (var f in new[] { statusFile, ongoingFile, lotFile, unitFile, unitProgressFile, cleanupFile, new FileInfo(GroupOverrideStore.PathOf(senderDir)) })
            if (f.Exists) fastSb.Append(f.FullName).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
        var fast = fastSb.ToString();

        _cache.TryGetValue(senderDir, out var cached);
        _slowAt.TryGetValue(senderDir, out var lastSlow);
        bool slowDue = cached == null || (DateTime.UtcNow - lastSlow).TotalSeconds >= SlowEverySeconds;
        if (cached != null && !slowDue && cached.FastSignature == fast) return cached;      // walang nabago, hindi na sinuri ang mabibigat na file

        var masterFile = Newest(Path.Combine(senderDir, "Correlation", "Master"), DashRecipe.Effective);
        var calFile = Newest(Path.Combine(senderDir, "Correlation", "Calibration"), DashRecipe.Effective);
        var trendDir = Path.Combine(senderDir, "trend");
        var trendXlsx = new FileInfo(TrendPath(trendDir, "master_trend", "master_trend.xlsx"));
        var latestXlsx = LatestTrendXlsx(trendDir);      // S4-11 (kung wala pa ang trend_latest.xlsx: ang pinakabagong Excel ng Run Trend sa Server)

        // mga larawan: huling png ng Master at Calibration, at ang dalawang trend png
        var imageFiles = new List<(string Caption, FileInfo? File)>
        {
            (ImgKeys.MasterChart, NewestPng(Path.Combine(senderDir, "Correlation", "Master"), DashRecipe.Effective)),
            (ImgKeys.CalibrationChart, NewestPng(Path.Combine(senderDir, "Correlation", "Calibration"), DashRecipe.Effective)),
            (ImgKeys.MasterTrend, new FileInfo(TrendPath(trendDir, "master_trend", "master_trend.png"))),
            (ImgKeys.LatestTrend, new FileInfo(TrendPath(trendDir, "trend", "trend_latest.png"))),
        };
        // Endorsement: isang png kada parameter ng trend at ng master trend
        foreach (var label in DashTrendMetrics.Labels)
        {
            imageFiles.Add((ImgKeys.TrendMetricPrefix + label, new FileInfo(TrendPath(trendDir, "trend", DashTrendMetrics.FileName("trend", label)))));
            imageFiles.Add((ImgKeys.MasterTrendMetricPrefix + label, new FileInfo(TrendPath(trendDir, "master_trend", DashTrendMetrics.FileName("master_trend", label)))));
        }

        // All recipes (combined): ang master_trend.xlsx ng bawat recipe folder (kasama ang (no recipe)) ay pinagsasama sa isang chart
        var combined = string.Equals(DashRecipe.Chosen, DashRecipe.All, StringComparison.Ordinal) ? DashRecipe.MasterTrendFiles(trendDir) : new List<(string Recipe, FileInfo File)>();

        // All recipes: lahat ng Master / Calibration xlsx, hindi lang ang pinakabago
        var allFiles = new List<(string Kind, FileInfo File)>();
        if (string.Equals(DashRecipe.Chosen, DashRecipe.All, StringComparison.Ordinal))
            foreach (var kind in new[] { "Master", "Calibration" })
                allFiles.AddRange(AllXlsx(Path.Combine(senderDir, "Correlation", kind)).Select(f => (kind, f)));

        var sig = new StringBuilder();
        foreach (var f in allFiles.Select(a => (FileInfo?)a.File).Concat(new FileInfo?[] { masterFile, calFile, trendXlsx, latestXlsx }).Concat(combined.Select(cf => (FileInfo?)cf.File)).Concat(imageFiles.Select(i => i.File)))
            if (f != null && f.Exists) sig.Append(f.FullName).Append('|').Append(f.LastWriteTimeUtc.Ticks).Append(';');
        var slow = sig.ToString();
        _slowAt[senderDir] = DateTime.UtcNow;

        if (cached != null && cached.SlowSignature == slow)
        {
            if (cached.FastSignature == fast) return cached;

            // ang mabibigat na file ay hindi nagbago: status, ongoing, lot at master unit lang ang muling babasahin
            var fresh = cached.ShallowCopy();
            fresh.FastSignature = fast;
            fresh.Signature = fast + slow;
            fresh.Status = ReadJson<StatusJson>(statusFile);
            fresh.Ongoing = ReadJson<OngoingJson>(ongoingFile);
            fresh.Lots = ReadJson<LotStateJson>(lotFile);
            fresh.GroupOverrides = GroupOverrideStore.Read(senderDir);
            fresh.RowEdits = RowEditStore.Read(senderDir);
            fresh.StandardReading = ReadJson<MasterUnitJson>(unitFile)?.StandardReading;
            fresh.UnitProgress = ReadJson<MasterUnitProgressJson>(unitProgressFile);
            fresh.CleanupNext = ReadJson<CleanupNextJson>(cleanupFile);
            _cache[senderDir] = fresh;
            return fresh;
        }
        var signature = fast + slow;

        var m = new DashMachine
        {
            Pc = Path.GetFileName(pcDir),
            Sender = Path.GetFileName(senderDir),
            Signature = signature,
            FastSignature = fast,
            SlowSignature = slow,
            Status = ReadJson<StatusJson>(statusFile),
            Ongoing = ReadJson<OngoingJson>(ongoingFile),
            Master = masterFile == null ? null : ReadResult(masterFile, "Master"),
            Calibration = calFile == null ? null : ReadResult(calFile, "Calibration"),
            Lots = ReadJson<LotStateJson>(lotFile),
            GroupOverrides = GroupOverrideStore.Read(senderDir),
            RowEdits = RowEditStore.Read(senderDir),
            Recipes = DashRecipe.Find(senderDir),
            SenderDir = realSenderDir,
            StandardReading = ReadJson<MasterUnitJson>(unitFile)?.StandardReading,
            UnitProgress = ReadJson<MasterUnitProgressJson>(unitProgressFile),
            CleanupNext = ReadJson<CleanupNextJson>(cleanupFile),
            MasterTrendFile = trendXlsx.Exists ? trendXlsx.FullName : "",
            // S4-11: data ng native chart (binabasa lang kapag nagbago ang file; ang cache ang gamit kung hindi)
            MasterTrendSeries = combined.Count > 0 ? DashTrendReader.ReadCombined(combined.Select(cf => (cf.Recipe, cf.File.FullName)))
                                                   : trendXlsx.Exists ? DashTrendReader.Read(trendXlsx.FullName) : null,
            LatestTrendSeries = latestXlsx.Exists ? DashTrendReader.Read(latestXlsx.FullName) : null,
        };
        // Totoong chart lang (data points), hindi picture: kung walang mabasang trend_latest.xlsx, ang data ng master_trend.xlsx ang gagamitin.
        // Kung wala talaga, nakasulat ang dahilan at ang file na hinanap (para alam kung ano ang kulang).
        if (m.LatestTrendSeries is not { Points.Count: > 0 } && m.MasterTrendSeries is { Points.Count: > 0 })
        {
            m.LatestTrendSeries = m.MasterTrendSeries;
            m.LatestTrendFromMaster = true;
        }
        if (m.LatestTrendSeries is not { Points.Count: > 0 })
            m.LatestTrendNote = !latestXlsx.Exists
                ? $"No trend data on the Server yet: trend_latest.xlsx (or trend-*.xlsx) is not in {Path.Combine(trendDir, "trend")} and there is no readable master_trend.xlsx. Run Trend in BMWW once."
                : $"Cannot read any data point from {latestXlsx.FullName} (see dashboard.log).";
        if (m.MasterTrendSeries is not { Points.Count: > 0 })
            m.MasterTrendNote = !trendXlsx.Exists
                ? $"No master_trend.xlsx on the Server yet ({trendXlsx.FullName}). Update master_trend in BMWW once."
                : $"Cannot read any data point from {trendXlsx.FullName} (see dashboard.log).";
        foreach (var (caption, file) in imageFiles)
            if (file != null && file.Exists) m.Images.Add(DashImageLoader.Read(caption, file.FullName));
        bool anyReadFailed = false;
        foreach (var (kind, file) in allFiles)
        {
            var ticks = file.LastWriteTimeUtc.Ticks;
            DashResult result;
            if (_results.TryGetValue(file.FullName, out var hit) && hit.Ticks == ticks) result = hit.Result;
            else
            {
                result = ReadResult(file, kind);
                if (result.ReadFailed) { anyReadFailed = true; continue; }
                _results[file.FullName] = (ticks, result);
            }
            if (result.Rows.Count > 0 || result.Status.Length > 0) m.AllResults.Add(result);      // walang "Correlation" sheet = hindi result
        }
        // Sheet 3 #7: kapag hindi nabasa ang Master / Calibration xlsx (naka-lock habang sinusulat), huwag itong i-cache bilang "walang laman":
        // ibang signature para mabasa ulit sa susunod, at ibang signature rin ang kapag nabasa na para mag-update ang screen.
        if (anyReadFailed || m.Master?.ReadFailed == true || m.Calibration?.ReadFailed == true)
        {
            m.SlowSignature = slow + "|retry";
            m.Signature = fast + m.SlowSignature;
        }
        _cache[senderDir] = m;
        return m;
    }

    /// <summary>
    /// trend_latest.xlsx ng huling Run Trend. Kung wala pa (hindi pa nagpapatakbo ng Run Trend mula nang idagdag ito), ang pinakabagong
    /// dated Excel ng Run Trend sa Server (trend\trend\[petsa]\trend-....xlsx; parehong layout), para tunay na chart at data points pa rin ang
    /// ipakita at hindi png. Walang sinusulat dito.
    /// </summary>
    private static FileInfo LatestTrendXlsx(string trendDir)
    {
        // Sheet5 #182: may piniling recipe = trend\\trend\\[recipe] lang
        var trendSub = DashRecipe.Effective.Length > 0 ? Path.Combine(trendDir, "trend", DashRecipe.Effective) : Path.Combine(trendDir, "trend");
        var main = new FileInfo(Path.Combine(trendSub, "trend_latest.xlsx"));
        if (main.Exists) return main;
        try
        {
            var dir = trendSub;
            if (Directory.Exists(dir))
            {
                var dated = new DirectoryInfo(dir).EnumerateFiles("trend-*.xlsx", SearchOption.AllDirectories)
                    .Where(f => !f.Name.StartsWith("~", StringComparison.Ordinal))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (dated != null) return dated;
            }
        }
        catch (Exception ex) { DashLog.Error("Latest trend xlsx fallback", ex); }
        return main;
    }

    // Trend at Master trend ay may sariling subfolder (trend\trend, trend\master_trend); kung wala pa roon, ang dating lugar (trend\).
    private static string TrendPath(string trendDir, string subFolder, string fileName)
    {
        // Sheet5 #182: may piniling recipe = ang subfolder ng recipe lang (kung wala roon, walang data para sa recipe na iyon; hindi ihahalo ang iba)
        if (DashRecipe.Effective.Length > 0) return Path.Combine(trendDir, subFolder, DashRecipe.Effective, fileName);
        var p = Path.Combine(trendDir, subFolder, fileName);
        return File.Exists(p) ? p : Path.Combine(trendDir, fileName);
    }

    private static FileInfo? NewestPng(string dir, string recipe = "")
    {
        if (!Directory.Exists(dir)) return null;
        return new DirectoryInfo(dir).EnumerateFiles("*.png", SearchOption.AllDirectories)
            .Where(f => !f.Name.EndsWith("-compare.png", StringComparison.OrdinalIgnoreCase))
            .Where(f => DashRecipe.FileIs(f.Name, recipe))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault();
    }

    /// <summary>Lahat ng result xlsx sa folder, pinakabago muna.</summary>
    private static List<FileInfo> AllXlsx(string dir) =>
        !Directory.Exists(dir) ? new() : new DirectoryInfo(dir).EnumerateFiles("*.xlsx", SearchOption.AllDirectories)
            .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();

    private static FileInfo? Newest(string dir, string recipe = "")
    {
        if (!Directory.Exists(dir)) return null;
        return new DirectoryInfo(dir).EnumerateFiles("*.xlsx", SearchOption.AllDirectories)
            .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))      // ~$ = temp file ng Excel
            .Where(f => DashRecipe.FileIs(f.Name, recipe))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault();
    }

    private static T? ReadJson<T>(FileInfo file) where T : class
    {
        try
        {
            if (!file.Exists) return null;
            using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<T>(fs, Opt);
        }
        catch (Exception ex)
        {
            DashLog.Error("Read json " + file.FullName, ex);       // naka-lock o sira ang file: susubukan ulit sa susunod na refresh
            return null;
        }
    }

    /// <summary>
    /// Basahin ang sheet "Correlation": mga linyang Record / Shift / Status / R Square / Slope... sa itaas,
    /// at ang table na may header Barcode | Actual | Master | Diff | Level. Kinokopya muna sa memory para hindi makandado ang file.
    /// </summary>
    private static DashResult ReadResult(FileInfo file, string kind)
    {
        var r = new DashResult { Kind = kind, FileName = file.Name, FilePath = file.FullName, FileTime = file.LastWriteTime };
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;

            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Correlation", out var ws)) return r;

            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int header = 0;
            for (int row = 1; row <= last; row++)
            {
                var key = ws.Cell(row, 1).GetString().Trim();
                var val = ws.Cell(row, 2).GetString().Trim();
                if (key == "Barcode" && val == "Actual") { header = row; break; }

                switch (key)
                {
                    case "Record" when r.Record.Length == 0: r.Record = val; break;
                    case "Shift" when r.Shift.Length == 0: r.Shift = val; break;
                    case "Status" when r.Status.Length == 0: r.Status = val; break;
                    case "R Square": r.RSquare = val; break;
                    case "Slope": r.Slope = val; break;
                    case "Intercept": r.Intercept = val; break;
                    case "Actual AVG": r.ActualAvg = val; break;
                    case "Master AVG": r.MasterAvg = val; break;
                    case "Mean Offset": r.MeanOffset = val; break;
                    case "Stdev": r.Stdev = val; break;
                    case "CV": r.Cv = val; break;
                    case "Trend Slope": r.TrendSlope = val; break;
                    case "Trend Intercept": r.TrendIntercept = val; break;
                    case "Trend R2": r.TrendR2 = val; break;
                }
            }

            if (header == 0) return r;
            for (int row = header + 1; row <= last; row++)
            {
                var barcode = ws.Cell(row, 1).GetString().Trim();
                if (barcode.Length == 0) break;
                r.Rows.Add(new DashReading
                {
                    Barcode = barcode,
                    Actual = CellNumber(ws.Cell(row, 2)),
                    Master = CellNumber(ws.Cell(row, 3)),
                    Diff = CellNumber(ws.Cell(row, 4)),
                    Level = ws.Cell(row, 5).GetString().Trim(),
                });
            }

            if (string.Equals(kind, "Calibration", StringComparison.OrdinalIgnoreCase)) FillCalibrationStats(r);
        }
        catch (Exception ex)
        {
            r.Rows.Clear();
            r.ReadFailed = true;
            DashLog.Error("Read xlsx " + file.FullName, ex);
        }
        return r;
    }

    /// <summary>
    /// Sheet 4 #2: ang Calibration file ay walang Mean Offset / Stdev / CV (Master file lang ang meron). Kapag blangko, kinukuwenta mula sa readings:
    /// Mean Offset = Actual AVG - Master AVG (kapareho ng BMWW > Calibration), Stdev = sample stdev ng Diff, CV = Stdev / Actual AVG x 100.
    /// Hindi ginagalaw ang value na galing sa file.
    /// </summary>
    private static void FillCalibrationStats(DashResult r)
    {
        try
        {
            var act = r.Rows.Where(x => x.Actual.HasValue).Select(x => x.Actual!.Value).ToList();
            var mas = r.Rows.Where(x => x.Master.HasValue).Select(x => x.Master!.Value).ToList();
            double? aAvg = double.TryParse(r.ActualAvg, NumberStyles.Float, Inv, out var a) ? a : act.Count > 0 ? act.Average() : null;
            double? mAvg = double.TryParse(r.MasterAvg, NumberStyles.Float, Inv, out var m) ? m : mas.Count > 0 ? mas.Average() : null;
            string F(double v) => v.ToString("0.######", Inv);

            if (string.IsNullOrWhiteSpace(r.MeanOffset) && aAvg.HasValue && mAvg.HasValue)
                r.MeanOffset = F(aAvg.Value - mAvg.Value);

            var diffs = r.Rows.Where(x => x.Diff.HasValue).Select(x => x.Diff!.Value).ToList();
            if (diffs.Count >= 2 && (string.IsNullOrWhiteSpace(r.Stdev) || string.IsNullOrWhiteSpace(r.Cv)))
            {
                double mean = diffs.Average();
                double sd = Math.Sqrt(diffs.Sum(d => (d - mean) * (d - mean)) / (diffs.Count - 1));
                if (string.IsNullOrWhiteSpace(r.Stdev)) r.Stdev = F(sd);
                if (string.IsNullOrWhiteSpace(r.Cv) && aAvg.HasValue && aAvg.Value != 0) r.Cv = F(sd / aAvg.Value * 100);
            }
        }
        catch { /* iwanan na blangko */ }
    }

    private static double? CellNumber(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        if (cell.TryGetValue<double>(out var d)) return d;
        return double.TryParse(cell.GetString(), NumberStyles.Float, Inv, out d) ? d : null;
    }
}
