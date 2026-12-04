namespace Slider_lapping;

/// <summary>
/// Constants ng Calibration (port ng calibration-config.js, barcode-checker-config.js at calibration-repeatability-config.js
/// ng BMWW_website developerOne). Lahat ng row / column ay 0-based, kapareho ng JS.
/// Ang Calibration ay gumagamit ng parehong Data source 1 at parehong threshold ng Master (MasterConfig).
/// </summary>
public static class CalibrationConfig
{
    // --- CSV layout ("Calibration Status List") ---
    public const string TitlePrefix = "calibration status";   // unang cell ng row 1; hindi sensitibo sa laki ng letra
    public const int TitleRow = 0;
    public const int GroupRow = 2;                            // Before / After / Master ...
    public const int BarcodeRow = 3;                          // header ng bawat reading
    public const int DataStartRow = 4;
    public const int DateColumn = 1;

    public const string GroupAfter = "after";
    public const string GroupBefore = "before";               // Daily Check: ginagamit na Actual kapag blangko ang After
    public const string GroupMaster = "master";

    /// <summary>Mga header na nagtatapos sa listahan ng barcode ng isang group.</summary>
    public static readonly string[] EndMarkers = { "avg", "avg.", "max", "max.", "std. phase", "slice" };

    public const int AverageScanColumns = 3;
    public const int LatestMaxFiles = 60;

    // --- Barcode checker (Calibration = 27 hanggang 30) ---
    public const int BarcodeMin = 27;
    public const int BarcodeMax = 30;
    public const int BarcodeListLimit = 5;

    // --- Repeatability ---
    /// <summary>Pinakamababang bahagi (0 hanggang 1) ng reference na barcode na dapat tugma sa file.</summary>
    public const double MinBarcodeOverlap = 0.5;

    public const string DailyCheckSuffix = " (Daily Check)";
    public const string DailyCheckSkippedText =
        "No Calibration record found. A Daily Check (Before) was skipped because it has a different number of barcodes than After. Check the file.";
}

/// <summary>Error ng Calibration analysis na may friendly na mensahe (code = kapareho ng JS).</summary>
public class CalibrationError : Exception
{
    public string Code { get; }

    public CalibrationError(string code, string? message = null) : base(message ?? TextFor(code))
    {
        Code = code;
    }

    private static string TextFor(string code) => code switch
    {
        "folderMissing"     => "The Data source 1 folder cannot be found. Check Settings.",
        "noPermission"      => "No permission to read the Data source 1 folder.",
        "emptyFolder"       => "There is no CSV file in the Data source 1 folder.",
        "noCalibrationFile" => "No Calibration file found in Data source 1 (a Calibration Status List with After and Master).",
        "noRecordToday"     => "No Calibration record for the selected date yet.",
        "noRegression"      => "R Square cannot be computed (not enough valid Actual / Master pairs, or all values are the same).",
        "noFileInRange"     => "No CSV file was modified between the Start date and End date.",
        "noRecordInRange"   => "No Calibration record found between the Start date and End date.",
        "noRecordInShift"   => "No record in the Morning or Night shift in the selected dates (check the shift times in Settings).",
        "noPreviousRecord"  => $"No earlier Calibration record in the last {MasterConfig.CompareLookbackDays} days before the selected date.",
        "noCurrent"         => "Run Calibration Correl first before comparing.",
        "fileTooLarge"      => "A CSV file is too large to read (over 50 MB).",
        _                   => "Something went wrong while reading the Calibration files.",
    };
}
