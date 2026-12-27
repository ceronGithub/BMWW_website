using System.IO;
using System.Text.Json;

namespace BMWW;

public class AppSettings
{
    public string ServerPath { get; set; } = "";
    public string SavingPath { get; set; } = "";
    public string SendToPath { get; set; } = "";
    public string DataSource1 { get; set; } = "";
    public string DataSource2 { get; set; } = "";
    public string DataSource3 { get; set; } = "";

    /// <summary>Data source 4: master unit files ([BARCODE]_[yyMMddHHmmss].csv at ..._Time.csv). Optional: kung blangko, walang master unit.</summary>
    public string DataSource4 { get; set; } = "";

    /// <summary>Data source 5: folder ng Current.ini (recipe na ginagamit ngayon ng machine; HostRecipe). Required tulad ng Data source 1-3.</summary>
    public string DataSource5 { get; set; } = "";

    /// <summary>Recipe (Data source 5): ang key sa Current.ini na may pangalan ng recipe.</summary>
    public string RecipeKey { get; set; } = "HostRecipe";

    /// <summary>Recipe: panghati ng pangalan ng recipe (U_Pemto3_Middle_1100HWY_M12 = hinahati sa _).</summary>
    public string RecipeSeparator { get; set; } = "_";

    /// <summary>
    /// Recipe: mga salita sa pangalan ng recipe na nagsasabi ng BAR TYPE, [salita]=[bar type] (hal. Long=LB;Middle=MB). Ang nasa UNAHAN ng salitang ito ay PROJECT,
    /// ang huling bahagi ay PROJECT MODEL. Magdagdag dito ng bagong salita (hal. Short=SB) kapag may bagong uri ng recipe.
    /// </summary>
    public string RecipeBarTypes { get; set; } = "Long=LB;Middle=MB";

    /// <summary>Pangalan ng sender. Dito ginagawa ang subfolder sa Server path: [ServerPath]\sender\[PC machine name]\[SenderName].</summary>
    public string SenderName { get; set; } = "";

    /// <summary>
    /// Manual na under-maint ng machine na ito (galing sa Settings). Kapag naka-on, under-maint ang machine
    /// kahit pass ang Master. Ang machine_status_detector (Sec 4) ang gagamit nito.
    /// </summary>
    public bool ManualUnderMaint { get; set; }

    /// <summary>Sheet4 #10: dahilan ng manual under-maint (halimbawa "replace spindle"). Lumalabas sa status, sa Dashboard at sa log.</summary>
    public string ManualMaintReason { get; set; } = "";

    /// <summary>Sheet4 #10: kailan itinakda ang manual under-maint (timestamp). Hindi nagbabago habang naka-on pa rin.</summary>
    public DateTime? ManualMaintSince { get; set; }

    /// <summary>
    /// ALARM (Lot tracking sa Dashboard): mga pangalan (title) ng window na humihingi ng user input bago magpatuloy ang measurement.
    /// Ang user ang nagta-type sa Settings; paghiwalayin ng ; o bagong linya. Kapag may bukas na window na may title na naglalaman
    /// ng alinman dito (hindi sensitive sa laki ng letra), ang ALARM ng ONGOING lot ay FOR CONTINUE; kung wala, CONTINUE RUNNING. Blangko = walang bantay.
    /// </summary>
    public string AlarmWindows { get; set; } = "";

    /// <summary>
    /// Sheet 4 #4: AUTO CONTINUE. Mga title (o bahagi ng title) ng window na kusang pipindutan ng BMWW ng button (AutoContinueButtons)
    /// pagkalipas ng ilang segundo, para magpatuloy ang measurement nang walang tao. Paghiwalayin ng ; o bagong linya. BLANGKO = OFF (default).
    /// Mag-type lang dito ng window na ligtas na kusang ituloy; ang ibang nasa Alarm ay binabantayan lang.
    /// </summary>
    public string AutoContinueWindows { get; set; } = "";

    /// <summary>Text ng button na pipindutin (hal. Continue; OK). Hindi sensitive sa laki ng letra; hindi binibilang ang &amp; ng hotkey.</summary>
    public string AutoContinueButtons { get; set; } = "Continue;OK";

    /// <summary>
    /// AUTO LOT TRACKING: mga title (o bahagi ng title) ng window ng machine software na nagsisimula ng measurement. Paglabas ng window, ilalabas ng BMWW
    /// ang Auto lot tracking prompt (Lot / Trial / Master Unit / MIT measurement, Operator, Barcode) at, pagkatapos sagutan, pipindutin ang button (AutoLotButtons).
    /// Paghiwalayin ng ; o bagong linya. BLANGKO = OFF (default). Huwag ilagay dito ang window na nasa Auto continue.
    /// </summary>
    public string AutoLotWindows { get; set; } = "";

    /// <summary>Auto lot tracking: text ng button na pipindutin pagkatapos masagutan ang prompt (hal. OK). BLANGKO = walang pipindutin (sasagutan lang ang prompt).</summary>
    public string AutoLotButtons { get; set; } = "OK";
    public bool SoundOn { get; set; } = true;       // tunog (beep) ng BMWW
    public bool VoiceOn { get; set; } = true;       // boses (hal. "Master passed.")

    /// <summary>Sheet 5: AUTO MAINTENANCE. UNDER-MAINT ang machine habang bukas ang window na may ganitong title. BLANGKO = OFF.</summary>
    public string AutoMaintWindows { get; set; } = "BM Maintenance Mode";

    /// <summary>Sheet 5: AUTO CAPTURE. Title (o bahagi) ng window na kukunan ng picture; ; o bagong linya. BLANGKO = OFF (default).</summary>
    public string AutoCaptureWindows { get; set; } = "";

    /// <summary>S4-04: ang dalawang kumpirmadong title ng window ng Production Mode app (sagot ni Ceron) na ilalagay sa Alarm.</summary>
    public const string DefaultAlarmWindows = "Move Adjust (Rowbar)\nCantilever Position Adjust\nRecv Process";

    /// <summary>S6-03: isang beses lang idadagdag ang "Recv Process" (error dialog ng machine, may OK) sa Alarm ng mga naka-save nang Settings.</summary>
    public const string ErrorAlarmWindow = "Recv Process";
    public bool ErrorAlarmApplied { get; set; }

    /// <summary>
    /// Isang beses lang ilalagay ang DefaultAlarmWindows kapag blangko pa ang Alarm; pagkatapos nito (o kapag nag-Save ang user sa Settings)
    /// ang blangko ay sinadya na = walang bantay, kaya hindi na ibabalik.
    /// </summary>
    public bool AlarmDefaultsApplied { get; set; }

    /// <summary>
    /// T15 Lot tagging: ang listahan ng tag sa dropdown ng Lot tracking (isa kada linya; bukod sa blangko at Incomplete na laging nandoon).
    /// TagListApplied = false: default (Re-measure, Rework, On hold, Passed with remark). Pagkatapos ng unang Save ng user, ang TagList na ang masusunod (puwedeng blangko).
    /// </summary>
    public string TagList { get; set; } = "";
    public bool TagListApplied { get; set; }

    /// <summary>T15: ALL = kapag may tinanggal na tag, aalisin din ito sa lahat ng lot na meron nito; NEW = ang lot na meron na nito ay ayos lang, hindi na lang ito mapipili sa mga bago.</summary>
    public string TagMode { get; set; } = "NEW";

    /// <summary>T15: mga tag (isa kada linya) na aalisin ng Lot tracking sa mga lot, mode ALL. Binubura ito pagkatapos mailapat.</summary>
    public string TagsToClear { get; set; } = "";

    /// <summary>Folder ng sender sa Server path (null kung kulang ang Server path o Sender name).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SenderFolder => SettingsRules.BuildSenderFolder(ServerPath, SenderName);

    /// <summary>UCL/CL/LCL ng bawat value ng Trend (key = TrendMetrics.List). Iisa para sa lahat ng cantilever.</summary>
    public Dictionary<string, TrendLimit> TrendLimits { get; set; } = TrendMetrics.Defaults();

    /// <summary>MU-LIMIT: UCL/CL/LCL ng average ng Master Unit (chart ng Master Unit tab). Blangko = ang dati: CL = standard reading, UCL / LCL = CL +- Tolerance. Hindi ito ang PASS / FAIL ng Lot tracking (55 / 70).</summary>
    public TrendLimit MasterUnitLimits { get; set; } = new();

    /// <summary>Limit ng isang value ng Trend / Master trend. Inalis na ang hiwalay na Master trend limits: pareho ang Trend limits (ang <paramref name="master"/> ay hindi na ginagamit; naiwan para hindi baguhin ang mga tumatawag). Ang lumang "MasterTrendLimits" sa settings file ay hindi pinapansin.</summary>
    public TrendLimit LimitFor(string key, bool master)
    {
        TrendLimit? trend = null;
        if (TrendLimits != null) TrendLimits.TryGetValue(key, out trend);
        return trend ?? new TrendLimit();
    }

    /// <summary>Global na oras ng shift (Day start/end, Night start/end).</summary>
    public ShiftTimes Shifts { get; set; } = new();

    /// <summary>Sec 10 - cleanup ng lumang export files. Naka-off hanggang buksan ng user sa Settings.</summary>
    public CleanupSettings Cleanup { get; set; } = new();

    /// <summary>
    /// Kinukumpleto ang trend/shift pagkatapos basahin ang file (lumang file na wala pa nito, o may null/mali):
    /// kulang na value -> blangko; walang kahit isang limit na naka-set -> default; maling shift -> default.
    /// Kapareho ng ginagawa ng trend-limits.js at shift-times.js sa website.
    /// </summary>
    public void Normalize()
    {
        var map = new Dictionary<string, TrendLimit>();
        foreach (var (key, _) in TrendMetrics.List)
        {
            TrendLimit? limit = null;
            if (TrendLimits != null) TrendLimits.TryGetValue(key, out limit);
            map[key] = limit ?? new TrendLimit();
        }
        TrendLimits = map.Values.Any(l => l.Ucl != null || l.Cl != null || l.Lcl != null)
            ? map
            : TrendMetrics.Defaults();

        MasterUnitLimits ??= new TrendLimit();
        AlarmWindows ??= "";
        AutoContinueWindows ??= "";
        AutoLotWindows ??= "";
        AutoLotButtons ??= "OK";
        AutoCaptureWindows ??= "";
        AutoMaintWindows ??= "";
        if (string.IsNullOrWhiteSpace(RecipeKey)) RecipeKey = "HostRecipe";
        if (string.IsNullOrEmpty(RecipeSeparator)) RecipeSeparator = "_";
        RecipeBarTypes ??= "";
        if (string.IsNullOrWhiteSpace(AutoContinueButtons)) AutoContinueButtons = "Continue;OK";
        if (!AlarmDefaultsApplied)
        {
            if (string.IsNullOrWhiteSpace(AlarmWindows)) AlarmWindows = DefaultAlarmWindows;
            AlarmDefaultsApplied = true;
        }
        if (!ErrorAlarmApplied)
        {
            // S6-03: dagdagan lang kung may laman na ang Alarm at wala pa ang title; ang blangko ay sinadyang walang bantay (hindi ginagalaw)
            if (!string.IsNullOrWhiteSpace(AlarmWindows) && !UserInputProbe.Keywords(AlarmWindows).Contains(ErrorAlarmWindow, StringComparer.OrdinalIgnoreCase))
                AlarmWindows = AlarmWindows.TrimEnd() + "\n" + ErrorAlarmWindow;
            ErrorAlarmApplied = true;
        }
        TagList ??= "";
        TagsToClear ??= "";
        TagMode = string.Equals(TagMode, "ALL", StringComparison.OrdinalIgnoreCase) ? "ALL" : "NEW";
        LotConfig.ApplyTags(this);              // T15
        Shifts ??= new ShiftTimes();
        Cleanup ??= new CleanupSettings();
        Cleanup.Normalize();

        // lumang default na hindi pa binago (07:30 / 18:30 / 19:30 / 06:30, may gap): gamitin ang bagong default
        if (Shifts.DayStart == "07:30" && Shifts.DayEnd == "18:30" && Shifts.NightStart == "19:30" && Shifts.NightEnd == "06:30")
            Shifts = new ShiftTimes();

        // dating default (07:30:02 - 19:30:01 / 19:30:02 - 07:30:01) na hindi binago: gamitin ang bagong default
        if (Shifts.DayStart == "07:30:02" && Shifts.DayEnd == "19:30:01" && Shifts.NightStart == "19:30:02" && Shifts.NightEnd == "07:30:01")
            Shifts = new ShiftTimes();

        if (!SettingsRules.ValidateShift(Shifts, out _)) Shifts = new ShiftTimes();
    }

    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(ServerPath) &&
        !string.IsNullOrWhiteSpace(SavingPath) &&
        !string.IsNullOrWhiteSpace(SendToPath) &&
        !string.IsNullOrWhiteSpace(DataSource1) &&
        !string.IsNullOrWhiteSpace(DataSource2) &&
        !string.IsNullOrWhiteSpace(DataSource3) &&
        !string.IsNullOrWhiteSpace(DataSource5) &&
        !string.IsNullOrWhiteSpace(SenderName);
}

/// <summary>
/// Mga value ng Trend at ang default na limits nila.
/// Kapareho ng METRIC_LIST at DEFAULT_LIMITS sa js/core/trend-config.js ng BMWW_website (Intercept: walang default).
/// </summary>
public static class TrendMetrics
{
    public static readonly IReadOnlyList<(string Key, string Label)> List = new[]
    {
        ("meanOffset", "Mean Offset"),
        ("stdev",      "Stdev"),
        ("cv",         "CV"),
        ("slope",      "Slope"),
        ("intercept",  "Intercept"),
        ("r2",         "R2"),
    };

    public static Dictionary<string, TrendLimit> Defaults() => new()
    {
        ["meanOffset"] = new TrendLimit { Ucl = 1.2,  Cl = 0,    Lcl = -1.2 },
        ["stdev"]      = new TrendLimit { Ucl = 3,    Cl = 1.5,  Lcl = 0 },
        ["cv"]         = new TrendLimit { Ucl = 1.5,  Cl = 0.75, Lcl = 0 },
        ["slope"]      = new TrendLimit { Ucl = 1.1,  Cl = 1,    Lcl = 0.9 },
        ["intercept"]  = new TrendLimit(),
        ["r2"]         = new TrendLimit { Ucl = 1.01, Cl = 0.99, Lcl = 0.97 },
    };
}

/// <summary>Trend limits: UCL / CL / LCL. Null = walang limit (ginagamit ng SettingsRules).</summary>
public class TrendLimit
{
    public double? Ucl { get; set; }
    public double? Cl { get; set; }
    public double? Lcl { get; set; }
}

/// <summary>
/// Sec 3.3 / 10: retention at frequency ng cleanup. Hiwalay ang araw para sa Saving path at Server path.
/// Hindi bababa sa MinDays (mas mahaba sa 1 month na kailangan ng Trend + today).
/// </summary>
public class CleanupSettings
{
    public const int MinDays = 35;
    public const int DefaultDays = 90;

    public bool Enabled { get; set; }
    public int SavingDays { get; set; } = DefaultDays;
    public int ServerDays { get; set; } = DefaultDays;
    public int EveryHours { get; set; } = 24;           // bilang ng "Run every" (ang unit ay nasa EveryUnit; Hours ang dati kaya tugma ang lumang settings)
    public string EveryUnit { get; set; } = "Hours";    // Hours / Days / Months / Years (S4-10: itinatakda ng user sa Settings)
    public int LotDays { get; set; } = DefaultDays;     // DONE lot rows na mas luma rito ay inaalis sa lot tracking

    public void Normalize()
    {
        if (SavingDays < MinDays) SavingDays = DefaultDays;
        if (ServerDays < MinDays) ServerDays = DefaultDays;
        if (LotDays < MinDays) LotDays = DefaultDays;
        if (!Units.Contains(EveryUnit)) EveryUnit = "Hours";
        if (EveryHours < 1 || EveryHours > MaxEvery(EveryUnit)) EveryHours = EveryUnit == "Hours" ? 24 : 1;
    }

    public static readonly string[] Units = { "Hours", "Days", "Months", "Years" };

    /// <summary>Pinakamalaking bilang ng "Run every" kada unit (Hours 168, Days 365, Months 36, Years 10).</summary>
    public static int MaxEvery(string unit) => unit switch { "Days" => 365, "Months" => 36, "Years" => 10, _ => 168 };

    /// <summary>Ang oras ng susunod na takbo kung ang huling takbo ay from.</summary>
    public DateTime AddInterval(DateTime from) => EveryUnit switch
    {
        "Days" => from.AddDays(EveryHours),
        "Months" => from.AddMonths(EveryHours),
        "Years" => from.AddYears(EveryHours),
        _ => from.AddHours(EveryHours),
    };
}

/// <summary>Oras ng shift sa anyong "HH:MM" (ginagamit ng SettingsRules.ValidateShift).</summary>
public class ShiftTimes
{
    // default: kapareho ng DEFAULT_TIMES sa js/core/shift-times.js ng BMWW_website
    // Default: Morning (DS) 06:50 AM - 06:30 PM, Night (NS) 06:50 PM - 06:30 AM (20 minutong pagitan); puwedeng palitan ng user sa Settings
    public string DayStart { get; set; } = "06:50:00";
    public string DayEnd { get; set; } = "18:30:00";
    public string NightStart { get; set; } = "18:50:00";
    public string NightEnd { get; set; } = "06:30:00";
}

/// <summary>Resulta ng pag-check ng settings file sa isang Saving Path.</summary>
public enum SettingsCheck
{
    /// <summary>May settings file at nabasa ito.</summary>
    Found,
    /// <summary>Wala pang settings file (o wala pang folder) - kailangan mag-setup.</summary>
    NotFound,
    /// <summary>May file pero hindi mabasa (sira ang JSON, walang access, atbp).</summary>
    Unreadable
}

/// <summary>
/// Ang settings file ay naka-save sa loob ng Saving Path:  [SavingPath]\BMWW_settings.json
/// Para malaman ng app kung nasaan ang Saving Path pag bukas, may maliit na pointer file
/// sa %AppData%\BMWW\location.txt na ang laman lang ay ang Saving Path.
/// </summary>
public static class SettingsService
{
    private const string SettingsFileName = "BMWW_settings.json";

    private static readonly string AppDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW");
    private static readonly string PointerFile = Path.Combine(AppDataDir, "location.txt");
    private static readonly string LegacyFile = Path.Combine(AppDataDir, "settings.json"); // lumang location

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    /// <summary>Full path ng settings file na kasalukuyang ginagamit (null kung wala pa).</summary>
    public static string? CurrentFilePath { get; private set; }

    /// <summary>
    /// Checker: tingnan kung may naka-save nang settings file sa ibinigay na Saving Path.
    /// Walang binabago sa disk at hindi nag-ta-throw; ang error (kung meron) ay nasa <paramref name="error"/>.
    /// </summary>
    public static SettingsCheck CheckAt(string savingPath, out AppSettings? settings, out string? error)
    {
        settings = null;
        error = null;

        if (string.IsNullOrWhiteSpace(savingPath)) return SettingsCheck.NotFound;

        try
        {
            var path = Path.Combine(savingPath.Trim(), SettingsFileName);
            if (!File.Exists(path)) return SettingsCheck.NotFound;

            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
            if (s == null)
            {
                error = "The file is empty.";
                return SettingsCheck.Unreadable;
            }

            s.Normalize();
            settings = s;
            return SettingsCheck.Found;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return SettingsCheck.Unreadable;
        }
    }

    public static AppSettings Load()
    {
        try
        {
            // 1) hanapin sa Saving Path
            if (File.Exists(PointerFile))
            {
                var dir = File.ReadAllText(PointerFile).Trim();
                var path = Path.Combine(dir, SettingsFileName);
                if (dir.Length > 0 && File.Exists(path))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                    if (s != null) { s.Normalize(); ApplySound(s); CurrentFilePath = path; return s; }
                }
            }

            // 2) lumang location (%AppData%) - para hindi mawala ang dating settings
            if (File.Exists(LegacyFile))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(LegacyFile));
                if (s != null) { s.Normalize(); ApplySound(s); CurrentFilePath = LegacyFile; return s; }
            }
        }
        catch { /* corrupt file -> blank settings */ }

        CurrentFilePath = null;
        return new AppSettings();
    }

    private static void ApplySound(AppSettings s) { VoiceAnnouncer.SoundOn = s.SoundOn; VoiceAnnouncer.VoiceOn = s.VoiceOn; }

    public static void Save(AppSettings s)
    {
        ApplySound(s);
        if (Uninstaller.Finished) return;       // S4-26: pagkatapos ng uninstall, wala nang isusulat
        Directory.CreateDirectory(s.SavingPath);
        var path = Path.Combine(s.SavingPath, SettingsFileName);
        File.WriteAllText(path, JsonSerializer.Serialize(s, Opt));

        // shift times din sa Server path (para mabasa ng Dashboard); hindi hadlang kung hindi maabot ang server
        ServerShift.Write(s);

        // tandaan kung nasaan ang Saving Path para mahanap pag bukas ulit
        Directory.CreateDirectory(AppDataDir);
        File.WriteAllText(PointerFile, s.SavingPath);

        // kung lumipat ng location, alisin ang lumang kopya para walang dalawang settings file
        var previous = CurrentFilePath;
        CurrentFilePath = path;
        if (previous != null && !string.Equals(previous, path, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(previous); } catch { /* ok lang kung hindi ma-delete */ }
        }
    }
}
