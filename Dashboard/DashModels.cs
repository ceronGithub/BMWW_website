using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Dashboard;

// ================= Raw data (galing sa server, read-only) =================

/// <summary>Laman ng machine_status.json (kapareho ng MachineStatusData ng BMWW; mga kailangan lang ng Dashboard).</summary>
public class StatusJson
{
    public string Machine { get; set; } = "";
    public string Sender { get; set; } = "";
    public string State { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool Manual { get; set; }
    public int FailCount { get; set; }
    public string LastMasterStatus { get; set; } = "";
    public DateTime? LastMasterDate { get; set; }
    public DateTime? LastCalibrationDate { get; set; }
    public bool LastCalibrationPass { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Laman ng machine_status\ongoing.json (isinulat ng BMWW). Kind blangko = walang ongoing.</summary>
public class OngoingJson
{
    public string Kind { get; set; } = "";
    public DateTime Since { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool UserInput { get; set; }              // ALARM: may window na naghihintay ng user input (Settings > Alarm ng BMWW)
    public string AlarmWindow { get; set; } = "";
    public bool Running { get; set; }               // S6-06: tumatakbo na ang machine (Stop button), bago pa isulat ang CSV
}

/// <summary>Isang row ng lot_tracking.json.</summary>
public class LotRowJson
{
    public bool Extended { get; set; }               // sinukat habang EXTENDED ang shift (galing sa BMWW)
    public string Id { get; set; } = "";             // [DS2|DS3]|[key]; para sa manual na group (group_overrides.json)
    public string Source { get; set; } = "";
    public string Barcode { get; set; } = "";
    public bool Unknown { get; set; }
    public string OverrideReason { get; set; } = "";   // BARCODE-01: dahilan ng OVERRIDE galing sa BMWW (blangko = walang override)
    public bool BarcodeExempt { get; set; }            // BARCODE-02: lumang UNKNOWN na lot (bago ang rule)
    public DateTime? OverrideAt { get; set; }
    public string OverrideBy { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime? End { get; set; }
    public string Status { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Note { get; set; } = "";
    public string Group { get; set; } = "";
    public double? Average { get; set; }
    public int? Sliders { get; set; }                // slider count ng data file (bar type); para sa Endorsement
    public string Operator { get; set; } = "";       // Lot Monitoring: manual input sa BMWW
    public string BarType { get; set; } = "";        // Lot Monitoring: manual LB / MB (blangko = galing sa slider count)
    public string Recipe { get; set; } = "";         // Sheet5: HostRecipe (Data source 5 ng BMWW, Current.ini) nang nagsimula ang measurement
    public string Project { get; set; } = "";
    public string ProjectModel { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string Type { get; set; } = "";           // Auto lot tracking: LOT / TRIAL / MIT (galing sa BMWW)
    public string RecipeBar { get; set; } = "";      // LB / MB galing sa recipe (Long / Middle)
    public string? ImageFile { get; set; }           // larawang inattach ng user: [Server]\sender\[PC]\[Sender]\lot_tracking\images\[ImageFile]
    public DateTime? UpdatedAt { get; set; }         // huling pagbabago ng DATA file habang ONGOING ("updating" indicator)
    public string FileUnit { get; set; } = "";       // lot unit mula sa pangalan ng file (hiwalay sa Barcode ng lot)
    public string LotUnitEdit { get; set; } = "";    // manual na Lot unit / Wafer / Rowbar No. / Block / Meas. No. galing sa BMWW (blangko = galing sa barcode)
    public string WaferEdit { get; set; } = "";
    public string RowbarEdit { get; set; } = "";
    public string BlockEdit { get; set; } = "";
    public int? MeasNoEdit { get; set; }
    public string MuResult { get; set; } = "";       // Master Unit PASS / FAIL (galing sa BMWW)
    public double? MuValue { get; set; }
    public double? MuCl { get; set; }
    public double? MuUcl { get; set; }
    public double? MuLcl { get; set; }
}

public class LotStateJson
{
    public DateTime UpdatedAt { get; set; }
    public bool BarcodeRuleOn { get; set; }            // BARCODE-02: false = hindi pa naka-update ang BMWW ng machine; walang hihinging barcode

    /// <summary>NO BARCODE: walang barcode, walang override, hindi lumang lot, at naipatupad na ng BMWW ng machine ang rule.</summary>
    public bool NeedsBarcode(LotRowJson r) => BarcodeRuleOn && r.Unknown && !r.BarcodeExempt && string.IsNullOrWhiteSpace(r.OverrideReason);
    public List<LotRowJson> Rows { get; set; } = new();
}

/// <summary>Isang slider sa table ng Master / Calibration (Barcode, Actual, Master, Diff, Level).</summary>
public class DashReading
{
    public string Barcode { get; set; } = "";
    public double? Actual { get; set; }
    public double? Master { get; set; }
    public double? Diff { get; set; }
    public string Level { get; set; } = "";
}

/// <summary>Pinakabagong Master o Calibration na nasa server (galing sa .xlsx, sheet "Correlation").</summary>
public class DashResult
{
    public string Kind { get; set; } = "";          // "Master" o "Calibration"
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public DateTime FileTime { get; set; }
    public string Status { get; set; } = "";        // PASS / WARNING / FAIL
    public string Record { get; set; } = "";
    public string Shift { get; set; } = "";
    public string RSquare { get; set; } = "";
    public string Slope { get; set; } = "";
    public string Intercept { get; set; } = "";
    public string ActualAvg { get; set; } = "";
    public string MasterAvg { get; set; } = "";
    // 6 na value ng Trend (galing sa Master file); blangko kung wala (hal. Calibration)
    public string MeanOffset { get; set; } = "";
    public string Stdev { get; set; } = "";
    public string Cv { get; set; } = "";
    public string TrendSlope { get; set; } = "";
    public string TrendIntercept { get; set; } = "";
    public string TrendR2 { get; set; } = "";
    public List<DashReading> Rows { get; set; } = new();
    /// <summary>True kapag hindi nabasa ang xlsx (naka-lock / kasusulat pa lang); hindi ito dapat ma-cache.</summary>
    public bool ReadFailed { get; set; }
}

public class DashMachine
{
    /// <summary>All recipes: lahat ng nasukat na Master at Calibration (pinakabago muna). Blangko kapag may piniling recipe.</summary>
    public List<DashResult> AllResults { get; set; } = new();

    public string Pc { get; set; } = "";
    public string Sender { get; set; } = "";
    public StatusJson? Status { get; set; }
    public OngoingJson? Ongoing { get; set; }

    /// <summary>Master / Calibration / Master Unit / Lot na kasalukuyang minemeasure; blangko kung wala o luma na ang heartbeat (BMWW na-off).</summary>
    public string OngoingKind =>
        Ongoing != null && (DateTime.Now - Ongoing.UpdatedAt).TotalSeconds < 60
            ? (Ongoing.Kind.Length > 0 ? Ongoing.Kind : Ongoing.Running ? "Measurement" : "")      // S6-06: "Measurement" = tumatakbo na pero wala pang CSV (hindi pa alam kung Master / Calibration / Lot)
            : "";

    /// <summary>ALARM: gaano katagal (segundo) pinaniniwalaan ang USER INPUT mula sa huling heartbeat ng BMWW (nagsusulat kada 2 segundo).</summary>
    public const double AlarmFreshSeconds = 30;

    /// <summary>S6-01: may window (Settings > Alarm, kasama ang error dialog) na naghihintay ng user; kahit anong klase ng measurement (Master / Calibration / Master Unit / Lot).</summary>
    public bool NeedsUser => Ongoing is { UserInput: true } && (DateTime.Now - Ongoing.UpdatedAt).TotalSeconds < AlarmFreshSeconds;
    public string NeedsUserWindow => Ongoing?.AlarmWindow ?? "";

    /// <summary>S6-08: kung ano ang minemeasure ngayon (barcode / wafer ng ONGOING lot, o master slider ng Master Unit); blangko kung hindi alam.</summary>
    public string MeasuringDetail
    {
        get
        {
            try
            {
                var kind = OngoingKind;
                if (kind == "Master Unit")
                {
                    var it = UnitProgress?.Items.Where(i => i.Ongoing && (DateTime.Now - i.Latest).TotalMinutes <= 30).OrderByDescending(i => i.Latest).FirstOrDefault();
                    return it == null ? "" : $"Master unit {it.Barcode}  (run {Math.Min(UnitProgress!.Needed, it.Complete + 1)} of {UnitProgress.Needed})";
                }
                if (kind == "Lot" || kind == "Measurement")
                {
                    var r = Lots?.Rows.Where(x => string.Equals((x.Status ?? "").Trim(), "ONGOING", StringComparison.OrdinalIgnoreCase) && (DateTime.Now - (x.UpdatedAt ?? x.Start)).TotalMinutes <= 30)
                        .OrderByDescending(x => x.Start).FirstOrDefault();
                    if (r != null) return "Barcode " + r.Barcode + (string.IsNullOrWhiteSpace(r.Group) ? "" : "  |  Wafer " + r.Group);
                }
            }
            catch { /* indication lang */ }
            return "";
        }
    }

    /// <summary>S5: huling senyales ng data ng machine (status, lot, ongoing, Master / Calibration file). Null = wala pang data.</summary>
    public DateTime? LastDataAt
    {
        get
        {
            var all = new List<DateTime?> { Status?.UpdatedAt, Lots?.UpdatedAt, Ongoing?.UpdatedAt, Master?.FileTime, Calibration?.FileTime };
            if (Lots != null && Lots.Rows.Count > 0) all.Add(Lots.Rows.Max(x => x.End ?? x.Start));
            var valid = all.Where(t => t.HasValue && t.Value.Year > 2000).Select(t => t!.Value).ToList();
            return valid.Count == 0 ? null : valid.Max();
        }
    }

    public DashResult? Master { get; set; }
    public DashResult? Calibration { get; set; }
    public LotStateJson? Lots { get; set; }
    public Dictionary<string, string> GroupOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);   // manual na group (lot_tracking\group_overrides.json)
    public RowEditData RowEdits { get; set; } = new();           // S4-16: Operator / Bar type / Tag na itinakda sa Dashboard (lot_tracking\row_edits.json)
    public MasterUnitProgressJson? UnitProgress { get; set; }
    public CleanupNextJson? CleanupNext { get; set; }          // machine_status\cleanup_next.json: susunod na cleanup ng machine (S4-10)
    public List<DashImage> Images { get; set; } = new();     // Master, Calibration at Trend na larawan

    // para sa Endorsement tab
    public string SenderDir { get; set; } = "";
    public double? StandardReading { get; set; }             // master unit standard reading (master_unit.json)
    public List<string> Recipes { get; set; } = new();       // Sheet5 #182: mga recipe na nakita sa Server para sa machine na ito
    public string MasterTrendFile { get; set; } = "";        // trend\master_trend.xlsx (blangko kung wala)
    public DashTrendSeries? MasterTrendSeries { get; set; }  // S4-11: data ng master_trend.xlsx para sa native chart (null = wala pa; png ang gagamitin)
    public DashTrendSeries? LatestTrendSeries { get; set; }  // S4-11: data ng trend_latest.xlsx (isinusulat ng BMWW sa server tuwing Run Trend)
    public bool LatestTrendFromMaster { get; set; }          // walang trend_latest.xlsx: ang totoong data ng master_trend.xlsx ang ginamit sa Trend chart
    public string LatestTrendNote { get; set; } = "";        // dahilan kung bakit walang Trend chart (blangko kung may chart)
    public string MasterTrendNote { get; set; } = "";        // dahilan kung bakit walang Master trend chart

    /// <summary>Pangalan + oras ng mga file; kapag nagbago, nagbago ang laman sa server.</summary>
    public string Signature { get; set; } = "";

    /// <summary>Signature ng maliliit na file (status, ongoing, lot, master unit): sinusuri kada refresh.</summary>
    public string FastSignature { get; set; } = "";

    /// <summary>Signature ng mabibigat na file (Master / Calibration xlsx, trend, larawan): sinusuri kada ilang segundo lang.</summary>
    public string SlowSignature { get; set; } = "";

    /// <summary>Kopya na may parehong Master / Calibration / larawan (hindi na binabasa ulit); ang status, ongoing at lot lang ang papalitan.</summary>
    public DashMachine ShallowCopy() => (DashMachine)MemberwiseClone();

    public string Name => Pc + " / " + Sender;
}

/// <summary>Bahagi lang ng master_unit.json na kailangan ng Dashboard.</summary>
public class MasterUnitJson
{
    public double? StandardReading { get; set; }
}

/// <summary>master_unit\master_unit_progress.json (isinulat ng BMWW): ilang run na ang tapos sa bawat master slider.</summary>
public class MasterUnitProgressJson
{
    public int Needed { get; set; } = 5;
    public List<MasterUnitProgressItemJson> Items { get; set; } = new();
}

public class MasterUnitProgressItemJson
{
    public string Barcode { get; set; } = "";
    public int Complete { get; set; }
    public bool Ongoing { get; set; }
    public DateTime Latest { get; set; }
}

/// <summary>Susunod na cleanup ng isang machine; isinusulat ng BMWW (CleanupService.WriteNext), binabasa lang ng Dashboard.</summary>
public class CleanupNextJson
{
    public bool Enabled { get; set; }
    public DateTime? NextRun { get; set; }
    public int SavingDays { get; set; }
    public int ServerDays { get; set; }
    public int LotDays { get; set; }
}

public class DashSnapshot
{
    public bool Reachable { get; set; }
    public string Root { get; set; } = "";
    public List<DashMachine> Machines { get; set; } = new();
    public string Signature { get; set; } = "";

    /// <summary>True = galing sa lokal na kopya ng BMWW_server_reader.bat (ServerCache), hindi direkta sa server.</summary>
    public bool FromCache { get; set; }
}

// ================= Mga row na ipinapakita sa tables =================

public static class Palette
{
    public static Brush Get(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>OPERATIONAL / PASS / DONE = green; WARNING / ONGOING = amber; UNDER-MAINT / FAIL = red; iba = grey.</summary>
    public static Brush ForStatus(string status) => (status ?? "").Trim().ToUpperInvariant() switch
    {
        "OPERATIONAL" or "PASS" or "DONE" => Get("OkBrush"),
        "WARNING" or "ONGOING" => Get("WarnBrush"),
        "UNDER-MAINT" or "FAIL" => Get("BadBrush"),
        _ => Get("BarMutedBrush"),
    };
}

public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>12-hour hh:mm:ss tt (Sec 0.4 ng spec).</summary>
    public static string Time(DateTime? t) => t.HasValue && t.Value.Year > 1 ? t.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) : "";

    public static string Num(double? v) => v.HasValue ? v.Value.ToString("0.0000", Inv) : "";
}

public class MachineRow
{
    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public Brush StateBrush { get; set; } = Brushes.Gray;
    /// <summary>"IDLE" (gray) o "ONGOING - Master" (red).</summary>
    public string Measuring { get; set; } = "IDLE";
    public Brush MeasuringBrush { get; set; } = Brushes.Gray;
    public string Reason { get; set; } = "";
    public string FailCount { get; set; } = "";
    public string LastMaster { get; set; } = "";
    public string LastCalibration { get; set; } = "";
    public string Updated { get; set; } = "";

    /// <summary>BH7: "ONGOING MASTER" / "ONGOING CALIBRATION" / "ONGOING CALIB OR MASTER" (iba: "ONGOING - Lot", "ONGOING - Master Unit").</summary>
    public static string OngoingLabel(string kind) => kind switch
    {
        "Master" => "ONGOING MASTER",
        "Calibration" => "ONGOING CALIBRATION",
        "Master or Calibration" => "ONGOING CALIB OR MASTER",
        _ => "ONGOING - " + kind,
    };

    public static MachineRow From(DashMachine m)
    {
        var s = m.Status;
        var state = s == null || string.IsNullOrWhiteSpace(s.State) ? "NO DATA" : s.State.Trim().ToUpperInvariant();
        // 2+ recipe na may FAIL: ipakita kung alin (hindi natatabunan ng pinakabagong PASS)
        var perRecipe = DashEndorsement.LatestPerRecipe(m);
        string? RecipeFail(string kind)
        {
            var all = perRecipe.Where(r => r.Kind == kind).ToList();
            var hit = all.Where(r => r.Status == "FAIL").Select(DashEndorsement.RecipeOf).ToList();
            return all.Count < 2 || hit.Count == 0 ? null : "FAIL (" + string.Join(", ", hit) + "), " + hit.Count + " of " + all.Count;
        }
        return new MachineRow
        {
            Name = m.Name,
            State = state,
            StateBrush = Palette.ForStatus(state),
            Measuring = m.OngoingKind.Length > 0 ? OngoingLabel(m.OngoingKind) : "IDLE",
            MeasuringBrush = m.OngoingKind.Length > 0 ? Palette.Get("BadBrush") : Palette.Get("BarMutedBrush"),
            Reason = s == null ? "" : s.Reason + (s.Manual ? " (manual)" : ""),
            FailCount = s == null ? "" : s.FailCount.ToString(),
            LastMaster = RecipeFail("Master") ?? (s == null || string.IsNullOrWhiteSpace(s.LastMasterStatus) ? "" : s.LastMasterStatus + "  " + Fmt.Time(s.LastMasterDate)),
            LastCalibration = RecipeFail("Calibration") ?? (s == null || s.LastCalibrationDate == null ? "" : (s.LastCalibrationPass ? "PASS" : "FAIL") + "  " + Fmt.Time(s.LastCalibrationDate)),
            Updated = s == null ? "" : Fmt.Time(s.UpdatedAt),
        };
    }
}

public class ReadingRow
{
    public string Barcode { get; set; } = "";
    public string Actual { get; set; } = "";
    public string Master { get; set; } = "";
    public string Diff { get; set; } = "";
    public string Level { get; set; } = "";

    private string LevelKey => (Level ?? "").Trim().ToLowerInvariant();

    /// <summary>Hugis ng Level (hindi kulay lang ang palatandaan): Green = bilog, Yellow = tatsulok, Red = parisukat, iba = diamond.</summary>
    public string LevelShape =>
        LevelKey.StartsWith("green") ? "\u25CF" :
        LevelKey.StartsWith("yellow") ? "\u25B2" :
        LevelKey.StartsWith("red") ? "\u25A0" :
        LevelKey.Length > 0 ? "\u25C6" : "";

    /// <summary>Kulay ng Level, galing sa Theme (OkBrush / WarnBrush / BadBrush) kaya sumusunod sa dark theme.</summary>
    public Brush LevelBrush =>
        LevelKey.StartsWith("green") ? Palette.Get("OkBrush") :
        LevelKey.StartsWith("yellow") ? Palette.Get("WarnBrush") :
        LevelKey.StartsWith("red") ? Palette.Get("BadBrush") : Palette.Get("MutedBrush");
}

public class ResultRow
{
    public string Key { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string Record { get; set; } = "";
    public string Shift { get; set; } = "";
    public string RSquare { get; set; } = "";
    public string Slope { get; set; } = "";
    public string Intercept { get; set; } = "";
    public string ActualAvg { get; set; } = "";
    public string MasterAvg { get; set; } = "";
    public string MeanOffset { get; set; } = "";
    public string Stdev { get; set; } = "";
    public string Cv { get; set; } = "";
    public string Recipe { get; set; } = "";         // galing sa @recipe sa pangalan ng file
    public string TrendSlope { get; set; } = "";
    public string TrendIntercept { get; set; } = "";
    public string TrendR2 { get; set; } = "";
    public string FileName { get; set; } = "";
    public List<ReadingRow> Readings { get; set; } = new();

    /// <summary>Master / Calibration png na katabi ng readings (nilalagay sa UI thread ng Render).</summary>
    public ImageSource? Chart { get; set; }
    public string ChartNote { get; set; } = "";

    private static string Dash(string v) => string.IsNullOrWhiteSpace(v) ? "-" : v;

    public static ResultRow From(DashMachine m, DashResult r)
    {
        var status = string.IsNullOrWhiteSpace(r.Status) ? "NO DATA" : r.Status.Trim().ToUpperInvariant();
        return new ResultRow
        {
            Key = m.Name + "|" + r.Kind + "|" + r.FilePath,
            Machine = m.Name,
            Kind = r.Kind,
            Status = status,
            StatusBrush = Palette.ForStatus(status),
            Record = r.Record,
            Shift = r.Shift,
            RSquare = r.RSquare,
            Slope = r.Slope,
            Intercept = r.Intercept,
            ActualAvg = r.ActualAvg,
            MasterAvg = r.MasterAvg,
            MeanOffset = Dash(r.MeanOffset),
            Stdev = Dash(r.Stdev),
            Cv = Dash(r.Cv),
            TrendSlope = Dash(r.TrendSlope),
            TrendIntercept = Dash(r.TrendIntercept),
            TrendR2 = Dash(r.TrendR2),
            FileName = r.FileName,
            Recipe = Dash(DashRecipe.FromFileName(r.FileName)),
            Readings = r.Rows.Select(x => new ReadingRow
            {
                Barcode = x.Barcode,
                Actual = Fmt.Num(x.Actual),
                Master = Fmt.Num(x.Master),
                Diff = Fmt.Num(x.Diff),
                Level = x.Level,
            }).ToList(),
        };
    }
}

public class LotRowVm
{
    private static readonly Regex UnitName = new(@"^(?<w>[A-Za-z0-9]{5})(?<r>[A-Za-z0-9]{2})(?<b>[A-Za-z0-9])$", RegexOptions.Compiled);

    public string Machine { get; set; } = "";
    public Dictionary<string, string> ShiftOps { get; set; } = new();     // S4-16: operator ng shift ng machine na ito ("[petsa]|[Shift]" -> pangalan)
    public string Source { get; set; } = "";
    public string Barcode { get; set; } = "";
    public string Status { get; set; } = "";
    public string StatusText { get; set; } = "";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string Tag { get; set; } = "";
    // S5 (multi-user TAG): sino at kailan ang huling nagtakda ng TAG, at ilang beses na itong pinalitan
    public int TagVersion { get; set; }
    public string TagInstance { get; set; } = "";
    public string TagBy { get; set; } = "";
    public string Group { get; set; } = "";
    public string Id { get; set; } = "";
    public string SenderDir { get; set; } = "";
    public bool GroupManual { get; set; }                // inilagay ng user sa group (may REMOVE sa ACTIONS)
    public string Key => SenderDir + "|" + Id;
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public DateTime? EndTime { get; set; }               // S5: para sa karaniwang oras ng pagsukat (LotTiming)
    public string Average { get; set; } = "";
    public double? AverageValue { get; set; }            // S4-15: numerong average (para sa chart at limit)
    public bool AverageOut { get; set; }                  // S4-15: labas sa UCL / LCL ng wafer (pula sa table)
    public WaferLimit? Limit { get; set; }                // limit ng wafer ng row (para sa VS LIMITS gauge)
    public string Note { get; set; } = "";
    public string MuText { get; set; } = "";
    public string MuTip { get; set; } = "";
    public bool Extended { get; set; }
    public DateTime StartTime { get; set; }

    // S5-03: bahagi ng "previous" ng wafer (mula sa mas naunang shift, kahit anong machine). Blangko = latest ng group.
    public string PrevFrom { get; set; } = "";
    public bool IsPrevious => PrevFrom.Length > 0;
    public string FromText => IsPrevious ? "PREV \u00B7 " + PrevFrom : "";

    /// <summary>S5-03: kopya ng row para sa previous na bahagi ng ibang group. Hindi ginagalaw ang orihinal (may sariling AverageOut at Limit ang kopya).</summary>
    public LotRowVm AsPrevious(string from)
    {
        var copy = (LotRowVm)MemberwiseClone();
        copy.PrevFrom = from;
        return copy;
    }

    // Larawang inattach sa Remarks (nasa server; binabasa lang kapag pinindot ang VIEW) at "updating" indicator
    private const double UpdatingWindowSeconds = 45;     // ONGOING na may pagbabago sa data file sa loob nito = "UPDATING"
    public string ImagePath { get; set; } = "";
    public bool HasImage => ImagePath.Length > 0;
    public DateTime? UpdatedAt { get; set; }
    public bool UpdatingShown { get; set; }              // ang estado na ipinapakita ngayon sa screen

    public bool Updating => Status == "ONGOING" && UpdatedAt.HasValue && (DateTime.Now - UpdatedAt.Value).TotalSeconds < UpdatingWindowSeconds;

    // S5: lot na matagal nang ONGOING (lampas sa karaniwang oras ng machine x Factor; tingnan ang LotTiming)
    public double TypicalMinutes { get; set; }           // 0 = hindi pa alam (kulang ang DONE na lot)
    public bool OverdueShown { get; set; }
    public bool Overdue => Status == "ONGOING" && TypicalMinutes > 0 && !LotTiming.IsUnderMaint(Machine) && (DateTime.Now - StartTime).TotalMinutes > TypicalMinutes * LotTiming.Factor;

    public string StatusLabel() => (Status == "ONGOING" ? (Updating ? "ONGOING \u00B7 UPDATING" : "ONGOING MEASURE") : Status) + (OverdueShown ? " \u00B7 OVER TIME" : "") + (Extended ? " \u00B7 EXTENDED" : "");

    /// <summary>Ayusin ang StatusText kung nagbago ang "updating". Ibabalik kung may nagbago.</summary>
    public bool RefreshUpdating()
    {
        bool flipped = false;
        bool now = Updating;
        if (now != UpdatingShown)
        {
            UpdatingShown = now;
            StatusText = StatusLabel();
            flipped = true;
        }
        bool overdue = Overdue;                          // S5: lumampas na sa karaniwang oras ng pagsukat
        if (overdue != OverdueShown) { OverdueShown = overdue; StatusText = StatusLabel(); flipped = true; }
        bool alarm = AlarmOn;                            // nag-stale ang heartbeat (BMWW na-off) = bumabalik sa CONTINUE
        if (alarm != AlarmShown) { AlarmShown = alarm; flipped = true; }
        return flipped;
    }

    // ALARM: FOR CONTINUE = may window (Settings > Alarm) na naghihintay ng user; CONTINUE RUNNING = tuloy ang measurement. Para sa ONGOING row lang;
    // ang DONE row ay blangko. Hindi ito nire-record sa mga bagong group table.
    public DateTime? AlarmAt { get; set; }               // UpdatedAt ng ongoing.json habang may user input
    public bool AlarmShown { get; set; }
    public bool AlarmOn => Status == "ONGOING" && AlarmAt.HasValue && (DateTime.Now - AlarmAt.Value).TotalSeconds < DashMachine.AlarmFreshSeconds;
    public string AlarmText => Status != "ONGOING" ? "" : AlarmOn ? "FOR CONTINUE" : "CONTINUE RUNNING";
    public Brush AlarmBrush => Palette.Get(AlarmOn ? "BadBrush" : "OkBrush");

    // Lot Monitoring header (kapareho ng BMWW Lot Tracking)
    public string Date { get; set; } = "";
    public string LotUnit { get; set; } = "";
    public string Wafer { get; set; } = "";
    public string RowbarNo { get; set; } = "";
    public string Block { get; set; } = "";
    public string Operator { get; set; } = "";
    public string BarType { get; set; } = "";
    public string Project { get; set; } = "";
    public string ProjectModel { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string Type { get; set; } = "";           // Auto lot tracking: LOT / TRIAL / MIT (galing sa BMWW)
    public string RawBarcode { get; set; } = "";
    public bool NeedsBarcode { get; set; }             // BARCODE-01: walang barcode at walang override (NO BARCODE)
    public string OverrideReason { get; set; } = "";   // BARCODE-01: dahilan ng override (blangko = wala)
    public string OverrideInfo { get; set; } = "";     // dahilan + PC / user na nag-override
    public DateTime? OverrideAt { get; set; }          // BARCODE-06: kailan nag-override (para sa Override report)
    public string OverrideBy { get; set; } = "";       // BARCODE-06: PC / user na nag-override

    // Naka-merge na cell: ipinapakita lang sa unang row ng magkakasunod na pareho (ApplyMerge)
    public string DateShow { get; set; } = "";
    public string WaferShow { get; set; } = "";
    public string BarcodeShow { get; set; } = "";
    public string OperatorShow { get; set; } = "";

    /// <summary>Meas. No.: ilang beses nang nasukat ang lot unit sa machine na ito (1, 2, 3 ...).</summary>
    public int MeasNo { get; set; }
    public int? MeasNoEdit { get; set; }             // manual galing sa BMWW; ang nauuna kaysa sa bilang
    public string MeasNoText => MeasNo > 0 ? MeasNo.ToString(CultureInfo.InvariantCulture) : "";

    public static void ApplyMeasNo(IEnumerable<LotRowVm> all)
    {
        foreach (var g in all.GroupBy(r => r.Machine + "|" + r.LotUnit.ToUpperInvariant()))
        {
            int n = 0;
            foreach (var r in g.OrderBy(x => x.StartTime))
            {
                int auto = r.LotUnit.Length == 0 ? 0 : ++n;
                r.MeasNo = r.MeasNoEdit ?? auto;
            }
        }
    }

    public static LotRowVm From(DashMachine m, LotRowJson r)
    {
        var status = string.IsNullOrWhiteSpace(r.Status) ? "" : r.Status.Trim().ToUpperInvariant();
        var unit = UnitName.Match((string.IsNullOrWhiteSpace(r.FileUnit) ? r.Barcode ?? "" : r.FileUnit).Trim());
        // manual (galing sa BMWW) ang nauuna: Wafer / Rowbar / Block edit, tapos Lot unit edit, tapos barcode
        var editUnit = string.IsNullOrWhiteSpace(r.LotUnitEdit) ? null : UnitName.Match(r.LotUnitEdit.Trim());
        var baseUnit = editUnit ?? unit;
        string wafer = !string.IsNullOrEmpty(r.WaferEdit) ? r.WaferEdit : baseUnit.Success ? baseUnit.Groups["w"].Value : "";
        string rowbar = !string.IsNullOrEmpty(r.RowbarEdit) ? r.RowbarEdit : baseUnit.Success ? baseUnit.Groups["r"].Value : "";
        string block = !string.IsNullOrEmpty(r.BlockEdit) ? r.BlockEdit : baseUnit.Success ? baseUnit.Groups["b"].Value : "";
        string lotUnit = !string.IsNullOrWhiteSpace(r.LotUnitEdit) && r.WaferEdit.Length + r.RowbarEdit.Length + r.BlockEdit.Length == 0 ? r.LotUnitEdit.Trim()
            : wafer.Length > 0 ? wafer + rowbar + block : "";
        // BAR TYPE: manual muna; kung wala, galing sa slider count: 90 = LB, 70 = MB (iba = ipakita ang bilang)
        string barType = !string.IsNullOrWhiteSpace(r.BarType) ? r.BarType.Trim()
            : !string.IsNullOrWhiteSpace(r.RecipeBar) ? r.RecipeBar.Trim()
            : r.Sliders == 90 ? "LB" : r.Sliders == 70 ? "MB" : r.Sliders?.ToString(CultureInfo.InvariantCulture) ?? "";
        string image = "";
        if (!string.IsNullOrWhiteSpace(r.ImageFile) && !string.IsNullOrWhiteSpace(m.SenderDir))
            image = System.IO.Path.Combine(m.SenderDir, "lot_tracking", "images", System.IO.Path.GetFileName(r.ImageFile));
        m.RowEdits.Rows.TryGetValue(r.Id ?? "", out var edit);              // S4-16: hindi pa nailalapat ng BMWW; ipakita agad
        if (edit?.BarType is { Length: > 0 } editedBar) barType = editedBar;
        var vm = new LotRowVm
        {
            Machine = m.Name,
            ShiftOps = m.RowEdits.ShiftOperators,
            Source = r.Source,
            Barcode = r.Unknown ? r.Barcode + (string.IsNullOrWhiteSpace(r.OverrideReason) ? "  (no barcode)" : "  (override)") : r.Barcode ?? "",
            RawBarcode = r.Barcode ?? "",
            NeedsBarcode = m.Lots?.NeedsBarcode(r) == true && string.IsNullOrWhiteSpace(edit?.Barcode) && string.IsNullOrWhiteSpace(edit?.OverrideReason),      // BARCODE-05 (#3): ang Fix na hindi pa nailalapat ng BMWW ay bilang naayos na
            OverrideReason = (r.OverrideReason ?? "").Trim(),
            OverrideAt = r.OverrideAt,
            OverrideBy = r.OverrideBy ?? "",
            OverrideInfo = string.IsNullOrWhiteSpace(r.OverrideReason) ? "" : (r.OverrideReason ?? "").Trim() + (string.IsNullOrWhiteSpace(r.OverrideBy) ? "" : "  (" + r.OverrideBy + ")"),
            Status = status,
            StatusText = status == "ONGOING" ? "ONGOING MEASURE" : status,
            StatusBrush = Palette.ForStatus(status),
            Tag = edit?.Tag != null ? (edit.Tag.Length == 0 ? "NO TAG" : edit.Tag) : string.IsNullOrEmpty(r.Tag) ? "NO TAG" : r.Tag,
            TagVersion = m.RowEdits.TagStamps.TryGetValue(r.Id ?? "", out var tagStamp) ? tagStamp.Version : 0,
            TagInstance = tagStamp?.Instance ?? "",
            TagBy = tagStamp?.By ?? "",
            Group = m.GroupOverrides.TryGetValue(r.Id ?? "", out var manualGroup) ? manualGroup : r.Group,
            GroupManual = m.GroupOverrides.ContainsKey(r.Id ?? ""),
            Id = r.Id ?? "",
            SenderDir = m.SenderDir,
            Start = Fmt.Time(r.Start),
            End = Fmt.Time(r.End),
            Average = Fmt.Num(r.Average),
            AverageValue = r.Average,
            Note = edit?.Remarks ?? r.Note,
            Extended = r.Extended,
            MuText = r.MuResult.Length > 0 ? r.MuResult : r.MuValue.HasValue ? "NO STD" : "NO MU",
            MuTip = !r.MuValue.HasValue ? "No Master Unit measurement for this lot"
                : !r.MuUcl.HasValue ? $"Value {r.MuValue:0.####} - no earlier Master Unit run to compare with"
                : $"Value {r.MuValue:0.####}   UCL {r.MuUcl:0.####}   CL {r.MuCl:0.####}   LCL {r.MuLcl:0.####}",
            StartTime = r.Start,
            EndTime = r.End,
            Date = r.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            LotUnit = lotUnit,
            MeasNoEdit = r.MeasNoEdit,
            Wafer = wafer,
            RowbarNo = rowbar,
            Block = block,
            Operator = edit?.Operator ?? r.Operator ?? "",
            BarType = barType,
            Project = r.Project ?? "",
            ProjectModel = r.ProjectModel ?? "",
            ProjectName = r.ProjectName ?? "",
            Type = r.Type ?? "",
            ImagePath = image,
            UpdatedAt = r.UpdatedAt,
            AlarmAt = m.Ongoing is { UserInput: true } ? m.Ongoing.UpdatedAt : null,
        };
        vm.AlarmShown = vm.AlarmOn;
        vm.UpdatingShown = vm.Updating;
        vm.StatusText = vm.StatusLabel();
        return vm;
    }

    /// <summary>Merge ng DATE, WAFER, BARCODE at OPERATOR: ang halaga ay nasa unang row lang ng magkakasunod na pareho (nakaayos na ang rows).</summary>
    public static void ApplyMerge(IList<LotRowVm> rows)
    {
        LotRowVm? p = null;
        foreach (var r in rows)
        {
            bool sameDate = p != null && p.Date == r.Date;
            bool sameLot = p != null && p.Machine == r.Machine && string.Equals(p.RawBarcode, r.RawBarcode, StringComparison.OrdinalIgnoreCase);
            r.DateShow = sameDate ? "" : r.Date;
            r.WaferShow = sameDate && r.Wafer.Length > 0 && p!.Wafer == r.Wafer ? "" : r.Wafer;
            r.BarcodeShow = sameLot ? "" : r.Barcode;
            r.OperatorShow = sameLot && p!.Operator == r.Operator ? "" : r.Operator;
            p = r;
        }
    }
}

/// <summary>Isang card kada machine sa taas ng Dashboard: pangalan, status (gray IDLE, red ONGOING, yellow ALMOST DONE, green DONE),
/// lot na minemeasure at progress (slider count ng data file / bar type: LB = 90, MB = 70).</summary>
public class MachineCardVm
{
    private const double AlmostDonePercent = 90;                  // dilaw kapag umabot na rito (%)
    private static readonly TimeSpan DoneShowFor = TimeSpan.FromMinutes(15);   // gaano katagal nakaberde ang DONE bago maging IDLE

    public string Name { get; set; } = "";
    public string State { get; set; } = "";
    public string StatusText { get; set; } = "IDLE";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string LotText { get; set; } = "";
    public double Progress { get; set; }
    public string ProgressText { get; set; } = "";
    public bool HasProgress { get; set; }

    public static MachineCardVm From(DashMachine m)
    {
        var s = m.Status;
        var vm = new MachineCardVm
        {
            Name = m.Name,
            State = s == null || string.IsNullOrWhiteSpace(s.State) ? "NO DATA" : s.State.Trim().ToUpperInvariant(),
            StatusBrush = Palette.Get("BarMutedBrush"),
            LotText = "No measurement right now.",
        };

        var rows = m.Lots?.Rows ?? new List<LotRowJson>();
        // Meas. No. ng lot unit sa machine na ito (1x, 2x, 3x ...): kapareho ng Lot tracking
        var vms = rows.Select(r => LotRowVm.From(m, r)).ToList();
        LotRowVm.ApplyMeasNo(vms);
        var measOf = new Dictionary<LotRowJson, int>();
        for (int i = 0; i < rows.Count; i++) measOf[rows[i]] = vms[i].MeasNo;
        bool Is(LotRowJson r, string st) => string.Equals((r.Status ?? "").Trim(), st, StringComparison.OrdinalIgnoreCase);
        // ONGOING na matagal nang walang bagong sulat ang data file (30 min) ay hindi na binibilang (naiwan lang ang status)
        var ongoing = rows.Where(r => Is(r, "ONGOING") && (DateTime.Now - (r.UpdatedAt ?? r.Start)).TotalMinutes <= 30)
            .OrderByDescending(r => r.Start).FirstOrDefault();
        var kind = m.OngoingKind;
        // S4-03: kung walang nahuling ONGOING na Master Unit (kind blangko) pero ang master_unit_progress.json ay may master slider na
        // ongoing at kaka-update lang (30 min), ituring na Master Unit ang sinusukat, para lumabas ang "Master unit ... Run n of 5".
        if (kind.Length == 0 && m.UnitProgress != null &&
            m.UnitProgress.Items.Any(i => i.Ongoing && (DateTime.Now - i.Latest).TotalMinutes <= 30))
            kind = "Master Unit";

        if (ongoing != null)
        {
            var lot = LotRowVm.From(m, ongoing);
            lot.MeasNo = measOf.TryGetValue(ongoing, out var mn) ? mn : 0;
            vm.LotText = Details(lot);
            int? target = lot.BarType.Equals("LB", StringComparison.OrdinalIgnoreCase) ? 90
                        : lot.BarType.Equals("MB", StringComparison.OrdinalIgnoreCase) ? 70
                        : ongoing.Sliders is > 0 ? (ongoing.Sliders <= 70 ? 70 : 90) : null;
            int done = ongoing.Sliders ?? 0;
            if (target != null)
            {
                vm.HasProgress = true;
                vm.Progress = Math.Min(100, done * 100.0 / target.Value);
                vm.ProgressText = $"{done} / {target} sliders  ({vm.Progress:0}%)";
            }
            bool almost = vm.HasProgress && vm.Progress >= AlmostDonePercent;
            vm.StatusText = almost ? "ALMOST DONE" : "ONGOING MEASUREMENT";
            vm.StatusBrush = Palette.Get(almost ? "WarnBrush" : "BadBrush");
            if (kind.Length > 0) vm.LotText += "\n+ " + kind + " measuring";
        }
        else if (kind.Length > 0)
        {
            vm.StatusText = "ONGOING MEASUREMENT";
            vm.StatusBrush = Palette.Get("BadBrush");
            vm.LotText = kind + " measurement is running.";

            // Master unit: 5 run kada master slider; ipakita kung nasaan na (galing sa master_unit_progress.json)
            var up = m.UnitProgress;
            var cur = up?.Items.OrderByDescending(i => i.Ongoing).ThenByDescending(i => i.Latest).FirstOrDefault();
            if (kind == "Master Unit" && up != null && cur != null && up.Needed > 0)
            {
                int done = Math.Min(cur.Complete, up.Needed);
                int runNo = Math.Min(up.Needed, done + (cur.Ongoing ? 1 : 0));
                vm.LotText = $"Master unit {cur.Barcode}\nRun {runNo} of {up.Needed}";
                vm.HasProgress = true;
                vm.Progress = done * 100.0 / up.Needed;
                vm.ProgressText = $"{done} / {up.Needed} runs done  ({vm.Progress:0}%)";
                if (up.Needed > 1 && done >= up.Needed - 1)
                {
                    vm.StatusText = "ALMOST DONE";
                    vm.StatusBrush = Palette.Get("WarnBrush");
                }
            }
        }
        else
        {
            var last = rows.Where(r => Is(r, "DONE") && r.End.HasValue).OrderByDescending(r => r.End).FirstOrDefault();
            if (last != null && DateTime.Now - last.End!.Value < DoneShowFor)
            {
                vm.StatusText = "DONE MEASUREMENT";
                vm.StatusBrush = Palette.Get("OkBrush");
                var doneLot = LotRowVm.From(m, last);
                doneLot.MeasNo = measOf.TryGetValue(last, out var dn) ? dn : 0;
                vm.LotText = Details(doneLot) + "\nDone " + Fmt.Time(last.End);
                vm.HasProgress = true;
                vm.Progress = 100;
                vm.ProgressText = "Measurement finished";
            }
        }
        return vm;
    }

    private static string Details(LotRowVm l)
    {
        var lines = new List<string> { "Lot " + (l.LotUnit.Length > 0 ? l.LotUnit : l.RawBarcode) };
        var parts = new List<string>();
        if (l.Wafer.Length > 0) parts.Add("Wafer " + l.Wafer);
        if (l.RowbarNo.Length > 0) parts.Add("Rowbar " + l.RowbarNo);
        if (l.Block.Length > 0) parts.Add("Block " + l.Block);
        if (parts.Count > 0) lines.Add(string.Join("  |  ", parts));
        var more = new List<string>();
        if (l.MeasNo > 0) more.Add("Measurement " + l.MeasNo.ToString(CultureInfo.InvariantCulture) + "x");
        if (l.BarType.Length > 0) more.Add("Bar type " + l.BarType);
        if (l.Operator.Length > 0) more.Add("Operator " + l.Operator);
        if (l.Start.Length > 0) more.Add("Received " + l.Start);
        if (more.Count > 0) lines.Add(string.Join("  |  ", more));
        return string.Join("\n", lines);
    }
}
