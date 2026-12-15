using System.IO;
using System.Text.Json;

namespace BMWW;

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
    /// <summary>true = may bukas na window (Settings > Alarm) na naghihintay ng user input; ito ang ALARM sa Lot tracking ng Dashboard.</summary>
    public bool UserInput { get; set; }
    /// <summary>Title ng window na nakita (para sa tooltip / log); blangko kung wala.</summary>
    public string AlarmWindow { get; set; } = "";
    /// <summary>S6-06: naka-enable ang Stop button ng Production Mode (tumatakbo na ang machine, kahit wala pang CSV).</summary>
    public bool Running { get; set; }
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
        MeasureKind.MasterOrCalibration => "Master or Calibration",
        _ => "",
    };

    public static void Save(AppSettings s, MeasureKind kind, DateTime since, string alarmWindow = "", bool running = false)
    {
        var d = new OngoingData
        {
            Machine = SettingsRules.MachineFolderName,
            Sender = s.SenderName ?? "",
            Kind = KindText(kind),
            Since = since,
            UpdatedAt = DateTime.Now,
            UserInput = !string.IsNullOrEmpty(alarmWindow),
            AlarmWindow = alarmWindow ?? "",
            Running = running,
        };
        Mirror.Write(s, MachineStatusStore.Folder, FileName, JsonSerializer.Serialize(d, Opt));
    }
}

/// <summary>Anong klase ng measurement ang kasalukuyang tumatakbo (ayon sa Data sources).</summary>
public enum MeasureKind { None, Master, Calibration, MasterUnit, Lot, MasterOrCalibration }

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

    /// <summary>
    /// Sheet 3 (CT356, FD405): Master / Calibration / Master Unit ay isinusulat ng machine nang paunti-unti at may puwang sa pagitan ng sulat
    /// na mas mahaba sa 20 segundo, kaya dating nawawala ang indication habang tumatakbo pa. Para sa mga ito, ongoing pa hangga't may sulat sa loob nito.
    /// (Ang Lot ay nananatili sa ActiveSeconds.)
    /// </summary>
    public const int MeasureHoldSeconds = 75;

    /// <summary>Master na kumpleto na ang 15 reading: tapos na kapag tahimik na ang file nang ganito katagal (segundo).</summary>
    public const int MasterQuietSeconds = 8;

    /// <summary>Master / Calibration / Master Unit / Lot ay nagla-lock ng tab at ng X button.</summary>
    public static bool Locks(MeasureKind k) =>
        k == MeasureKind.Master || k == MeasureKind.Calibration || k == MeasureKind.MasterUnit || k == MeasureKind.Lot || k == MeasureKind.MasterOrCalibration;

    public static MeasureKind Detect(AppSettings s)
    {
        var best = MeasureKind.None;
        var bestTime = DateTime.MinValue;

        var f1 = NewestActiveCsv((s.DataSource1 ?? "").Trim(), MeasureHoldSeconds);
        if (f1 != null)
        {
            var kind1 = ClassifyFile(f1.FullName);
            bool quiet = (DateTime.UtcNow - f1.LastWriteTimeUtc).TotalSeconds >= MasterQuietSeconds;
            // kumpleto na ang 15 reading ng Master at huminto na ang sulat = tapos na (hindi na hihintayin ang buong MeasureHoldSeconds)
            bool finished = kind1 == MeasureKind.Master && quiet && LastRowComplete(f1.FullName);
            if (!finished)
            {
                best = kind1;
                bestTime = f1.LastWriteTimeUtc;
            }
        }

        else
        {
            // BH7: may bagong folder sa Data source 1 = ongoing na (Master o Calibration pa lang ang hindi alam);
            // kapag may 2nd CSV na sa loob, binubuksan ang unang CSV na may _TIME at binibilang ang slider (15 = Master, 27 pataas = Calibration)
            var folderKind = FolderKind((s.DataSource1 ?? "").Trim(), MeasureHoldSeconds, out var folderStamp);
            if (folderKind != null) { best = folderKind.Value; bestTime = folderStamp; }
        }

        var f4 = NewestActiveCsv((s.DataSource4 ?? "").Trim(), MeasureHoldSeconds);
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

    /// <summary>BH7: pinakabagong folder (isang level) sa loob ng Data source na may sulat sa loob ng <paramref name="seconds"/>; null kung wala.</summary>
    private static MeasureKind? FolderKind(string folder, int seconds, out DateTime stampUtc)
    {
        stampUtc = DateTime.MinValue;
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
            var limit = DateTime.UtcNow.AddSeconds(-seconds);
            DirectoryInfo? best = null;
            foreach (var d in new DirectoryInfo(folder).EnumerateDirectories())
                if (d.LastWriteTimeUtc >= limit && (best == null || d.LastWriteTimeUtc > best.LastWriteTimeUtc)) best = d;
            if (best == null) return null;
            var csvs = best.EnumerateFiles("*.csv").OrderBy(f => f.CreationTimeUtc).ToList();
            stampUtc = best.LastWriteTimeUtc;
            foreach (var f in csvs) if (f.LastWriteTimeUtc > stampUtc) stampUtc = f.LastWriteTimeUtc;
            if (csvs.Count < 2) return MeasureKind.MasterOrCalibration;
            var first = csvs.FirstOrDefault(f => f.Name.Contains("_time", StringComparison.OrdinalIgnoreCase)) ?? csvs[0];
            return ClassifyFile(first.FullName);
        }
        catch { return null; }
    }

    private static FileInfo? NewestActiveCsv(string folder, int seconds = ActiveSeconds)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
            var limit = DateTime.UtcNow.AddSeconds(-seconds);
            FileInfo? best = null;
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.csv"))
                if (f.LastWriteTimeUtc >= limit && (best == null || f.LastWriteTimeUtc > best.LastWriteTimeUtc))
                    best = f;
            return best;
        }
        catch { return null; }
    }

    /// <summary>
    /// Master: kumpleto na ba ang huling row ng data (lahat ng 15 Actual reading ay may numero)? Ang dulo lang ng file ang binabasa (magaan kahit malaki ang file).
    /// ASSUMPTION: habang tumatakbo pa ang Master, may blangko pa ang mga reading na hindi pa nasusukat; kung hindi ito totoo sa machine, ang
    /// MeasureHoldSeconds pa rin ang magtatapos ng ongoing (mas mabagal lang).
    /// </summary>
    private static bool LastRowComplete(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int take = (int)Math.Min(fs.Length, 65536);
            if (take <= 0) return false;
            fs.Seek(-take, SeekOrigin.End);
            var buf = new byte[take];
            int n = 0, got;
            while (n < take && (got = fs.Read(buf, n, take - n)) > 0) n += got;
            var lines = System.Text.Encoding.UTF8.GetString(buf, 0, n).Split('\n');
            string? last = null;
            for (int i = lines.Length - 1; i >= 0; i--)
                if (lines[i].Trim().Length > 0) { last = lines[i].TrimEnd('\r'); break; }
            if (last == null) return false;
            var cols = last.Split(',');
            int count = 0;
            for (int i = 0; i < MasterConfig.PointCount; i++)
            {
                int c = MasterConfig.ActualStartColumn + i;
                if (c < cols.Length && double.TryParse(cols[c].Trim().Trim('"'), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out _)) count++;
            }
            return count == MasterConfig.PointCount;
        }
        catch { return false; }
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
    /// Ang Master at Calibration ay parehong "Calibration Status List" (parehong title sa unang linya), kaya ang bilang ng barcode
    /// sa header ang batayan: 15 = Master, 27 hanggang 30 = Calibration. Isinusulat nang paunti-unti ang header, kaya habang tumatakbo pa:
    ///   mas marami sa 15 = Calibration na (hindi na puwedeng Master, kahit hindi pa umaabot sa 27);
    ///   eksaktong 15 = Master;
    ///   mas kaunti sa 15 = hindi pa alam (MasterOrCalibration: parehong tab ay naka-lock hanggang malaman).
    /// Hindi "Calibration Status List" o hindi mabasa = Master (gaya ng dati).
    /// </summary>
    private static MeasureKind ClassifyFile(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, true);
            var buf = new char[65536];                      // sapat para sa unang mga linya (title, group, barcode header)
            int n = 0, got;
            while (n < buf.Length && (got = sr.Read(buf, n, buf.Length - n)) > 0) n += got;
            var rows = MasterCsv.Parse(new string(buf, 0, n));
            if (!CalibrationAnalysis.IsCalibrationFile(rows)) return MeasureKind.Master;
            int count = CalibrationAnalysis.HeaderBarcodeCount(rows);
            if (count > MasterConfig.PointCount) return MeasureKind.Calibration;
            return count == MasterConfig.PointCount ? MeasureKind.Master : MeasureKind.MasterOrCalibration;
        }
        catch { return MeasureKind.Master; }
    }
}
