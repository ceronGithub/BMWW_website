using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Endorsement > machine tab > Images: ang mga auto-captured picture (AutoCapture.cs) ng machine na ito sa shift na ito.
/// Nasa [Server path]\endorsement\[petsa]-[shift]\auto_capture, at ang pangalan ng file ay [yyyyMMdd_HHmmss]__[PC]__[title].png (luma: isang underscore),
/// kaya ang picture ng isang machine ay nakikilala sa PC name. Walang dependency sa AppSettings (naka-link din sa Dashboard).
/// </summary>
public static class EndorsementAutoImages
{
    public const string FolderName = "auto_capture";     // kapareho ng AutoCapture.Folder
    private const int MaxImages = 24;                    // pinakabago lang; ayaw nating mabigat ang pahina
    private const int ThumbWidth = 900;                  // naka-decode nang maliit; ang buong laki ay lalabas sa click (enlarge)

    /// <summary>Maikling label ng target (key = pangalan ng subfolder ng auto_capture). Blangko ang key = Images sheet (walang label).</summary>
    public static string TargetLabel(string key) => key switch
    {
        "correl" => "Correl",
        "calibration" => "Calibration",
        "repeat" => "Repeatability",
        "mastertrend" => "Master trend",
        "machinetrend" => "Machine trend",
        "lots" => "Lots",
        _ => ""
    };

    private static readonly string[] TargetKeys = { "", "correl", "calibration", "repeat", "mastertrend", "machinetrend", "lots" };

    /// <summary>
    /// Pangalan ng file: bago = [yyyyMMdd_HHmmss]__[PC]__[title].png (dobleng underscore, kaya ang PC "M1" ay hindi na mapagkakamalang "M1_2");
    /// luma = [yyyyMMdd_HHmmss]_[PC]_[title].png (tinatanggap pa rin). Ibinabalik kung sa PC na ito ang file at ang title.
    /// </summary>
    public static bool TryParse(string fileName, string pc, out string title)
    {
        title = "";
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var p = (pc ?? "").Trim();
        if (p.Length == 0 || stem.Length < 17) return false;
        var rest = stem[15..];                                  // pagkatapos ng yyyyMMdd_HHmmss
        var marker = rest.StartsWith("__", StringComparison.Ordinal) ? "__" + p + "__" : "_" + p + "_";
        if (!rest.StartsWith(marker, StringComparison.OrdinalIgnoreCase)) return false;
        title = rest[marker.Length..].Trim();
        return true;
    }

    /// <summary>Ang mga folder ng auto_capture: ang mismong folder (Images sheet) at ang subfolder ng bawat target.</summary>
    private static IEnumerable<(string Key, string Dir)> Dirs(string autoDir)
    {
        foreach (var key in TargetKeys) yield return (key, key.Length == 0 ? autoDir : Path.Combine(autoDir, key));
    }

    /// <param name="endorsementRoot">[Server path]\endorsement</param>
    /// <param name="shiftKey">hal. 2026-12-19|Morning</param>
    /// <param name="pc">PC name ng machine (kapareho ng EndorsementMachine.Pc)</param>
    public static List<EndorsementAutoImage> Load(string? endorsementRoot, string shiftKey, string pc)
    {
        var list = new List<EndorsementAutoImage>();
        if (string.IsNullOrWhiteSpace(endorsementRoot) || string.IsNullOrWhiteSpace(pc)) return list;
        try
        {
            var auto = Path.Combine(endorsementRoot, shiftKey.Replace('|', '-'), FolderName);
            if (!Directory.Exists(auto)) return list;

            // kasama na ang auto_capture\[target]; nasa pangalan ang petsa at oras kaya pinakabago muna sa lahat ng folder
            var files = new List<(FileInfo File, string Key, string Title)>();
            foreach (var (key, dir) in Dirs(auto))
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png"))
                    if (TryParse(f.Name, pc, out var title)) files.Add((f, key, title));
            }

            foreach (var (f, key, title) in files.OrderByDescending(x => x.File.Name, StringComparer.Ordinal).Take(MaxImages))
            {
                var image = Decode(f.FullName);
                if (image == null) continue;
                var label = title.Length == 0 ? Path.GetFileNameWithoutExtension(f.Name) : title;
                var tag = TargetLabel(key);
                list.Add(new EndorsementAutoImage
                {
                    Label = tag.Length > 0 ? "[" + tag + "] " + label : label,
                    Time = TimeOf(f),
                    Path = f.FullName,
                    Source = image
                });
            }
        }
        catch { /* hindi mabasa ang server sa ngayon; walang ipapakita */ }
        return list;
    }

    /// <summary>Bilang at pinakabagong oras ng mga picture ng shift (kasama ang subfolder ng target); nagbabago kapag may nadagdag, para mag-refresh ang Images tab.</summary>
    public static string Signature(string? endorsementRoot, string shiftKey)
    {
        long count = 0, newest = 0;
        try
        {
            if (!string.IsNullOrWhiteSpace(endorsementRoot))
            {
                var dir = Path.Combine(endorsementRoot, shiftKey.Replace('|', '-'), FolderName);
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png", SearchOption.AllDirectories))
                    {
                        count++;
                        if (f.LastWriteTimeUtc.Ticks > newest) newest = f.LastWriteTimeUtc.Ticks;
                    }
            }
        }
        catch { /* hindi mabasa; laktawan */ }
        return "autoimg=" + count + "|" + newest;
    }

    private static ImageSource? Decode(string path)
    {
        try
        {
            byte[] data;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                data = ms.ToArray();
            }
            if (data.Length == 0) return null;
            using var stream = new MemoryStream(data);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = ThumbWidth;
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>Oras ng capture mula sa pangalan ng file; kapag hindi mabasa, ang date modified.</summary>
    private static string TimeOf(FileInfo f)
    {
        var n = f.Name;
        if (n.Length >= 15 && DateTime.TryParseExact(n[..15], "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            return t.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);
        return f.LastWriteTime.ToString("yyyy-MM-dd hh:mm:ss tt", CultureInfo.InvariantCulture);
    }
}
