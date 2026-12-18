using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace BMWW;

// ---------- mga resulta ----------

public record Regression(double Slope, double Intercept, double RSquared, int PairCount);

public class LatestResult
{
    public string FileName { get; set; } = "";
    public DateTime RecordDate { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public List<double?> Actual { get; set; } = new();
    public List<double?> Master { get; set; } = new();
    public Regression Regression { get; set; } = new(0, 0, 0, 0);
    public string Status { get; set; } = "";
    public double? ActualAverage { get; set; }
    public double? MasterAverage { get; set; }
    public double?[] TrendValues { get; set; } = new double?[6];   // Mean Offset, Stdev, CV, Slope, Intercept, R2 (Master file, Y hanggang AD)
    public int CheckedFiles { get; set; }
    public int UnreadableCount { get; set; }
}

public class RangeColumn
{
    public string Key { get; set; } = "";
    public DateTime Time { get; set; }
    public List<double?> Values { get; set; } = new();
    public string FileName { get; set; } = "";
    public string? Shift { get; set; }
    public string? ShiftDay { get; set; }

    /// <summary>Sariling Master ng record (Calibration lang). Null = gamitin ang Master ng pinakabagong record.</summary>
    public List<double?>? MasterValues { get; set; }
}

public class BarcodeStat
{
    public string Barcode { get; set; } = "";
    public double? Master { get; set; }
    public double? ActualAverage { get; set; }
    public double? AverageDifference { get; set; }
    public double? MaxDifference { get; set; }
}

public class RangeStats
{
    public double AverageDifference { get; set; }
    public double Score { get; set; }
    public double MaxDifference { get; set; }
    public string WorstBarcode { get; set; } = "";
    public double ActualAverage { get; set; }
    public double MasterAverage { get; set; }
    public double Difference { get; set; }
    public int PairCount { get; set; }
    public string Status { get; set; } = "";
    public List<BarcodeStat> PerBarcode { get; set; } = new();
}

public class RangeResult
{
    public List<string> Barcodes { get; set; } = new();
    public List<RangeColumn> Columns { get; set; } = new();
    public List<double?> Master { get; set; } = new();
    public DateTime? MasterDate { get; set; }
    public RangeStats Stats { get; set; } = new();
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int FileCount { get; set; }
    public int MasterFileCount { get; set; }
    public int RecordCount { get; set; }
    public int UnreadableCount { get; set; }
    public bool ByShift { get; set; }
    /// <summary>Sheet5 #182: recipe ng Repeatability na ito (blangko = walang Data source 5). Iisang recipe lang ang laman ng bawat Repeatability.</summary>
    public string Recipe { get; set; } = "";
    /// <summary>Kapag may ibang recipe sa saklaw na hindi isinama (hal. "Other recipes in the range (not included): X").</summary>
    public string RecipeNote { get; set; } = "";
}

public class WorstSlider
{
    public string Barcode { get; set; } = "";
    public int Index { get; set; }
    public double Actual { get; set; }
    public double Master { get; set; }
    public double Difference { get; set; }
    public DeviationLevel Level { get; set; }
}

public enum SliderTrend { Worse, Better, Same, Unknown }

public class SliderCompare
{
    public string Barcode { get; set; } = "";
    public double? CurrentActual { get; set; }
    public double? CurrentMaster { get; set; }
    public double? PreviousActual { get; set; }
    public double? PreviousMaster { get; set; }
    public double? CurrentDifference { get; set; }
    public double? PreviousDifference { get; set; }
    public double? Change { get; set; }
    public DeviationLevel CurrentLevel { get; set; }
    public DeviationLevel PreviousLevel { get; set; }
    public SliderTrend Trend { get; set; }
    public bool MasterChanged { get; set; }
    public bool IsAttention { get; set; }
}

public class CompareSummary
{
    public int WorseCount { get; set; }
    public int BetterCount { get; set; }
    public int SameCount { get; set; }
    public int UnknownCount { get; set; }
    public SliderCompare? BiggestIncrease { get; set; }
    public double RSquaredChange { get; set; }
}

public class CompareResult
{
    public LatestResult Current { get; set; } = new();
    public LatestResult Previous { get; set; } = new();
    public List<SliderCompare> Sliders { get; set; } = new();
    public CompareSummary Summary { get; set; } = new();
}

/// <summary>Isang record na nakita sa napiling petsa. Kapag higit sa isa, pipili ang user (Master at Calibration).</summary>
public class RecordOption
{
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public int Row { get; set; }
    public DateTime Date { get; set; }
    public string? Shift { get; set; }                 // "Morning" / "Night" / null kung labas sa dalawang shift
    public ActualSource Source { get; set; }           // Calibration lang (After o Before = Daily Check)
    public string? ShiftDay { get; set; }              // araw ng shift (yyyy-MM-dd); ang Night na lampas hatinggabi ay sa naunang araw
    public double? RSquared { get; set; }              // para makita agad sa listahan kung alin ang maganda
    public string Status { get; set; } = "";
}

public class RecordListResult
{
    public List<RecordOption> Options { get; set; } = new();   // pinakabago muna
    public int CheckedFiles { get; set; }
    public int UnreadableCount { get; set; }
}

// ---------- CSV reader (port ng csv-reader.js) ----------

public static class MasterCsv
{
    private static readonly Regex DatePattern = new(
        @"^(\d{1,4})[/-](\d{1,2})[/-](\d{1,4})(?:[ T,]+(\d{1,2}):(\d{2})(?::(\d{2}))?\s*([AaPp][Mm])?)?$",
        RegexOptions.Compiled);

    public class CsvFile
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public DateTime Modified { get; set; }
    }

    /// <summary>Lahat ng .csv sa mismong folder (hindi kasama ang subfolder).</summary>
    public static List<CsvFile> ListCsv(string folder, out int skipped)
    {
        skipped = 0;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) throw new MasterError("folderMissing");

        var list = new List<CsvFile>();
        try
        {
            foreach (var path in Directory.EnumerateFiles(folder, MasterConfig.CsvPattern, SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var fi = new FileInfo(path);
                    list.Add(new CsvFile { Name = fi.Name, Path = fi.FullName, Modified = fi.LastWriteTime });
                }
                catch { skipped++; }
            }
        }
        catch (UnauthorizedAccessException) { throw new MasterError("noPermission"); }
        catch (DirectoryNotFoundException) { throw new MasterError("folderMissing"); }
        return list;
    }

    /// <summary>Binabasa ang CSV (puwedeng bukas pa sa ibang program, hal. habang sinusulat ng machine).</summary>
    public static List<string[]> ReadRows(string path)
    {
        if (new FileInfo(path).Length > MasterConfig.CsvMaxBytes) throw new MasterError("fileTooLarge");
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, true);
        return Parse(sr.ReadToEnd());
    }

    public static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new System.Text.StringBuilder();
        bool inQuotes = false;
        if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString());
                rows.Add(row.ToArray());
                row = new List<string>();
                field.Clear();
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }

    public static string Cell(List<string[]> rows, int r, int c) =>
        r >= 0 && r < rows.Count && c >= 0 && c < rows[r].Length ? rows[r][c] : "";

    /// <summary>Bilang ng header sa row 2 (hindi blangko).</summary>
    public static int CountHeaders(List<string[]> rows)
    {
        if (MasterConfig.HeaderRow >= rows.Count) return 0;
        var row = rows[MasterConfig.HeaderRow];
        int count = 0;
        for (int i = 0; i < Math.Min(row.Length, MasterConfig.HeaderScanColumns); i++)
            if (row[i].Trim() != "") count++;
        return count;
    }

    public static double? ToNumber(string? value)
    {
        var t = (value ?? "").Trim();
        if (t == "") return null;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
    }

    private static int FixYear(int y) => y < 100 ? 2000 + y : y;

    /// <summary>M/D/Y (D/M/Y kapag higit 12 ang una), Y-M-D; may oras o wala, may AM/PM.</summary>
    public static DateTime? ParseAnyDate(string? value)
    {
        var m = DatePattern.Match((value ?? "").Trim());
        if (!m.Success) return null;

        int p1 = int.Parse(m.Groups[1].Value), p2 = int.Parse(m.Groups[2].Value), p3 = int.Parse(m.Groups[3].Value);
        int year, month, day;
        if (m.Groups[1].Value.Length == 4) { year = p1; month = p2; day = p3; }
        else
        {
            year = FixYear(p3);
            if (p1 > 12) { day = p1; month = p2; } else { month = p1; day = p2; }
        }

        int hour = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
        int minute = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) : 0;
        int second = m.Groups[6].Success ? int.Parse(m.Groups[6].Value) : 0;
        if (m.Groups[7].Success)
        {
            bool pm = m.Groups[7].Value.ToLowerInvariant() == "pm";
            if (pm && hour < 12) hour += 12;
            if (!pm && hour == 12) hour = 0;
        }

        try
        {
            if (year < 1 || year > 9999 || hour > 23 || minute > 59 || second > 59) return null;
            return new DateTime(year, month, day, hour, minute, second);
        }
        catch { return null; }
    }

    public static string FormatDateTime(DateTime d, bool meridiem = false)
    {
        if (!meridiem) return d.ToString("MM/dd/yyyy HH:mm", CultureInfo.InvariantCulture);
        return d.ToString("MM/dd/yyyy hh:mm tt", CultureInfo.InvariantCulture);
    }
}

// ---------- analysis (port ng master-analysis.js, master-shift.js, master-compare.js) ----------

public static class MasterAnalysis
{
    private static readonly Regex BarcodePattern = new(@"^[^\s,;""'<>]+$", RegexOptions.Compiled);

    private static double Round(double v) => Math.Round(v, MasterConfig.RoundDigits);

    private static double? Average(IEnumerable<double?> values)
    {
        var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count > 0 ? list.Average() : null;
    }

    private static void ReadPoints(List<string[]> rows, int r, out List<double?> actual, out List<double?> master)
    {
        actual = new List<double?>();
        master = new List<double?>();
        for (int i = 0; i < MasterConfig.PointCount; i++)
        {
            actual.Add(MasterCsv.ToNumber(MasterCsv.Cell(rows, r, MasterConfig.ActualStartColumn + i)));
            master.Add(MasterCsv.ToNumber(MasterCsv.Cell(rows, r, MasterConfig.MasterStartColumn + i)));
        }
    }

    private static List<string> ReadBarcodes(List<string[]> rows)
    {
        var list = new List<string>();
        for (int i = 0; i < MasterConfig.PointCount; i++)
            list.Add(MasterCsv.Cell(rows, MasterConfig.BarcodeRow, MasterConfig.ActualStartColumn + i).Trim());
        return list;
    }

    /// <summary>Barcode checker: 15 barcode, walang blangko, walang doble, tamang anyo. Throw kapag mali.</summary>
    private static void CheckBarcodes(List<string> barcodes, string fileName)
    {
        var problems = new List<string>();

        if (barcodes.Count < MasterConfig.BarcodeMin || barcodes.Count > MasterConfig.BarcodeMax)
            problems.Add($"{barcodes.Count} barcodes read, expected {MasterConfig.BarcodeMin}");

        var blank = new List<int>();
        for (int i = 0; i < barcodes.Count; i++) if (barcodes[i] == "") blank.Add(i + 1);
        if (blank.Count > 0)
            problems.Add($"{blank.Count} blank barcode(s) (slot {Limit(blank.Select(x => x.ToString()))})");

        var filled = barcodes.Where(b => b != "").ToList();
        var dups = filled.GroupBy(b => b).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (dups.Count > 0) problems.Add($"duplicate barcode: {Limit(dups)}");

        var bad = filled.Where(b => !BarcodePattern.IsMatch(b)).Distinct().ToList();
        if (bad.Count > 0) problems.Add($"barcode with a wrong format: {Limit(bad)}");

        if (problems.Count == 0) return;
        throw new MasterError("barcodeCheck",
            $"Reading of {fileName} was stopped: {string.Join("; ", problems)}. Check the file to avoid reading wrong data.");
    }

    private static string Limit(IEnumerable<string> items)
    {
        var list = items.ToList();
        var text = string.Join(", ", list.Take(MasterConfig.BarcodeListLimit));
        return list.Count > MasterConfig.BarcodeListLimit ? text + " and more" : text;
    }

    /// <summary>Linear regression at R squared (parang RSQ ng Excel). Null kung hindi makalkula.</summary>
    public static Regression? ComputeRegression(IList<double?> xs, IList<double?> ys)
    {
        var pairs = new List<(double X, double Y)>();
        for (int i = 0; i < xs.Count; i++)
            if (xs[i].HasValue && ys[i].HasValue) pairs.Add((xs[i]!.Value, ys[i]!.Value));
        if (pairs.Count < 2) return null;

        double xMean = pairs.Average(p => p.X), yMean = pairs.Average(p => p.Y);
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var p in pairs)
        {
            sxx += Math.Pow(p.X - xMean, 2);
            syy += Math.Pow(p.Y - yMean, 2);
            sxy += (p.X - xMean) * (p.Y - yMean);
        }
        if (sxx == 0 || syy == 0) return null;
        double slope = sxy / sxx;
        return new Regression(slope, yMean - slope * xMean, (sxy * sxy) / (sxx * syy), pairs.Count);
    }

    public static string ClassifyLatest(double r2) =>
        r2 >= MasterConfig.PassMin ? "PASS" : r2 < MasterConfig.FailBelow ? "FAIL" : "WARNING";

    /// <summary>
    /// Status ng Master ayon sa R2 AT sa Trend limits (Settings > Trend limits): kapag ang Mean Offset, Stdev, CV, Slope o R2
    /// ng record ay lumagpas sa UCL o bumaba sa LCL = FAIL. Ang Intercept ay walang limit. Kung walang limit na naka-set
    /// o walang trend value, R2 lang ang batayan (dating asal).
    /// </summary>
    public static string ClassifyWithTrend(double r2, double?[]? trend)
    {
        var status = ClassifyLatest(r2);
        if (trend == null || status == "FAIL") return status;
        try
        {
            var limits = SettingsService.Load().TrendLimits;
            for (int i = 0; i < TrendMetrics.List.Count && i < trend.Length; i++)
            {
                if (!limits.TryGetValue(TrendMetrics.List[i].Key, out var limit)) continue;
                if (TrendAnalysis.StateOf(trend[i], limit) != LimitState.Ok) return "FAIL";
            }
        }
        catch { /* walang settings: R2 lang */ }
        return status;
    }

    public static string ClassifyRange(double avgDiff) =>
        avgDiff <= MasterConfig.RangePassMax ? "PASS" : avgDiff <= MasterConfig.RangeWarningMax ? "WARNING" : "FAIL";

    /// <summary>green / yellow / red mula sa |actual - master|; None kung kulang ang data.</summary>
    public static DeviationLevel ClassifyDeviation(double? actual, double? master)
    {
        if (!actual.HasValue || !master.HasValue) return DeviationLevel.None;
        double diff = Round(Math.Abs(actual.Value - master.Value));
        if (diff <= MasterConfig.GreenMax) return DeviationLevel.Green;
        if (diff <= MasterConfig.YellowMax) return DeviationLevel.Yellow;
        return DeviationLevel.Red;
    }

    public static (string Barcode, double Difference)? FindWorstSlider(IList<string> barcodes, IList<double?> actual, IList<double?> master)
    {
        (string, double)? worst = null;
        for (int i = 0; i < barcodes.Count; i++)
        {
            if (!actual[i].HasValue || !master[i].HasValue) continue;
            double d = Math.Abs(actual[i]!.Value - master[i]!.Value);
            if (worst == null || d > worst.Value.Item2) worst = (barcodes[i], d);
        }
        return worst;
    }

    public static RangeStats ComputeRepeatability(IList<RangeColumn> columns, IList<double?> master, IList<string> barcodes)
    {
        double sumDiff = 0, maxDiff = 0, actualTotal = 0;
        int pairCount = 0, actualCount = 0;
        string worstBarcode = "";

        // bawat barcode: 0 actualSum, 1 actualCount, 2 diffSum, 3 diffCount, 4 max
        var per = barcodes.Select(_ => new double[5]).ToList();

        foreach (var col in columns)
        {
            for (int i = 0; i < col.Values.Count && i < barcodes.Count; i++)
            {
                if (!col.Values[i].HasValue) continue;
                double a = col.Values[i]!.Value;
                actualTotal += a; actualCount++;
                per[i][0] += a; per[i][1] += 1;
                if (!master[i].HasValue) continue;
                double d = Math.Abs(a - master[i]!.Value);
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
        double score = pairCount > 0 ? Math.Max(0, 100 - avgDiff) : 0;

        return new RangeStats
        {
            AverageDifference = avgDiff, Score = score, MaxDifference = maxDiff, WorstBarcode = worstBarcode,
            ActualAverage = actualAvg, MasterAverage = masterAvg, Difference = Math.Abs(actualAvg - masterAvg),
            PairCount = pairCount, Status = ClassifyRange(avgDiff),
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
    /// Latest Master: pinakabagong master record sa pagitan ng start at end (buong araw ng end kasama).
    /// Walang end = isang araw lang.
    /// </summary>
    public static LatestResult AnalyzeLatest(string folder, DateTime start, DateTime? end, IProgress<string>? progress)
    {
        DateTime dayStart = start.Date;
        DateTime dayEnd = (end ?? start).Date.AddDays(1);

        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new MasterError("emptyFolder");
        files = files.OrderByDescending(f => f.Modified).Take(MasterConfig.LatestMaxFiles).ToList();

        bool hasMasterFile = false;
        int unreadable = skipped;

        for (int fi = 0; fi < files.Count; fi++)
        {
            var item = files[fi];
            progress?.Report($"Reading {item.Name} ({fi + 1} of {files.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            if (MasterCsv.CountHeaders(rows) != MasterConfig.HeaderCount) continue;
            hasMasterFile = true;

            int bestIndex = -1;
            DateTime? bestDate = null;
            for (int r = MasterConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, MasterConfig.DateColumn));
                if (d.HasValue && d.Value >= dayStart && d.Value < dayEnd && (!bestDate.HasValue || d.Value > bestDate.Value))
                { bestDate = d; bestIndex = r; }
            }
            if (bestIndex < 0) continue;

            var barcodes = ReadBarcodes(rows);
            CheckBarcodes(barcodes, item.Name);

            ReadPoints(rows, bestIndex, out var actual, out var master);
            var reg = ComputeRegression(master, actual) ?? throw new MasterError("noRegression");

            var trendValues = TrendAnalysis.ReadValues(rows, bestIndex);

            return new LatestResult
            {
                FileName = item.Name, RecordDate = bestDate!.Value, Barcodes = barcodes,
                Actual = actual, Master = master, Regression = reg, Status = ClassifyWithTrend(reg.RSquared, trendValues),
                ActualAverage = MasterCsv.ToNumber(MasterCsv.Cell(rows, bestIndex, MasterConfig.ActualAvgColumn)) ?? Average(actual),
                MasterAverage = MasterCsv.ToNumber(MasterCsv.Cell(rows, bestIndex, MasterConfig.MasterAvgColumn)) ?? Average(master),
                TrendValues = trendValues,
                CheckedFiles = fi + 1, UnreadableCount = unreadable
            };
        }
        throw new MasterError(hasMasterFile ? "noRecordToday" : "noMasterFile");
    }

    /// <summary>Range Master: lahat ng master file na ang last modified ay nasa pagitan ng start at end.</summary>
    public static RangeResult AnalyzeRange(string folder, DateTime start, DateTime end, IProgress<string>? progress)
    {
        DateTime rangeStart = start.Date;
        DateTime rangeEnd = end.Date.AddDays(1);

        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new MasterError("emptyFolder");
        var candidates = files.Where(f => f.Modified >= rangeStart && f.Modified < rangeEnd).OrderBy(f => f.Modified).ToList();
        if (candidates.Count == 0) throw new MasterError("noFileInRange");

        var columnMap = new Dictionary<string, RangeColumn>();
        List<string>? barcodes = null;
        DateTime? latestDate = null;
        List<double?>? latestMaster = null;
        int masterFileCount = 0, recordCount = 0, unreadable = skipped;

        for (int fi = 0; fi < candidates.Count; fi++)
        {
            var item = candidates[fi];
            progress?.Report($"Reading {item.Name} ({fi + 1} of {candidates.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            if (MasterCsv.CountHeaders(rows) != MasterConfig.HeaderCount) continue;
            masterFileCount++;

            var fileBarcodes = ReadBarcodes(rows);
            CheckBarcodes(fileBarcodes, item.Name);
            barcodes ??= fileBarcodes;

            for (int r = MasterConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, MasterConfig.DateColumn));
                if (!d.HasValue) continue;
                recordCount++;
                ReadPoints(rows, r, out var actual, out var master);
                var key = MasterCsv.FormatDateTime(d.Value);
                if (!columnMap.ContainsKey(key))
                    columnMap[key] = new RangeColumn { Key = key, Time = d.Value, Values = actual, FileName = item.Name };
                if (!latestDate.HasValue || d.Value > latestDate.Value) { latestDate = d; latestMaster = master; }
            }
        }

        if (masterFileCount == 0) throw new MasterError("noMasterFile");
        if (recordCount == 0) throw new MasterError("noRecordInRange");

        var columns = columnMap.Values.OrderBy(c => c.Time).ToList();
        return new RangeResult
        {
            Barcodes = barcodes!, Columns = columns, Master = latestMaster!, MasterDate = latestDate,
            Stats = ComputeRepeatability(columns, latestMaster!, barcodes!),
            StartDate = start, EndDate = end, FileCount = candidates.Count,
            MasterFileCount = masterFileCount, RecordCount = recordCount, UnreadableCount = unreadable
        };
    }

    // ---------- shift (master-shift.js) ----------

    /// <summary>Anong shift ang oras na ito: (Name, DayKey) o null kung labas sa dalawang shift. Oras ay galing sa Settings.</summary>
    public static (string Name, string DayKey)? GetShiftOf(DateTime date, ShiftTimes t)
    {
        var extended = ShiftExtensions.Find(date);          // EXTENDED: bilang pa rin sa in-extend na shift
        if (extended != null) return (extended.Name, extended.DayKey);

        // segundo ng araw (default: Morning 06:50 AM - 06:30 PM, Night 06:50 PM - 06:30 AM)
        int second = date.Hour * 3600 + date.Minute * 60 + date.Second;
        int dayStart = SettingsRules.ParseTime(t.DayStart) ?? 24600;      // 06:50:00
        int dayEnd = SettingsRules.ParseTime(t.DayEnd) ?? 66600;          // 18:30:00
        int nightStart = SettingsRules.ParseTime(t.NightStart) ?? 67800;  // 18:50:00
        int nightEnd = SettingsRules.ParseTime(t.NightEnd) ?? 23400;      // 06:30:00

        if (second >= dayStart && second <= dayEnd) return ("Morning", date.ToString("yyyy-MM-dd"));
        if (second >= nightStart) return ("Night", date.ToString("yyyy-MM-dd"));
        if (second <= nightEnd) return ("Night", date.AddDays(-1).ToString("yyyy-MM-dd"));
        return null;
    }

    /// <summary>Latest per shift: pinakahuling record ng bawat shift kada petsa; kinakalkula ulit ang stats.</summary>
    public static RangeResult ApplyShiftMode(RangeResult result, ShiftTimes shifts)
    {
        var latest = new Dictionary<string, RangeColumn>();
        foreach (var col in result.Columns)
        {
            var s = GetShiftOf(col.Time, shifts);
            if (s == null) continue;
            var key = s.Value.DayKey + "|" + s.Value.Name;
            if (!latest.TryGetValue(key, out var cur) || col.Time > cur.Time)
                latest[key] = new RangeColumn
                {
                    Key = col.Key, Time = col.Time, Values = col.Values, FileName = col.FileName,
                    Shift = s.Value.Name, ShiftDay = s.Value.DayKey
                };
        }
        var columns = latest.Values.OrderBy(c => c.Time).ToList();
        if (columns.Count == 0) throw new MasterError("noRecordInShift");

        result.ByShift = true;
        result.Columns = columns;
        result.RecordCount = columns.Count;
        result.Stats = ComputeRepeatability(columns, result.Master, result.Barcodes);
        return result;
    }

    // ---------- compare (master-compare.js) ----------

    private static double? Diff(double? a, double? m) => a.HasValue && m.HasValue ? Round(Math.Abs(a.Value - m.Value)) : null;

    private static int Rank(DeviationLevel l) => l switch { DeviationLevel.Green => 0, DeviationLevel.Yellow => 1, DeviationLevel.Red => 2, _ => -1 };

    /// <summary>Pinakabagong master record BAGO ang napiling petsa (hanggang 7 araw pabalik).</summary>
    public static LatestResult FindPrevious(string folder, DateTime selected, IProgress<string>? progress)
    {
        try
        {
            return AnalyzeLatest(folder, selected.Date.AddDays(-MasterConfig.CompareLookbackDays), selected.Date.AddDays(-1), progress);
        }
        catch (MasterError e) when (e.Code == "noRecordToday" || e.Code == "noMasterFile")
        {
            throw new MasterError("noPreviousRecord");
        }
    }

    /// <summary>Worst slider na na-detect: yellow o red. Null kung green lahat.</summary>
    public static WorstSlider? DetectWorst(LatestResult r)
    {
        WorstSlider? worst = null;
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            var d = Diff(r.Actual[i], r.Master[i]);
            if (!d.HasValue) continue;
            if (worst == null || d.Value > worst.Difference)
                worst = new WorstSlider { Barcode = r.Barcodes[i], Index = i, Actual = r.Actual[i]!.Value, Master = r.Master[i]!.Value, Difference = d.Value };
        }
        if (worst == null) return null;
        worst.Level = ClassifyDeviation(worst.Actual, worst.Master);
        return Rank(worst.Level) >= Rank(DeviationLevel.Yellow) ? worst : null;
    }

    private static SliderTrend GetTrend(double? change, DeviationLevel cur, DeviationLevel prev)
    {
        if (!change.HasValue) return SliderTrend.Unknown;
        bool hasRank = Rank(cur) >= 0 && Rank(prev) >= 0;
        if (change.Value >= MasterConfig.WorsenMin || (hasRank && Rank(cur) > Rank(prev))) return SliderTrend.Worse;
        if (change.Value <= -MasterConfig.WorsenMin || (hasRank && Rank(cur) < Rank(prev))) return SliderTrend.Better;
        return SliderTrend.Same;
    }

    /// <summary>Pinagtutugma ang slider ng dalawang record ayon sa pangalan ng barcode.</summary>
    public static CompareResult CompareRecords(LatestResult current, LatestResult previous)
    {
        var prevIndex = new Dictionary<string, int>();
        for (int i = 0; i < previous.Barcodes.Count; i++) prevIndex[previous.Barcodes[i]] = i;

        var sliders = new List<SliderCompare>();
        for (int i = 0; i < current.Barcodes.Count; i++)
        {
            var barcode = current.Barcodes[i];
            int pi = prevIndex.TryGetValue(barcode, out var found) ? found : -1;
            double? pa = pi >= 0 ? previous.Actual[pi] : null;
            double? pm = pi >= 0 ? previous.Master[pi] : null;
            double? ca = current.Actual[i], cm = current.Master[i];

            var curDiff = Diff(ca, cm);
            var prevDiff = Diff(pa, pm);
            var curLevel = ClassifyDeviation(ca, cm);
            var prevLevel = ClassifyDeviation(pa, pm);
            double? change = curDiff.HasValue && prevDiff.HasValue ? Round(curDiff.Value - prevDiff.Value) : null;
            var trend = GetTrend(change, curLevel, prevLevel);

            sliders.Add(new SliderCompare
            {
                Barcode = barcode, CurrentActual = ca, CurrentMaster = cm, PreviousActual = pa, PreviousMaster = pm,
                CurrentDifference = curDiff, PreviousDifference = prevDiff, Change = change,
                CurrentLevel = curLevel, PreviousLevel = prevLevel, Trend = trend,
                MasterChanged = pm.HasValue && cm.HasValue && Round(Math.Abs(cm.Value - pm.Value)) > 0,
                IsAttention = trend == SliderTrend.Worse || (curLevel != DeviationLevel.None && curLevel != DeviationLevel.Green)
            });
        }

        SliderCompare? biggest = null;
        foreach (var s in sliders)
            if (s.Change.HasValue && s.Change.Value > 0 && (biggest == null || s.Change.Value > biggest.Change!.Value)) biggest = s;

        return new CompareResult
        {
            Current = current, Previous = previous, Sliders = sliders,
            Summary = new CompareSummary
            {
                WorseCount = sliders.Count(s => s.Trend == SliderTrend.Worse),
                BetterCount = sliders.Count(s => s.Trend == SliderTrend.Better),
                SameCount = sliders.Count(s => s.Trend == SliderTrend.Same),
                UnknownCount = sliders.Count(s => s.Trend == SliderTrend.Unknown),
                BiggestIncrease = biggest,
                RSquaredChange = current.Regression.RSquared - previous.Regression.RSquared
            }
        };
    }

    // ---------- petsa + shift (Morning / Night) at pagpili ng record ----------

    public const string ShiftAll = "All";
    public const string ShiftMorning = "Morning";
    public const string ShiftNight = "Night";

    /// <summary>
    /// Pasok ba ang record sa mga araw (startDay hanggang endDay) at shift na napili?
    /// All = ayon sa kalendaryo. Morning / Night = ayon sa araw ng shift (ang Night na lampas hatinggabi ay sa naunang araw).
    /// </summary>
    public static bool MatchesShift(DateTime recordDate, DateTime startDay, DateTime endDay, string shift, ShiftTimes shifts)
    {
        if (shift == ShiftAll || string.IsNullOrEmpty(shift))
        {
            // ayon sa kalendaryo (kasama ang madaling-araw ng Night shift ng naunang araw = "before") ...
            if (recordDate >= startDay.Date && recordDate < endDay.Date.AddDays(1)) return true;

            // ... at pati ang Night shift ng napiling araw na lumampas na ng hatinggabi (= "after")
            var own = GetShiftOf(recordDate, shifts);
            return own != null
                && DateTime.TryParseExact(own.Value.DayKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ownDay)
                && ownDay >= startDay.Date && ownDay <= endDay.Date;
        }

        var s = GetShiftOf(recordDate, shifts);
        if (s == null || s.Value.Name != shift) return false;
        if (!DateTime.TryParseExact(s.Value.DayKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return false;
        return day >= startDay.Date && day <= endDay.Date;
    }

    /// <summary>Isang linya ng record sa listahan: oras | shift | file | R Square at status.</summary>
    public static string DescribeOption(RecordOption o, string fileLabel, string recipe = "")
    {
        string shift = o.Shift ?? "Outside shift";
        // Night na lampas hatinggabi: sabihin kung anong araw ng shift ito kabilang
        if (o.Shift != null && o.ShiftDay != null && o.ShiftDay != o.Date.ToString("yyyy-MM-dd"))
            shift += $" (of {o.ShiftDay})";
        var r2 = o.RSquared.HasValue ? $"R\u00B2 {o.RSquared.Value.ToString("F4", CultureInfo.InvariantCulture)} {o.Status}" : "R\u00B2 -";
        var rec = (recipe ?? "").Trim().Length > 0 ? $"  |  {recipe.Trim()}" : "";       // Sheet5 #182: recipe ng record
        return $"{MasterCsv.FormatDateTime(o.Date, true)}  |  {shift}  |  {fileLabel}  |  {r2}{rec}";
    }

    /// <summary>"3 records: 1 Morning, 2 Night" para sa mensahe ng listahan.</summary>
    public static string CountByShift(IEnumerable<RecordOption> options)
    {
        var parts = options.GroupBy(o => o.Shift ?? "Outside shift")
            .OrderBy(g => g.Key == ShiftMorning ? 0 : g.Key == ShiftNight ? 1 : 2)
            .Select(g => $"{g.Count()} {g.Key}");
        return string.Join(", ", parts);
    }

    public static MasterError NoRecordError(string shift, bool previous = false) =>
        shift == ShiftAll
            ? new MasterError(previous ? "noPreviousRecord" : "noRecordToday")
            : new MasterError(previous ? "noPreviousRecord" : "noRecordInShift",
                previous
                    ? $"No earlier {shift} shift record in the last {MasterConfig.CompareLookbackDays} days before the selected date."
                    : $"No {shift} shift record for the selected date (check the shift times in Settings).");

    /// <summary>
    /// Lahat ng Master record sa pagitan ng startDay at endDay (kasama) na pasok sa shift, pinakabago muna.
    /// Ang parehong oras sa dalawang file ay isa lang ang kinukuha (ang file na mas bagong na-modify).
    /// </summary>
    public static RecordListResult ListRecords(string folder, DateTime startDay, DateTime endDay, string shift, ShiftTimes shifts, IProgress<string>? progress)
    {
        var files = MasterCsv.ListCsv(folder, out int skipped);
        if (files.Count == 0) throw new MasterError("emptyFolder");
        files = files.OrderByDescending(f => f.Modified).Take(MasterConfig.DayScanMaxFiles).ToList();

        bool hasMasterFile = false;
        int unreadable = skipped;
        var seen = new HashSet<DateTime>();
        var options = new List<RecordOption>();

        for (int fi = 0; fi < files.Count; fi++)
        {
            var item = files[fi];

            // ang file na huling na-modify bago ang startDay ay wala nang record na sakop (at alam na may Master file na): lampasan
            if (hasMasterFile && item.Modified < startDay.Date) continue;

            progress?.Report($"Reading {item.Name} ({fi + 1} of {files.Count})...");

            List<string[]> rows;
            try { rows = MasterCsv.ReadRows(item.Path); }
            catch { unreadable++; continue; }

            if (MasterCsv.CountHeaders(rows) != MasterConfig.HeaderCount) continue;
            hasMasterFile = true;
            if (item.Modified < startDay.Date) continue;

            for (int r = MasterConfig.DataStartRow; r < rows.Count; r++)
            {
                var d = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, r, MasterConfig.DateColumn));
                if (!d.HasValue || !MatchesShift(d.Value, startDay, endDay, shift, shifts)) continue;
                if (!seen.Add(d.Value)) continue;

                ReadPoints(rows, r, out var optActual, out var optMaster);
                var optReg = ComputeRegression(optMaster, optActual);
                var optShift = GetShiftOf(d.Value, shifts);
                options.Add(new RecordOption
                {
                    FileName = item.Name, FilePath = item.Path, Row = r, Date = d.Value,
                    Shift = optShift?.Name, ShiftDay = optShift?.DayKey,
                    // Sheet3 #4: parehong batayan ng status ng record (R2 + Trend limits), para hindi PASS sa listahan pero FAIL kapag binuksan
                    RSquared = optReg?.RSquared, Status = optReg == null ? "" : ClassifyWithTrend(optReg.RSquared, TrendAnalysis.ReadValues(rows, r))
                });
            }
        }

        if (options.Count == 0) throw hasMasterFile ? NoRecordError(shift) : new MasterError("noMasterFile");
        return new RecordListResult
        {
            Options = options.OrderByDescending(o => o.Date).ToList(),
            CheckedFiles = files.Count, UnreadableCount = unreadable
        };
    }

    /// <summary>Binabasa ang napiling record (barcode check, Actual, Master, R squared). Pareho ng AnalyzeLatest.</summary>
    public static LatestResult BuildLatest(RecordOption opt, int checkedFiles, int unreadable)
    {
        var rows = MasterCsv.ReadRows(opt.FilePath);
        var at = MasterCsv.ParseAnyDate(MasterCsv.Cell(rows, opt.Row, MasterConfig.DateColumn));
        if (!at.HasValue || at.Value != opt.Date)
            throw new MasterError("fileChanged", $"{opt.FileName} changed while it was being read. Please press Master Correl again.");

        var barcodes = ReadBarcodes(rows);
        CheckBarcodes(barcodes, opt.FileName);

        ReadPoints(rows, opt.Row, out var actual, out var master);
        var reg = ComputeRegression(master, actual) ?? throw new MasterError("noRegression");

        var trendValues = TrendAnalysis.ReadValues(rows, opt.Row);

        return new LatestResult
        {
            FileName = opt.FileName, RecordDate = opt.Date, Barcodes = barcodes,
            Actual = actual, Master = master, Regression = reg, Status = ClassifyWithTrend(reg.RSquared, trendValues),
            ActualAverage = MasterCsv.ToNumber(MasterCsv.Cell(rows, opt.Row, MasterConfig.ActualAvgColumn)) ?? Average(actual),
            MasterAverage = MasterCsv.ToNumber(MasterCsv.Cell(rows, opt.Row, MasterConfig.MasterAvgColumn)) ?? Average(master),
            TrendValues = trendValues,
            CheckedFiles = checkedFiles, UnreadableCount = unreadable
        };
    }

    /// <summary>Compare vs previous na may shift: pinakabagong record ng parehong shift BAGO ang napiling petsa (hanggang 7 araw pabalik).</summary>
    public static LatestResult FindPrevious(string folder, DateTime selected, string shift, ShiftTimes shifts, IProgress<string>? progress)
    {
        if (shift == ShiftAll || string.IsNullOrEmpty(shift)) return FindPrevious(folder, selected, progress);
        try
        {
            var list = ListRecords(folder, selected.Date.AddDays(-MasterConfig.CompareLookbackDays), selected.Date.AddDays(-1), shift, shifts, progress);
            return BuildLatest(list.Options[0], list.CheckedFiles, list.UnreadableCount);
        }
        catch (MasterError e) when (e.Code == "noRecordInShift" || e.Code == "noMasterFile")
        {
            throw NoRecordError(shift, previous: true);
        }
    }

    /// <summary>
    /// Sheet5 #182: Compare vs previous na kaparehong RECIPE lang. Ang naunang record ay yung pinakabago na ang recipe (recipeAt) ay kapareho ng
    /// recipe ng kasalukuyang record. Blangko ang recipe (walang Data source 5) = dating daloy.
    /// </summary>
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
                throw new MasterError("noPreviousRecord", $"No earlier record with the same recipe ({recipe}) in the last {MasterConfig.CompareLookbackDays} days before the selected date.");
            return BuildLatest(pick, list.CheckedFiles, list.UnreadableCount);
        }
        catch (MasterError e) when (e.Code == "noRecordInShift" || e.Code == "noRecordToday" || e.Code == "noMasterFile")
        {
            throw new MasterError("noPreviousRecord");
        }
    }

    /// <summary>
    /// Sheet5 #182: Repeatability kada RECIPE. Iisang recipe lang ang kinukuwenta (ang recipe ng pinakabagong record sa saklaw); ang ibang recipe
    /// ay hindi hinahalo. Walang recipe info (walang Data source 5) = walang pagbabago. Tawagin bago ang ApplyShiftMode.
    /// </summary>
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
            if (match.Col == null) throw new MasterError("noRecordInShift", $"No record with recipe {chosenRecipe.Trim()} in the selected dates.");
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
        result.Stats = ComputeRepeatability(cols, result.Master, result.Barcodes);
        return result;
    }

    /// <summary>Repeatability: Morning o Night lang ang itira (All = walang pagbabago). Kinakalkula ulit ang stats.</summary>
    public static RangeResult ApplyShiftFilter(RangeResult result, string shift, ShiftTimes shifts)
    {
        if (shift == ShiftAll || string.IsNullOrEmpty(shift)) return result;
        var columns = result.Columns.Where(c => GetShiftOf(c.Time, shifts)?.Name == shift).ToList();
        if (columns.Count == 0)
            throw new MasterError("noRecordInShift", $"No {shift} shift record in the selected dates (check the shift times in Settings).");

        result.Columns = columns;
        result.RecordCount = columns.Count;
        result.Stats = ComputeRepeatability(columns, result.Master, result.Barcodes);
        return result;
    }
}
