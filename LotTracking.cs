using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace BMWW;

/// <summary>
/// Sec 9 - Lot Tracking (Data source 2 at Data source 3).
///   9.2 walang barcode sa pangalan  -> UNKNOWN-n + flag (puwedeng itama ng user: scan / manual input)
///   9.4 Method A: bagong file / folder = ONGOING ang pinakabago, DONE ang mga nauna
///       Method B: _Time file na may END TIME = DONE (kumpirmasyon, lalo na sa pinakahuling row)
///   9.5 tags (dropdown) + note + optional larawan
///   9.6 lot unit average = average ng L18, L19, L20 ng DATA file; grouping sa pamamagitan ng drag and drop
///   Saving: [Saving path]\lot_tracking\[PC]\lot_tracking.json/.csv at kapareho sa Server path (golden rule).
/// </summary>
public static class LotConfig
{
    public const string Folder = "lot_tracking";
    public const string JsonFile = "lot_tracking.json";
    public const string CsvFile = "lot_tracking.csv";
    public const string Ungrouped = "Ungrouped";
    public const string Ongoing = "ONGOING";
    public const string Done = "DONE";
    public const string Ds2 = "DS2";
    public const string Ds3 = "DS3";
    public const int LookbackDays = 30;       // [ASSUMED] mga file na mas luma rito ay hindi na bagong row
    public const int MaxAverageTries = 3;
    public const int AverageRule = 2;         // 1 = L18-L20 (luma, mali sa rowbar); 2 = [Summary] > Average > Mww. Ang DONE na row na mas mababa ang AverageRule ay isang beses na kinukuwenta ulit sa scan
    public const int StaleMinutes = 30;       // ONGOING na walang END TIME at hindi na nagbabago ang data file nang ganito katagal = DONE na
    public const string Incomplete = "Incomplete";
    public const int LbSliders = 90;          // BAR TYPE LB
    public const int MbSliders = 70;          // BAR TYPE MB
    public static readonly int[] FullBars = { LbSliders, MbSliders };   // kumpletong bar (para sa BAR TYPE / progress; hindi na pang-Incomplete)
    public const int IncompleteBelow = 30;    // S4-13 (AB623): slider count na mas kaunti rito = Incomplete (hiwalay sa BAR TYPE na 90 / 70)

    /// <summary>Mga default na tag (bukod sa blangko at Incomplete). T15: puwedeng palitan ng user sa Settings > Lot tags.</summary>
    public static readonly string[] DefaultExtraTags = { "Re-measure", "Rework", "On hold", "Passed with remark" };
    public const int MaxTags = 20;
    public const int MaxTagLength = 30;

    private static string[] _tags = BuildTags(DefaultExtraTags);

    /// <summary>Mga tag sa dropdown. Blangko = walang tag; ang Incomplete ay laging nandito (awtomatiko ito).</summary>
    public static string[] Tags => _tags;

    private static string[] BuildTags(IEnumerable<string> extra) => new[] { "", Incomplete }.Concat(extra).ToArray();

    /// <summary>T15: ang tags na tinype ng user (isa kada linya o paghiwalayin ng ;). Inaalis ang blangko, doble at ang Incomplete.</summary>
    public static List<string> ParseTags(string? text)
    {
        var list = new List<string>();
        foreach (var raw in (text ?? "").Split(new[] { '\n', '\r', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.Trim();
            if (t.Length > MaxTagLength) t = t[..MaxTagLength].Trim();
            if (t.Length == 0 || t.Equals(Incomplete, StringComparison.OrdinalIgnoreCase)) continue;
            if (list.Any(x => x.Equals(t, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(t);
            if (list.Count >= MaxTags) break;
        }
        return list;
    }

    /// <summary>T15: gamitin ang tag list ng Settings (hindi pa na-set = default).</summary>
    public static void ApplyTags(AppSettings s) =>
        _tags = BuildTags(s.TagListApplied ? ParseTags(s.TagList) : DefaultExtraTags);
}

public class LotRow
{
    public string Id { get; set; } = "";               // [DS2|DS3]|[key]
    public string Source { get; set; } = "";
    public string Barcode { get; set; } = "";
    // AUTO LOT: lot unit ng rowbar mula sa pangalan ng file (hal. 4A25C20A); hiwalay na sa Barcode ng lot (hal. P2530) na itinatanong sa operator
    public string FileUnit { get; set; } = "";
    public bool Unknown { get; set; }                  // UNKNOWN-n: walang barcode (naka-flag)
    // BARCODE-01: dahilan ng OVERRIDE (walang barcode pero pinayagan ng user). Blangko = hindi nag-override.
    public string OverrideReason { get; set; } = "";
    public bool BarcodeExempt { get; set; }             // BARCODE-02: lumang UNKNOWN na lot (bago ang rule); hindi hinihingan ng barcode at kasama pa rin sa output
    public DateTime? OverrideAt { get; set; }
    public string OverrideBy { get; set; } = "";        // "[PC] / [Windows user]"
    public DateTime Start { get; set; }
    public DateTime? End { get; set; }
    public string Status { get; set; } = LotConfig.Ongoing;
    public string Tag { get; set; } = "";
    public string Note { get; set; } = "";
    public string? ImagePath { get; set; }
    public string Group { get; set; } = LotConfig.Ungrouped;      // awtomatiko: ang Wafer (LotTracker.AutoGroup)
    public bool GroupManual { get; set; }              // true = inilagay ng user sa Dashboard sa isang group (group_overrides.json); hindi na ginagalaw ng AutoGroup
    public double? Average { get; set; }
    public int? Sliders { get; set; }                  // Slider count ng DATA file (bar type)
    public int AverageTries { get; set; }
    public int AverageRule { get; set; }                // aling rule ang gumawa ng Average (LotConfig.AverageRule); 0 = luma na JSON, kukuwentahin ulit nang isang beses
    public DateTime? AverageFileTime { get; set; }      // oras ng data file noong huling subok; nagbago = ulit ang subok ng AVERAGE
    public string DataPath { get; set; } = "";
    public string? TimePath { get; set; }

    // Editable Status / automatic Tag / larawan / updating (idinagdag; ang luma na JSON ay tuloy pa ring mababasa)
    public bool StatusManual { get; set; }             // true = ang user ang nagtakda ng Status (hindi na babaguhin ng auto Method A / B)
    public bool TagManual { get; set; }                // true = ang user ang nagtakda ng Tag (hindi na babaguhin ng automatic Tag)
    public bool TagAuto { get; set; }                  // true = ang Tag ay awtomatiko (Incomplete); puwedeng tanggalin ng auto kapag kumpleto na pala
    public string? ImageFile { get; set; }             // pangalan ng kopya ng larawan sa [Saving|Server]\lot_tracking\images (para mabasa ng Dashboard)
    public DateTime? UpdatedAt { get; set; }           // huling pagbabago ng DATA file habang ONGOING ("updating" indicator sa Dashboard)
    public bool SliderLive { get; set; }               // true = ang Sliders ay galing sa ONGOING (hindi pa pinal); babasahin ulit pagka-DONE

    // Lot Monitoring header: OPERATOR (manual), BAR TYPE (manual: LB / MB; blangko = galing sa slider count), MACHINE NAME (PC)
    public string Operator { get; set; } = "";
    public string BarType { get; set; } = "";
    // Sheet5: recipe (Data source 5, Current.ini) nang nagsimula ang measurement
    public string Recipe { get; set; } = "";          // HostRecipe (hal. U_Pemto3_Middle_1100HWY_M12)
    public string Project { get; set; } = "";         // hal. U_Pemto3
    public string ProjectModel { get; set; } = "";    // hal. M12
    public string ProjectName { get; set; } = "";     // buong HostRecipe
    public string RecipeBar { get; set; } = "";       // LB / MB galing sa recipe (Long / Middle)
    public string Machine { get; set; } = "";

    // Manual na pag-edit ng Lot unit / Wafer / Rowbar No. / Block / Meas. No. (blangko = awtomatiko, galing sa barcode). Date, oras at Average ay hindi puwedeng baguhin.
    public string LotUnitEdit { get; set; } = "";
    public string WaferEdit { get; set; } = "";
    public string RowbarEdit { get; set; } = "";
    public string BlockEdit { get; set; } = "";
    public int? MeasNoEdit { get; set; }

    /// <summary>BARCODE-01: walang barcode at walang override = "NO BARCODE"; hindi isinasama sa group Excel at Endorsement hangga't hindi naaayos.</summary>
    [JsonIgnore] public bool NeedsBarcode => Unknown && !BarcodeExempt && OverrideReason.Trim().Length == 0;
    [JsonIgnore] public bool HasOverride => Unknown && OverrideReason.Trim().Length > 0;
    /// <summary>BARCODE-05 (#1): oras ng pagtatapos (o simula kung wala pang END).</summary>
    [JsonIgnore] public DateTime Finished => End ?? Start;
    /// <summary>BARCODE-05 (#1): DONE na lot na kalalabas lang (huling LotTracker.RecentDone); hindi kasama ang mga luma.</summary>
    [JsonIgnore] public bool IsRecentDone => Status == LotConfig.Done && DateTime.Now - Finished <= LotTracker.RecentDone;
    /// <summary>BARCODE-05 (#1): NO BARCODE na dapat ipaalam ngayon: ONGOING, o DONE na kalalabas lang (para hindi tahimik na mawala sa Excel / Endorsement).</summary>
    [JsonIgnore] public bool NeedsBarcodeNow => NeedsBarcode && (IsOngoing || IsRecentDone);
    [JsonIgnore] public string BarcodeText => !Unknown ? Barcode : HasOverride ? Barcode + "  (override)" : Barcode + "  (no barcode)";
    /// <summary>Remarks para sa Excel: ang Note ng user + ang dahilan ng override (kung mayroon).</summary>
    [JsonIgnore] public string RemarksText => HasOverride ? ((Note ?? "").Trim().Length > 0 ? Note + " | " : "") + "OVERRIDE: " + OverrideReason.Trim() : Note ?? "";
    [JsonIgnore] public string StartText => LotFormat.Time(Start);
    [JsonIgnore] public string EndText => End.HasValue ? LotFormat.Time(End.Value) : "";
    [JsonIgnore] public string AverageText => Average.HasValue ? Average.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "";
    [JsonIgnore] public bool IsOngoing => Status == LotConfig.Ongoing;
    // Lot unit (hal. 4A25C20A) = Wafer (4A25C) + Rowbar No. (20) + Block (A); kinukuha sa FileUnit (pangalan ng file)
    // Manual (LotUnitEdit / WaferEdit / RowbarEdit / BlockEdit) ang nauuna; kung wala, galing sa FileUnit; lumang row na walang FileUnit = sa barcode.
    [JsonIgnore] private string UnitSource => LotUnitEdit.Length > 0 ? LotUnitEdit : FileUnit.Length > 0 ? FileUnit : Barcode;
    [JsonIgnore] public string Wafer => WaferEdit.Length > 0 ? WaferEdit : LotFormat.Part(UnitSource, "w");
    [JsonIgnore] public string RowbarNo => RowbarEdit.Length > 0 ? RowbarEdit : LotFormat.Part(UnitSource, "r");
    [JsonIgnore] public string Block => BlockEdit.Length > 0 ? BlockEdit : LotFormat.Part(UnitSource, "b");
    [JsonIgnore] public string LotUnit => LotUnitEdit.Length > 0 && WaferEdit.Length + RowbarEdit.Length + BlockEdit.Length == 0 ? LotUnitEdit
        : Wafer.Length == 0 ? "" : Wafer + RowbarNo + Block;
    [JsonIgnore] public string DateText => Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    [JsonIgnore] public string MachineText => Machine.Length > 0 ? Machine : SettingsRules.MachineFolderName;
    // BAR TYPE: manual muna; tapos ang recipe (Long = LB, Middle = MB); kung wala, galing sa slider count ng file: 90 = LB, 70 = MB (iba = ipakita ang bilang, incomplete)
    [JsonIgnore] public string BarTypeText => BarType.Length > 0 ? BarType
        : RecipeBar.Length > 0 ? RecipeBar
        : Sliders == LotConfig.LbSliders ? "LB" : Sliders == LotConfig.MbSliders ? "MB" : SliderText;
    public bool Extended { get; set; }                   // sinukat habang EXTENDED ang shift
    // Master Unit ng lote (MasterUnitMark): PASS / FAIL; blangko = walang pamantayan pa
    public string MuResult { get; set; } = "";
    public double? MuValue { get; set; }             // null = walang Master Unit na kapares (NO MU)
    public double? MuCl { get; set; }
    public double? MuUcl { get; set; }
    public double? MuLcl { get; set; }
    [JsonIgnore] public string MuText => MuResult.Length > 0 ? MuResult : MuValue.HasValue ? "NO STD" : "NO MU";
    [JsonIgnore] public string MuTip => !MuValue.HasValue ? "No Master Unit measurement for this lot"
        : !MuUcl.HasValue ? $"Value {MuValue:0.####} - no earlier Master Unit run to compare with"
        : $"Value {MuValue:0.####}   UCL {MuUcl:0.####}   CL {MuCl:0.####}   LCL {MuLcl:0.####}";
    [JsonIgnore] public string StatusText => (IsOngoing ? "ONGOING MEASURE" : Status) + (Extended ? " \u00B7 EXTENDED" : "");
    [JsonIgnore] public string TagText => Tag.Length == 0 ? "NO TAG" : Tag;

    // Mga naka-merge na cell (DATE, WAFER, BARCODE, OPERATOR): ipinapakita lang sa unang row ng magkakasunod na pareho. Kinukuwenta sa LotFormat.ApplyMerge.
    // Meas. No.: ilang beses nang nasukat ang lot unit na ito sa machine (1, 2, 3 ...); kinukuwenta sa LotFormat.ApplyMeasNo, hindi sine-save
    [JsonIgnore] public int MeasNo { get; set; }
    [JsonIgnore] public string MeasNoText => MeasNo > 0 ? MeasNo.ToString(CultureInfo.InvariantCulture) : "";
    [JsonIgnore] public string DateShow { get; set; } = "";
    [JsonIgnore] public string WaferShow { get; set; } = "";
    [JsonIgnore] public string BarcodeShow { get; set; } = "";
    [JsonIgnore] public string OperatorShow { get; set; } = "";

    [JsonIgnore] public string SliderText => Sliders.HasValue ? Sliders.Value.ToString(CultureInfo.InvariantCulture) : "";
}

public class LotState
{
    public DateTime UpdatedAt { get; set; }
    public int NextUnknown { get; set; }
    public bool BarcodeRuleOn { get; set; }              // BARCODE-02: true = naipatupad na ang barcode rule (ang mga lumang UNKNOWN ay BarcodeExempt na)
    public DateTime? BarcodeAskSince { get; set; }      // AUTO LOT: mga measurement mula rito ay hinihingan ng barcode (hindi na galing sa file name)
    public DateTime? BarcodeRuleSince { get; set; }      // BARCODE-05 (#2): petsa ng unang takbo ng rule; ang DONE na lot na natapos bago nito ay exempt. Nasa barcode_rule.json din (Saving at Server)
    public List<string> Groups { get; set; } = new();
    public List<LotRow> Rows { get; set; } = new();
}

/// <summary>Isang file o folder na nakita sa Data source 2 / 3.</summary>
public class LotEntry
{
    public string Source { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Barcode { get; set; }
    public DateTime Start { get; set; }
    public string DataPath { get; set; } = "";
    public string? TimePath { get; set; }
}

public static class LotFormat
{
    public static string Time(DateTime t) => t.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);

    /// <summary>Meas. No. kada lot unit (Wafer + Rowbar + Block) kada machine, ayon sa Start (pinakauna = 1). Walang lot unit = 0. Ipasa ang LAHAT ng rows (hindi ang naka-filter).</summary>
    public static void ApplyMeasNo(IEnumerable<LotRow> all)
    {
        foreach (var g in all.GroupBy(r => r.MachineText + "|" + r.LotUnit.ToUpperInvariant()))
        {
            int n = 0;
            foreach (var r in g.OrderBy(x => x.Start).ThenBy(x => x.Id))
            {
                int auto = r.LotUnit.Length == 0 ? 0 : ++n;
                r.MeasNo = r.MeasNoEdit ?? auto;             // manual ang nauuna
            }
        }
    }

    /// <summary>
    /// Merge ng mga cell (DATE, WAFER, BARCODE, OPERATOR): ang halaga ay nasa unang row lang ng magkakasunod na pareho.
    /// Ang rows ay dapat nakaayos na (pinakabago muna). Hindi binabago ang data, display lang.
    /// </summary>
    public static void ApplyMerge(IList<LotRow> rows)
    {
        LotRow? p = null;
        foreach (var r in rows)
        {
            bool sameDate = p != null && p.DateText == r.DateText;
            bool sameBarcode = p != null && string.Equals(p.Barcode, r.Barcode, StringComparison.OrdinalIgnoreCase);
            r.DateShow = sameDate ? "" : r.DateText;
            r.WaferShow = sameDate && r.Wafer.Length > 0 && p!.Wafer == r.Wafer ? "" : r.Wafer;
            r.BarcodeShow = sameBarcode ? "" : r.BarcodeText;
            r.OperatorShow = sameBarcode && p!.Operator == r.Operator ? "" : r.Operator;
            p = r;
        }
    }

    private static readonly Regex UnitName = new(
        @"^(?<w>[A-Za-z0-9]{5})(?<r>[A-Za-z0-9]{2})(?<b>[A-Za-z0-9])$", RegexOptions.Compiled);

    /// <summary>
    /// BARCODE-06: ang barcode ay ang barcode ng LOT (hal. P2530), hindi ang lot unit; maraming rowbar sa isang barcode. Walang hugis na hinihingi:
    /// titik at / o numero lang, hindi bababa sa 5, walang maximum. Ibabalik ang mensahe ng mali; null = ayos.
    /// </summary>
    public const int MinBarcodeLength = 5;

    public static string? CheckBarcode(string? code)
    {
        var c = (code ?? "").Trim();
        if (c.Length < MinBarcodeLength || !c.All(ch => char.IsAsciiLetterOrDigit(ch)))
            return $"This is not a valid lot barcode (example: P2530). Use letters and / or numbers only, at least {MinBarcodeLength} characters. Scan again, or use OVERRIDE if the bar really has no barcode.";
        return null;
    }

    /// <summary>Hatiin ang lot unit: w = Wafer, r = Rowbar No., b = Block. Blangko kung hindi tugma ang barcode (hal. UNKNOWN-1).</summary>
    public static string Part(string barcode, string group)
    {
        var m = UnitName.Match((barcode ?? "").Trim());
        return m.Success ? m.Groups[group].Value : "";
    }
}

public static class LotScanner
{
    private static readonly Regex FolderName = new(
        @"^(?<bc>.+?)_(?<ts>\d{12})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Basahin ang listahan ng files/folders ng isang Data source (hindi binabago ang anumang nasa folder).</summary>
    public static List<LotEntry> Scan(string folder, string source, out bool reachable)
    {
        var list = new List<LotEntry>();
        reachable = false;
        if (string.IsNullOrWhiteSpace(folder)) return list;

        try
        {
            if (!Directory.Exists(folder)) return list;
            reachable = true;
            var cutoff = DateTime.Now.AddDays(-LotConfig.LookbackDays);
            var map = new Dictionary<string, LotEntry>(StringComparer.OrdinalIgnoreCase);

            // --- mga file: [BARCODE]_[yyMMddHHmmss].csv at ..._Time.csv ---
            foreach (var path in Directory.EnumerateFiles(folder, "*.csv"))
            {
                var name = Path.GetFileName(path);
                string key;
                string? barcode = null;
                string stamp = "";
                bool isTime;

                if (MasterUnitProcessor.TryParseName(name, out var bc, out var ts, out var t))
                {
                    barcode = bc; stamp = ts; isTime = t; key = bc + "_" + ts;
                }
                else
                {
                    key = Path.GetFileNameWithoutExtension(name);
                    isTime = key.EndsWith("_Time", StringComparison.OrdinalIgnoreCase);
                    if (isTime) key = key[..^5];
                }

                if (!map.TryGetValue(key, out var e))
                {
                    e = new LotEntry
                    {
                        Source = source, Key = key, Barcode = barcode,
                        Start = MasterUnitProcessor.ParseStamp(stamp) ?? SafeWriteTime(path),
                    };
                    map[key] = e;
                }
                if (isTime) e.TimePath = path; else e.DataPath = path;
            }
            foreach (var e in map.Values)
                if (e.DataPath.Length > 0 && e.Start >= cutoff) list.Add(e);

            // --- mga folder: bagong folder = bagong lot ---
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                try
                {
                    var name = Path.GetFileName(dir);
                    var m = FolderName.Match(name);
                    var start = m.Success ? MasterUnitProcessor.ParseStamp(m.Groups["ts"].Value) : null;
                    start ??= Directory.GetCreationTime(dir);
                    if (start.Value < cutoff) continue;

                    string? data = null, time = null;
                    foreach (var f in Directory.EnumerateFiles(dir, "*.csv"))
                    {
                        if (Path.GetFileNameWithoutExtension(f).EndsWith("_Time", StringComparison.OrdinalIgnoreCase)) time ??= f;
                        else data ??= f;
                    }

                    // Folder na walang sariling CSV pero may kapangalang .csv file: ang file ang DataPath (doon ang [Summary] / AVERAGE)
                    if (data == null && map.TryGetValue(name, out var flat) && flat.DataPath.Length > 0) continue;

                    list.Add(new LotEntry
                    {
                        Source = source, Key = name,
                        Barcode = m.Success ? m.Groups["bc"].Value : null,
                        Start = start.Value,
                        DataPath = data ?? dir,
                        TimePath = time,
                    });
                }
                catch { /* isang folder na hindi mabasa; laktawan */ }
            }
        }
        catch (Exception ex)
        {
            reachable = false;
            ErrorTrap.Log("Lot tracking scan " + source, ex);
        }
        return list;
    }

    /// <summary>Oras ng huling pagbabago ng file (o folder). Null kung wala o hindi mabasa.</summary>
    public static DateTime? FileTime(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            if (File.Exists(path)) return File.GetLastWriteTime(path);
            if (Directory.Exists(path)) return Directory.GetLastWriteTime(path);
        }
        catch { /* hindi mabasa ngayon */ }
        return null;
    }

    private static DateTime SafeWriteTime(string path)
    {
        try { return File.GetLastWriteTime(path); } catch { return DateTime.Now; }
    }

    /// <summary>
    /// Method B: END TIME mula sa _Time file = pinakabagong petsa/oras na nakasulat dito, kung mas huli sa simula.
    /// Null kung wala pa (o naka-lock ang file; susubukan ulit sa susunod na refresh).
    /// </summary>
    public static DateTime? ReadEnd(string? timePath, DateTime start)
    {
        if (string.IsNullOrWhiteSpace(timePath) || !File.Exists(timePath)) return null;
        string text;
        try
        {
            using var fs = new FileStream(timePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            text = sr.ReadToEnd();
        }
        catch { return null; }

        DateTime? max = null;
        foreach (var token in text.Split(new[] { ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = token.Trim().Trim('"');
            if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year >= 2000)
                if (max == null || d > max) max = d;
        }
        return max.HasValue && max.Value > start ? max : null;
    }

    /// <summary>Pinakamahabang makatwirang tagal ng isang measurement ng lot (oras). Mas mahaba rito ang END TIME = mali ang nabasa.</summary>
    public const int MaxMeasureHours = 12;

    /// <summary>END TIME na mas huli sa Start at hindi lalampas sa MaxMeasureHours. Kung hindi, null (mali ang nabasa).</summary>
    public static DateTime? Plausible(DateTime? end, DateTime start) =>
        end.HasValue && end.Value > start && (end.Value - start).TotalHours <= MaxMeasureHours ? end : null;

    /// <summary>
    /// Sheet 3 (C673, B512): END TIME mula sa DATA file mismo: ang row sa ilalim ng header na "Start time, End time, Rowbar count, Slider count".
    /// Ito ang pinakatiyak na pinagmulan (hindi nakadepende sa _Time file). Null kung wala pa o hindi makatwiran.
    /// </summary>
    public static DateTime? ReadEndFromData(string? dataPath, DateTime start)
    {
        if (string.IsNullOrWhiteSpace(dataPath) || !File.Exists(dataPath)) return null;
        try
        {
            var rows = MasterCsv.ReadRows(dataPath);
            for (int i = rows.Count - 2; i >= 0; i--)
            {
                var head = rows[i];
                int col = Array.FindIndex(head, h => h.Trim().Equals("End time", StringComparison.OrdinalIgnoreCase));
                if (col < 0) continue;
                var data = rows[i + 1];
                if (col < data.Length &&
                    DateTime.TryParse(data[col].Trim().Trim('"'), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year >= 2000)
                    return Plausible(d, start);
                return null;
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Pinakamahusay na END TIME: una ang nasa DATA file, pangalawa ang _Time file. Ang _Time na oras na mali ang petsa (hal. oras lang ang nakasulat,
    /// kaya ibang araw ang nabasa) ay inililipat sa araw ng Start; kapag hindi pa rin makatwiran, null.
    /// </summary>
    public static DateTime? ReadEndBest(string? timePath, string? dataPath, DateTime start)
    {
        var fromData = ReadEndFromData(dataPath, start);
        if (fromData.HasValue) return fromData;

        var t = ReadEnd(timePath, start);
        if (!t.HasValue) return null;
        var ok = Plausible(t, start);
        if (ok.HasValue) return ok;

        var rebased = start.Date + t.Value.TimeOfDay;
        if (rebased < start) rebased = rebased.AddDays(1);
        return Plausible(rebased, start);
    }

    /// <summary>True kung ang file ay isinulat sa loob ng huling ActiveSeconds (kasusulat pa lang ng machine = hindi pa tapos ang measurement).</summary>
    public static bool RecentlyWritten(string? path)
    {
        var t = FileTime(path);
        return t.HasValue && (DateTime.Now - t.Value).TotalSeconds < OngoingProbe.ActiveSeconds;
    }

    /// <summary>
    /// Lot unit average = ang row "Average" sa column "Mww" ng [Summary] table ng DATA file (ang tunay na average ng rowbar).
    /// Null kung hindi mabasa o wala pa ang Summary (hindi kailanman ginagawa-gawa ang AVERAGE).
    /// </summary>
    public static double? ReadAverage(string dataPath)
    {
        if (string.IsNullOrWhiteSpace(dataPath) || !File.Exists(dataPath)) return null;
        try { return ReadSummaryAverage(MasterCsv.ReadRows(dataPath)); }
        catch { return null; }
    }

    /// <summary>[Summary] -> header row (",WRR,Mww,PT,...") -> row na nagsisimula sa "Average"; ang value ay nasa column ng "Mww".</summary>
    internal static double? ReadSummaryAverage(List<string[]> rows)
    {
        for (int r = 0; r + 1 < rows.Count; r++)
        {
            if (rows[r].Length == 0 || !rows[r][0].Trim().StartsWith("[Summary]", StringComparison.OrdinalIgnoreCase)) continue;

            int col = Array.FindIndex(rows[r + 1], h => h.Trim().Equals("Mww", StringComparison.OrdinalIgnoreCase));
            if (col < 0) return null;

            for (int i = r + 2; i < rows.Count; i++)
            {
                var first = rows[i].Length > 0 ? rows[i][0].Trim() : "";
                if (first.Equals("Average", StringComparison.OrdinalIgnoreCase)) return MasterCsv.ToNumber(MasterCsv.Cell(rows, i, col));
                if (first.StartsWith("Start time", StringComparison.OrdinalIgnoreCase)) break;     // dulo na ng Summary
            }
            return null;
        }
        return null;
    }

    /// <summary>Slider count ng DATA file: ang row sa ilalim ng header na "Start time, End time, Rowbar count, Slider count". Null kung wala o hindi mabasa.</summary>
    public static int? ReadSliderCount(string dataPath)
    {
        if (string.IsNullOrWhiteSpace(dataPath) || !File.Exists(dataPath)) return null;
        try
        {
            var rows = MasterCsv.ReadRows(dataPath);
            for (int i = rows.Count - 2; i >= 0; i--)          // nasa dulo ng file, kaya mula sa baba
            {
                var head = rows[i];
                int col = Array.FindIndex(head, h => h.Trim().Equals("Slider count", StringComparison.OrdinalIgnoreCase));
                if (col < 0) continue;
                var data = rows[i + 1];
                if (col < data.Length && int.TryParse(data[col].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0) return n;
            }
            return null;
        }
        catch { return null; }
    }
}

public static class LotTracker
{
    /// <summary>Alarm fix: true habang tumatakbo ang machine (Stop enabled) o may bukas na alarm window (naghihintay ng user). Hindi ito minamarkahang DONE ng Method B / C.</summary>
    public static volatile bool MachineBusy;

    /// <summary>R88 / R113: hiwalay na flag kung alarm window ang dahilan ng MachineBusy (False = Stop button lang ng Production Mode).</summary>
    public static volatile bool AlarmOpen;
    /// <summary>R88 / R113: hanggang ilang minuto na tahimik ang DATA file ay hawak pa ng MachineBusy ang lot bilang ONGOING. Pagkatapos nito, tuloy ang Method B / C (DONE).</summary>
    public const int RunningHoldMinutes = 30, AlarmHoldMinutes = 120;

    /// <summary>True kung dapat pang hawakan bilang ONGOING ang pinakahuling row dahil busy ang machine. May hangganan para hindi ma-stuck ang lot na tapos na (walang END TIME).</summary>
    private static bool BusyHolds(LotRow row)
    {
        if (!MachineBusy) return false;
        var last = LotScanner.FileTime(row.DataPath) ?? row.UpdatedAt ?? row.Start;
        return (DateTime.Now - last).TotalMinutes < (AlarmOpen ? AlarmHoldMinutes : RunningHoldMinutes);
    }

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    /// <summary>
    /// ends = END TIME ng bawat row (id -> oras) na nabasa na sa background, para hindi mag-IO sa UI thread.
    /// Pagsamahin ang nakita sa DS2/DS3 at ang naka-save na rows (hindi nawawala ang tag, note, group, barcode ng user).
    /// Ibabalik kung may nagbago (para i-save at i-refresh ang screen).
    /// </summary>
    public static bool Merge(LotState st, List<LotEntry> entries, bool ds2Reachable, bool ds3Reachable,
                             IReadOnlyDictionary<string, DateTime> ends)
    {
        bool changed = false;
        var byId = new Dictionary<string, LotRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in st.Rows) byId[r.Id] = r;
        if (!st.BarcodeAskSince.HasValue) { st.BarcodeAskSince = DateTime.Now; changed = true; }

        foreach (var e in entries)
        {
            var id = e.Source + "|" + e.Key;
            if (!byId.TryGetValue(id, out var row))
            {
                row = new LotRow { Id = id, Source = e.Source, Start = e.Start, Machine = SettingsRules.MachineFolderName };
                // ang lumang measurement (bago ang BarcodeAskSince) ay barcode pa rin ang nasa file name
                if (string.IsNullOrWhiteSpace(e.Barcode) || e.Start >= st.BarcodeAskSince.Value.AddMinutes(-1))
                {
                    st.NextUnknown++;
                    row.Barcode = "UNKNOWN-" + st.NextUnknown;
                    row.Unknown = true;
                }
                else row.Barcode = e.Barcode!;
                st.Rows.Add(row);
                byId[id] = row;
                changed = true;
            }
            if (row.FileUnit.Length == 0 && LotFormat.Part(e.Barcode ?? "", "w").Length > 0) { row.FileUnit = e.Barcode!.Trim(); changed = true; }
            if (AutoGroup(row)) changed = true;
            if (RecipeReader.Stamp(row)) changed = true;      // Sheet5: Project / recipe galing sa Data source 5
            if (row.DataPath != e.DataPath) { row.DataPath = e.DataPath; changed = true; }
            if (e.TimePath != null && row.TimePath != e.TimePath) { row.TimePath = e.TimePath; changed = true; }
        }

        foreach (var r in st.Rows) changed |= AutoGroup(r);            // existing rows
        // Mga lumang row (lampas sa lookback) na folder ang na-save na DataPath: ibalik sa kapangalang .csv file
        foreach (var r in st.Rows)
            if (r.DataPath.Length > 0 && Directory.Exists(r.DataPath) && File.Exists(r.DataPath + ".csv"))
            {
                r.DataPath += ".csv";
                changed = true;
            }
        // Sheet 3 (C673): ang DONE na row na mali ang END TIME (mas maaga sa Start o lampas MaxMeasureHours) ay itinatama kapag may tamang nabasa
        foreach (var r in st.Rows)
            if (r.Status == LotConfig.Done && !r.StatusManual && r.End.HasValue && LotScanner.Plausible(r.End, r.Start) == null
                && ends.TryGetValue(r.Id, out var fixedEnd) && r.End != fixedEnd)
            {
                r.End = fixedEnd;
                changed = true;
            }
        if (ds2Reachable) changed |= UpdateStatus(st, LotConfig.Ds2, ends);
        if (ds3Reachable) changed |= UpdateStatus(st, LotConfig.Ds3, ends);
        if (changed) st.UpdatedAt = DateTime.Now;
        return changed;
    }

    /// <summary>Awtomatikong group = Wafer. Kapag may bagong wafer, may bagong group na agad (walang manual na gagawin).</summary>
    public static bool AutoGroup(LotRow row)
    {
        if (row.GroupManual) return false;                 // manual na group mula sa Dashboard
        var wafer = row.Wafer;
        if (wafer.Length == 0 && !row.Unknown) wafer = row.Barcode.Trim();   // BARCODE-06: barcode ng lot (hal. P2530) na walang hugis ng lot unit = ang group
        if (wafer.Length == 0 || string.Equals(row.Group, wafer, StringComparison.OrdinalIgnoreCase)) return false;
        row.Group = wafer;
        return true;
    }

    /// <summary>
    /// Manual na group galing sa Dashboard: [Sender folder]\lot_tracking\group_overrides.json  { "overrides": { "[row Id]": "[group]" } }.
    /// Ibabalik ang null kung hindi maabot ang server / hindi mabasa ang file (walang babaguhin); walang file = walang override.
    /// </summary>
    public const string OverridesFile = "group_overrides.json";

    public static Dictionary<string, string>? ReadGroupOverrides(AppSettings s)
    {
        try
        {
            var sender = s.SenderFolder;
            if (string.IsNullOrWhiteSpace(sender) || !Directory.Exists(sender)) return null;
            var path = Path.Combine(sender, LotConfig.Folder, OverridesFile);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!top.Name.Equals("overrides", StringComparison.OrdinalIgnoreCase) || top.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var p in top.Value.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                        map[p.Name] = p.Value.GetString()!.Trim();
            }
            return map;
        }
        catch (Exception ex) { ErrorTrap.Log("Lot group overrides", ex); return null; }
    }

    // ---------- S4-16: Operator / Bar type / Tag na itinakda sa Dashboard (Per shift table) ----------

    /// <summary>[Sender folder]\lot_tracking\row_edits.json  { "rows": { "[row Id]": { "operator", "barType", "tag" } }, "shiftOperators": {...} }. Isinusulat ng Dashboard.</summary>
    public const string RowEditsFile = "row_edits.json";

    public class RowEdit
    {
        public string? Operator { get; set; }
        public string? BarType { get; set; }
        public string? Tag { get; set; }        // null = walang pagbabago; "" = alisin ang tag
        public string? Remarks { get; set; }    // null = walang pagbabago; "" = blangko ang Remarks
        public string? Status { get; set; }     // ONGOING / DONE (galing sa manual na edit sa Excel / CSV; hindi galing sa row_edits.json ng Dashboard)
        public string? Barcode { get; set; }            // BARCODE-05 (#3): barcode na inilagay sa Dashboard (Fix)
        public string? OverrideReason { get; set; }     // BARCODE-05 (#3): OVERRIDE na itinakda sa Dashboard (Fix)
        public string? By { get; set; }                 // BARCODE-05 (#3): "user@PC" ng Dashboard
    }

    /// <summary>null = hindi maabot ang server / hindi mabasa (walang babaguhin); walang file = walang laman.</summary>
    public static Dictionary<string, RowEdit>? ReadRowEdits(AppSettings s)
    {
        try
        {
            var sender = s.SenderFolder;
            if (string.IsNullOrWhiteSpace(sender) || !Directory.Exists(sender)) return null;
            var path = Path.Combine(sender, LotConfig.Folder, RowEditsFile);
            var map = new Dictionary<string, RowEdit>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!top.Name.Equals("rows", StringComparison.OrdinalIgnoreCase) || top.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var p in top.Value.EnumerateObject())
                {
                    if (p.Value.ValueKind != JsonValueKind.Object) continue;
                    var e = new RowEdit();
                    foreach (var f in p.Value.EnumerateObject())
                    {
                        if (f.Value.ValueKind != JsonValueKind.String) continue;
                        var v = f.Value.GetString() ?? "";
                        if (f.Name.Equals("operator", StringComparison.OrdinalIgnoreCase)) e.Operator = v.Trim();
                        else if (f.Name.Equals("barType", StringComparison.OrdinalIgnoreCase)) e.BarType = v.Trim();
                        else if (f.Name.Equals("tag", StringComparison.OrdinalIgnoreCase)) e.Tag = v.Trim();
                        else if (f.Name.Equals("remarks", StringComparison.OrdinalIgnoreCase)) e.Remarks = v.Trim();
                        else if (f.Name.Equals("barcode", StringComparison.OrdinalIgnoreCase)) e.Barcode = v.Trim();
                        else if (f.Name.Equals("overrideReason", StringComparison.OrdinalIgnoreCase)) e.OverrideReason = v.Trim();
                        else if (f.Name.Equals("by", StringComparison.OrdinalIgnoreCase)) e.By = v.Trim();
                    }
                    map[p.Name] = e;
                }
            }
            return map;
        }
        catch (Exception ex) { ErrorTrap.Log("Lot row edits", ex); return null; }
    }

    /// <summary>"shiftOperators" ng row_edits.json ("yyyy-MM-dd|Morning" -> pangalan). Walang file / hindi mabasa = walang laman.</summary>
    public static Dictionary<string, string> ReadShiftOperators(AppSettings s)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var sender = s.SenderFolder;
            if (string.IsNullOrWhiteSpace(sender)) return map;
            var path = Path.Combine(sender, LotConfig.Folder, RowEditsFile);
            if (!File.Exists(path)) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!top.Name.Equals("shiftOperators", StringComparison.OrdinalIgnoreCase) || top.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var p in top.Value.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                        map[p.Name] = p.Value.GetString()!.Trim();
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Lot shift operators", ex); }
        return map;
    }

    /// <summary>
    /// Default ng blangkong Operator = operator ng shift: galing sa shiftOperators; kung wala, ang operator na nailagay na sa
    /// ibang row ng parehong shift (pinakabago). Hindi pinapalitan ang may laman na.
    /// </summary>
    public static bool ApplyShiftOperators(LotState st, IReadOnlyDictionary<string, string> shiftOps, ShiftTimes? shifts)
    {
        bool changed = false;
        var nowKey = ShiftAssigner.Assign(DateTime.Now, shifts).Key;
        // ang placeholder ay itinuturing na blangko: napapalitan kapag may totoong pangalan na
        static bool NoName(string op) => op.Length == 0 || op == "DS-OPERATOR" || op == "NS-OPERATOR";
        foreach (var g in st.Rows.GroupBy(r => r.MachineText + "\n" + ShiftAssigner.Assign(r.Start, shifts).Key).ToList())
        {
            if (g.All(r => !NoName(r.Operator))) continue;
            var key = g.Key[(g.Key.IndexOf('\n') + 1)..];
            var name = shiftOps.TryGetValue(key, out var o) ? o
                     : g.Where(r => !NoName(r.Operator)).OrderByDescending(r => r.Start).Select(r => r.Operator).FirstOrDefault() ?? "";
            // tapos na ang shift at walang naglagay ng pangalan: DS-OPERATOR / NS-OPERATOR
            if (name.Length == 0 && key != nowKey) name = key.EndsWith("|Night", StringComparison.Ordinal) ? "NS-OPERATOR" : "DS-OPERATOR";
            if (name.Length == 0) continue;
            foreach (var r in g.Where(r => NoName(r.Operator) && r.Operator != name)) { r.Operator = name; changed = true; }
        }
        return changed;
    }

    /// <summary>
    /// Ilapat ang mga pagbabago ng Dashboard. Operator at Bar type: itinatakda. Tag: ang pinili ng user ay TagManual (hindi na ginagalaw ng automatic Tag);
    /// "" = alisin ang tag at balik sa automatic. Ang mga nailapat na Id ay nasa applied (aalisin sa file pagkatapos mai-save ang lot_tracking.json).
    /// </summary>
    public static bool ApplyRowEdits(LotState st, Dictionary<string, RowEdit>? edits, List<string> applied)
    {
        if (edits == null || edits.Count == 0) return false;
        bool changed = false;
        foreach (var r in st.Rows)
        {
            if (!edits.TryGetValue(r.Id, out var e)) continue;
            if (e.Operator != null && !string.Equals(r.Operator, e.Operator, StringComparison.Ordinal)) { r.Operator = e.Operator; changed = true; }
            if (e.BarType != null && !string.Equals(r.BarType, e.BarType, StringComparison.Ordinal)) { r.BarType = e.BarType; changed = true; }
            if (e.Remarks != null && !string.Equals(r.Note, e.Remarks, StringComparison.Ordinal)) { r.Note = e.Remarks; changed = true; }
            changed |= ApplyBarcodeEdit(r, e);       // BARCODE-05 (#3): Fix galing sa Dashboard
            if (e.Status != null)
            {
                var v = e.Status.Trim().ToUpperInvariant();
                if (v == LotConfig.Ongoing && r.Status != LotConfig.Ongoing) { r.Status = LotConfig.Ongoing; r.End = null; r.StatusManual = true; changed = true; AutoTag(r); }
                else if (v == LotConfig.Done && r.Status != LotConfig.Done) { r.Status = LotConfig.Done; r.End ??= DateTime.Now; r.StatusManual = true; changed = true; AutoTag(r); }
            }
            if (e.Tag != null)
            {
                if (e.Tag.Length == 0)
                {
                    if (r.TagManual || r.Tag.Length > 0) { r.Tag = ""; r.TagManual = false; r.TagAuto = false; changed = true; AutoTag(r); }
                }
                else if (!string.Equals(r.Tag, e.Tag, StringComparison.Ordinal) || !r.TagManual)
                {
                    r.Tag = e.Tag; r.TagManual = true; r.TagAuto = false; changed = true; AutoTag(r);
                }
            }
            applied.Add(r.Id);
        }
        return changed || applied.Count > 0;
    }

    /// <summary>
    /// BARCODE-05 (#3): ang Fix ng Dashboard. May Barcode = itakda ang barcode (balido lang); may OverrideReason = OVERRIDE (para sa lot na walang barcode).
    /// Nasa history (barcode_history.csv) ang bawat pagbabago.
    /// </summary>
    private static bool ApplyBarcodeEdit(LotRow r, RowEdit e)
    {
        var by = string.IsNullOrWhiteSpace(e.By) ? "Dashboard" : e.By!.Trim() + " (Dashboard)";
        if (!string.IsNullOrWhiteSpace(e.Barcode))
        {
            var code = e.Barcode!.Trim();
            if (LotFormat.CheckBarcode(code) != null) { ErrorTrap.Log("Lot row edits", new InvalidDataException("Dashboard barcode ignored (invalid): " + code)); return false; }
            if (!r.Unknown && string.Equals(r.Barcode, code, StringComparison.OrdinalIgnoreCase)) return false;
            var old = r.Barcode;
            var action = r.Unknown ? "SET" : "CHANGE";
            r.Barcode = code; r.Unknown = false;
            r.OverrideReason = ""; r.OverrideAt = null; r.OverrideBy = "";
            AutoGroup(r);
            BarcodeHistory.Add(action, r, old, code, "", by);
            return true;
        }
        if (!string.IsNullOrWhiteSpace(e.OverrideReason) && r.Unknown)
        {
            var reason = e.OverrideReason!.Trim();
            if (BarcodeOverrideReasons.Check(reason) != null) return false;
            if (string.Equals(r.OverrideReason.Trim(), reason, StringComparison.Ordinal)) return false;
            r.OverrideReason = reason; r.OverrideAt = DateTime.Now; r.OverrideBy = by;
            BarcodeHistory.Add("OVERRIDE", r, r.Barcode, r.Barcode, reason, by);
            return true;
        }
        return false;
    }

    /// <summary>Alisin sa row_edits.json ang mga nailapat na (para hindi mabalik ang mga susunod na pagbabago ng user sa BMWW). Ang shiftOperators ay hindi ginagalaw.</summary>
    public static void ConsumeRowEdits(AppSettings s, IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0) return;
        try
        {
            var sender = s.SenderFolder;
            if (string.IsNullOrWhiteSpace(sender)) return;
            var path = Path.Combine(sender, LotConfig.Folder, RowEditsFile);
            if (!File.Exists(path)) return;
            var root = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
            if (root == null) return;
            var rowsKey = root.Select(kv => kv.Key).FirstOrDefault(k => k.Equals("rows", StringComparison.OrdinalIgnoreCase));
            if (rowsKey == null || root[rowsKey] is not JsonObject rows) return;
            bool any = false;
            foreach (var id in ids)
            {
                var key = rows.Select(kv => kv.Key).FirstOrDefault(k => k.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (key != null && rows.Remove(key)) any = true;
            }
            if (!any) return;
            var temp = path + ".tmp";
            File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        catch (Exception ex) { ErrorTrap.Log("Lot row edits consume", ex); }
    }

    /// <summary>Ilapat ang manual na group ng Dashboard. Kapag inalis sa group (wala na sa overrides), balik sa awtomatikong group = Wafer.</summary>
    public static bool ApplyGroupOverrides(LotState st, Dictionary<string, string>? over)
    {
        if (over == null) return false;
        bool changed = false;
        foreach (var r in st.Rows)
        {
            if (over.TryGetValue(r.Id, out var g) && g.Length > 0)
            {
                if (!r.GroupManual || !string.Equals(r.Group, g, StringComparison.Ordinal)) { r.Group = g; r.GroupManual = true; changed = true; }
            }
            else if (r.GroupManual)
            {
                r.GroupManual = false;
                r.Group = LotConfig.Ungrouped;
                AutoGroup(r);
                changed = true;
            }
        }
        return changed;
    }

    private static bool UpdateStatus(LotState st, string source, IReadOnlyDictionary<string, DateTime> ends)
    {
        bool changed = false;
        var rows = st.Rows.Where(r => r.Source == source).OrderBy(r => r.Start).ThenBy(r => r.Id).ToList();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.StatusManual) continue;                       // itinakda ng user: hindi ginagalaw
            if (row.Status == LotConfig.Done) continue;           // nananatiling DONE

            DateTime? end = ends.TryGetValue(row.Id, out var found) ? found : null;   // nabasa na sa background
            bool isLast = i == rows.Count - 1;

            if (!isLast)                                           // Method A: may mas bago na, tapos na ito
            {
                row.Status = LotConfig.Done;
                row.End = end ?? rows[i + 1].Start;
                changed = true;
            }
            else if (BusyHolds(row) && ReadEndFromData(row.DataPath, row.Start) == null) { /* may user interaction o tumatakbo pa ang machine: hindi pa tapos */ }
            else if (end.HasValue)                                 // Method B: may END TIME na ang pinakahuli
            {
                row.Status = LotConfig.Done;
                row.End = end;
                changed = true;
            }
            else if ((DateTime.Now - (row.UpdatedAt ?? row.Start)).TotalMinutes > LotConfig.StaleMinutes)
            {
                row.Status = LotConfig.Done;                       // Method C: matagal nang walang bagong sulat, hindi na ito ongoing
                row.End = row.UpdatedAt ?? row.Start;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>
    /// Sec 10 - cleanup ng lot tracking: alisin ang DONE na rows na ang Start ay mas luma sa cutoff. Hindi ginagalaw ang ONGOING.
    /// Start ang batayan dahil iyon din ang ginagamit ng scanner (LookbackDays = 30); ang retention ay hindi bababa sa
    /// CleanupSettings.MinDays (35), kaya hindi na muling madadagdag ang inalis na row. Ibabalik ang mga inalis.
    /// </summary>
    public static List<LotRow> Prune(LotState st, DateTime cutoff)
    {
        var old = st.Rows.Where(r => r.Status == LotConfig.Done && r.Start < cutoff).ToList();
        if (old.Count == 0) return old;

        var ids = old.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        st.Rows.RemoveAll(r => ids.Contains(r.Id));
        st.UpdatedAt = DateTime.Now;
        return old;
    }

    /// <summary>
    /// Automatic Tag (S4-13, AB623): DONE na row na ang slider count ay MAS KAUNTI SA 30 = "Incomplete". Ang BAR TYPE (LB 90 / MB 70) ay hiwalay at hindi na batayan nito.
    /// Hindi ginagalaw kapag ang user ang nagtakda ng tag (TagManual). Kapag 30 pataas na pala, inaalis ang awtomatikong Incomplete.
    /// Ibabalik kung may nagbago.
    /// </summary>
    public static bool AutoTag(LotRow row)
    {
        bool tagChanged = false;
        if (!(row.TagManual || row.Status != LotConfig.Done || !row.Sliders.HasValue || row.SliderLive))
        {
            bool incomplete = row.Sliders!.Value < LotConfig.IncompleteBelow;
            if (incomplete && row.Tag.Length == 0) { row.Tag = LotConfig.Incomplete; row.TagAuto = true; tagChanged = true; }
            else if (!incomplete && row.TagAuto && row.Tag == LotConfig.Incomplete) { row.Tag = ""; row.TagAuto = false; tagChanged = true; }
        }
        bool remarked = AutoRemark(row);        // pagkatapos ng Tag, dahil ang Remarks ay sumusunod sa Tag
        return tagChanged || remarked;
    }

    private const string RemarkDone = "DONE MEASUREMENT";
    private const string RemarkRemeasure = "FOR RE-MEASURE";
    private const string RemarkRemeasureOld = "RE-MEASURE";      // dating text: awtomatiko rin, napapalitan ng bago

    /// <summary>
    /// Automatic Remarks (DONE lang): may Tag = FOR RE-MEASURE; walang Tag at kulang ang slider (Incomplete) = FOR RE-MEASURE; walang Tag at kumpleto = DONE MEASUREMENT;
    /// hindi pa DONE = blangko. Blangko o dating automatic na Remarks lang ang pinapalitan; hindi ginagalaw ang tinype ng user.
    /// </summary>
    private static bool AutoRemark(LotRow row)
    {
        var current = row.Note ?? "";
        if (current.Length > 0 && current != RemarkDone && current != RemarkRemeasure && current != RemarkRemeasureOld) return false;

        string wanted = row.Status != LotConfig.Done ? ""
            : row.Tag.Length > 0 ? RemarkRemeasure
            : !row.Sliders.HasValue || row.SliderLive ? current
            : row.Sliders.Value < LotConfig.IncompleteBelow ? RemarkRemeasure : RemarkDone;
        if (wanted == current) return false;
        row.Note = wanted;
        return true;
    }

    /// <summary>
    /// Mga row na kailangan pang basahin ang average (DONE, may data file, hindi pa umabot sa max na subok).
    /// Kapag nagbago ang data file mula noong huling subok, bumabalik sa 0 ang bilang (dati, 3 palpak habang sinusulat pa = wala nang AVERAGE kailanman).
    /// </summary>
    public static List<LotRow> NeedAverage(LotState st) =>
        st.Rows.Where(r => r.Status == LotConfig.Done && (r.Average == null || r.Sliders == null || r.SliderLive || r.AverageRule < LotConfig.AverageRule) && r.DataPath.Length > 0
                           && File.Exists(r.DataPath) && CanTryAverage(r)).ToList();

    private static bool CanTryAverage(LotRow r)
    {
        var written = File.GetLastWriteTimeUtc(r.DataPath);
        if (r.AverageFileTime != written) { r.AverageFileTime = written; r.AverageTries = 0; }
        return r.AverageTries < LotConfig.MaxAverageTries;
    }

    // ---------- save / load ----------

    private static string? SavingFile(AppSettings s)
    {
        var dir = Mirror.SavingDir(s, LotConfig.Folder);
        return dir == null ? null : Path.Combine(dir, LotConfig.JsonFile);
    }

    private static string? ServerFile(AppSettings s)
    {
        var dir = Mirror.ServerDir(s, LotConfig.Folder);
        return dir == null ? null : Path.Combine(dir, LotConfig.JsonFile);
    }

    /// <summary>
    /// True kung nawawala ang lot_tracking.json sa Saving path, o sa Server (kapag maabot ang Sender folder; offline ang server = hindi binibilang).
    /// Ginagamit ng LotView para gawin ulit ang file kapag nabura (hal. aksidenteng na-delete); kapag meron na, normal na update lang.
    /// </summary>
    public static bool JsonMissing(AppSettings s)
    {
        try
        {
            var saving = SavingFile(s);
            if (saving != null && !File.Exists(saving)) return true;
            var server = ServerFile(s);
            var sender = s.SenderFolder;
            if (server != null && !string.IsNullOrWhiteSpace(sender) && Directory.Exists(sender) && !File.Exists(server)) return true;
        }
        catch { /* hindi maabot ngayon: susubukan ulit sa susunod */ }
        return false;
    }

    /// <summary>Basahin ang naka-save na rows, tags at groups (Saving path muna, saka Server path). Walang file = bago.</summary>
    public static LotState Load(AppSettings s)
    {
        foreach (var path in new[] { SavingFile(s), ServerFile(s) })
        {
            try
            {
                if (path == null || !File.Exists(path)) continue;
                var st = JsonSerializer.Deserialize<LotState>(File.ReadAllText(path, Encoding.UTF8), Opt);
                if (st == null) continue;
                st.Rows ??= new();
                st.Groups ??= new();
                return st;
            }
            catch (Exception ex) { ErrorTrap.Log("Lot tracking load", ex); }
        }
        return new LotState();
    }

    /// <summary>Gaano katagal pagkatapos matapos ang lot ay "kalalabas lang" pa para sa popup / alert ng NO BARCODE (#1).</summary>
    public static readonly TimeSpan RecentDone = TimeSpan.FromHours(24);

    public const string BarcodeRuleFile = "barcode_rule.json";

    /// <summary>
    /// BARCODE-05 (#2): ang petsa ng unang takbo ng barcode rule. Itinatabi sa lot_tracking.json (BarcodeRuleSince) at sa barcode_rule.json ng Saving at Server,
    /// kaya kahit mabura o ma-reset ang lot_tracking.json, ang pinakamaagang nakitang petsa ang gagamitin. Walang nakita kahit saan = ngayon (unang takbo).
    /// </summary>
    public static DateTime ResolveBarcodeRuleSince(AppSettings s, LotState st)
    {
        var dirs = new[] { Mirror.SavingDir(s, LotConfig.Folder), Mirror.ServerDir(s, LotConfig.Folder) };
        var found = new List<DateTime>();
        if (st.BarcodeRuleSince.HasValue) found.Add(st.BarcodeRuleSince.Value);
        foreach (var d in dirs)
        {
            var t = ReadRuleFile(d);
            if (t.HasValue) found.Add(t.Value);
        }
        var since = found.Count > 0 ? found.Min() : DateTime.Now;
        foreach (var d in dirs)
            if (d != null && ReadRuleFile(d) != since) WriteRuleFile(d, since);        // itabi sa wala pa (o mas bago) na kopya
        return since;
    }

    private static DateTime? ReadRuleFile(string? dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) return null;
            var path = Path.Combine(dir, BarcodeRuleFile);
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Name.Equals("since", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String
                    && DateTime.TryParse(p.Value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return t;
        }
        catch (Exception ex) { ErrorTrap.Log("Barcode rule read", ex); }
        return null;
    }

    private static void WriteRuleFile(string dir, DateTime since)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, BarcodeRuleFile);
            var temp = path + ".tmp";
            var body = "{ \"since\": \"" + since.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "\" }";
            File.WriteAllText(temp, body, new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        catch { /* hindi maabot ngayon (hal. offline ang server): susubukan ulit sa susunod na pagbukas */ }
    }

    /// <summary>
    /// BARCODE-02 (Endorsement): hindi pa naka-update ang BMWW ng machine na iyon (walang BarcodeRuleOn), kaya lahat ng UNKNOWN ay exempt.
    /// Hindi na ito ginagamit ng BMWW Lot tracking mismo (tingnan ang bersyon na may petsa sa ibaba); naka-memory lang ang binabago ng Endorsement.
    /// </summary>
    public static bool EnableBarcodeRule(LotState st)
    {
        if (st.BarcodeRuleOn) return false;
        foreach (var r in st.Rows)
            if (r.Unknown) r.BarcodeExempt = true;
        st.BarcodeRuleOn = true;
        return true;
    }

    /// <summary>
    /// BARCODE-02 / 05: itakda ang petsa ng rule at i-exempt ang mga lumang lot (tingnan ang ApplyBarcodeExempt).
    /// Ibabalik ang true kung may binago (kailangang i-save). Ligtas ulit-ulitin.
    /// </summary>
    public static bool EnableBarcodeRule(LotState st, DateTime since)
    {
        bool changed = false;
        if (!st.BarcodeRuleOn) { st.BarcodeRuleOn = true; changed = true; }
        if (st.BarcodeRuleSince != since) { st.BarcodeRuleSince = since; changed = true; }
        return ApplyBarcodeExempt(st) | changed;
    }

    /// <summary>
    /// BARCODE-05 (#2, #9): exempt ay ayon sa PETSA, hindi sa flag lang: ang UNKNOWN na lot na DONE na at natapos BAGO ang BarcodeRuleSince.
    /// Ang ONGOING ay hindi exempt (hihingan pa rin ng barcode); ang lot na tumatakbo noong nag-update at natapos pagkatapos ay hindi rin exempt.
    /// Tinatawag sa bawat takbo ng Lot tracking, kaya pati ang mga row na bumalik sa rescan matapos ma-reset ang lot_tracking.json ay naaayos.
    /// </summary>
    public static bool ApplyBarcodeExempt(LotState st)
    {
        if (!st.BarcodeRuleSince.HasValue) return false;
        var since = st.BarcodeRuleSince.Value;
        bool changed = false;
        foreach (var r in st.Rows)
            if (r.Unknown && !r.BarcodeExempt && r.Status == LotConfig.Done && r.Finished < since && r.OverrideReason.Trim().Length == 0)
            {
                r.BarcodeExempt = true;
                changed = true;
            }
        return changed;
    }

    /// <summary>
    /// BARCODE-05 (#6): ibang ONGOING o bagong lot (huling LotTracker.RecentDone) sa machine na ito na ginagamit na ang barcode.
    /// Babala lang (puwedeng re-measure), hindi hadlang.
    /// </summary>
    public static LotRow? FindBarcodeInUse(LotState st, LotRow self, string code)
    {
        var c = (code ?? "").Trim();
        if (c.Length == 0) return null;
        return st.Rows
            .Where(r => !ReferenceEquals(r, self) && !r.Unknown && string.Equals(r.Barcode, c, StringComparison.OrdinalIgnoreCase)
                        && (r.IsOngoing || DateTime.Now - r.Start <= RecentDone))
            .OrderByDescending(r => r.Start).FirstOrDefault();
    }

    public static string ToJson(LotState st) => JsonSerializer.Serialize(st, Opt);

    public static string ToCsv(LotState st) => ToCsv(st.Rows);

    public static string ToCsv(IEnumerable<LotRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Source,Barcode,NoBarcode,Start,End,Status,Tag,Group,Average,Note,Wafer,Rowbar,Block,Sliders,Operator,BarType,Machine,MeasNo,Project,ProjectModel,ProjectName");
        foreach (var r in rows.OrderByDescending(x => x.Start))
        {
            sb.AppendLine(string.Join(",",
                Csv(r.Source), Csv(r.Barcode), r.Unknown ? "YES" : "", Csv(r.StartText), Csv(r.EndText),
                Csv(r.Status), Csv(r.Tag), Csv(r.Group), Csv(r.AverageText), Csv(r.Note),
                Csv(r.Wafer), Csv(r.RowbarNo), Csv(r.Block), Csv(r.SliderText),
                Csv(r.Operator), Csv(r.BarTypeText), Csv(r.MachineText), r.MeasNoText, Csv(r.Project), Csv(r.ProjectModel), Csv(r.ProjectName)));
        }
        return sb.ToString();
    }

    private static string Csv(string v) =>
        v.Contains(',') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

    /// <summary>Kopya ng mga larawang inattach ng user: [Saving]\lot_tracking\images\[PC] at [Sender folder]\lot_tracking\images (golden rule).</summary>
    public const string ImagesFolder = "lot_tracking\\images";

    /// <summary>Pangalan ng kopya ng larawan: galing sa Id ng row (ligtas sa file name) + extension ng orihinal.</summary>
    public static string ImageName(LotRow r, string sourcePath)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(r.Id.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        var ext = Path.GetExtension(sourcePath);
        return safe + (ext.Length == 0 ? ".png" : ext.ToLowerInvariant());
    }

    public const string GroupsFolder = "lot_groups";
    private static readonly Dictionary<string, string> _groupCsvCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Kada group (= wafer) ay may sariling subfolder at CSV: [Saving path]\lot_groups\[wafer]\[PC]\[wafer].csv at
    /// [Server path]\sender\[PC]\[Sender]\lot_groups\[wafer]\[wafer].csv. Isinusulat lang kapag nagbago ang laman.
    /// </summary>
    public static MirrorResult SaveGroups(AppSettings s, IEnumerable<LotRow> rows)
    {
        bool savingOk = true, serverOk = true; string? error = null;
        var invalid = Path.GetInvalidFileNameChars();
        var allRows = rows as IReadOnlyList<LotRow> ?? rows.ToList();
        var operatorOf = LotGroupsExcel.OperatorOf(s, allRows);       // blangkong Operator = operator ng shift (sa Excel ng group)
        rows = allRows;
        // group = Wafer (awtomatiko); kapag inilagay ng user sa Dashboard sa ibang group, ang pangalan ng group na iyon (sariling subfolder at CSV)
        foreach (var g in rows.Select(r => (Row: r, Key: r.GroupManual && r.Group.Length > 0 ? r.Group : r.Wafer))
                              .Where(x => x.Key.Length > 0)
                              .GroupBy(x => x.Key, x => x.Row, StringComparer.OrdinalIgnoreCase))
        {
            var name = new string(g.Key.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            var csv = ToCsv(g);
            var sig = csv + "\u0001" + string.Join("|", g.Select(r => operatorOf(r) + "/" + r.MuText));   // pati Master Unit (nasa xlsx, wala sa csv)
            lock (_groupCsvCache)
            {
                if (_groupCsvCache.TryGetValue(name, out var old) && old == sig) continue;
            }
            var res = Mirror.Write(s, Path.Combine(GroupsFolder, name), name + ".csv", csv);
            var resX = Mirror.WriteBytes(s, Path.Combine(GroupsFolder, name), name + ".xlsx", LotGroupsExcel.Build(g, operatorOf));
            LotFileSync.WroteMirror(s, Path.Combine(GroupsFolder, name), name + ".csv", g, res);
            LotFileSync.WroteMirror(s, Path.Combine(GroupsFolder, name), name + ".xlsx", g, resX, operatorOf);
            if (res.AllOk && resX.AllOk) lock (_groupCsvCache) _groupCsvCache[name] = sig;
            savingOk &= res.SavingOk && resX.SavingOk; serverOk &= res.ServerOk && resX.ServerOk; error ??= res.Error ?? resX.Error;
        }
        return new MirrorResult(savingOk, serverOk, error);
    }

    /// <summary>Isulat sa saving at server (golden rule). Tinatawag sa background thread.</summary>
    public static MirrorResult Save(AppSettings s, string json, string csv)
    {
        var a = Mirror.WriteSafe(s, LotConfig.Folder, LotConfig.JsonFile, json);
        var b = Mirror.Write(s, LotConfig.Folder, LotConfig.CsvFile, csv);
        return new MirrorResult(a.SavingOk && b.SavingOk, a.ServerOk && b.ServerOk, a.Error ?? b.Error);
    }
}
