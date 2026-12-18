using System.Text.RegularExpressions;

namespace BMWW;

// ---------- mga resulta ----------

public enum ActualSource { None, After, Before }

public record BarcodeCheckResult(bool Ok, int Count, string Message);

public class CalibrationLayout
{
    public int AfterStart { get; set; }
    public int BeforeStart { get; set; } = -1;
    public int MasterStart { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public BarcodeCheckResult Check { get; set; } = new(true, 0, "");
    public int AfterAverageColumn { get; set; } = -1;
    public int BeforeAverageColumn { get; set; } = -1;
    public int MasterAverageColumn { get; set; } = -1;
    /// <summary>true = may Before (Daily Check) group pero iba ang bilang ng barcode kaysa After, kaya nilaktawan ang Daily Check.</summary>
    public bool BeforeMismatch { get; set; }
}

public class SkippedCalibrationFile
{
    public string Name { get; set; } = "";
    public int BarcodeCount { get; set; }
    public double Overlap { get; set; }
}

public class RejectedCalibrationFile
{
    public string Name { get; set; } = "";
    public string Reason { get; set; } = "";
}

/// <summary>RangeResult ng Calibration: may dagdag na listahan ng file na nilaktawan.</summary>
public class CalibrationRangeResult : RangeResult
{
    public List<SkippedCalibrationFile> SkippedFiles { get; set; } = new();
    public List<RejectedCalibrationFile> BarcodeRejected { get; set; } = new();
}

/// <summary>
/// Calibration analysis. Port ng calibration-analysis.js, calibration-compare.js at calibration-repeatability.js
/// ng BMWW_website (developerOne). Actual = After (o Before kapag blangko ang After = Daily Check); Master = Master.
/// Ginagamit ang parehong resulta (LatestResult, RangeResult) at kalkulasyon (R squared, compare) ng MasterAnalysis.
/// Read-only: binabasa lang ang CSV.
/// </summary>
public static class CalibrationAnalysis
{
    private static readonly Regex BarcodePattern = new(@"^[^\s,;""'<>]+$", RegexOptions.Compiled);

    private static string Norm(string? v) => (v ?? "").Trim().ToLowerInvariant();

    private static double? Average(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count > 0 ? list.Average() : null;
    }

    // ---------- layout ----------

    public static bool IsCalibrationFile(List<string[]> rows) =>
        Norm(MasterCsv.Cell(rows, CalibrationConfig.TitleRow, 0)).StartsWith(CalibrationConfig.TitlePrefix);

    private static int FindGroupColumn(List<string[]> rows, string group)
    {
        if (CalibrationConfig.GroupRow >= rows.Count) return -1;
        return Array.FindIndex(rows[CalibrationConfig.GroupRow], c => Norm(c) == group);
    }

    /// <summary>Listahan ng barcode (row ng header) simula sa column; humihinto sa blangko o sa AVG / Max / Std. Phase / Slice.</summary>
    private static List<string> ReadBarcodes(List<string[]> rows, int startColumn)
    {
        var list = new List<string>();
        for (int column = startColumn; ; column++)
        {
            var text = MasterCsv.Cell(rows, CalibrationConfig.BarcodeRow, column).Trim();
            if (text == "" || CalibrationConfig.EndMarkers.Contains(text.ToLowerInvariant())) break;
            list.Add(text);
        }
        return list;
    }

    /// <summary>Bilang ng barcode sa After group ng header: 15 = Master, 27 hanggang 30 = Calibration (0 = wala pa o hindi nabasa).</summary>
    public static int HeaderBarcodeCount(List<string[]> rows)
    {
        int group = FindGroupColumn(rows, CalibrationConfig.GroupAfter);
        return group < 0 ? 0 : ReadBarcodes(rows, group + 1).Count;
    }

    private static int FindAverageColumn(List<string[]> rows, int fromColumn)
    {
        for (int offset = 0; offset < CalibrationConfig.AverageScanColumns; offset++)
            if (Norm(MasterCsv.Cell(rows, CalibrationConfig.BarcodeRow, fromColumn + offset)).StartsWith("avg")) return fromColumn + offset;
        return -1;
    }

    /// <summary>Barcode checker: 27 hanggang 30 barcode, walang blangko, walang doble, tamang anyo.</summary>
    public static BarcodeCheckResult CheckBarcodes(IList<string> raw)
    {
        var trimmed = raw.Select(b => (b ?? "").Trim()).ToList();
        var problems = new List<string>();

        var blank = new List<string>();
        for (int i = 0; i < trimmed.Count; i++) if (trimmed[i] == "") blank.Add((i + 1).ToString());
        var filled = trimmed.Where(b => b != "").ToList();

        if (filled.Count < CalibrationConfig.BarcodeMin || filled.Count > CalibrationConfig.BarcodeMax)
            problems.Add($"{filled.Count} barcodes read, expected {CalibrationConfig.BarcodeMin} to {CalibrationConfig.BarcodeMax}");
        if (blank.Count > 0) problems.Add($"{blank.Count} blank barcode(s) (slot {Limit(blank)})");

        var dups = filled.GroupBy(b => b.ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => g.First()).ToList();
        if (dups.Count > 0) problems.Add($"duplicate barcode: {Limit(dups)}");

        var bad = filled.Where(b => !BarcodePattern.IsMatch(b)).Distinct().ToList();
        if (bad.Count > 0) problems.Add($"barcode with a wrong format: {Limit(bad)}");

        return new BarcodeCheckResult(problems.Count == 0, filled.Count, string.Join("; ", problems));
    }

    private static string Limit(IEnumerable<string> items)
    {
        var list = items.ToList();
        var text = string.Join(", ", list.Take(CalibrationConfig.BarcodeListLimit));
        return list.Count > CalibrationConfig.BarcodeListLimit ? text + " and more" : text;
    }

    private static CalibrationError BarcodeError(BarcodeCheckResult check, string fileName) =>
        new("barcodeCheck", $"Reading of {fileName} was stopped: {check.Message}. Check the file to avoid reading wrong data.");

    /// <summary>
    /// Master file ba ito? Ang Master at Calibration ay nasa iisang Data source 1 at iisa ang anyo ng file ("Calibration Status List"),
    /// pero ang Master ay 15 barcode at ang Calibration ay 27 hanggang 30.
    /// </summary>
    private static bool IsMasterFile(int barcodeCount) =>
        barcodeCount >= MasterConfig.BarcodeMin && barcodeCount <= MasterConfig.BarcodeMax;

    /// <summary>
    /// Ayos ng calibration file. Null kung hindi ito calibration file, hindi tugma ang After at Master,
    /// o Master file ito (15 barcode): nilalaktawan ito at hindi error. Ang ibang maling bilang ng barcode
    /// (halimbawa 20) ay nahuhuli pa rin ng barcode checker.
    /// </summary>
    public static CalibrationLayout? LocateLayout(List<string[]> rows)
    {
        if (!IsCalibrationFile(rows)) return null;
        int afterGroup = FindGroupColumn(rows, CalibrationConfig.GroupAfter);
        int masterGroup = FindGroupColumn(rows, CalibrationConfig.GroupMaster);
        if (afterGroup < 0 || masterGroup < 0) return null;

        int afterStart = afterGroup + 1, masterStart = masterGroup + 1;
        var barcodes = ReadBarcodes(rows, afterStart);
        if (barcodes.Count == 0 || ReadBarcodes(rows, masterStart).Count != barcodes.Count) return null;
        if (IsMasterFile(barcodes.Count)) return null;

        // Before (para sa Daily Check record na blangko ang After); -1 kung wala o hindi tugma ang barcode
        int beforeGroup = FindGroupColumn(rows, CalibrationConfig.GroupBefore);
        bool beforeMatches = beforeGroup >= 0 && ReadBarcodes(rows, beforeGroup + 1).Count == barcodes.Count;
        int beforeStart = beforeMatches ? beforeGroup + 1 : -1;

        return new CalibrationLayout
        {
            AfterStart = afterStart, BeforeStart = beforeStart, MasterStart = masterStart, Barcodes = barcodes,
            BeforeMismatch = beforeGroup >= 0 && !beforeMatches,
            Check = CheckBarcodes(barcodes),
            AfterAverageColumn = FindAverageColumn(rows, afterStart + barcodes.Count),
            BeforeAverageColumn = beforeStart >= 0 ? FindAverageColumn(rows, beforeStart + barcodes.Count) : -1,
            MasterAverageColumn = FindAverageColumn(rows, masterStart + barcodes.Count),
        };
    }

    // ---------- record ----------

    private static bool HasValues(List<string[]> rows, int r, int startColumn, int count)
    {
        for (int i = 0; i < count; i++)
            if (MasterCsv.ToNumber(MasterCsv.Cell(rows, r, startColumn + i)).HasValue) return true;
        return false;
    }

    /// <summary>Alin ang Actual ng row: After (buong calibration), Before (Daily Check) o None kung walang laman ang pareho.</summary>
    public static ActualSource GetActualSource(List<string[]> rows, int r, CalibrationLayout layout)
    {
        int count = layout.Barcodes.Count;
        if (HasValues(rows, r, layout.AfterStart, count)) return ActualSource.After;
        if (layout.BeforeStart >= 0 && HasValues(rows, r, layout.BeforeStart, count)) return ActualSource.Before;
        return ActualSource.None;
    }

    public static string TypeSuffix(ActualSource source) => source == ActualSource.Before ? CalibrationConfig.DailyCheckSuffix : "";

    private static void ReadPoints(List<string[]> rows, int r, CalibrationLayout layout, ActualSource source,
        out List<double?> actual, out List<double?> master)
    {
        int actualStart = source == ActualSource.Before ? layout.BeforeStart : layout.AfterStart;
        actual = new List<double?>();
        master = new List<double?>();
        for (int i = 0; i < layout.Barcodes.Count; i++)
        {
            actual.Add(MasterCsv.ToNumber(MasterCsv.Cell(rows, r, actualStart + i)));
            master.Add(MasterCsv.ToNumber(MasterCsv.Cell(rows, r, layout.MasterStart + i)));
        }
    }

    private static LatestResult BuildResult(List<string[]> rows, int r, DateTime date, string fileName, ActualSource source,
        CalibrationLayout layout, int checkedFiles, int unreadable)
    {
        ReadPoints(rows, r, layout, source, out var actual, out var master);
        var reg = MasterAnalysis.ComputeRegression(master, actual) ?? throw new CalibrationError("noRegression");

        int actualAvgColumn = source == ActualSource.Before ? layout.BeforeAverageColumn : layout.AfterAverageColumn;
        double? actualAvg = actualAvgColumn >= 0 ? MasterCsv.ToNumber(MasterCsv.Cell(rows, r, actualAvgColumn)) : null;
        double? masterAvg = layout.MasterAverageColumn >= 0 ? MasterCsv.ToNumber(MasterCsv.Cell(rows, r, layout.MasterAverageColumn)) : null;

        return new LatestResult
        {
            FileName = fileName + TypeSuffix(source), RecordDate = date, Barcodes = layout.Barcodes,
            Actual = actual, Master = master, Regression = reg, Status = MasterAnalysis.ClassifyLatest(reg.RSquared),
            ActualAverage = actualAvg ?? Average(actual), MasterAverage = masterAvg ?? Average(master),
            CheckedFiles = checkedFiles, UnreadableCount = unreadable
        };
    }

    // ---------- Calibration Correl ----------

    /// <summary>Pinakabagong calibration record sa pagitan ng start at end (buong araw ng end kasama). Walang end = isang araw lang.</summary>
    public static LatestResult AnalyzeLatest(string folder, DateTime start, DateTime? end, IProgress<string>? progress)
    {
        DateTime dayStart = start.Date;
        DateTime dayEnd = (end ?? start).Date.AddDays(1);

        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new CalibrationError("emptyFolder");
        files = files.OrderByDescending(f => f.Modified).Take(CalibrationConfig.LatestMaxFiles).ToList();

        bool hasCalibrationFile = false;
        bool dailyCheckSkipped = false;
        int unreadable = skipped;

        for (int fi = 0; fi < files.Count; fi++)
        {
            var item = files[fi];
            progress?.Report($"Reading {item.Name} ({fi + 1} of {files.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            var layout = LocateLayout(rows);
            if (layout == null) continue;
            hasCalibrationFile = true;
            if (layout.BeforeMismatch) dailyCheckSkipped = true;

            // pinakabagong record ng araw na may laman (After o Before)
            int bestIndex = -1;
            DateTime? bestDate = null;
            var bestSource = ActualSource.None;
            for (int r = CalibrationConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, CalibrationConfig.DateColumn));
                if (!d.HasValue || d.Value < dayStart || d.Value >= dayEnd || (bestDate.HasValue && d.Value <= bestDate.Value)) continue;
                var source = GetActualSource(rows, r, layout);
                if (source != ActualSource.None) { bestDate = d; bestIndex = r; bestSource = source; }
            }
            if (bestIndex < 0) continue;

            if (!layout.Check.Ok) throw BarcodeError(layout.Check, item.Name);
            return BuildResult(rows, bestIndex, bestDate!.Value, item.Name, bestSource, layout, fi + 1, unreadable);
        }
        if (hasCalibrationFile && dailyCheckSkipped)
            throw new CalibrationError("noRecordToday", CalibrationConfig.DailyCheckSkippedText);
        throw new CalibrationError(hasCalibrationFile ? "noRecordToday" : "noCalibrationFile");
    }

    // ---------- Compare sliders ----------

    /// <summary>Pinakabagong calibration record BAGO ang napiling petsa (hanggang 7 araw pabalik).</summary>
    public static LatestResult FindPrevious(string folder, DateTime selected, IProgress<string>? progress)
    {
        DateTime windowStart = selected.Date.AddDays(-MasterConfig.CompareLookbackDays);
        DateTime windowEnd = selected.Date;

        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new CalibrationError("emptyFolder");
        files = files.OrderByDescending(f => f.Modified).Take(CalibrationConfig.LatestMaxFiles).ToList();

        int unreadable = skipped;
        DateTime? bestDate = null;
        int bestRow = -1;
        List<string[]>? bestRows = null;
        CalibrationLayout? bestLayout = null;
        var bestSource = ActualSource.None;
        string bestFile = "";

        for (int fi = 0; fi < files.Count; fi++)
        {
            var item = files[fi];
            progress?.Report($"Reading {item.Name} ({fi + 1} of {files.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            var layout = LocateLayout(rows);
            if (layout == null) continue;

            for (int r = CalibrationConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, CalibrationConfig.DateColumn));
                if (!d.HasValue || d.Value < windowStart || d.Value >= windowEnd) continue;
                var source = GetActualSource(rows, r, layout);
                if (source == ActualSource.None) continue;
                if (!bestDate.HasValue || d.Value > bestDate.Value)
                { bestDate = d; bestRow = r; bestRows = rows; bestLayout = layout; bestSource = source; bestFile = item.Name; }
            }
        }

        if (bestRows == null || bestLayout == null || !bestDate.HasValue) throw new CalibrationError("noPreviousRecord");
        if (!bestLayout.Check.Ok) throw BarcodeError(bestLayout.Check, bestFile + TypeSuffix(bestSource));
        return BuildResult(bestRows, bestRow, bestDate.Value, bestFile, bestSource, bestLayout, files.Count, unreadable);
    }

    // ---------- Calibration Repeatability ----------

    private class RecordEntry
    {
        public DateTime Date { get; set; }
        public ActualSource Source { get; set; }
        public Dictionary<string, double?> Actual { get; set; } = new();
        public Dictionary<string, double?> Master { get; set; } = new();
    }

    private class FileEntry
    {
        public string Name { get; set; } = "";
        public List<string> Barcodes { get; set; } = new();
        public BarcodeCheckResult Check { get; set; } = new(true, 0, "");
        public List<RecordEntry> Records { get; set; } = new();
    }

    private static RecordEntry ReadRecord(List<string[]> rows, int r, CalibrationLayout layout, ActualSource source, DateTime date)
    {
        int actualStart = source == ActualSource.Before ? layout.BeforeStart : layout.AfterStart;
        var entry = new RecordEntry { Date = date, Source = source };
        for (int i = 0; i < layout.Barcodes.Count; i++)
        {
            var barcode = layout.Barcodes[i];
            if (entry.Actual.ContainsKey(barcode)) continue;
            entry.Actual[barcode] = MasterCsv.ToNumber(MasterCsv.Cell(rows, r, actualStart + i));
            entry.Master[barcode] = MasterCsv.ToNumber(MasterCsv.Cell(rows, r, layout.MasterStart + i));
        }
        return entry;
    }

    private static double OverlapRatio(IEnumerable<string> fileBarcodes, IList<string> reference)
    {
        if (reference.Count == 0) return 0;
        var set = new HashSet<string>(fileBarcodes);
        return reference.Count(set.Contains) / (double)reference.Count;
    }

    /// <summary>Repeatability: bawat record ay inihahambing sa SARILING Master (column.MasterValues); ang master list ay para sa display lang.</summary>
    public static RangeStats ComputeOwnMasterStats(IList<RangeColumn> columns, IList<double?> master, IList<string> barcodes)
    {
        double sumDiff = 0, maxDiff = 0, actualTotal = 0;
        int pairCount = 0, actualCount = 0;
        string worstBarcode = "";
        var per = barcodes.Select(_ => new double[5]).ToList();   // 0 actualSum, 1 actualCount, 2 diffSum, 3 diffCount, 4 max

        foreach (var col in columns)
        {
            for (int i = 0; i < col.Values.Count && i < barcodes.Count; i++)
            {
                if (!col.Values[i].HasValue) continue;
                double a = col.Values[i]!.Value;
                actualTotal += a; actualCount++;
                per[i][0] += a; per[i][1] += 1;

                double? own = col.MasterValues != null && i < col.MasterValues.Count ? col.MasterValues[i] : master[i];
                if (!own.HasValue) continue;
                double d = Math.Abs(a - own.Value);
                sumDiff += d; pairCount++;
                per[i][2] += d; per[i][3] += 1;
                if (d > per[i][4]) per[i][4] = d;
                if (d > maxDiff) { maxDiff = d; worstBarcode = barcodes[i]; }
            }
        }

        var masterNumbers = master.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        double masterAvg = masterNumbers.Count > 0 ? masterNumbers.Sum() / master.Count : 0;
        double actualAvg = actualCount > 0 ? actualTotal / actualCount : 0;
        double avgDiff = pairCount > 0 ? sumDiff / pairCount : MasterConfig.NoPairDifference;

        return new RangeStats
        {
            AverageDifference = avgDiff, Score = pairCount > 0 ? Math.Max(0, 100 - avgDiff) : 0,
            MaxDifference = maxDiff, WorstBarcode = worstBarcode,
            ActualAverage = actualAvg, MasterAverage = masterAvg, Difference = Math.Abs(actualAvg - masterAvg),
            PairCount = pairCount, Status = MasterAnalysis.ClassifyRange(avgDiff),
            PerBarcode = barcodes.Select((b, i) => new BarcodeStat
            {
                Barcode = b, Master = master[i],
                ActualAverage = per[i][1] > 0 ? per[i][0] / per[i][1] : null,
                AverageDifference = per[i][3] > 0 ? per[i][2] / per[i][3] : null,
                MaxDifference = per[i][3] > 0 ? per[i][4] : null,
            }).ToList()
        };
    }

    /// <summary>
    /// Lahat ng calibration file na ang last modified ay nasa pagitan ng start at end.
    /// Ang barcode ay ang pinakamahabang listahan sa mga file (reference); ang file na hindi tugma o mali ang barcode ay nilalaktawan
    /// at nasa SkippedFiles / BarcodeRejected. Ang Master na ipinapakita ay mula sa pinakabagong record.
    /// </summary>
    public static CalibrationRangeResult AnalyzeRange(string folder, DateTime start, DateTime end, IProgress<string>? progress)
    {
        DateTime rangeStart = start.Date;
        DateTime rangeEnd = end.Date.AddDays(1);

        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new CalibrationError("emptyFolder");
        var candidates = files.Where(f => f.Modified >= rangeStart && f.Modified < rangeEnd).OrderBy(f => f.Modified).ToList();
        if (candidates.Count == 0) throw new CalibrationError("noFileInRange");

        // unang daan: basahin ang bawat file at kunin ang mga record
        var entries = new List<FileEntry>();
        int unreadable = skipped;
        for (int fi = 0; fi < candidates.Count; fi++)
        {
            var item = candidates[fi];
            progress?.Report($"Reading {item.Name} ({fi + 1} of {candidates.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            var layout = LocateLayout(rows);
            if (layout == null) continue;

            var entry = new FileEntry { Name = item.Name, Barcodes = layout.Barcodes, Check = layout.Check };
            for (int r = CalibrationConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, CalibrationConfig.DateColumn));
                if (!d.HasValue) continue;
                var source = GetActualSource(rows, r, layout);
                if (source == ActualSource.None) continue;
                entry.Records.Add(ReadRecord(rows, r, layout, source, d.Value));
            }
            entries.Add(entry);
        }
        if (entries.Count == 0) throw new CalibrationError("noCalibrationFile");

        // barcode checker: file na may record pero mali ang barcode ay hindi ginagamit (iniuulat)
        var rejected = new List<RejectedCalibrationFile>();
        var usable = new List<FileEntry>();
        var firstRejectedCheck = (BarcodeCheckResult?)null;
        var firstRejectedName = "";
        foreach (var e in entries)
        {
            if (e.Records.Count == 0 || e.Check.Ok) { usable.Add(e); continue; }
            rejected.Add(new RejectedCalibrationFile { Name = e.Name, Reason = e.Check.Message });
            firstRejectedCheck ??= e.Check;
            if (firstRejectedName == "") firstRejectedName = e.Name;
        }

        // reference = pinakamahabang listahan ng barcode (kapag pareho ang haba, ang mas bagong file)
        List<string>? reference = null;
        foreach (var e in usable)
        {
            if (e.Records.Count == 0) continue;
            if (reference == null || e.Barcodes.Count >= reference.Count) reference = e.Barcodes.ToList();
        }
        if (reference == null)
        {
            if (firstRejectedCheck != null) throw BarcodeError(firstRejectedCheck, firstRejectedName);
            throw new CalibrationError("noRecordInRange");
        }

        // ikalawang daan: ang tugma lang sa reference
        var columnMap = new Dictionary<string, RangeColumn>();
        var skippedFiles = new List<SkippedCalibrationFile>();
        DateTime? latestDate = null;
        List<double?>? latestMaster = null;
        int calibrationFileCount = 0, recordCount = 0;

        foreach (var e in usable)
        {
            double ratio = OverlapRatio(e.Barcodes, reference);
            if (ratio < CalibrationConfig.MinBarcodeOverlap)
            {
                skippedFiles.Add(new SkippedCalibrationFile { Name = e.Name, BarcodeCount = e.Barcodes.Count, Overlap = ratio });
                continue;
            }
            calibrationFileCount++;
            foreach (var rec in e.Records)
            {
                recordCount++;
                var actual = reference.Select(b => rec.Actual.TryGetValue(b, out var v) ? v : null).ToList();
                var master = reference.Select(b => rec.Master.TryGetValue(b, out var v) ? v : null).ToList();
                var key = MasterCsv.FormatDateTime(rec.Date) + TypeSuffix(rec.Source);
                if (!columnMap.ContainsKey(key))
                    columnMap[key] = new RangeColumn { Key = key, Time = rec.Date, Values = actual, MasterValues = master, FileName = e.Name };
                if (!latestDate.HasValue || rec.Date > latestDate.Value) { latestDate = rec.Date; latestMaster = master; }
            }
        }
        if (recordCount == 0 || latestMaster == null) throw new CalibrationError("noRecordInRange");

        var columns = columnMap.Values.OrderBy(c => c.Time).ToList();
        return new CalibrationRangeResult
        {
            Barcodes = reference, Columns = columns, Master = latestMaster, MasterDate = latestDate,
            Stats = ComputeOwnMasterStats(columns, latestMaster, reference),
            StartDate = start, EndDate = end, FileCount = candidates.Count,
            MasterFileCount = calibrationFileCount, RecordCount = recordCount, UnreadableCount = unreadable,
            SkippedFiles = skippedFiles, BarcodeRejected = rejected
        };
    }

    /// <summary>Latest per shift: pinakahuling record ng bawat shift kada petsa; kinakalkula ulit ang stats (kasama ang sariling Master ng record).</summary>
    public static RangeResult ApplyShiftMode(RangeResult result, ShiftTimes shifts)
    {
        var latest = new Dictionary<string, RangeColumn>();
        foreach (var col in result.Columns)
        {
            var s = MasterAnalysis.GetShiftOf(col.Time, shifts);
            if (s == null) continue;
            var key = s.Value.DayKey + "|" + s.Value.Name;
            if (!latest.TryGetValue(key, out var cur) || col.Time > cur.Time)
                latest[key] = new RangeColumn
                {
                    Key = col.Key, Time = col.Time, Values = col.Values, MasterValues = col.MasterValues, FileName = col.FileName,
                    Shift = s.Value.Name, ShiftDay = s.Value.DayKey
                };
        }
        var columns = latest.Values.OrderBy(c => c.Time).ToList();
        if (columns.Count == 0) throw new CalibrationError("noRecordInShift");

        result.ByShift = true;
        result.Columns = columns;
        result.RecordCount = columns.Count;
        result.Stats = ComputeOwnMasterStats(columns, result.Master, result.Barcodes);
        return result;
    }

    // ---------- petsa + shift (Morning / Night) at pagpili ng record ----------

    public static CalibrationError NoRecordError(string shift, bool previous = false) =>
        shift == MasterAnalysis.ShiftAll
            ? new CalibrationError(previous ? "noPreviousRecord" : "noRecordToday")
            : new CalibrationError(previous ? "noPreviousRecord" : "noRecordInShift",
                previous
                    ? $"No earlier {shift} shift Calibration record in the last {MasterConfig.CompareLookbackDays} days before the selected date."
                    : $"No {shift} shift Calibration record for the selected date (check the shift times in Settings).");

    /// <summary>
    /// Lahat ng Calibration record (After o Before/Daily Check) sa pagitan ng startDay at endDay (kasama) na pasok sa shift, pinakabago muna.
    /// Ang parehong oras at uri sa dalawang file ay isa lang ang kinukuha (ang file na mas bagong na-modify).
    /// </summary>
    public static RecordListResult ListRecords(string folder, DateTime startDay, DateTime endDay, string shift, ShiftTimes shifts, IProgress<string>? progress)
    {
        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new CalibrationError("emptyFolder");
        files = files.OrderByDescending(f => f.Modified).Take(MasterConfig.DayScanMaxFiles).ToList();

        bool hasCalibrationFile = false;
        bool dailyCheckSkipped = false;
        int unreadable = skipped;
        var seen = new HashSet<(DateTime, ActualSource)>();
        var options = new List<RecordOption>();

        for (int fi = 0; fi < files.Count; fi++)
        {
            var item = files[fi];

            // ang file na huling na-modify bago ang startDay ay wala nang record na sakop (at alam na may Calibration file na): lampasan
            if (hasCalibrationFile && item.Modified < startDay.Date) continue;

            progress?.Report($"Reading {item.Name} ({fi + 1} of {files.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            var layout = LocateLayout(rows);
            if (layout == null) continue;
            hasCalibrationFile = true;
            if (layout.BeforeMismatch) dailyCheckSkipped = true;
            if (item.Modified < startDay.Date) continue;

            for (int r = CalibrationConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, CalibrationConfig.DateColumn));
                if (!d.HasValue || !MasterAnalysis.MatchesShift(d.Value, startDay, endDay, shift, shifts)) continue;
                var source = GetActualSource(rows, r, layout);
                if (source == ActualSource.None) continue;
                if (!seen.Add((d.Value, source))) continue;

                ReadPoints(rows, r, layout, source, out var optActual, out var optMaster);
                var optReg = MasterAnalysis.ComputeRegression(optMaster, optActual);
                var optShift = MasterAnalysis.GetShiftOf(d.Value, shifts);
                options.Add(new RecordOption
                {
                    FileName = item.Name, FilePath = item.Path, Row = r, Date = d.Value, Source = source,
                    Shift = optShift?.Name, ShiftDay = optShift?.DayKey,
                    RSquared = optReg?.RSquared, Status = optReg == null ? "" : MasterAnalysis.ClassifyLatest(optReg.RSquared)
                });
            }
        }

        if (options.Count == 0 && hasCalibrationFile && dailyCheckSkipped)
            throw new CalibrationError("noRecordToday", CalibrationConfig.DailyCheckSkippedText);
        if (options.Count == 0) throw hasCalibrationFile ? NoRecordError(shift) : new CalibrationError("noCalibrationFile");
        return new RecordListResult
        {
            Options = options.OrderByDescending(o => o.Date).ToList(),
            CheckedFiles = files.Count, UnreadableCount = unreadable
        };
    }

    /// <summary>Binabasa ang napiling record. Pareho ng AnalyzeLatest (barcode check, After o Before, R squared).</summary>
    public static LatestResult BuildLatest(RecordOption opt, int checkedFiles, int unreadable)
    {
        var rows = MasterCsv.ReadRows(opt.FilePath);
        var layout = LocateLayout(rows) ?? throw new CalibrationError("noCalibrationFile");
        var at = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, opt.Row, CalibrationConfig.DateColumn));
        if (!at.HasValue || at.Value != opt.Date)
            throw new CalibrationError("fileChanged", $"{opt.FileName} changed while it was being read. Please press Calibration Correl again.");

        if (!layout.Check.Ok) throw BarcodeError(layout.Check, opt.FileName);
        return BuildResult(rows, opt.Row, opt.Date, opt.FileName, opt.Source, layout, checkedFiles, unreadable);
    }

    /// <summary>Compare vs previous na may shift: pinakabagong record ng parehong shift BAGO ang napiling petsa (hanggang 7 araw pabalik).</summary>
    public static LatestResult FindPrevious(string folder, DateTime selected, string shift, ShiftTimes shifts, IProgress<string>? progress)
    {
        if (shift == MasterAnalysis.ShiftAll || string.IsNullOrEmpty(shift)) return FindPrevious(folder, selected, progress);
        try
        {
            var list = ListRecords(folder, selected.Date.AddDays(-MasterConfig.CompareLookbackDays), selected.Date.AddDays(-1), shift, shifts, progress);
            return BuildLatest(list.Options[0], list.CheckedFiles, list.UnreadableCount);
        }
        catch (CalibrationError e) when (e.Code == "noRecordInShift" || e.Code == "noCalibrationFile")
        {
            throw NoRecordError(shift, previous: true);
        }
    }

    /// <summary>Sheet5 #182: Repeatability kada RECIPE (tingnan ang MasterAnalysis.ApplyRecipeFilter). Tawagin bago ang ApplyShiftMode.</summary>
    public static RangeResult ApplyRecipeFilter(RangeResult result, Func<DateTime, string> recipeAt, string chosenRecipe = "")
    {
        var tagged = result.Columns.Select(c => (Col: c, Recipe: (recipeAt(c.Time) ?? "").Trim())).ToList();
        if (tagged.Count == 0) return result;
        var latest = tagged.OrderBy(x => x.Col.Time).Last();
        // piniling recipe sa dropdown (blangko = ang pinakabagong recipe sa saklaw)
        var chosenKey = ExportService.RecipeKey(chosenRecipe);
        if (chosenKey.Length > 0)
        {
            var match = tagged.Where(x => ExportService.RecipeKey(x.Recipe) == chosenKey).OrderBy(x => x.Col.Time).LastOrDefault();
            if (match.Col == null) throw new CalibrationError("noRecordInShift", $"No record with recipe {chosenRecipe.Trim()} in the selected dates.");
            latest = match;
        }
        var key = ExportService.RecipeKey(latest.Recipe);
        if (key.Length == 0) return result;

        result.Recipe = latest.Recipe;
        var others = tagged.Where(x => ExportService.RecipeKey(x.Recipe) != key).Select(x => x.Recipe.Length == 0 ? "(no recipe)" : x.Recipe).Distinct().ToList();
        if (others.Count == 0) return result;

        var cols = tagged.Where(x => ExportService.RecipeKey(x.Recipe) == key).Select(x => x.Col).ToList();
        result.RecipeNote = "Other recipes in the range (not included): " + string.Join(", ", others);
        result.Columns = cols;
        result.RecordCount = cols.Count;
        result.Stats = ComputeOwnMasterStats(cols, result.Master, result.Barcodes);
        return result;
    }

    /// <summary>Sheet5 #182: Compare vs previous na kaparehong RECIPE lang (tingnan ang MasterAnalysis.FindPrevious na may recipe).</summary>
    public static LatestResult FindPrevious(string folder, DateTime selected, string shift, ShiftTimes shifts, IProgress<string>? progress,
        Func<DateTime, string>? recipeAt, string? recipe)
    {
        if (recipeAt == null || ExportService.RecipeKey(recipe).Length == 0) return FindPrevious(folder, selected, shift, shifts, progress);
        var want = ExportService.RecipeKey(recipe);
        try
        {
            var list = ListRecords(folder, selected.Date.AddDays(-MasterConfig.CompareLookbackDays), selected.Date.AddDays(-1), shift, shifts, progress);
            var pick = list.Options.FirstOrDefault(o => ExportService.RecipeKey(recipeAt(o.Date)) == want);
            if (pick == null)
                throw new CalibrationError("noPreviousRecord", $"No earlier Calibration record with the same recipe ({recipe}) in the last {MasterConfig.CompareLookbackDays} days before the selected date.");
            return BuildLatest(pick, list.CheckedFiles, list.UnreadableCount);
        }
        catch (CalibrationError e) when (e.Code == "noRecordInShift" || e.Code == "noRecordToday" || e.Code == "noCalibrationFile")
        {
            throw new CalibrationError("noPreviousRecord");
        }
    }

    /// <summary>Repeatability: Morning o Night lang ang itira (All = walang pagbabago). Kinakalkula ulit ang stats (kasama ang sariling Master ng record).</summary>
    public static RangeResult ApplyShiftFilter(RangeResult result, string shift, ShiftTimes shifts)
    {
        if (shift == MasterAnalysis.ShiftAll || string.IsNullOrEmpty(shift)) return result;
        var columns = result.Columns.Where(c => MasterAnalysis.GetShiftOf(c.Time, shifts)?.Name == shift).ToList();
        if (columns.Count == 0)
            throw new CalibrationError("noRecordInShift", $"No {shift} shift Calibration record in the selected dates (check the shift times in Settings).");

        result.Columns = columns;
        result.RecordCount = columns.Count;
        result.Stats = ComputeOwnMasterStats(columns, result.Master, result.Barcodes);
        return result;
    }
}
