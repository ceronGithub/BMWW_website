using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Endorsement > machine tab > Images: ang mga auto-captured picture (AutoCapture.cs) ng machine na ito sa shift na ito.
/// Nasa [Server path]\endorsement\[petsa]-[shift]\auto_capture, at ang pangalan ng file ay [yyyyMMdd_HHmmss]_[PC]_[title].png,
/// kaya ang picture ng isang machine ay nakikilala sa PC name. Walang dependency sa AppSettings (naka-link din sa Dashboard).
/// </summary>
public static class EndorsementAutoImages
{
    public const string FolderName = "auto_capture";     // kapareho ng AutoCapture.Folder
    private const int MaxImages = 24;                    // pinakabago lang; ayaw nating mabigat ang pahina
    private const int ThumbWidth = 900;                  // naka-decode nang maliit; ang buong laki ay lalabas sa click (enlarge)

    /// <param name="endorsementRoot">[Server path]\endorsement</param>
    /// <param name="shiftKey">hal. 2026-12-19|Morning</param>
    /// <param name="pc">PC name ng machine (kapareho ng EndorsementMachine.Pc)</param>
    public static List<EndorsementAutoImage> Load(string? endorsementRoot, string shiftKey, string pc)
    {
        var list = new List<EndorsementAutoImage>();
        if (string.IsNullOrWhiteSpace(endorsementRoot) || string.IsNullOrWhiteSpace(pc)) return list;
        try
        {
            var dir = Path.Combine(endorsementRoot, shiftKey.Replace('|', '-'), FolderName);
            if (!Directory.Exists(dir)) return list;

            var marker = "_" + pc.Trim() + "_";
            var files = new DirectoryInfo(dir).EnumerateFiles("*.png")
                .Where(f => f.Name.Contains(marker, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)        // nasa pangalan ang petsa at oras: pinakabago muna
                .Take(MaxImages).ToList();

            foreach (var f in files)
            {
                var image = Decode(f.FullName);
                if (image == null) continue;
                list.Add(new EndorsementAutoImage
                {
                    Label = TitleOf(f.Name, marker),
                    Time = TimeOf(f),
                    Path = f.FullName,
                    Source = image
                });
            }
        }
        catch { /* hindi mabasa ang server sa ngayon; walang ipapakita */ }
        return list;
    }

    /// <summary>Bilang at pinakabagong oras ng mga picture ng shift; nagbabago kapag may nadagdag, para mag-refresh ang Images tab.</summary>
    public static string Signature(string? endorsementRoot, string shiftKey)
    {
        long count = 0, newest = 0;
        try
        {
            if (!string.IsNullOrWhiteSpace(endorsementRoot))
            {
                var dir = Path.Combine(endorsementRoot, shiftKey.Replace('|', '-'), FolderName);
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png"))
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

    /// <summary>"20261219_083012_PC01_Move Adjust (Rowbar).png" -> "Move Adjust (Rowbar)".</summary>
    private static string TitleOf(string fileName, string marker)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        int i = name.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        var title = i >= 0 ? name[(i + marker.Length)..] : name;
        return title.Length == 0 ? name : title;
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
