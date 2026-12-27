using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Text.RegularExpressions;
using BMWW;

namespace Dashboard;

// =====================================================================
//  Endorsement ng Dashboard (A-lite): kapareho ng pahina ng BMWW (EndorsementPage.xaml, naka-link),
//  pero READ-ONLY: binabasa lang ang Server path. Hindi ito nagre-render o nagsusulat ng PDF;
//  ang PDF ay ginagawa ng BMWW (kusa sa palitan ng shift, o Create Report) at binabasa lang dito para sa PRINT at EMAIL.
// =====================================================================

/// <summary>Shift times na isinulat ng BMWW: [Server path]\settings\shift_times.json</summary>
public class ShiftTimesJson
{
    public string DayStart { get; set; } = "06:50:00";
    public string DayEnd { get; set; } = "18:30:00";
    public string NightStart { get; set; } = "18:50:00";
    public string NightEnd { get; set; } = "06:30:00";
}

public static class DashShift
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    public static string FilePath(string serverPath) => Path.Combine(serverPath.Trim(), "settings", "shift_times.json");

    /// <summary>Basahin ang shift times. found = false kung wala pang file (default ang gagamitin: Morning 06:50 AM-06:30 PM).</summary>
    public static ShiftTimesJson Load(string serverPath, out bool found)
    {
        found = false;
        try
        {
            var path = FilePath(serverPath);
            if (!File.Exists(path)) return new ShiftTimesJson();
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var t = JsonSerializer.Deserialize<ShiftTimesJson>(fs, Opt);
            if (t == null) return new ShiftTimesJson();
            found = true;
            return t;
        }
        catch (Exception ex)
        {
            DashLog.Error("Shift times", ex);
            return new ShiftTimesJson();
        }
    }

    /// <summary>"HH:mm:ss" / "HH:mm" / 12-hour na oras -> segundo ng araw. Null kung hindi mabasa.</summary>
    private static int? Seconds(string? text, int fallback)
    {
        var s = (text ?? "").Trim();
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var d))
            return d.Hour * 3600 + d.Minute * 60 + d.Second;
        return fallback;
    }

    /// <summary>Kapareho ng MasterAnalysis.GetShiftOf ng BMWW.</summary>
    public static (string Name, string DayKey)? ShiftOf(DateTime date, ShiftTimesJson t)
    {
        int second = date.Hour * 3600 + date.Minute * 60 + date.Second;
        int dayStart = Seconds(t.DayStart, 24600) ?? 24600;
        int dayEnd = Seconds(t.DayEnd, 66600) ?? 66600;
        int nightStart = Seconds(t.NightStart, 67800) ?? 67800;
        int nightEnd = Seconds(t.NightEnd, 23400) ?? 23400;

        if (second >= dayStart && second <= dayEnd) return ("Morning", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (second >= nightStart) return ("Night", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (second <= nightEnd) return ("Night", date.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return null;
    }

    /// <summary>Kapareho ng ShiftClock.KeyAt: "yyyy-MM-dd|Morning" o "yyyy-MM-dd|Night"; sa gap, ang huling natapos na shift.</summary>
    public static string KeyAt(DateTime now, ShiftTimesJson t)
    {
        var cur = ShiftOf(now, t);
        if (cur != null) return cur.Value.DayKey + "|" + cur.Value.Name;
        for (int back = 1; back <= 24 * 60; back++)
        {
            var s = ShiftOf(now.AddMinutes(-back), t);
            if (s != null) return s.Value.DayKey + "|" + s.Value.Name;
        }
        return "";
    }

    public static string KeyNow(ShiftTimesJson t) => KeyAt(DateTime.Now, t);

    /// <summary>"2026-12-10|Night" -> "2026-12-10|Morning". Blangko kung hindi Night ang key.</summary>
    public static string DayShiftKeyOf(string shiftKey)
    {
        const string night = "|Night";
        if (string.IsNullOrEmpty(shiftKey) || !shiftKey.EndsWith(night, StringComparison.Ordinal)) return "";
        return shiftKey.Substring(0, shiftKey.Length - night.Length) + "|Morning";
    }

    /// <summary>NS endorsement: True kung ang lot ay nagsimula sa DS ng parehong araw (kapareho ng EndorsementLotScope ng BMWW).</summary>
    public static bool IsCombinedDayLot(DateTime? lotStart, ShiftTimesJson t, string shiftKey)
    {
        var dayKey = DayShiftKeyOf(shiftKey);
        if (dayKey.Length == 0 || !lotStart.HasValue || lotStart.Value.Year <= 1) return false;
        return KeyAt(lotStart.Value, t) == dayKey;
    }

    /// <summary>"2026-12-03|Morning" -> "Morning shift  |  2026-12-03".</summary>
    public static string Label(string key)
    {
        var p = key.Split('|');
        return p.Length == 2 ? $"{p[1]} shift  |  {p[0]}" : key;
    }
}

/// <summary>Bubuo ng EndorsementCard (ang card ng BMWW) mula sa DashMachine. Tinatawag sa UI thread (kailangan ang brushes at decode ng larawan).</summary>
public static class DashEndorsement
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Regex UnitName = new(@"^(?<w>[A-Za-z0-9]{5})(?<r>[A-Za-z0-9]{2})(?<b>[A-Za-z0-9])$", RegexOptions.Compiled);

    private static Brush Res(string key) => Palette.Get(key);
    private static string Time(DateTime? t) => t.HasValue && t.Value.Year > 1 ? t.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) : "-";
    private static string ShortTime(DateTime? t) => t.HasValue && t.Value.Year > 1 ? t.Value.ToString("yyyy-MM-dd hh:mm tt", Inv) : "-";
    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.0000", Inv) : "-";
    private static string Part(string barcode, string g) { var m = UnitName.Match((barcode ?? "").Trim()); return m.Success ? m.Groups[g].Value : ""; }

    private static Brush StatusWordBrush(string word) => (word ?? "").ToUpperInvariant() switch
    {
        "PASS" => Res("OkBrush"), "WARNING" => Res("WarnBrush"), "FAIL" => Res("BadBrush"), _ => Res("InkBrush")
    };

    private static Brush LevelWordBrush(string level) => (level ?? "").ToLowerInvariant() switch
    {
        "green" => Res("OkBrush"), "yellow" => Res("WarnBrush"), "red" => Res("BadBrush"), _ => Res("InkBrush")
    };

    /// <summary>Decode ng isang larawan; kapag pumalpak, nasa note ang dahilan.</summary>
    private static System.Windows.Media.ImageSource? Img(DashImage? i, out string note)
    {
        note = "";
        if (i == null) return null;
        if (i.Data == null) { note = $"cannot be loaded ({i.Error})"; return null; }
        var src = DashImageLoader.Decode(i.Data, out var err);
        if (src == null) note = $"cannot be loaded ({err})";
        return src;
    }

    public static List<EndorsementMetricImage> Metrics(DashMachine m, string prefix, Func<DateTime?, bool> include, string namePrefix = "")
    {
        var list = new List<EndorsementMetricImage>();
        foreach (var label in DashTrendMetrics.Labels)
        {
            var img = m.Images.FirstOrDefault(i => i.Caption == prefix + label);
            if (img == null || !include(img.Time)) continue;
            var src = Img(img, out var note);
            list.Add(new EndorsementMetricImage { Label = namePrefix + label, Source = src, Note = src == null ? note : "" });
        }
        return list;
    }

    public static string RecipeOf(DashResult r)
    {
        var n = Path.GetFileNameWithoutExtension(r.FileName);
        int i = n.LastIndexOf('@');
        return i < 0 ? "" : n[(i + 1)..];
    }

    /// <summary>Pinakabagong resulta ng bawat (kind, recipe), loob ng 12 oras mula sa pinakabago ng kind (All recipes lang may laman ang AllResults).</summary>
    public static List<DashResult> LatestPerRecipe(DashMachine m) =>
        m.AllResults.Where(r => RecipeOf(r).Length > 0)
            .GroupBy(r => r.Kind).SelectMany(kind =>
            {
                var newest = kind.Max(r => r.FileTime);
                return kind.Where(r => (newest - r.FileTime).TotalHours < 12)
                    .GroupBy(RecipeOf).Select(g => g.OrderByDescending(r => r.FileTime).First());
            }).ToList();

    public static ImageSource? ChartOf(DashResult r)
    {
        var png = Path.ChangeExtension(r.FilePath, ".png");
        if (!File.Exists(png)) return null;
        var data = DashImageLoader.Read("Recipe chart", png).Data;
        return data == null ? null : DashImageLoader.Decode(data, out _);
    }

    /// <summary>2+ recipe sa shift: isang dagdag na pahina (Master / Calibration) kada recipe. Kulang sa 2 = walang dagdag.</summary>
    public static List<EndorsementCard> RecipePages(DashMachine m, ShiftTimesJson shifts, string shiftKey)
    {
        var pages = new List<EndorsementCard>();
        var inShift = m.AllResults.Where(r => RecipeOf(r).Length > 0 && DashShift.KeyAt(r.FileTime, shifts) == shiftKey).ToList();
        var recipes = inShift.GroupBy(RecipeOf).OrderBy(g => g.Min(r => r.FileTime)).ToList();
        if (recipes.Count < 2) return pages;

        foreach (var g in recipes)
        {
            var master = g.Where(r => r.Kind == "Master").OrderByDescending(r => r.FileTime).FirstOrDefault();
            var cal = g.Where(r => r.Kind == "Calibration").OrderByDescending(r => r.FileTime).FirstOrDefault();
            var c = Build(m, shifts, shiftKey);
            c.Key += "|" + g.Key;
            c.Title += "  [" + g.Key + "]";
            c.ShiftLabel += "   |   RECIPE: " + g.Key;

            c.MasterText = master == null ? "No Master of this recipe in this shift." : $"Last Master: {master.Status} on {Time(master.FileTime)}";
            c.MasterLines = Lines(master);
            c.MasterRecord = master == null || master.Record.Length == 0 ? "" : "Record: " + master.Record;
            c.MasterFile = master?.FilePath ?? "";
            c.MasterFileName = master == null ? "" : master.FileName + "   (updated " + Time(master.FileTime) + ")";
            c.MasterImage = master == null ? null : ChartOf(master);
            c.MasterImageNote = "";
            c.CalibrationLines = Lines(cal);
            c.CalibrationRecord = cal == null ? "" : "Record: " + cal.Record;

            c.Kpis = new[] { (Label: "LAST MASTER", Result: master), (Label: "LAST CALIBRATION", Result: cal) }
                .Select(k => new EndorsementKpi
                {
                    Label = k.Label,
                    Value = k.Result?.Status ?? "",
                    Brush = k.Result == null ? Res("MutedBrush") : StatusWordBrush(k.Result.Status),
                    Sub = k.Result == null ? "None of this recipe in this shift" : Time(k.Result.FileTime)
                }).ToList();
            c.FailDetailMaster = c.FailDetailCalibration = c.MissingCalibration = "";

            // Trend, Repeatability at Lots: nasa unang pahina ng machine
            c.TrendNativeFactory = null; c.MasterTrendNativeFactory = null;
            c.TrendImage = null; c.TrendLatestImage = null; c.TrendMetrics = new(); c.MasterTrendMetrics = new();
            c.TrendText = "Trend and Repeatability: on the first page of this machine.";
            c.MasterRep.NoDataText = c.CalRep.NoDataText = "On the first page of this machine.";
            c.HasLots = false; c.LotText = "Lots: on the first page of this machine."; c.LotLines = new(); c.LotNow = "";
            pages.Add(c);
        }
        return pages;
    }

    private static List<MasterLine> Lines(DashResult? r) => (r?.Rows ?? new()).Select(x =>
    {
        var lvl = (x.Level ?? "").Trim();
        var tone = lvl.ToLowerInvariant() switch { "green" => "Ok", "yellow" => "Warn", "red" => "Bad", _ => "" };
        return new MasterLine
        {
            Barcode = x.Barcode, ActualText = Num(x.Actual), MasterText = Num(x.Master), DiffText = Num(x.Diff), Level = lvl,
            LevelBack = Res(tone.Length > 0 ? tone + "SoftBrush" : "SubtleBrush"), LevelFore = Res(tone.Length > 0 ? tone + "Brush" : "MutedBrush")
        };
    }).ToList();

    public static EndorsementCard Build(DashMachine m, ShiftTimesJson shifts, string shiftKey)
    {
        bool InShift(DateTime? t) => t.HasValue && t.Value.Year > 1 && DashShift.KeyAt(t.Value, shifts) == shiftKey;

        var card = new EndorsementCard
        {
            Title = $"{m.Pc}  -  {m.Sender}",
            Key = m.Pc + "|" + m.Sender,
            ShowActions = true,                        // sa screen: 1 png kada row na may scroll bar; may Open Path Directory
            ShiftLabel = DashShift.Label(shiftKey),
            GeneratedText = "Updated " + Time(DateTime.Now)
        };

        // status
        if (m.Status == null)
        {
            card.StatusText = "NO DATA";
            card.StatusBrush = Res("MutedBrush");
            card.StatusDetail = "No machine status file on the server yet.";
        }
        else
        {
            bool under = m.Status.State == "UNDER-MAINT";
            card.StatusText = m.Status.State;
            card.StatusBrush = Res(under ? "BadBrush" : "OkBrush");
            var detail = new List<string>();
            if (under && !string.IsNullOrWhiteSpace(m.Status.Reason)) detail.Add(m.Status.Reason);
            if (m.Status.Manual) detail.Add("set manually");
            detail.Add("updated " + Time(m.Status.UpdatedAt));
            card.StatusDetail = string.Join("   |   ", detail);
        }

        // master (ng shift na ito lang)
        var masterImg = m.Images.FirstOrDefault(i => i.Caption == ImgKeys.MasterChart);
        DateTime? masterTime = masterImg?.Time ?? m.Master?.FileTime;
        bool masterDateIn = m.Status != null && InShift(m.Status.LastMasterDate);
        bool masterIn = InShift(masterTime);

        var master = new List<string>();
        if (masterDateIn) master.Add($"Last Master: {m.Status!.LastMasterStatus} on {Time(m.Status.LastMasterDate)}");
        if (masterIn && m.StandardReading.HasValue) master.Add("Master unit standard reading: " + m.StandardReading.Value.ToString("0.0000", Inv)
            + "  (UCL " + (m.StandardReading.Value + 2).ToString("0.0000", Inv) + ", LCL " + (m.StandardReading.Value - 2).ToString("0.0000", Inv) + ")");
        card.MasterText = master.Count > 0 ? string.Join("   |   ", master) : "No Master yet in this shift.";
        // Sheet3 #8: dati, walang MASTER CHART ("No data") kapag ang Master ay wala sa shift na ito. Ngayon (screen ng Dashboard lang),
        // ipinapakita ang pinakabagong Master correl (data points) na may "(not in this shift)", kapareho ng Calibration chart.
        bool masterLatest = !masterIn && m.Master != null && m.Master.Rows.Count > 0;
        if (masterIn || masterLatest)
        {
            if (m.Master != null)
            {
                foreach (var r in m.Master.Rows)
                {
                    var lvl = (r.Level ?? "").Trim();
                    Brush back = Res("SubtleBrush"), fore = Res("MutedBrush");
                    if (lvl.Equals("Green", StringComparison.OrdinalIgnoreCase)) { back = Res("OkSoftBrush"); fore = Res("OkBrush"); }
                    else if (lvl.Equals("Yellow", StringComparison.OrdinalIgnoreCase)) { back = Res("WarnSoftBrush"); fore = Res("WarnBrush"); }
                    else if (lvl.Equals("Red", StringComparison.OrdinalIgnoreCase)) { back = Res("BadSoftBrush"); fore = Res("BadBrush"); }
                    card.MasterLines.Add(new MasterLine
                    {
                        Barcode = r.Barcode, ActualText = Num(r.Actual), MasterText = Num(r.Master), DiffText = Num(r.Diff),
                        Level = lvl, LevelBack = back, LevelFore = fore
                    });
                }
                card.MasterRecord = string.IsNullOrWhiteSpace(m.Master.Record) ? "" : "Record: " + m.Master.Record;
                if (masterLatest) card.MasterRecord += (card.MasterRecord.Length > 0 ? "  " : "") + "(not in this shift)";
                var masterRecipe = DashRecipe.Label(m.Master.FileName);       // aling recipe ang ipinapakita
                if (masterRecipe.Length > 0) card.MasterRecord += (card.MasterRecord.Length > 0 ? "  " : "") + masterRecipe;
                if (m.Master.FilePath.Length > 0)
                {
                    card.MasterFile = m.Master.FilePath;
                    card.MasterFileName = m.Master.FileName + "   (updated " + Time(m.Master.FileTime) + ")";
                }
            }
            if (masterImg != null)
            {
                card.MasterImage = Img(masterImg, out var note);
                if (card.MasterImage == null) card.MasterImageNote = "The Master chart image " + note + ": " + masterImg.Path;
            }
        }

        // Sheet 3 #8: Calibration correl chart (data points) - ang pinakabagong Calibration; bihira ang Calibration kaya hindi limitado sa shift na ito
        if (m.Calibration != null && m.Calibration.Rows.Count > 0)
        {
            foreach (var r in m.Calibration.Rows)
                card.CalibrationLines.Add(new MasterLine
                {
                    Barcode = r.Barcode, ActualText = Num(r.Actual), MasterText = Num(r.Master), DiffText = Num(r.Diff), Level = (r.Level ?? "").Trim()
                });
            var rec = string.IsNullOrWhiteSpace(m.Calibration.Record) ? "" : "Record: " + m.Calibration.Record;
            card.CalibrationRecord = rec + (InShift(m.Calibration.FileTime) ? "" : (rec.Length > 0 ? "  " : "") + "(not in this shift)");
            var calRecipe = DashRecipe.Label(m.Calibration.FileName);
            if (calRecipe.Length > 0) card.CalibrationRecord += (card.CalibrationRecord.Length > 0 ? "  " : "") + calRecipe;
        }

        // trend: master_trend.png (laging kasama), trend_latest.png (ng shift na ito lang), isang png kada parameter
        var mt = m.Images.FirstOrDefault(i => i.Caption == ImgKeys.MasterTrend);
        var tl = m.Images.FirstOrDefault(i => i.Caption == ImgKeys.LatestTrend);
        // Sa screen ng Dashboard, ipinapakita ang pinakabagong Trend kahit hindi ito galing sa shift na ito
        // (may paalala sa caption). Ang PDF / print ay gawa ng BMWW at shift lang ang laman, kaya hindi ito apektado.
        bool latestIn = tl != null;
        const string NotThisShift = "  (not in this shift)";

        // Pangalan ng Trend chart: ang Sender name na naka-set sa BMWW Settings + ang pangalan ng value (Trend limits)
        card.TrendMetrics = Metrics(m, ImgKeys.TrendMetricPrefix, _ => true, string.IsNullOrWhiteSpace(m.Sender) ? "" : m.Sender.Trim() + "  -  ");
        card.MasterTrendMetrics = Metrics(m, ImgKeys.MasterTrendMetricPrefix, _ => true);
        if (card.TrendMetrics.Count > 0)
        {
            var newest = m.Images.Where(i => i.Caption.StartsWith(ImgKeys.TrendMetricPrefix)).Max(i => i.Time);
            card.TrendMetricsCaption = "One chart per parameter  -  latest run, updated " + Time(newest) + (InShift(newest) ? "" : NotThisShift);
        }
        if (card.MasterTrendMetrics.Count > 0)
        {
            var newest = m.Images.Where(i => i.Caption.StartsWith(ImgKeys.MasterTrendMetricPrefix)).Max(i => i.Time);
            card.MasterTrendMetricsCaption = "One chart per parameter  -  all Data source 1, updated " + Time(newest);
        }

        if (mt != null)
        {
            card.TrendImageCaption = "master_trend.png  -  all Data source 1, updated " + Time(mt.Time);
            card.TrendImage = Img(mt, out var n1);
            if (card.TrendImage == null) card.MasterTrendNote = "master_trend.png " + n1 + ".";
        }
        if (latestIn)
        {
            card.TrendLatestCaption = "trend_latest.png  -  latest run, updated " + Time(tl!.Time) + (InShift(tl.Time) ? "" : NotThisShift);
            card.TrendLatestImage = Img(tl, out var n2);
            if (card.TrendLatestImage == null) card.TrendLatestNote = "trend_latest.png " + n2 + ".";
        }
        {
            var open = tl ?? m.Images.FirstOrDefault(i => i.Caption.StartsWith(ImgKeys.TrendMetricPrefix));
            if (open != null && open.Path.Length > 0) { card.TrendOpenFile = open.Path; card.TrendOpenName = System.IO.Path.GetFileName(open.Path); }
        }
        if (m.MasterTrendFile.Length > 0)
        {
            card.TrendFile = m.MasterTrendFile;
            card.TrendFileName = Path.GetFileName(m.MasterTrendFile) + "   (updated " + Time(File.GetLastWriteTime(m.MasterTrendFile)) + ")";
        }
        // Actual chart (data points, zoom, UCL / LCL) galing sa trend_latest.xlsx at master_trend.xlsx ng machine na ito, hindi png.
        // Kung wala pang xlsx (o walang point), ang png ang ipinapakita gaya ng dati.
        try
        {
            var senderName = string.IsNullOrWhiteSpace(m.Sender) ? "" : m.Sender.Trim() + "  -  ";
            if (m.LatestTrendSeries is { Points.Count: > 0 } latestSeries)
            {
                var cap = (m.LatestTrendFromMaster ? "Real data points from master_trend.xlsx (trend_latest.xlsx is not on the Server yet), updated " : "One chart per parameter  -  latest run, updated ") + Time(latestSeries.Updated) + (!m.LatestTrendFromMaster && DashRecipe.Chosen == DashRecipe.All ? "  (newest recipe)" : "") + (InShift(latestSeries.Updated) ? "" : NotThisShift);
                card.TrendNativeFactory = () => DashTrendChart.BuildAll(latestSeries, cap, senderName);
                card.TrendMetrics = new(); card.TrendLatestImage = null; card.TrendLatestNote = "";
            }
            if (m.MasterTrendSeries is { Points.Count: > 0 } masterSeries)
            {
                var shown = masterSeries.TotalPoints > masterSeries.Points.Count ? $"latest {masterSeries.Points.Count} of {masterSeries.TotalPoints} points, " : "";
                var recs = string.Join(", ", masterSeries.Points.Select(pt => pt.Recipe).Where(r => !string.IsNullOrEmpty(r)).Distinct());
                var cap = "One chart per parameter  -  all Data source 1 (" + shown + (recs.Length > 0 ? "recipes: " + recs + ", " : "") + "updated " + Time(masterSeries.Updated) + ")"
                    + (recs.Length == 0 && DashRecipe.Chosen == DashRecipe.All && m.Recipes.Count > 0 ? "  -  not combined: no per-recipe master_trend on the Server yet (Stop and Start BMWW_server_reader.bat)" : "");
                card.MasterTrendNativeFactory = () => DashTrendChart.BuildAll(masterSeries, cap, "Master trend  -  ");
                card.MasterTrendMetrics = new(); card.TrendImage = null; card.MasterTrendNote = "";
            }
            // Walang picture: kung walang data, ang dahilan lang ang ipinapakita
            if (card.TrendNativeFactory == null)
            {
                card.TrendMetrics = new(); card.TrendMetricsCaption = ""; card.TrendLatestImage = null; card.TrendLatestCaption = "";
                card.TrendLatestNote = m.LatestTrendNote;
            }
            if (card.MasterTrendNativeFactory == null)
            {
                card.MasterTrendMetrics = new(); card.MasterTrendMetricsCaption = ""; card.TrendImage = null; card.TrendImageCaption = "";
                card.MasterTrendNote = m.MasterTrendNote;
            }
        }
        catch (Exception ex) { DashLog.Error("Native endorsement trend " + m.Pc, ex); }
        card.TrendText = (mt == null && !latestIn && m.MasterTrendFile.Length == 0) ? "No data" : "";
        if (card.HasTrendMetrics || card.HasMasterTrendMetrics) card.TrendText = "";

        // lots: ONGOING na lahat, ang DONE na natapos sa shift na ito, at sa NS: ang lot na nagsimula sa DS ng parehong araw
        var lotRows = m.Lots == null
            ? new List<LotRowJson>()
            : m.Lots.Rows.Where(r => !m.Lots.NeedsBarcode(r)     // BARCODE-01: NO BARCODE (walang override) = hindi kasama
                && (r.Status == "ONGOING" || InShift(r.End ?? r.Start)
                || DashShift.IsCombinedDayLot(r.Start, shifts, shiftKey))).ToList();
        int noBarcodeExcluded = m.Lots == null ? 0 : m.Lots.Rows.Count(r => m.Lots.NeedsBarcode(r)
            && (r.Status == "ONGOING" || InShift(r.End ?? r.Start)));
        bool combinedDayLots = lotRows.Any(r => DashShift.IsCombinedDayLot(r.Start, shifts, shiftKey));
        if (m.Lots == null)
        {
            card.LotText = "No data";
        }
        else if (lotRows.Count == 0)
        {
            card.LotText = "No lots in this shift." + (noBarcodeExcluded > 0 ? $"  ({noBarcodeExcluded} NO BARCODE not included)" : "");
            card.LotUpdated = "Updated " + Time(m.Lots.UpdatedAt);
        }
        else
        {
            card.HasLots = true;
            card.LotOngoing = lotRows.Count(r => r.Status == "ONGOING");
            card.LotDone = lotRows.Count(r => r.Status == "DONE");
            card.LotUnknown = lotRows.Count(r => r.Unknown);
            card.LotTags = string.Join(",  ", lotRows.Where(r => !string.IsNullOrEmpty(r.Tag)).GroupBy(r => r.Tag).Select(g => $"{g.Key}: {g.Count()}"));
            var summary = $"ONGOING {card.LotOngoing}   |   DONE {card.LotDone}   |   WITHOUT BARCODE {card.LotUnknown}";
            if (noBarcodeExcluded > 0) summary += $"   |   {noBarcodeExcluded} NO BARCODE (not included)";
            if (combinedDayLots) summary += "   |   includes Morning (DS) lots";
            card.LotSummary = card.HasLotTags ? summary + "   |   Tags - " + card.LotTags : summary;
            int maxLines = combinedDayLots ? int.MaxValue : 10;     // combined (NS + DS): lahat ng lot, may scroll sa screen
            var ordered = lotRows.OrderByDescending(r => r.Status == "ONGOING").ThenByDescending(r => r.Start).ToList();
            card.LotLines = ordered.Take(maxLines).Select(r => new LotLine
            {
                Barcode = r.Unknown ? r.Barcode + (string.IsNullOrWhiteSpace(r.OverrideReason) ? "  (no barcode)" : "  (override)") : r.Barcode,
                Wafer = Part(string.IsNullOrWhiteSpace(r.FileUnit) ? r.Barcode : r.FileUnit, "w"), Rowbar = Part(string.IsNullOrWhiteSpace(r.FileUnit) ? r.Barcode : r.FileUnit, "r"), Block = Part(string.IsNullOrWhiteSpace(r.FileUnit) ? r.Barcode : r.FileUnit, "b"),
                BarType = r.Sliders.HasValue ? r.Sliders.Value.ToString(Inv) : "",
                Start = r.Start.ToString("MM-dd hh:mm tt", Inv),
                End = r.End.HasValue ? r.End.Value.ToString("MM-dd hh:mm tt", Inv) : "",
                Status = r.Status, Tag = r.Tag,
                StatusBrush = Res(r.Status == "ONGOING" ? "WarnBrush" : "OkBrush")
            }).ToList();
            if (ordered.Count > maxLines) card.LotMore = $"+ {ordered.Count - maxLines} more lot(s). See the Lot tracking tab for all of them.";
            card.LotUpdated = "Updated " + Time(m.Lots.UpdatedAt);
        }

        // KPI strip
        var kMaster = new EndorsementKpi { Label = "LAST MASTER", Brush = Res("MutedBrush"), Sub = "No Master in this shift" };
        if (masterDateIn)
        {
            kMaster.Value = m.Status!.LastMasterStatus.Length > 0 ? m.Status.LastMasterStatus : "-";
            kMaster.Brush = StatusWordBrush(m.Status.LastMasterStatus);
            kMaster.Sub = ShortTime(m.Status.LastMasterDate);
        }
        var kCal = new EndorsementKpi { Label = "LAST CALIBRATION", Brush = Res("MutedBrush"), Sub = "No Calibration in this shift" };
        if (m.Status != null && InShift(m.Status.LastCalibrationDate))
        {
            kCal.Value = m.Status.LastCalibrationPass ? "PASS" : "FAIL";
            kCal.Brush = Res(m.Status.LastCalibrationPass ? "OkBrush" : "BadBrush");
            kCal.Sub = ShortTime(m.Status.LastCalibrationDate);
        }
        // "All recipes" at 2+ recipe sa shift: FAIL kapag may FAIL na recipe (kapareho ng BMWW)
        if (DashRecipe.Effective.Length == 0)
        {
            card.FailDetailMaster = CombineRecipes(m.SenderDir, "Master", InShift, kMaster);
            card.FailDetailCalibration = CombineRecipes(m.SenderDir, "Calibration", InShift, kCal);
            card.MissingCalibration = NoCalibration(m.SenderDir, InShift);
            kMaster.Sub += EarlierNote(m.SenderDir, "Master", InShift);
            kCal.Sub += EarlierNote(m.SenderDir, "Calibration", InShift);
        }

        var kWorst = new EndorsementKpi { Label = "WORST SLIDER", Brush = Res("MutedBrush"), Sub = "No Master reading" };
        if (masterIn && m.Master != null)
        {
            var worst = m.Master.Rows.Where(r => r.Diff.HasValue).OrderByDescending(r => Math.Abs(r.Diff!.Value)).FirstOrDefault();
            if (worst != null)
            {
                kWorst.Value = worst.Barcode;
                kWorst.Brush = LevelWordBrush(worst.Level ?? "");
                kWorst.Sub = "diff " + Num(worst.Diff);
            }
        }
        // improvement_3 #10: inalis ang "LOTS NOW" card; redundant sa LOT MONITORING table sa ibaba (parehong ONGOING / DONE na data)
        card.Kpis = new List<EndorsementKpi> { kMaster, kCal, kWorst };
        return card;
    }

    /// <summary>Status ng pinakabagong Master / Calibration ng bawat recipe sa shift. Ibinabalik ang detalye ng FAIL (blangko = walang FAIL).</summary>
    private static string CombineRecipes(string senderDir, string kind, Func<DateTime?, bool> inShift, EndorsementKpi kpi)
    {
        try
        {
            var dir = Path.Combine(senderDir, "Correlation", kind);
            if (!Directory.Exists(dir)) return "";
            var runs = new DirectoryInfo(dir).EnumerateFiles("*.xlsx", SearchOption.AllDirectories)
                .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal) && inShift(f.LastWriteTime) && f.Name.Contains('@'))
                .GroupBy(f => { var n = Path.GetFileNameWithoutExtension(f.Name); return n[(n.LastIndexOf('@') + 1)..]; })
                .Select(g => (Recipe: g.Key, Status: CorrelStatus(g.OrderByDescending(f => f.LastWriteTimeUtc).First().FullName)))
                .ToList();
            if (runs.Count < 2) return "";
            foreach (var word in new[] { "FAIL", "WARNING" })
            {
                var hit = runs.Where(r => r.Status.Contains(word)).Select(r => r.Recipe).ToList();
                if (hit.Count == 0) continue;
                if (word == "WARNING" && kpi.Value == "FAIL") return "";
                kpi.Value = word; kpi.Brush = StatusWordBrush(word);
                kpi.Sub = "(" + string.Join(", ", hit) + "), " + hit.Count + " of " + runs.Count;
                return word == "FAIL" ? " " + kpi.Sub : "";
            }
        }
        catch (Exception ex) { DashLog.Error("Recipe status " + senderDir, ex); }
        return "";
    }

    /// <summary>Bilang ng naunang FAIL (.fails katabi ng xlsx) na napatungan ng bagong sukat sa shift.</summary>
    private static string EarlierNote(string senderDir, string kind, Func<DateTime?, bool> inShift)
    {
        try
        {
            var dir = Path.Combine(senderDir, "Correlation", kind);
            if (!Directory.Exists(dir)) return "";
            int n = 0;
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.fails", SearchOption.AllDirectories))
            {
                var xlsx = Path.ChangeExtension(f.FullName, ".xlsx");
                if (!File.Exists(xlsx) || !inShift(File.GetLastWriteTime(xlsx))) continue;
                n += Math.Max(0, File.ReadAllLines(f.FullName).Count(l => l.Trim().Length > 0) - (CorrelStatus(xlsx).Contains("FAIL") ? 1 : 0));
            }
            return n == 0 ? "" : "   |   " + n + " earlier FAIL";
        }
        catch (Exception ex) { DashLog.Error("Earlier FAIL " + senderDir, ex); return ""; }
    }

    private static string CorrelStatus(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var wb = new ClosedXML.Excel.XLWorkbook(fs);
        if (!wb.TryGetWorksheet("Correlation", out var ws)) return "";
        for (int r = 1; r <= 20; r++)
            if (ws.Cell(r, 1).GetString().Trim() == "Status") return ws.Cell(r, 2).GetString().Trim().ToUpperInvariant();
        return "";
    }

    /// <summary>Recipe na may Master pero walang Calibration sa shift (kapag 2+ recipe lang).</summary>
    private static string NoCalibration(string senderDir, Func<DateTime?, bool> inShift)
    {
        try
        {
            HashSet<string> Of(string kind)
            {
                var dir = Path.Combine(senderDir, "Correlation", kind);
                return !Directory.Exists(dir) ? new HashSet<string>() : new DirectoryInfo(dir).EnumerateFiles("*.xlsx", SearchOption.AllDirectories)
                    .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal) && inShift(f.LastWriteTime) && f.Name.Contains('@'))
                    .Select(f => { var n = Path.GetFileNameWithoutExtension(f.Name); return n[(n.LastIndexOf('@') + 1)..]; }).ToHashSet();
            }
            var master = Of("Master"); var cal = Of("Calibration");
            return master.Union(cal).Count() < 2 ? "" : string.Join(", ", master.Except(cal));
        }
        catch (Exception ex) { DashLog.Error("Recipe calibration " + senderDir, ex); return ""; }
    }
}

/// <summary>
/// PRINT at EMAIL ng Dashboard: ginagamit ang PINAKABAGONG PDF sa [Server path]\endorsement\ (gawa ng BMWW).
/// Hindi nagre-render at hindi nagsusulat ng anuman sa server.
/// </summary>
public static class DashReport
{
    public const string Folder = "endorsement";

    public static string? Root(string serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), Folder);

    /// <summary>Pinakabagong Endorsement_*.pdf (ayon sa date modified); null kung wala pa.</summary>
    public static string? LatestPdf(string serverPath)
    {
        var root = Root(serverPath);
        try
        {
            if (root == null || !Directory.Exists(root)) return null;
            return Directory.EnumerateFiles(root, "Endorsement_*.pdf", SearchOption.AllDirectories)
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception ex)
        {
            DashLog.Error("Latest endorsement pdf", ex);
            return null;
        }
    }

    /// <summary>Pinakabagong Endorsement_*.xlsx (gawa ng BMWW kasabay ng PDF); null kung wala pa. Hindi isinasama ang temp file ng Excel (~$).</summary>
    public static string? LatestXlsx(string serverPath)
    {
        var root = Root(serverPath);
        try
        {
            if (root == null || !Directory.Exists(root)) return null;
            return Directory.EnumerateFiles(root, "Endorsement_*.xlsx", SearchOption.AllDirectories)
                .Select(f => new FileInfo(f))
                .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception ex)
        {
            DashLog.Error("Latest endorsement xlsx", ex);
            return null;
        }
    }

    /// <summary>"Endorsement_2026-12-03-Morning.pdf" -> "2026-12-03-Morning".</summary>
    public static string LabelOf(string pdf)
    {
        var label = Path.GetFileNameWithoutExtension(pdf);
        return label.StartsWith("Endorsement_", StringComparison.OrdinalIgnoreCase) ? label.Substring("Endorsement_".Length) : label;
    }

    /// <summary>
    /// PRINT: ipinapadala ang PDF sa default na PDF app gamit ang "print" verb. Kung walang PDF app na sumusuporta nito,
    /// bubuksan ang PDF para i-print ng user (Ctrl+P). Ibabalik ang mensahe para sa user.
    /// </summary>
    public static (string Message, bool Bad) Print(string pdf)
    {
        try
        {
            Process.Start(new ProcessStartInfo(pdf) { Verb = "print", UseShellExecute = true, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            return ($"Sent {Path.GetFileName(pdf)} to the printer.", false);
        }
        catch (Exception)
        {
            try
            {
                Process.Start(new ProcessStartInfo(pdf) { UseShellExecute = true });
                return ($"Opened {Path.GetFileName(pdf)}. Press Ctrl+P there to print it.", false);
            }
            catch (Exception ex2)
            {
                DashLog.Error("Print endorsement", ex2);
                return ("Cannot print: " + ex2.Message, true);
            }
        }
    }

    public static string? EmailOutlook(string pdf, string subject, string body)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Outlook.Application");
            if (type == null)
            {
                Reveal(pdf);
                return "Outlook (desktop) was not found on this PC. The report folder was opened so you can attach the PDF yourself, or use the Gmail option.";
            }
            dynamic app = Activator.CreateInstance(type)!;
            dynamic mail = app.CreateItem(0);       // 0 = olMailItem
            mail.Subject = subject;
            mail.Body = body;
            mail.Attachments.Add(pdf);
            mail.Display(false);
            return null;
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement outlook", ex);
            Reveal(pdf);
            return "Outlook could not create the message (" + ex.Message + "). The report folder was opened so you can attach the PDF yourself.";
        }
    }

    public static string? EmailGmail(string pdf, string subject, string body)
    {
        try
        {
            var url = "https://mail.google.com/mail/?view=cm&fs=1&su=" + Uri.EscapeDataString(subject) + "&body=" + Uri.EscapeDataString(body);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            Reveal(pdf);
            return null;
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement gmail", ex);
            return "Gmail could not be opened: " + ex.Message;
        }
    }

    public static void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { DashLog.Error("Endorsement reveal " + path, ex); }
    }
}
