using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BMWW;

/// <summary>
/// Sec 5 - Master unit monitoring (Data source 4).
/// Bawat run ay gumagawa ng 2 file: [BARCODE]_[yyMMddHHmmss].csv (data) at [BARCODE]_[yyMMddHHmmss]_Time.csv (may end time).
/// Ang mga run ng isang barcode na wala pang 60 minuto ang pagitan ay IISANG test session (hindi naghahalo ang magkaibang test).
/// Kada lote: 1 Master Unit test na may 1-3 iteration; 3 slider kada iteration (L18, L19, L20 ng data file).
/// Ang run na walang value (failed iteration) ay hindi binibilang; ang unang run na may value ang resulta ng lote.
/// Average ng run = karaniwang average ng 3 slider (L18, L19, L20), 2026-12-19 (dati trimmed average = gitnang value).
/// Kapag walang run na may value at 10 minuto nang tahimik: nire-record na INCOMPLETE (hindi kasama sa standard reading).
/// Ang standard reading ay ang average ng lahat ng average ng bawat master_slider.
/// </summary>
public static class MasterUnitConfig
{
    public const int RunsNeeded = 1;
    public const int ShiftErrorRuns = 3;       // 3 iteration na walang value = shift error
    public const int SessionGapMinutes = 60;   // mas mahaba rito ang pagitan = bagong test session
    public const int IdleMinutes = 10;         // walang bagong run nang ganito katagal = i-record na INCOMPLETE
    public const int IncompleteMax = 50;
    public const int ValueRow1 = 17;          // L18 (0-based row)
    public const int ValueRows = 3;           // L18, L19, L20
    public const int ValueColumn = 11;        // column L (0-based)
    public const string Folder = "master_unit";
    public const string JsonFile = "master_unit.json";
    public const string CsvFile = "master_unit.csv";
    public const string HistoryFile = "master_unit_history.json";     // S4-10b
    public const int HistoryMaxPerBarcode = 200;
    public const string ProgressFile = "master_unit_progress.json";
    public const int ReadRetries = 3;
}

/// <summary>Isang run sa Data source 4 (data file + ang kapares nitong _Time file).</summary>
public class MasterUnitRun
{
    public string Barcode { get; set; } = "";
    public string Stamp { get; set; } = "";
    public DateTime Time { get; set; }
    public string DataPath { get; set; } = "";
    public string? TimePath { get; set; }
    public bool Complete => TimePath != null;
    public string Key => Barcode + "_" + Stamp;
}

public class MasterUnitItem
{
    public string Barcode { get; set; } = "";
    public double Average { get; set; }
    public int ValueCount { get; set; }
    public List<string> Files { get; set; } = new();
    public DateTime ComputedAt { get; set; }
}

/// <summary>S4-10b: isang compute ng isang master slider (para sa chart ng Master Unit). Hindi ginagamit ng compute mismo.</summary>
public class MasterUnitHistoryEntry
{
    public string Barcode { get; set; } = "";
    public double Average { get; set; }
    public DateTime At { get; set; }
}

public class MasterUnitHistory
{
    public List<MasterUnitHistoryEntry> Entries { get; set; } = new();
}

/// <summary>Test session na kulang sa 5 run. Nire-record lang; HINDI kasama sa standard reading.</summary>
public class MasterUnitIncomplete
{
    public string Barcode { get; set; } = "";
    public string FirstStamp { get; set; } = "";   // unang run ng session (pagkakakilanlan)
    public DateTime Latest { get; set; }
    public int Runs { get; set; }                  // run na may value
    public int NoValueRuns { get; set; }           // failed: walang value
    public int ValueCount { get; set; }
    public double? Average { get; set; }           // pang-tingin lang
}

/// <summary>Isang test session ng isang master slider (mga run na hindi pa nagagamit).</summary>
public class MasterUnitSession
{
    public string Barcode { get; set; } = "";
    public List<MasterUnitRun> Runs { get; set; } = new();
    public List<(MasterUnitRun Run, List<double> Values)> Good { get; set; } = new();
    public List<MasterUnitRun> NoValue { get; set; } = new();
    public bool Unreadable { get; set; }
    public bool Ongoing { get; set; }
    public bool Idle { get; set; }                 // 10 minuto nang walang bago
    public bool Closed { get; set; }               // lampas na sa session gap: wala nang sasali
    public string FirstStamp => Runs[0].Stamp;
    public DateTime Latest => Runs[^1].Time;
}

public class MasterUnitData
{
    public DateTime UpdatedAt { get; set; }
    public double? StandardReading { get; set; }
    public List<MasterUnitItem> Items { get; set; } = new();
    public List<MasterUnitIncomplete> Incomplete { get; set; } = new();
}

/// <summary>Progress ng bawat master slider sa Data source 4 (para sa machine card ng Dashboard): ilang run na ang tapos sa 5.</summary>
public class MasterUnitProgressItem
{
    public string Barcode { get; set; } = "";
    public int Complete { get; set; }          // kumpletong run (may _Time file) na hindi pa nagagamit sa compute
    public bool Ongoing { get; set; }          // may run na tumatakbo pa (data file na wala pang _Time)
    public DateTime Latest { get; set; }
}

public class MasterUnitProgress
{
    public int Needed { get; set; } = MasterUnitConfig.RunsNeeded;
    public List<MasterUnitProgressItem> Items { get; set; } = new();
}

/// <summary>Mga run na nagamit na (para hindi ma-compute ulit). Local lang sa PC.</summary>
public class MasterUnitState
{
    public List<string> UsedRuns { get; set; } = new();
}

public class MasterUnitOutcome
{
    public bool Computed { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public double? StandardReading { get; set; }
    public string Message { get; set; } = "";
}

public static class MasterUnitProcessor
{
    private static readonly Regex NamePattern = new(
        @"^(?<bc>.+)_(?<ts>\d{12})(?<time>_Time)?\.csv$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------- pagbasa ng mga file ----------

    public static bool TryParseName(string fileName, out string barcode, out string stamp, out bool isTime)
    {
        barcode = stamp = "";
        isTime = false;
        var m = NamePattern.Match(fileName);
        if (!m.Success) return false;
        barcode = m.Groups["bc"].Value;
        stamp = m.Groups["ts"].Value;
        isTime = m.Groups["time"].Success;
        return true;
    }

    /// <summary>yyMMddHHmmss -> petsa. Kapag hindi tumugma, ang oras ng file ang gagamitin ng tumatawag.</summary>
    public static DateTime? ParseStamp(string stamp) =>
        DateTime.TryParseExact(stamp, "yyMMddHHmmss", Inv, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Lahat ng run sa folder (kumpleto o hindi), pinakaluma muna.</summary>
    public static List<MasterUnitRun> Scan(string folder)
    {
        var runs = new Dictionary<string, MasterUnitRun>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return new();

        foreach (var path in Directory.EnumerateFiles(folder, "*.csv"))
        {
            if (!TryParseName(Path.GetFileName(path), out var bc, out var stamp, out var isTime)) continue;
            var key = bc + "_" + stamp;
            if (!runs.TryGetValue(key, out var run))
            {
                run = new MasterUnitRun
                {
                    Barcode = bc, Stamp = stamp,
                    Time = ParseStamp(stamp) ?? File.GetLastWriteTime(path)
                };
                runs[key] = run;
            }
            if (isTime) run.TimePath = path; else run.DataPath = path;
        }

        // may data file lang ang binibilang (ang _Time lang na walang data ay hindi run)
        return runs.Values.Where(r => r.DataPath.Length > 0).OrderBy(r => r.Time).ThenBy(r => r.Stamp).ToList();
    }

    /// <summary>Ilang bagong kumpletong run ang naghihintay (para malaman kung may 5 na).</summary>
    public static int PendingCompleteRuns(string folder, MasterUnitState state)
    {
        var used = new HashSet<string>(state.UsedRuns, StringComparer.OrdinalIgnoreCase);
        return Scan(folder).Count(r => r.Complete && !used.Contains(r.Key));
    }

    // ---------- kuwenta ----------

    /// <summary>(sum - max - min) / (N - 2). Kailangan ng hindi bababa sa 3 value; null kung kulang.</summary>
    public static double? TrimmedAverage(IList<double> values)
    {
        if (values.Count < 3) return null;
        double sum = 0, max = double.MinValue, min = double.MaxValue;
        foreach (var v in values)
        {
            sum += v;
            if (v > max) max = v;
            if (v < min) min = v;
        }
        return (sum - max - min) / (values.Count - 2);
    }

    /// <summary>Sheet5 #173-175: average ng 3 slider (L18, L19, L20), hindi ang gitnang value. Null kung walang value.</summary>
    public static double? SliderAverage(IList<double> values) => values.Count == 0 ? null : values.Average();

    /// <summary>Standard reading = average ng lahat ng average ng bawat master_slider.</summary>
    public static double? StandardReading(IEnumerable<MasterUnitItem> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? null : list.Average(i => i.Average);
    }

    /// <summary>L18, L19, L20 ng isang data file. Null kung hindi mabasa pagkatapos ng ilang retry.</summary>
    internal static List<double>? ReadValues(string path)
    {
        for (int attempt = 0; attempt < MasterUnitConfig.ReadRetries; attempt++)
        {
            try
            {
                var rows = MasterCsv.ReadRows(path);
                var values = new List<double>();
                for (int i = 0; i < MasterUnitConfig.ValueRows; i++)
                {
                    var v = MasterCsv.ToNumber(MasterCsv.Cell(rows, MasterUnitConfig.ValueRow1 + i, MasterUnitConfig.ValueColumn));
                    if (v.HasValue) values.Add(v.Value);
                }
                return values;
            }
            catch { Thread.Sleep(300); }       // naka-open o ginagamit pa: subukan ulit
        }
        return null;
    }

    // ---------- test session ----------

    private static DateTime LastWrite(MasterUnitRun r)
    {
        try
        {
            var t = File.GetLastWriteTime(r.TimePath ?? r.DataPath);
            return t > r.Time ? t : r.Time;
        }
        catch { return r.Time; }
    }

    /// <summary>I-group ang mga hindi pa nagagamit na run kada barcode at kada test session, pinakaluma muna.</summary>
    public static List<MasterUnitSession> Sessions(IEnumerable<MasterUnitRun> runs, DateTime now)
    {
        var sessions = new List<MasterUnitSession>();
        var gap = TimeSpan.FromMinutes(MasterUnitConfig.SessionGapMinutes);

        foreach (var group in runs.GroupBy(r => r.Barcode, StringComparer.OrdinalIgnoreCase))
        {
            MasterUnitSession? cur = null;
            foreach (var run in group.OrderBy(r => r.Time).ThenBy(r => r.Stamp))
            {
                if (cur == null || run.Time - cur.Latest > gap)
                {
                    cur = new MasterUnitSession { Barcode = group.Key };
                    sessions.Add(cur);
                }
                cur.Runs.Add(run);
            }
        }

        foreach (var session in sessions)
        {
            foreach (var run in session.Runs.Where(r => r.Complete))
            {
                var v = ReadValues(run.DataPath);
                if (v == null) session.Unreadable = true;
                else if (v.Count == 0) session.NoValue.Add(run);
                else session.Good.Add((run, v));
            }
            var last = session.Runs.Max(LastWrite);
            session.Ongoing = session.Runs.Any(r => !r.Complete && now - LastWrite(r) <= gap);
            session.Idle = !session.Ongoing && now - last >= TimeSpan.FromMinutes(MasterUnitConfig.IdleMinutes);
            session.Closed = !session.Ongoing && now - session.Latest > gap;
        }
        return sessions.OrderBy(s => s.Runs[0].Time).ToList();
    }

    // ---------- proseso ----------

    private static string? StatePath(AppSettings s)
    {
        var root = (s.SavingPath ?? "").Trim();
        return root.Length == 0 ? null : Path.Combine(root, "state", SettingsRules.MachineFolderName, "master_unit_state.json");
    }

    public static MasterUnitState LoadState(AppSettings s)
    {
        try
        {
            var p = StatePath(s);
            if (p != null && File.Exists(p)) return JsonSerializer.Deserialize<MasterUnitState>(File.ReadAllText(p)) ?? new();
        }
        catch { /* sira ang file -> parang bago */ }
        return new MasterUnitState();
    }

    private static void SaveState(AppSettings s, MasterUnitState st)
    {
        try
        {
            var p = StatePath(s);
            if (p == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, JsonSerializer.Serialize(st, Opt));
        }
        catch { /* hindi kritikal */ }
    }

    public static MasterUnitData LoadData(AppSettings s)
    {
        try
        {
            var dir = Mirror.SavingDir(s, MasterUnitConfig.Folder);
            var p = dir == null ? null : Path.Combine(dir, MasterUnitConfig.JsonFile);
            if (p != null && File.Exists(p)) return JsonSerializer.Deserialize<MasterUnitData>(File.ReadAllText(p)) ?? new();
        }
        catch { }
        return new MasterUnitData();
    }

    /// <summary>
    /// I-compute ang lahat ng master_slider na may 5 bagong kumpletong run at i-update ang monitoring.
    /// calibrationPassed = kondisyon 5.1/5.2 (may calibration correl na PASS); kung false, walang gagawin.
    /// </summary>
    public static MasterUnitOutcome Process(AppSettings s, bool calibrationPassed)
    {
        var outcome = new MasterUnitOutcome();
        var folder = (s.DataSource4 ?? "").Trim();
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            outcome.Message = "Data source 4 is not set or cannot be found.";
            return outcome;
        }
        if (!calibrationPassed)
        {
            outcome.Message = "Waiting for a PASS Calibration.";
            return outcome;
        }

        var state = LoadState(s);
        var used = new HashSet<string>(state.UsedRuns, StringComparer.OrdinalIgnoreCase);
        var data = LoadData(s);
        var changed = false;
        var newHistory = new List<MasterUnitHistoryEntry>();

        var incompleteChanged = false;

        foreach (var session in Sessions(Scan(folder).Where(r => !used.Contains(r.Key)), DateTime.Now))
        {
            var bc = session.Barcode;
            if (session.Unreadable)
            {
                outcome.Message = $"A file of {bc} could not be read; will retry.";
                continue;                   // hindi minarkahan na nagamit: susubukan ulit
            }

            var good = session.Good.ToList();
            var noValue = session.NoValue.ToList();
            while (good.Count >= MasterUnitConfig.RunsNeeded)
            {
                var set = good.Take(MasterUnitConfig.RunsNeeded).ToList();
                var values = set.SelectMany(g => g.Values).ToList();
                var avg = SliderAverage(values) ?? values.Average();      // average ng 3 slider (sagot ni Ceron); ang values ay hindi walang laman dito

                var item = data.Items.FirstOrDefault(i => string.Equals(i.Barcode, bc, StringComparison.OrdinalIgnoreCase));
                if (item == null) { item = new MasterUnitItem { Barcode = bc }; data.Items.Add(item); }
                item.Average = avg;
                item.ValueCount = values.Count;
                item.Files = set.Select(g => Path.GetFileName(g.Run.DataPath)).ToList();
                item.ComputedAt = DateTime.Now;
                newHistory.Add(new MasterUnitHistoryEntry { Barcode = bc, Average = avg, At = item.ComputedAt });

                var lastTime = set[^1].Run.Time;
                foreach (var g in set) used.Add(g.Run.Key);
                var failed = noValue.Where(r => r.Time <= lastTime).ToList();
                foreach (var run in failed) used.Add(run.Key);
                // shift error bago ang run na may value: itira ang record nito
                if (failed.Count >= MasterUnitConfig.ShiftErrorRuns && !data.Incomplete.Any(x => SameSession(x, bc, failed[0].Stamp)))
                    data.Incomplete.Add(new MasterUnitIncomplete
                        { Barcode = bc, FirstStamp = failed[0].Stamp, Latest = failed[^1].Time, NoValueRuns = failed.Count });
                noValue.RemoveAll(r => r.Time <= lastTime);
                good.RemoveRange(0, MasterUnitConfig.RunsNeeded);
                data.Incomplete.RemoveAll(x => SameSession(x, bc, session.FirstStamp) && x.NoValueRuns < MasterUnitConfig.ShiftErrorRuns);
                if (!outcome.Barcodes.Contains(bc)) outcome.Barcodes.Add(bc);
                changed = true;
            }

            // kulang sa 5: i-record na INCOMPLETE kapag tumigil na ang pagdating ng run
            if (!session.Idle || good.Count + noValue.Count == 0) continue;

            var first = good.Select(g => g.Run).Concat(noValue).OrderBy(r => r.Time).First().Stamp;
            var left = good.SelectMany(g => g.Values).ToList();
            var entry = new MasterUnitIncomplete
            {
                Barcode = bc, FirstStamp = first, Latest = session.Latest,
                Runs = good.Count, NoValueRuns = noValue.Count,
                ValueCount = left.Count, Average = SliderAverage(left),
            };
            var old = data.Incomplete.FirstOrDefault(x => SameSession(x, bc, first));
            if (old == null || old.Runs != entry.Runs || old.NoValueRuns != entry.NoValueRuns || old.ValueCount != entry.ValueCount)
            {
                if (old != null) data.Incomplete.Remove(old);
                data.Incomplete.Add(entry);
                incompleteChanged = true;
            }
            if (session.Closed)             // wala nang sasali: huwag nang ihalo sa susunod na test
            {
                foreach (var g in good) used.Add(g.Run.Key);
                foreach (var run in noValue) used.Add(run.Key);
                incompleteChanged = true;
            }
        }

        if (!changed && !incompleteChanged) return outcome;

        data.Incomplete = data.Incomplete.OrderBy(x => x.Latest).TakeLast(MasterUnitConfig.IncompleteMax).ToList();
        if (!changed)                       // INCOMPLETE lang: hindi gagalawin ang standard reading at Last update
        {
            Write(s, data);
            state.UsedRuns = used.ToList();
            SaveState(s, state);
            return outcome;
        }

        data.StandardReading = StandardReading(data.Items);
        data.UpdatedAt = DateTime.Now;

        var res = Write(s, data);
        AppendHistory(s, newHistory);                       // S4-10b: dagdag lang; hindi apektado ang compute kapag pumalya
        state.UsedRuns = used.ToList();
        SaveState(s, state);

        outcome.Computed = true;
        outcome.StandardReading = data.StandardReading;
        outcome.Message = res.AllOk ? "Master unit updated." : "Master unit updated (" + res.Error + ")";
        return outcome;
    }

    /// <summary>Isulat ang master_unit monitoring (json at csv) sa saving at server.</summary>
    private static string _lastProgress = "";

    /// <summary>
    /// Isulat ang progress ng mga master slider (saving + server): ilang run na ang tapos sa 5 at kung may tumatakbo pa.
    /// Binabasa ng Dashboard para sa progress bar ng machine card. Isinusulat lang kapag nagbago ang laman.
    /// </summary>
    public static void WriteProgress(AppSettings s)
    {
        try
        {
            var folder = (s.DataSource4 ?? "").Trim();
            if (folder.Length == 0 || !Directory.Exists(folder)) return;

            var used = new HashSet<string>(LoadState(s).UsedRuns, StringComparer.OrdinalIgnoreCase);
            var items = new List<MasterUnitProgressItem>();
            foreach (var g in Sessions(Scan(folder).Where(r => !used.Contains(r.Key)), DateTime.Now)
                         .GroupBy(x => x.Barcode, StringComparer.OrdinalIgnoreCase))
            {
                var cur = g.Last();         // pinakabagong test session lang ng barcode
                if (cur.Closed) continue;
                items.Add(new MasterUnitProgressItem
                {
                    Barcode = g.Key,
                    Complete = cur.Good.Count,
                    Ongoing = cur.Ongoing,
                    Latest = cur.Latest,
                });
            }
            var json = JsonSerializer.Serialize(new MasterUnitProgress { Items = items.OrderByDescending(i => i.Latest).Take(20).ToList() }, Opt);
            if (json == _lastProgress) return;
            var res = Mirror.Write(s, MasterUnitConfig.Folder, MasterUnitConfig.ProgressFile, json);
            if (res.AllOk) _lastProgress = json;
        }
        catch (Exception ex) { ErrorTrap.Log("Master unit progress", ex); }
    }

    /// <summary>S4-10b: dagdagan ang master_unit_history.json (Saving at Server) ng bagong compute; pinakabagong 200 kada barcode.</summary>
    public static void AppendHistory(AppSettings s, List<MasterUnitHistoryEntry> add)
    {
        if (add.Count == 0) return;
        try
        {
            var hist = LoadHistory(s);
            hist.Entries.AddRange(add);
            hist.Entries = hist.Entries
                .GroupBy(e => e.Barcode, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.OrderBy(e => e.At).TakeLast(MasterUnitConfig.HistoryMaxPerBarcode))
                .OrderBy(e => e.At).ToList();
            Mirror.Write(s, MasterUnitConfig.Folder, MasterUnitConfig.HistoryFile, JsonSerializer.Serialize(hist, Opt));
        }
        catch (Exception ex) { ErrorTrap.Log("Master unit history", ex); }
    }

    public static MasterUnitHistory LoadHistory(AppSettings s)
    {
        foreach (var dir in new[] { Mirror.SavingDir(s, MasterUnitConfig.Folder), Mirror.ServerDir(s, MasterUnitConfig.Folder) })
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            try
            {
                var p = Path.Combine(dir, MasterUnitConfig.HistoryFile);
                if (File.Exists(p)) return JsonSerializer.Deserialize<MasterUnitHistory>(File.ReadAllText(p)) ?? new();
            }
            catch { }
        }
        return new MasterUnitHistory();
    }

    private static bool SameSession(MasterUnitIncomplete x, string barcode, string firstStamp) =>
        x.FirstStamp == firstStamp && string.Equals(x.Barcode, barcode, StringComparison.OrdinalIgnoreCase);

    public static MirrorResult Write(AppSettings s, MasterUnitData data)
    {
        var json = Mirror.Write(s, MasterUnitConfig.Folder, MasterUnitConfig.JsonFile, JsonSerializer.Serialize(data, Opt));

        var sb = new StringBuilder();
        sb.AppendLine("Barcode,Average,Values,Computed at,Files");
        foreach (var i in data.Items.OrderBy(i => i.Barcode, StringComparer.OrdinalIgnoreCase))
            sb.AppendLine(string.Join(",", Csv(i.Barcode), i.Average.ToString("0.######", Inv), i.ValueCount,
                i.ComputedAt.ToString("yyyy-MM-dd hh:mm:ss tt", Inv), Csv(string.Join(" | ", i.Files))));
        sb.AppendLine(string.Join(",", "STANDARD READING",
            data.StandardReading?.ToString("0.######", Inv) ?? "", "", "Last update: " + data.UpdatedAt.ToString("yyyy-MM-dd hh:mm:ss tt", Inv), ""));
        foreach (var x in data.Incomplete)
            sb.AppendLine(string.Join(",", Csv(x.Barcode), x.Average?.ToString("0.######", Inv) ?? "", x.ValueCount,
                x.Latest.ToString("yyyy-MM-dd hh:mm:ss tt", Inv),
                $"INCOMPLETE {x.Runs}/{MasterUnitConfig.RunsNeeded} runs; no value: {x.NoValueRuns}"));
        var csv = Mirror.Write(s, MasterUnitConfig.Folder, MasterUnitConfig.CsvFile, sb.ToString());

        return new MirrorResult(json.SavingOk && csv.SavingOk, json.ServerOk && csv.ServerOk, json.Error ?? csv.Error);
    }

    private static string Csv(string v) => v.Contains(',') || v.Contains('"') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
