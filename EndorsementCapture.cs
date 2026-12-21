using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Dialog ng chart (EndorsementPage.ShowChartDialog) > "Add to Endorsement Excel > Images": ang picture na nakabukas ay sine-save
/// bilang png sa [Saving / Server path]\endorsement\[petsa]-[shift]\capturing\ (shift ng oras ng pag-add, kapareho ng auto_capture),
/// at ang EndorsementXlsx ay nilalagay ang lahat ng picture ng shift sa sheet "Images".
/// Pangalan ng file: [yyyyMMdd_HHmmss]_[pamagat ng chart].png. Walang binabago sa Data sources.
/// </summary>
public static class EndorsementCapture
{
    public const string Folder = "capturing";
    public const string SheetName = "Images";
    private const string Stamp = "yyyyMMdd_HHmmss";

    /// <summary>
    /// Saan puwedeng idagdag ang picture. Key blangko = sheet "Images" (capturing\ mismo, kapareho ng dati);
    /// ang iba ay section ng Summary sheet, at ang picture ay nasa subfolder na ipinangalan sa key (capturing\[key]\).
    /// </summary>
    public static readonly IReadOnlyList<(string Key, string Label)> Targets = new (string Key, string Label)[]
    {
        ("", "Images sheet"),
        ("correl", "Summary > MASTER CORREL"),
        ("calibration", "Summary > CALIBRATION CORREL"),
        ("repeat", "Summary > MASTER & CALIBRATION REPEATABILITY"),
        ("mastertrend", "Summary > MASTER TREND"),
        ("machinetrend", "Summary > MACHINE TREND"),
        ("lots", "Summary > COMBINE LOT MEASUREMENT"),
    };

    /// <summary>I-save ang picture sa Saving at sa Server path. Hindi nagta-throw: ang resulta ang may mensahe.</summary>
    public static (bool Ok, string Message) Add(AppSettings s, string title, ImageSource source, string target = "")
    {
        try
        {
            if (source is not BitmapSource bmp) return (false, "This picture cannot be captured.");
            var roots = new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) }.Where(r => r != null).Select(r => r!).ToList();
            if (roots.Count == 0) return (false, "Set the Saving path or the Server path in Settings first.");

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var png = new MemoryStream();
            encoder.Save(png);

            var now = DateTime.Now;
            var safe = string.Concat((title ?? "").Split(Path.GetInvalidFileNameChars())).Trim();
            if (safe.Length == 0) safe = "Chart";
            if (safe.Length > 60) safe = safe[..60];
            var shiftFolder = EndorsementReport.NameOf(ShiftAssigner.Assign(now, s.Shifts).Key);
            var fileName = $"{now.ToString(Stamp, CultureInfo.InvariantCulture)}_{safe}.png";

            int saved = 0;
            var errors = new List<string>();
            foreach (var root in roots)
            {
                try
                {
                    var dir = Path.Combine(root, shiftFolder, Folder);
                    if (target.Length > 0) dir = Path.Combine(dir, target);
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, fileName), png.ToArray());
                    saved++;
                }
                catch (Exception ex) { errors.Add(root + ": " + ex.Message); }
            }
            if (saved == 0) return (false, "Cannot save: " + string.Join(" | ", errors));
            return (true, "Added to " + (Targets.FirstOrDefault(t => t.Key == target).Label ?? "Images sheet") + (errors.Count > 0 ? "   (" + string.Join(" | ", errors) + ")" : ""));
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement capturing add", ex);
            return (false, "Cannot save: " + ex.Message);
        }
    }

    /// <summary>Lahat ng picture ng shift, ayon sa oras ng pag-add (Saving path muna; kapag iisa ang pangalan, isa lang).</summary>
    public static List<(string Title, DateTime Time, byte[] Data)> Read(AppSettings s, string shiftKey, string target = "")
    {
        var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir0 in Dirs(s, shiftKey))
        {
            try
            {
                var dir = target.Length > 0 ? Path.Combine(dir0, target) : dir0;
                if (!Directory.Exists(dir)) continue;
                foreach (var f in Directory.EnumerateFiles(dir, "*.png"))
                    files.TryAdd(Path.GetFileName(f), f);
            }
            catch { /* hindi mabasa ang folder na ito; laktawan */ }
        }

        var list = new List<(string Title, DateTime Time, byte[] Data)>();
        foreach (var (name, path) in files)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                var stem = Path.GetFileNameWithoutExtension(name);
                DateTime time;
                string title;
                if (stem.Length > Stamp.Length
                    && DateTime.TryParseExact(stem[..Stamp.Length], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                    title = stem[(Stamp.Length + 1)..].Trim();
                else { time = File.GetLastWriteTime(path); title = stem; }
                list.Add((title.Length > 0 ? title : "Chart", time, bytes));
            }
            catch (Exception ex) { ErrorTrap.Log("Endorsement capturing read", ex); }
        }
        return list;
    }

    /// <summary>Bilang, laki at pinakabagong oras ng mga picture ng shift; nagbabago kapag may nadagdag, para ma-update ang Excel.</summary>
    public static string Signature(AppSettings s, string shiftKey)
    {
        var sb = new StringBuilder();
        foreach (var dir in Dirs(s, shiftKey))
        {
            long count = 0, bytes = 0, newest = 0;
            try
            {
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png", SearchOption.AllDirectories))
                    {
                        count++; bytes += f.Length;
                        if (f.LastWriteTimeUtc.Ticks > newest) newest = f.LastWriteTimeUtc.Ticks;
                    }
            }
            catch { /* hindi mabasa; laktawan */ }
            sb.Append("capturing=").Append(count).Append('|').Append(bytes).Append('|').Append(newest).Append(';');
        }
        // auto_capture (Images sheet ng Excel): bilang, laki at pinakabagong oras, para ma-update ang Excel kapag may bagong auto image
        var name = EndorsementReport.NameOf(shiftKey);
        foreach (var root in new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) })
        {
            if (root == null) continue;
            long count = 0, bytes = 0, newest = 0;
            try
            {
                var dir = Path.Combine(root, name, EndorsementAutoImages.FolderName);
                if (Directory.Exists(dir))
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png", SearchOption.AllDirectories))      // kasama ang auto_capture\[target]
                    {
                        count++; bytes += f.Length;
                        if (f.LastWriteTimeUtc.Ticks > newest) newest = f.LastWriteTimeUtc.Ticks;
                    }
            }
            catch { /* hindi mabasa; laktawan */ }
            sb.Append("auto=").Append(count).Append('|').Append(bytes).Append('|').Append(newest).Append(';');
        }
        return sb.ToString();
    }

    private static IEnumerable<string> Dirs(AppSettings s, string shiftKey)
    {
        var name = EndorsementReport.NameOf(shiftKey);
        foreach (var root in new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) })
            if (root != null) yield return Path.Combine(root, name, Folder);
    }
}
