using System.IO;
using System.Text.Json;

namespace BMWW;

// ---------- Trend (port ng trend-config.js, trend-reader.js, trend-limits.js, trend-overrides.js ng BMWW_website developerOne) ----------

public static class TrendConfig
{
    public const int CantileverColumn = 2;              // column C
    public const int DefaultDays = MaxDays - 1;   // 2 buwan, paatras mula ngayon
    public const int MaxDays = 62;
    public const int MaxFiles = 300;
    public const int FileLookaheadDays = 2;             // ang mas bagong file ay may record ng nakaraang araw
    public const int OverrideMax = 500;

    // kapareho ng order ng TrendMetrics.List (Mean Offset, Stdev, CV, Slope, Intercept, R2)
    public static readonly string[] Headers = { "mean offset", "stdev", "cv", "slope", "intercept", "r2" };
    public static readonly int[] FallbackColumns = { 24, 25, 26, 27, 28, 29 };   // Y hanggang AD
    public static readonly int[] Digits = { 4, 4, 4, 4, 4, 5 };

    public static string ShiftDisplay(string shift) => shift == "Morning" ? "Day" : shift;
}

/// <summary>Isang master record: oras, cantilever at 6 na value ng Trend.</summary>
public class TrendRecord
{
    public string Id { get; set; } = "";
    public DateTime Time { get; set; }
    public string FileName { get; set; } = "";
    public string Cantilever { get; set; } = "";
    public double?[] Values { get; set; } = new double?[6];
    public string Shift { get; set; } = "";             // Morning / Night / "" kung labas sa shift
    public string ShiftDay { get; set; } = "";          // yyyy-MM-dd ng simula ng shift
}

/// <summary>Isang point sa chart: ang record ng isang shift ng isang petsa.</summary>
public class TrendPoint
{
    public string SlotKey { get; set; } = "";
    public string Shift { get; set; } = "";
    public string ShiftDay { get; set; } = "";
    public TrendRecord Record { get; set; } = new();
    public bool IsOverride { get; set; }
    public string Label => TrendAnalysis.FormatPointLabel(this);
}

public class TrendChange
{
    public int Index { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Label { get; set; } = "";
}

public class TrendRun
{
    public List<TrendRecord> Records { get; set; } = new();
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public int FileCount { get; set; }
    public int MasterFileCount { get; set; }
    public int UnreadableCount { get; set; }
}

public enum LimitState { Ok, Above, Below }

public static class TrendAnalysis
{
    private static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd");

    /// <summary>Hinahanap ang column ng bawat value sa header row (row 4); kung wala, ang nakatakdang column (Y hanggang AD).</summary>
    public static int[] LocateColumns(List<string[]> rows)
    {
        var map = new int[TrendConfig.Headers.Length];
        var header = MasterConfig.BarcodeRow < rows.Count ? rows[MasterConfig.BarcodeRow] : Array.Empty<string>();
        int scan = Math.Min(header.Length, MasterConfig.HeaderScanColumns);
        for (int m = 0; m < map.Length; m++)
        {
            int found = -1;
            for (int i = 0; i < scan; i++)
                if (header[i].Trim().ToLowerInvariant() == TrendConfig.Headers[m]) { found = i; break; }
            map[m] = found >= 0 ? found : TrendConfig.FallbackColumns[m];
        }
        return map;
    }

    /// <summary>Ang 6 na value ng Trend (Mean Offset, Stdev, CV, Slope, Intercept, R2) ng isang row ng Master file. Blangko = null.</summary>
    public static double?[] ReadValues(List<string[]> rows, int row)
    {
        var columns = LocateColumns(rows);
        var values = new double?[columns.Length];
        for (int m = 0; m < columns.Length; m++)
            values[m] = MasterCsv.ToNumber(MasterCsv.Cell(rows, row, columns[m]));
        return values;
    }

    private static void ReadFileRecords(List<string[]> rows, string fileName, int[] columns, DateTime windowStart, DateTime windowEnd,
        ShiftTimes shifts, Dictionary<string, TrendRecord> map)
    {
        for (int r = MasterConfig.DataStartRow; r < rows.Count; r++)
        {
            var date = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, MasterConfig.DateColumn));
            if (date == null || date < windowStart || date >= windowEnd) continue;

            var values = new double?[columns.Length];
            bool hasValue = false;
            for (int m = 0; m < columns.Length; m++)
            {
                values[m] = MasterCsv.ToNumber(MasterCsv.Cell(rows, r, columns[m]));
                if (values[m].HasValue) hasValue = true;
            }
            if (!hasValue) continue;

            var cantilever = MasterCsv.Cell(rows, r, TrendConfig.CantileverColumn).Trim();
            var id = date.Value.Ticks + "|" + cantilever;
            if (map.ContainsKey(id)) continue;                   // doble (parehong oras at cantilever)

            var shift = MasterAnalysis.GetShiftOf(date.Value, shifts);
            map[id] = new TrendRecord
            {
                Id = id, Time = date.Value, FileName = fileName, Cantilever = cantilever, Values = values,
                Shift = shift?.Name ?? "", ShiftDay = shift?.DayKey ?? ""
            };
        }
    }

    /// <summary>Binabasa ang mga master file (15 headers) na posibleng may record sa saklaw. Basa lang.</summary>
    public static TrendRun ReadRecords(string folder, DateTime start, DateTime end, ShiftTimes shifts, IProgress<string>? progress)
    {
        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new MasterError("emptyFolder");

        var rangeStart = start.Date;
        var windowEnd = end.Date.AddDays(2);                     // hanggang 06:30 ng kinabukasan ng End date (Night shift)
        var fileLimit = end.Date.AddDays(1 + TrendConfig.FileLookaheadDays);

        var candidates = files.Where(f => f.Modified >= rangeStart && f.Modified < fileLimit).OrderBy(f => f.Modified).ToList();
        if (candidates.Count == 0) throw new MasterError("noFileInRange");
        if (candidates.Count > TrendConfig.MaxFiles)
            throw new MasterError("tooManyFiles", "Too many files in this range. Shorten the date range.");

        var map = new Dictionary<string, TrendRecord>();
        int masterFiles = 0, unreadable = skipped;
        for (int i = 0; i < candidates.Count; i++)
        {
            var f = candidates[i];
            progress?.Report($"Reading {i + 1} of {candidates.Count}: {f.Name}");
            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(f.Path); }
            catch { unreadable++; continue; }

            if (MasterCsv.CountHeaders(rows) != MasterConfig.HeaderCount) continue;
            masterFiles++;
            ReadFileRecords(rows, f.Name, LocateColumns(rows), rangeStart, windowEnd, shifts, map);
        }
        if (masterFiles == 0) throw new MasterError("noMasterFile", "No master data yet. Trend needs at least one Master file in Data source 1.");

        var list = map.Values.OrderBy(r => r.Time).ToList();
        var startKey = DayKey(start);
        var endKey = DayKey(end);
        if (!list.Any(r => r.Shift != "" && string.CompareOrdinal(r.ShiftDay, startKey) >= 0 && string.CompareOrdinal(r.ShiftDay, endKey) <= 0))
            throw new MasterError("noRecordInRange");

        return new TrendRun
        {
            Records = list, Start = start.Date, End = end.Date, FileCount = candidates.Count,
            MasterFileCount = masterFiles, UnreadableCount = unreadable
        };
    }

    /// <summary>
    /// Binabasa LAHAT ng master file sa Data source 1 (walang saklaw ng petsa) para sa master_trend.
    /// Basa lang; walang isinusulat sa Data source.
    /// </summary>
    public static TrendRun ReadAll(string folder, ShiftTimes shifts, IProgress<string>? progress)
    {
        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new MasterError("emptyFolder");

        var map = new Dictionary<string, TrendRecord>();
        int masterFiles = 0, unreadable = skipped;
        var ordered = files.OrderBy(f => f.Modified).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            var f = ordered[i];
            progress?.Report($"master_trend: reading {i + 1} of {ordered.Count}: {f.Name}");
            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(f.Path); }
            catch { unreadable++; continue; }

            if (MasterCsv.CountHeaders(rows) != MasterConfig.HeaderCount) continue;
            masterFiles++;
            ReadFileRecords(rows, f.Name, LocateColumns(rows), DateTime.MinValue, DateTime.MaxValue, shifts, map);
        }
        if (masterFiles == 0) throw new MasterError("noMasterFile", "No master data yet. Trend needs at least one Master file in Data source 1.");

        var list = map.Values.OrderBy(r => r.Time).ToList();
        if (!list.Any(r => r.Shift != "")) throw new MasterError("noRecordInRange");

        var first = list.First(r => r.Shift != "");
        var last = list.Last(r => r.Shift != "");
        return new TrendRun
        {
            Records = list, Start = DateTime.Parse(first.ShiftDay), End = DateTime.Parse(last.ShiftDay),
            FileCount = ordered.Count, MasterFileCount = masterFiles, UnreadableCount = unreadable
        };
    }

    /// <summary>Ang point ng bawat shift ng lahat ng petsa (may Set ng user).</summary>
    public static List<TrendPoint> PickAllPoints(IEnumerable<TrendRecord> records, IDictionary<string, string> overrides) =>
        PickPoints(records, overrides, DateTime.MinValue, DateTime.MaxValue);

    /// <summary>
    /// Sheet5 #182: ang point ng bawat shift ng lahat ng petsa, KADA RECIPE (ang recipe ayon sa oras ng record, RecipeHistory). Ang slot na may record ng
    /// dalawang recipe ay may sariling point sa bawat recipe. Walang recipe (walang Data source 5) = PickAllPoints.
    /// </summary>
    public static List<TrendPoint> PickAllPointsByRecipe(AppSettings s, IEnumerable<TrendRecord> records, IDictionary<string, string> overrides)
    {
        var list = records.ToList();
        var groups = list.GroupBy(r => ExportService.RecipeKey(RecipeHistory.At(s, r.Time))).ToList();
        if (groups.Count == 1 && groups[0].Key.Length == 0) return PickAllPoints(list, overrides);
        var all = new List<TrendPoint>();
        foreach (var g in groups) all.AddRange(PickAllPoints(g, overrides));
        return all;
    }

    /// <summary>
    /// Sheet5 #182: Trend kada RECIPE. Iisang recipe lang ang laman ng Run Trend: ang recipe ng pinakabagong record sa saklaw; ang ibang recipe ay hindi
    /// hinahalo. Ibinabalik ang recipe (blangko = walang Data source 5, walang binago) at ang paalala kung may naiwan.
    /// </summary>
    public static string KeepLatestRecipe(AppSettings s, TrendRun run, out string note, string chosenRecipe = "")
    {
        note = "";
        if (run.Records.Count == 0) return "";
        var tagged = run.Records.Select(r => (Rec: r, Recipe: (RecipeHistory.At(s, r.Time) ?? "").Trim())).ToList();
        var latest = tagged.OrderBy(x => x.Rec.Time).Last();
        var chosenKey = ExportService.RecipeKey(chosenRecipe);       // piniling recipe sa dropdown (blangko = pinakabago)
        if (chosenKey.Length > 0)
        {
            var match = tagged.Where(x => ExportService.RecipeKey(x.Recipe) == chosenKey).OrderBy(x => x.Rec.Time).LastOrDefault();
            if (match.Rec == null) { note = $"No record with recipe {chosenRecipe.Trim()} in the selected dates."; run.Records = new List<TrendRecord>(); return chosenRecipe.Trim(); }
            latest = match;
        }
        var key = ExportService.RecipeKey(latest.Recipe);
        if (key.Length == 0) return "";

        var others = tagged.Where(x => ExportService.RecipeKey(x.Recipe) != key).Select(x => x.Recipe.Length == 0 ? "(no recipe)" : x.Recipe).Distinct().ToList();
        if (others.Count > 0)
        {
            run.Records = tagged.Where(x => ExportService.RecipeKey(x.Recipe) == key).Select(x => x.Rec).ToList();
            note = "Other recipes in the range (not included): " + string.Join(", ", others);
        }
        if (run.Records.Any(r => RecipeHistory.IsInferredAt(s, r.Time)))
            note = (note.Length > 0 ? note + "   |   " : "") + "The recipe of older records is inferred from the lots (not read from Current.ini).";
        return latest.Recipe;
    }

    /// <summary>Ang point ng bawat shift kada petsa: ang Set ng user kung meron, kung wala ang pinakahuling record.</summary>
    public static List<TrendPoint> PickPoints(IEnumerable<TrendRecord> records, IDictionary<string, string> overrides, DateTime start, DateTime end)
    {
        var startKey = DayKey(start);
        var endKey = DayKey(end);
        var slots = new Dictionary<string, (string Shift, string Day, TrendRecord? Latest, TrendRecord? Chosen)>();

        foreach (var r in records)
        {
            if (r.Shift == "" || string.CompareOrdinal(r.ShiftDay, startKey) < 0 || string.CompareOrdinal(r.ShiftDay, endKey) > 0) continue;
            var key = SlotKey(r);
            slots.TryGetValue(key, out var slot);
            if (slot.Latest == null) slot = (r.Shift, r.ShiftDay, null, null);
            if (slot.Latest == null || r.Time > slot.Latest.Time) slot.Latest = r;
            if (overrides.TryGetValue(key, out var id) && id == r.Id) slot.Chosen = r;
            slots[key] = slot;
        }

        return slots.Select(kv => new TrendPoint
            {
                SlotKey = kv.Key, Shift = kv.Value.Shift, ShiftDay = kv.Value.Day,
                Record = kv.Value.Chosen ?? kv.Value.Latest!,
                IsOverride = kv.Value.Chosen != null && kv.Value.Chosen.Id != kv.Value.Latest!.Id
            })
            .OrderBy(p => p.ShiftDay, StringComparer.Ordinal)
            .ThenBy(p => p.Shift == "Morning" ? 0 : 1)
            .ToList();
    }

    public static string SlotKey(TrendRecord r) => r.ShiftDay + "|" + r.Shift;

    public static List<TrendRecord> RecordsOfDay(IEnumerable<TrendRecord> records, DateTime day) =>
        records.Where(r => r.Time.Date == day.Date).OrderBy(r => r.Time).ToList();

    public static List<TrendChange> FindCantileverChanges(IList<TrendPoint> points)
    {
        var list = new List<TrendChange>();
        for (int i = 1; i < points.Count; i++)
        {
            var from = points[i - 1].Record.Cantilever;
            var to = points[i].Record.Cantilever;
            if (from != to) list.Add(new TrendChange { Index = i, From = from, To = to, Label = FormatPointLabel(points[i]) });
        }
        return list;
    }

    /// <summary>"MM/dd Day" o "MM/dd Night" (petsa ng simula ng shift).</summary>
    public static string FormatPointLabel(TrendPoint p) =>
        (p.ShiftDay.Length >= 10 ? p.ShiftDay.Substring(5).Replace('-', '/') : p.ShiftDay) + " " + TrendConfig.ShiftDisplay(p.Shift);

    public static LimitState StateOf(double? value, TrendLimit limit)
    {
        if (!value.HasValue) return LimitState.Ok;
        if (limit.Ucl.HasValue && value.Value > limit.Ucl.Value) return LimitState.Above;
        if (limit.Lcl.HasValue && value.Value < limit.Lcl.Value) return LimitState.Below;
        return LimitState.Ok;
    }

    public static bool HasAnyLimit(AppSettings s) =>
        s.TrendLimits.Values.Any(l => l.Ucl != null || l.Cl != null || l.Lcl != null);
}

/// <summary>Mga Set ng user (slot key -> record id). Naka-save sa %AppData%\BMWW\trend_overrides.json (kapareho ng bmww.trendOverrides sa website).</summary>
public static class TrendOverrides
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "trend_overrides.json");

    public static Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* sira ang file -> blangko */ }
        return new();
    }

    public static void Save(Dictionary<string, string> map)
    {
        try
        {
            while (map.Count > TrendConfig.OverrideMax) map.Remove(map.Keys.First());
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(map));
        }
        catch { /* hindi kritikal */ }
    }
}
