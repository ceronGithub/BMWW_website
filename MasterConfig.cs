namespace Slider_lapping;

/// <summary>
/// Constants ng Master (port ng CONFIG.MASTER, compareConfig at barcodeCheckerConfig ng BMWW_website developerOne).
/// Lahat ng column / row ay 0-based, kapareho ng JS.
/// </summary>
public static class MasterConfig
{
    // --- CSV layout ---
    public const long CsvMaxBytes = 52428800;
    public const int HeaderCount = 15;          // Master file = 15 headers sa row 2
    public const int HeaderScanColumns = 300;
    public const int HeaderRow = 1;
    public const int BarcodeRow = 3;
    public const int DataStartRow = 4;
    public const int DateColumn = 1;
    public const int ActualStartColumn = 5;     // F:T
    public const int PointCount = 15;
    public const int MasterStartColumn = 104;
    public const int ActualAvgColumn = 20;
    public const int MasterAvgColumn = 120;

    // --- Master Correl (R squared) ---
    public const double PassMin = 0.99;         // PASS >= 0.99
    public const double FailBelow = 0.97;       // FAIL < 0.97, WARNING sa pagitan
    public const int LatestMaxFiles = 60;
    public const int DayScanMaxFiles = 300;     // pinakamaraming file na tinitingnan para sa isang araw (lahat ng file mula sa napiling petsa pataas)

    // --- Master Repeatability ---
    public const double RangePassMax = 1;       // PASS <= 1
    public const double RangeWarningMax = 3;    // WARNING <= 3, FAIL > 3
    public const double NoPairDifference = 999;
    public const int RangeDefaultDays = 7;
    public const int RangeMaxLines = 150;

    // --- Kulay ng bawat reading ayon sa |actual - master| ---
    public const double GreenMax = 1.5;
    public const double YellowMax = 2.5;
    public const int RoundDigits = 6;

    // --- Compare sliders ---
    public const int CompareLookbackDays = 7;
    public const double WorsenMin = 0.3;

    // --- Barcode checker (Master = eksaktong 15) ---
    public const int BarcodeMin = 15;
    public const int BarcodeMax = 15;
    public const int BarcodeListLimit = 5;

    public const string CsvPattern = "*.csv";
}

public enum DeviationLevel { None = 0, Green = 1, Yellow = 2, Red = 3 }

/// <summary>Error ng Master analysis na may friendly na mensahe (code = kapareho ng JS).</summary>
public class MasterError : Exception
{
    public string Code { get; }

    public MasterError(string code, string? message = null) : base(message ?? TextFor(code))
    {
        Code = code;
    }

    private static string TextFor(string code) => code switch
    {
        "folderMissing"    => "The Data source 1 folder cannot be found. Check Settings.",
        "noPermission"     => "No permission to read the Data source 1 folder.",
        "emptyFolder"      => "There is no CSV file in the Data source 1 folder.",
        "noMasterFile"     => "No Master file found in Data source 1 (a Master CSV has 15 headers).",
        "noRecordToday"    => "No Master record for the selected date yet.",
        "noRegression"     => "R Square cannot be computed (not enough valid Actual / Master pairs).",
        "noFileInRange"    => "No CSV file was modified between the Start date and End date.",
        "noRecordInRange"  => "No Master record found between the Start date and End date.",
        "noRecordInShift"  => "No record in the Morning or Night shift in the selected dates (check the shift times in Settings).",
        "noPreviousRecord" => $"No earlier Master record in the last {MasterConfig.CompareLookbackDays} days before the selected date.",
        "noCurrent"        => "Run Master Correl first before comparing.",
        "fileTooLarge"     => "A CSV file is too large to read (over 50 MB).",
        _                  => "Something went wrong while reading the Master files.",
    };
}
