// FILE:    Dashboard\Clo1aMasterStandard.cs
// PURPOSE: Binabasa, vine-validate at sine-save ang CLO1A master standard (Excel) sa [Saving path]\master_standard.
// DEPENDS: ClosedXML, DashLog
// VERSION: v1 | 2026-12-10 | bago (CM-2: master standard uploader)
using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>
/// CLO1A master standard: Excel na may SLIDER NO (column A) at ELG-RESISTANCE (column B) kada position, hal. CLO1A_MASTER_DATA.xlsx
/// (B1 = slider type, hal. H4A25C-85B). "*****" = over-range / walang halaga (hindi ginagamit sa correlation).
/// Ang Upload ay sinusuri muna ang file, saka kinokopya sa [Saving path]\master_standard\[pangalan]_[yyyyMMdd-HHmmss].xlsx (temp muna, saka rename).
/// Ang pinakabagong kopya ang ACTIVE; nananatili ang mga luma sa folder. Walang sinusulat sa orihinal na file.
/// </summary>
public static class Clo1aMasterStandard
{
    /// <summary>Pangalan ng subfolder sa loob ng Saving path.</summary>
    public const string FolderName = "master_standard";

    // Pinakamaliit na bilang ng may-halagang point bago ituring na master standard (pangontra sa maling Excel).
    private const int MinValidPoints = 10;
    // Hangganan ng pagbasa ng row at ng SLIDER NO (proteksyon sa sobrang laking sheet).
    private const int MaxRows = 5000;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Isang position ng master standard.</summary>
    public sealed class StandardPoint
    {
        /// <summary>SLIDER NO (kapareho ng position ng RES sa MASTER file; nagsisimula sa 1).</summary>
        public int SliderNo { get; set; }
        /// <summary>null = over-range ("*****") o walang reading.</summary>
        public double? Resistance { get; set; }
    }

    /// <summary>Laman ng isang master standard file.</summary>
    public sealed class Info
    {
        public string FilePath { get; set; } = "";
        /// <summary>Slider type mula sa B1 (hal. H4A25C-85B); blangko kung wala.</summary>
        public string SliderType { get; set; } = "";
        public DateTime SavedAt { get; set; }
        public List<StandardPoint> Points { get; set; } = new();
        public int ValidCount => Points.Count(p => p.Resistance != null);
        public int OverRangeCount => Points.Count - ValidCount;
    }

    /// <summary>Resulta ng Upload / LoadActive. Info = null at Error blangko: wala pang na-upload.</summary>
    public sealed class Result
    {
        public Info? Info { get; set; }
        /// <summary>Friendly na mensahe (English, para sa user); blangko kung walang error.</summary>
        public string Error { get; set; } = "";
    }

    /// <summary>Basahin at i-validate ang master standard Excel.</summary>
    /// <param name="file">Buong path ng .xlsx; puwedeng bukas sa Excel (binabasa lang).</param>
    /// <exception cref="InvalidDataException">Hindi mukhang master standard ang laman (mensahe ay friendly).</exception>
    public static Info Parse(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var book = new XLWorkbook(stream);

        // Ang sheet na pinakamaraming may-halagang point ang kukunin (hindi nakadepende sa pangalan ng sheet).
        Info? best = null;
        int? bestDuplicate = null;
        foreach (var sheet in book.Worksheets)
        {
            var (info, duplicate) = ReadSheet(sheet);
            if (best != null && info.ValidCount <= best.ValidCount) continue;
            best = info;
            bestDuplicate = duplicate;
        }
        if (best == null || best.ValidCount < MinValidPoints)
            throw new InvalidDataException($"This Excel does not look like a CLO1A master standard. Expected SLIDER NO in column A and the resistance in column B, with at least {MinValidPoints} values.");
        if (bestDuplicate != null)
            throw new InvalidDataException($"SLIDER NO {bestDuplicate} appears more than once in the master standard. Fix the Excel and upload it again.");
        best.FilePath = file;
        return best;
    }

    /// <summary>Suriin ang file; kung tama, kopyahin sa [Saving path]\master_standard bilang bagong ACTIVE. Hindi nagtatapon ng exception: nasa Result.Error ang problema.</summary>
    public static Result Upload(string savingPath, string sourceFile)
    {
        Info info;
        try { info = Parse(sourceFile); }
        catch (InvalidDataException ex) { return Fail(ex.Message); }
        catch (IOException ex)
        {
            DashLog.Error("Master standard read", ex);
            return Fail("Cannot read the file. If it is open in Excel, close it and try again. (" + ex.Message + ")");
        }
        catch (Exception ex)         // sira o hindi tunay na .xlsx: iba-iba ang exception ng Excel library
        {
            DashLog.Error("Master standard parse", ex);
            return Fail("This is not a valid Excel (.xlsx) file: " + ex.Message);
        }

        var dir = Path.Combine(savingPath, FolderName);
        try
        {
            Directory.CreateDirectory(dir);
            var target = NewTargetPath(dir, sourceFile);
            var temp = target + ".tmp";
            File.Copy(sourceFile, temp, true);
            File.Move(temp, target);
            // Pinapanatili ng File.Copy ang lumang petsa ng source; kailangan ang bagong oras para ito ang maging pinakabago (ACTIVE).
            File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
            info.FilePath = target;
            info.SavedAt = File.GetLastWriteTime(target);
            return new Result { Info = info };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DashLog.Error("Master standard save", ex);
            return Fail("Cannot save the master standard into " + dir + ". " + ex.Message);
        }
    }

    /// <summary>Ang ACTIVE na master standard (pinakabagong .xlsx sa master_standard), nababasa na.</summary>
    public static Result LoadActive(string savingPath)
    {
        var file = FindActive(savingPath);
        if (file == null) return new Result();
        try
        {
            var info = Parse(file);
            info.SavedAt = File.GetLastWriteTime(file);
            return new Result { Info = info };
        }
        catch (InvalidDataException ex) { return Fail(Path.GetFileName(file) + ": " + ex.Message); }
        catch (Exception ex)
        {
            DashLog.Error("Master standard load", ex);
            return Fail("Cannot read " + Path.GetFileName(file) + ": " + ex.Message);
        }
    }

    /// <summary>Buong path ng pinakabagong .xlsx sa [Saving path]\master_standard; null kung wala.</summary>
    public static string? FindActive(string savingPath)
    {
        if (savingPath.Length == 0) return null;
        var dir = Path.Combine(savingPath, FolderName);
        if (!Directory.Exists(dir)) return null;
        return new DirectoryInfo(dir).EnumerateFiles("*.xlsx")
            .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault()?.FullName;
    }

    private static Result Fail(string message) => new() { Error = message };

    /// <summary>[dir]\[pangalan]_[yyyyMMdd-HHmmss].xlsx; kapag may kapareho (parehong segundo), dinadagdagan ng _2, _3...</summary>
    private static string NewTargetPath(string dir, string sourceFile)
    {
        var name = Path.GetFileNameWithoutExtension(sourceFile);
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", Inv);
        var path = Path.Combine(dir, $"{name}_{stamp}.xlsx");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(dir, $"{name}_{stamp}_{n}.xlsx");
        return path;
    }

    /// <summary>Basahin ang isang sheet: A = SLIDER NO (buong numero), B = resistance o "*****". Ibang row (header, blangko) ay nilalaktawan.</summary>
    private static (Info Info, int? Duplicate) ReadSheet(IXLWorksheet sheet)
    {
        var info = new Info();
        if (sheet.Cell(1, 1).GetString().Contains("SLIDER", StringComparison.OrdinalIgnoreCase))
            info.SliderType = sheet.Cell(1, 2).GetString().Trim();

        var seen = new HashSet<int>();
        int? duplicate = null;
        var last = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 0, MaxRows);
        for (var row = 1; row <= last; row++)
        {
            if (!TryWholeNumber(sheet.Cell(row, 1), out var sliderNo)) continue;
            var cell = sheet.Cell(row, 2);
            double? resistance;
            if (TryNumber(cell, out var value) && value > 0) resistance = value;
            else if (IsOverRange(cell)) resistance = null;
            else continue;
            if (!seen.Add(sliderNo)) { duplicate ??= sliderNo; continue; }
            info.Points.Add(new StandardPoint { SliderNo = sliderNo, Resistance = resistance });
        }
        info.Points.Sort((x, y) => x.SliderNo.CompareTo(y.SliderNo));
        return (info, duplicate);
    }

    private static bool TryNumber(IXLCell cell, out double value)
    {
        value = 0;
        var v = cell.Value;
        if (v.IsNumber) { value = v.GetNumber(); return true; }
        return v.IsText && double.TryParse(v.GetText().Trim(), NumberStyles.Float, Inv, out value);
    }

    private static bool TryWholeNumber(IXLCell cell, out int number)
    {
        number = 0;
        if (!TryNumber(cell, out var d) || d < 1 || d > MaxRows || d != Math.Floor(d)) return false;
        number = (int)d;
        return true;
    }

    /// <summary>"*****" (puro asterisk) = over-range.</summary>
    private static bool IsOverRange(IXLCell cell)
    {
        var v = cell.Value;
        if (!v.IsText) return false;
        var text = v.GetText().Trim();
        return text.Length > 0 && text.All(c => c == '*');
    }
}
