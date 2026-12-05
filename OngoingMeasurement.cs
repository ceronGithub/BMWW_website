using System.IO;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Isinusulat ang [Saving][Server]\machine_status\ongoing.json para makita ng Dashboard kung ano ang ongoing.
/// Kinukumpirma ng UpdatedAt (heartbeat habang ongoing); kapag matagal na itong hindi na-update, hindi ito pinaniniwalaan ng Dashboard.
/// </summary>
public class OngoingData
{
    public string Machine { get; set; } = "";
    public string Sender { get; set; } = "";
    /// <summary>"" = wala; "Master", "Calibration", "Master Unit" o "Lot".</summary>
    public string Kind { get; set; } = "";
    public DateTime Since { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public static class OngoingStore
{
    public const string FileName = "ongoing.json";
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static string KindText(MeasureKind k) => k switch
    {
        MeasureKind.Master => "Master",
        MeasureKind.Calibration => "Calibration",
        MeasureKind.MasterUnit => "Master Unit",
        MeasureKind.Lot => "Lot",
        _ => "",
    };

    public static void Save(AppSettings s, MeasureKind kind, DateTime since)
    {
        var d = new OngoingData
        {
            Machine = SettingsRules.MachineFolderName,
            Sender = s.SenderName ?? "",
            Kind = KindText(kind),
            Since = since,
            UpdatedAt = DateTime.Now,
        };
        Mirror.Write(s, MachineStatusStore.Folder, FileName, JsonSerializer.Serialize(d, Opt));
    }
}

/// <summary>Anong klase ng measurement ang kasalukuyang tumatakbo (ayon sa Data sources).</summary>
public enum MeasureKind { None, Master, Calibration, MasterUnit, Lot }

/// <summary>
/// ONGOING MEASUREMENT: may CSV (o folder ng lot) na kasusulat pa lang ng machine, ibig sabihin tumatakbo pa ang measurement.
///   Data source 1 -> Master o Calibration (tinitingnan ang title sa unang linya ng file)
///   Data source 4 -> Master Unit
///   Data source 2 / 3 -> Lot (indication lang)
/// Walang binabago sa mga file; binabasa lang (FileShare.ReadWrite).
/// </summary>
public static class OngoingProbe
{
    /// <summary>Kung ang huling sulat sa file ay mas bago pa dito (segundo), ongoing pa. Mas matagal na = tapos na.</summary>
    public const int ActiveSeconds = 20;

    /// <summary>Master / Calibration / Master Unit / Lot ay nagla-lock ng tab at ng X button.</summary>
    public static bool Locks(MeasureKind k) =>
        k == MeasureKind.Master || k == MeasureKind.Calibration || k == MeasureKind.MasterUnit || k == MeasureKind.Lot;

    public static MeasureKind Detect(AppSettings s)
    {
        var best = MeasureKind.None;
        var bestTime = DateTime.MinValue;

        var f1 = NewestActiveCsv((s.DataSource1 ?? "").Trim());
        if (f1 != null)
        {
            best = LooksLikeCalibration(f1.FullName) ? MeasureKind.Calibration : MeasureKind.Master;
            bestTime = f1.LastWriteTimeUtc;
        }

        var f4 = NewestActiveCsv((s.DataSource4 ?? "").Trim());
        if (f4 != null && f4.LastWriteTimeUtc > bestTime)
        {
            best = MeasureKind.MasterUnit;
            bestTime = f4.LastWriteTimeUtc;
        }

        if (best == MeasureKind.None &&
            (HasActiveLot((s.DataSource2 ?? "").Trim()) || HasActiveLot((s.DataSource3 ?? "").Trim())))
            best = MeasureKind.Lot;

        return best;
    }

    private static FileInfo? NewestActiveCsv(string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
            var limit = DateTime.UtcNow.AddSeconds(-ActiveSeconds);
            FileInfo? best = null;
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.csv"))
                if (f.LastWriteTimeUtc >= limit && (best == null || f.LastWriteTimeUtc > best.LastWriteTimeUtc))
                    best = f;
            return best;
        }
        catch { return null; }
    }

    private static bool HasActiveLot(string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return false;
            // Sheet 3 (AF66, AF119, AF172, E715): dating nagiging "Lot ongoing" kahit ang LastWriteTime lang ng isang FOLDER ang nagbago
            // (nagbabago ito sa kahit anong kopya / paglikha / antivirus), at kahit anong CSV (pati _Time file). Ngayon: DATA csv lang
            // (hindi _Time) na talagang isinulat sa loob ng ActiveSeconds, sa folder mismo o sa loob ng folder ng lot.
            var limit = DateTime.UtcNow.AddSeconds(-ActiveSeconds);
            var di = new DirectoryInfo(folder);
            if (di.EnumerateFiles("*.csv").Any(f => IsRecentData(f, limit))) return true;
            foreach (var d in di.EnumerateDirectories())
            {
                if (d.LastWriteTimeUtc < limit) continue;          // pang-filter lang: hindi sapat na ebidensya mag-isa
                if (d.EnumerateFiles("*.csv").Any(f => IsRecentData(f, limit))) return true;
            }
            return false;
        }
        catch { return false; }
    }

    private static bool IsRecentData(FileInfo f, DateTime limitUtc) =>
        f.LastWriteTimeUtc >= limitUtc && !Path.GetFileNameWithoutExtension(f.Name).EndsWith("_Time", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Ang Master at Calibration ay parehong "Calibration Status List" (parehong title sa unang linya),
    /// kaya ang bilang ng barcode sa header ang batayan: 15 = Master, iba (27 hanggang 30) = Calibration.
    /// </summary>
    private static bool LooksLikeCalibration(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, true);
            var buf = new char[65536];                      // sapat para sa unang mga linya (title, group, barcode header)
            int n = 0, got;
            while (n < buf.Length && (got = sr.Read(buf, n, buf.Length - n)) > 0) n += got;
            var rows = MasterCsv.Parse(new string(buf, 0, n));
            if (!CalibrationAnalysis.IsCalibrationFile(rows)) return false;
            int count = CalibrationAnalysis.HeaderBarcodeCount(rows);
            // Sheet 3 (A416): ang Master na kasusulat pa lang ay kulang pa ang barcode sa header, kaya dating napagkakamalang Calibration.
            // Calibration lang kapag umabot na sa minimum ng Calibration (27); mas kaunti doon = Master.
            return count >= CalibrationConfig.BarcodeMin;
        }
        catch { return false; }
    }
}
