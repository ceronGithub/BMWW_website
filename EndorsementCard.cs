using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BMWW;

// Ibinukod mula sa EndorsementView.xaml.cs para magamit din ng Dashboard (naka-link sa Dashboard.csproj).
// Walang ibang kailangan kundi System.Windows.Media. Ang EndorsementPage.xaml ay nagba-bind sa mga property dito.

/// <summary>Isang KPI sa itaas ng pahina (Last Master, Last Calibration, Worst Slider, Lots Now).</summary>
public class EndorsementKpi
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "-";
    public string Sub { get; set; } = "";
    public Brush Brush { get; set; } = Brushes.Black;
}

/// <summary>Isang png ng isang parameter (Mean Offset, Stdev, ...) sa Trend o Master trend ng card.</summary>
public class EndorsementMetricImage
{
    public string Label { get; set; } = "";
    public ImageSource? Source { get; set; }
    public string Note { get; set; } = "";
    public bool HasSource => Source != null;
    public bool HasNote => Note.Length > 0;
}

/// <summary>Isang auto-captured picture (Settings > Auto capture) sa Images tab ng machine.</summary>
public class EndorsementAutoImage
{
    public string Label { get; set; } = "";       // title ng window na kinunan
    public string Time { get; set; } = "";
    public string Path { get; set; } = "";        // buong path ng png (Open Path Directory)
    public ImageSource? Source { get; set; }
}

/// <summary>Isang machine card sa Endorsement tab (mga text at larawan na handa nang ipakita).</summary>
public class EndorsementCard
{
    public string FailDetailMaster { get; set; } = "";          // 2+ recipe: aling recipe ang FAIL (para sa ATTENTION)
    public string FailDetailCalibration { get; set; } = "";
    public string MissingCalibration { get; set; } = "";
    public string Title { get; set; } = "";
    public string Key { get; set; } = "";                       // PC|Sender (para manatili ang napiling tab)
    public string ShiftLabel { get; set; } = "";                // hal. "Morning shift  |  2026-12-03"
    public string GeneratedText { get; set; } = "";
    public List<EndorsementKpi> Kpis { get; set; } = new();
    public string StatusText { get; set; } = "NO DATA";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
    public string StatusDetail { get; set; } = "";

    /// <summary>True sa tab (may Open Path Directory); false sa report na PDF / print.</summary>
    public bool ShowActions { get; set; } = true;

    /// <summary>Images tab: mga auto-captured picture ng machine sa shift na ito (pinakabago muna). Sa screen lang; wala sa PDF / print.</summary>
    public List<EndorsementAutoImage> AutoImages { get; set; } = new();
    public bool HasAutoImages => AutoImages.Count > 0;
    public bool NoAutoImages => AutoImages.Count == 0;

    public string MasterText { get; set; } = "";
    public bool HasMasterText => MasterText.Length > 0;
    public string MasterRecord { get; set; } = "";
    public bool HasMasterRecord => MasterRecord.Length > 0;
    public List<MasterLine> MasterLines { get; set; } = new();
    public bool HasMasterLines => MasterLines.Count > 0;
    public bool NoMaster => !HasMasterText && !HasMasterLines && !HasMasterImage && !HasMasterFile;
    public string MasterFile { get; set; } = "";
    public string MasterFileName { get; set; } = "";
    public bool HasMasterFile => MasterFile.Length > 0;
    public bool HasMasterFileUi => ShowActions && HasMasterFile;
    public string MasterImageNote { get; set; } = "";
    public bool HasMasterImageNote => MasterImageNote.Length > 0;
    public ImageSource? MasterImage { get; set; }
    public bool HasMasterImage => MasterImage != null;
    /// <summary>BK585: actual chart (may data points) mula sa MasterLines; bagong element kada basa (hindi puwedeng may dalawang parent). Null kung kulang ang data; larawan ang fallback.</summary>
    public System.Windows.FrameworkElement? MasterChartNative
    {
        get
        {
            try { return CorrelChart.Build("Master Correl", MasterLines.Select(l => (l.Barcode, l.ActualText, l.MasterText, l.Level)), "", "", ""); }
            catch { return null; }
        }
    }
    public bool HasMasterChartNative => MasterChartNative != null;
    /// <summary>Sheet 3 #8: Calibration correl chart (may data points, hindi larawan). Lines galing sa Calibration xlsx ng Dashboard; wala = hindi lalabas.</summary>
    public List<MasterLine> CalibrationLines { get; set; } = new();
    public string CalibrationRecord { get; set; } = "";
    public System.Windows.FrameworkElement? CalibrationChartNative
    {
        get
        {
            try { return CorrelChart.Build("Calibration Correl", CalibrationLines.Select(l => (l.Barcode, l.ActualText, l.MasterText, l.Level)), "", "", ""); }
            catch { return null; }
        }
    }
    public bool HasCalibrationChartNative => CalibrationChartNative != null;
    public bool ImageFallbackVisible => HasMasterImage && !HasMasterChartNative;
    public bool NoMasterImage => MasterImage == null && !HasMasterImageNote && !HasMasterChartNative;
    /// <summary>Actual chart (may data points) ng Trend (latest run) at Master trend ng machine na ito; galing sa Dashboard (xlsx). Bagong element kada basa (hindi puwedeng may dalawang parent). Null = png ang fallback.</summary>
    public Func<System.Windows.FrameworkElement?>? TrendNativeFactory { get; set; }
    public Func<System.Windows.FrameworkElement?>? MasterTrendNativeFactory { get; set; }
    public System.Windows.FrameworkElement? TrendNative { get { try { return TrendNativeFactory?.Invoke(); } catch { return null; } } }
    public System.Windows.FrameworkElement? MasterTrendNative { get { try { return MasterTrendNativeFactory?.Invoke(); } catch { return null; } } }
    public bool HasTrendNative => TrendNativeFactory != null;
    public bool HasMasterTrendNative => MasterTrendNativeFactory != null;
    public string TrendText { get; set; } = "";
    public bool HasTrendText => TrendText.Length > 0;
    public ImageSource? TrendImage { get; set; }
    public bool HasTrendImage => TrendImage != null;
    public string TrendImageCaption { get; set; } = "";
    public ImageSource? TrendLatestImage { get; set; }
    public bool HasTrendLatestImage => TrendLatestImage != null;
    public string TrendLatestCaption { get; set; } = "";
    public string TrendFile { get; set; } = "";
    public string TrendFileName { get; set; } = "";
    public bool HasTrendFile => TrendFile.Length > 0;
    public bool HasTrendFileUi => ShowActions && HasTrendFile;
    // Trend (latest run): Open Path Directory (folder ng trend png), sa screen lang
    public string TrendOpenFile { get; set; } = "";
    public string TrendOpenName { get; set; } = "";
    public bool HasTrendOpenUi => ShowActions && TrendOpenFile.Length > 0;
    public bool NotShowActions => !ShowActions;
    public string TrendImageNote { get; set; } = "";
    public bool HasTrendImageNote => TrendImageNote.Length > 0;
    public string TrendLatestNote { get; set; } = "";
    public bool HasTrendLatestNote => TrendLatestNote.Length > 0;
    // Trend: isang png kada parameter; kapag wala pa ang mga iyon, ang pinagsamang trend_latest.png
    // Layout ng Trend at Master trend: sa screen, 1 png kada row at may scroll bar; sa report (PDF / print, ShowActions = false)
    // walang scroll bar, kaya compact na 2 column para magkasya sa isang A4 na pahina.
    public int MetricColumns => ShowActions ? 1 : 2;
    // Sa screen, buong lapad ang Trend at Master trend (magkahiwalay na row) kaya mas malaki ang mga png; sa report, kapareho ng dati.
    public double MetricMaxHeight => ShowActions ? 700 : double.PositiveInfinity;
    public ScrollBarVisibility MetricScroll => ShowActions ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    // Sa screen: walang limit sa taas, kaya ang bawat Trend chart ay buong lapad (kapareho ng Master trend) at nasa kaliwa. Sa report: kapareho ng dati.
    public double MetricImageMaxHeight => ShowActions ? double.PositiveInfinity : 150;
    public HorizontalAlignment MetricImageAlign => ShowActions ? HorizontalAlignment.Left : HorizontalAlignment.Center;
    /// <summary>Taas ng bawat Master trend png sa screen (naka-zoom in; may horizontal scroll). Sa report: kapareho ng MetricImageMaxHeight.</summary>
    public double MasterTrendImageHeight => ShowActions ? 420 : 150;
    /// <summary>Taas ng Master chart: mas malaki sa screen; sa report, 230 para kasya sa pahina.</summary>
    public double MasterChartMaxHeight => ShowActions ? 380 : 230;

    public List<EndorsementMetricImage> TrendMetrics { get; set; } = new();
    public bool HasTrendMetrics => TrendMetrics.Count > 0;
    public string TrendMetricsCaption { get; set; } = "";
    public bool ShowTrendLatestImage => !HasTrendMetrics && HasTrendLatestImage;
    public bool NoTrendLatest => !HasTrendMetrics && !HasTrendNative && TrendLatestImage == null && !HasTrendLatestNote;
    public string MasterTrendNote { get; set; } = "";
    public bool HasMasterTrendNote => MasterTrendNote.Length > 0;
    // Master trend: isang png kada parameter; kapag wala pa ang mga iyon, ang pinagsamang master_trend.png
    public List<EndorsementMetricImage> MasterTrendMetrics { get; set; } = new();
    public bool HasMasterTrendMetrics => MasterTrendMetrics.Count > 0;
    public string MasterTrendMetricsCaption { get; set; } = "";
    public bool ShowMasterTrendImage => !HasMasterTrendMetrics && HasTrendImage;
    public bool NoMasterTrend => !HasMasterTrendMetrics && !HasMasterTrendNative && TrendImage == null && !HasTrendFile && !HasMasterTrendNote;
    public string LotText { get; set; } = "";
    public bool HasLots { get; set; }
    public bool NoLots => !HasLots;
    public int LotOngoing { get; set; }
    public int LotDone { get; set; }
    public int LotUnknown { get; set; }
    public string LotTags { get; set; } = "";
    public bool HasLotTags => LotTags.Length > 0;
    public string LotSummary { get; set; } = "";
    public string LotNow { get; set; } = "";
    public bool HasLotNow => LotNow.Length > 0;
    public string LotUpdated { get; set; } = "";
    public List<LotLine> LotLines { get; set; } = new();
    public bool HasLotLines => LotLines.Count > 0;
    public string LotMore { get; set; } = "";
    public bool HasLotMore => LotMore.Length > 0;

    // Master / Calibration Repeatability (summary, table kada slider at chart)
    public RepeatBlock MasterRep { get; set; } = new() { Title = "MASTER REPEATABILITY", NoDataText = "No Master Repeatability yet." };
    public RepeatBlock CalRep { get; set; } = new() { Title = "CALIBRATION REPEATABILITY", NoDataText = "No Calibration Repeatability yet." };

    // Sa screen: may scroll (pahalang / patayo) kaya buo ang text at walang putol; sa report (PDF / print) kasya sa pahina, kapareho ng dati.
    /// <summary>Pinakamaliit na lapad ng malalaking table sa screen (lumalabas ang pahalang na scroll kapag mas makitid ang window).</summary>
    public double TableMinWidth => ShowActions ? 900 : 0;
    /// <summary>Pinakamaliit na lapad ng table na nasa kalahating pahina (Master reading, Repeatability).</summary>
    public double HalfTableMinWidth => ShowActions ? 460 : 0;
    /// <summary>Taas ng lot table sa screen bago mag-scroll (lahat ng lot ay nasa loob). Sa report: walang limit.</summary>
    public double LotMaxHeight => ShowActions ? 460 : double.PositiveInfinity;
}

/// <summary>Isang linya ng summary ng Repeatability (Status, Repeatability %, Avg diff, ...).</summary>
public class RepeatLine
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
    public Brush Brush { get; set; } = Brushes.Black;
}

/// <summary>Isang slider sa table ng Repeatability.</summary>
public class RepeatRow
{
    public string Barcode { get; set; } = "";
    public string Master { get; set; } = "-";
    public string Last { get; set; } = "-";
    public string ActualAvg { get; set; } = "-";
    public string AvgDiff { get; set; } = "-";
    public string MaxDiff { get; set; } = "-";
}

/// <summary>Master Repeatability o Calibration Repeatability ng isang machine (handa nang ipakita).</summary>
public class RepeatBlock
{
    public string Title { get; set; } = "";
    public string NoDataText { get; set; } = "No data";
    public bool HasData { get; set; }
    public bool NoData => !HasData;
    public string Note { get; set; } = "";
    public List<RepeatLine> Lines { get; set; } = new();
    public bool HasLines => Lines.Count > 0;
    public string LastHead { get; set; } = "LAST";
    public List<RepeatRow> Rows { get; set; } = new();
    public bool HasRows => Rows.Count > 0;
    public ImageSource? Image { get; set; }
    public bool HasImage => Image != null;
    public string ImageNote { get; set; } = "";
    public bool HasImageNote => ImageNote.Length > 0;
}

/// <summary>Isang linya sa lot table ng footer (parehong column ng Lot Tracking tab).</summary>
public class LotLine
{
    public string Barcode { get; set; } = "";
    public string Wafer { get; set; } = "";
    public string Rowbar { get; set; } = "";
    public string Block { get; set; } = "";
    public string BarType { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public string Status { get; set; } = "";
    public string Tag { get; set; } = "";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
}

/// <summary>Isang linya sa Master table ng card (may kulay ang Level).</summary>
public class MasterLine
{
    public string Barcode { get; set; } = "";
    public string ActualText { get; set; } = "";
    public string MasterText { get; set; } = "";
    public string DiffText { get; set; } = "";
    public string Level { get; set; } = "";
    public Brush LevelBack { get; set; } = Brushes.Transparent;
    public Brush LevelFore { get; set; } = Brushes.Gray;
}
