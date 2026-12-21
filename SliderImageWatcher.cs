using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Fix sheet C18: AUTO CAPTURE ng pangit na slider image. Binabantayan ang bagong Rvs_OscPhs_*.png sa
/// [Data source 2 / 3]\[lot folder]\[slider folder] at sa Rough sub-folder. Kapag walang katugmang base sample, kinokopya ang picture sa
/// endorsement\[petsa-shift]\auto_capture (Saving at Server), kaya lumalabas sa Images sheet at sa Captured images. Basa lang sa Data source.
/// Dagdag na base: [Saving path]\slider_base\*.png. Para i-OFF: gumawa ng [Saving path]\slider_base\OFF.txt.
/// </summary>
public sealed class SliderImageWatcher
{
    private const string Pattern = "Rvs_OscPhs_*.png";
    private const string TitleStart = "BAD SLIDER";
    private const int MaxKeep = 20;

    private readonly DateTime _since = DateTime.Now.AddMinutes(-2);      // ang mga luma ay hindi binabalikan
    private readonly Dictionary<string, DateTime> _done = new(StringComparer.OrdinalIgnoreCase);
    private List<SliderImageCheck.Features> _base = new();
    private DateTime _baseLoaded;
    private int _running;

    /// <summary>Tawagin kada scan; tumatakbo sa background para hindi maantala ang heartbeat.</summary>
    public void Run(AppSettings s)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        Task.Run(() =>
        {
            try { Scan(s); }
            catch (Exception ex) { ErrorTrap.Log("Slider image", ex); }
            finally { Interlocked.Exchange(ref _running, 0); }
        });
    }

    private void Scan(AppSettings s)
    {
        var saving = (s.SavingPath ?? "").Trim();
        var extra = saving.Length > 0 ? Path.Combine(saving, "slider_base") : "";
        if (extra.Length > 0 && File.Exists(Path.Combine(extra, "OFF.txt"))) return;

        var now = DateTime.Now;
        if ((now - _baseLoaded).TotalMinutes >= 1) { _base = LoadBase(extra); _baseLoaded = now; }
        if (_base.Count == 0) return;

        foreach (var old in _done.Where(d => (now - d.Value).TotalHours > 3).Select(d => d.Key).ToList()) _done.Remove(old);

        foreach (var source in new[] { s.DataSource2, s.DataSource3 })
        {
            var root = (source ?? "").Trim();
            if (root.Length == 0 || !Directory.Exists(root)) continue;
            foreach (var lot in Recent(root, now.AddHours(-2)))
                foreach (var slider in Recent(lot.FullName, now.AddMinutes(-15)))
                {
                    Check(s, slider.FullName, slider.Name, "", now);
                    Check(s, Path.Combine(slider.FullName, "Rough"), slider.Name, " ROUGH", now);
                }
        }
    }

    private static List<DirectoryInfo> Recent(string folder, DateTime after)
    {
        try { return new DirectoryInfo(folder).EnumerateDirectories().Where(d => d.LastWriteTime >= after).ToList(); }
        catch { return new(); }
    }

    private void Check(AppSettings s, string folder, string slider, string kind, DateTime now)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var f in new DirectoryInfo(folder).EnumerateFiles(Pattern))
        {
            var written = f.LastWriteTime;
            if (written < _since || (now - written).TotalSeconds < 2 || _done.ContainsKey(f.FullName)) continue;    // < 2 s = sinusulat pa
            try
            {
                var (image, pixels) = Read(f.FullName);
                var features = SliderImageCheck.Measure(pixels, image.PixelWidth, image.PixelHeight);
                if (!_base.Any(b => SliderImageCheck.Matches(features, b)))
                    Save(s, image, pixels, $"{TitleStart}{kind} {slider}", written);
                _done[f.FullName] = now;
            }
            catch (Exception ex) { ErrorTrap.Log("Slider image", ex); }      // uulitin sa susunod na scan
        }
    }

    private static (BitmapSource Image, byte[] Pixels) Read(Stream stream)
    {
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        image.Freeze();
        var pixels = new byte[image.PixelWidth * 4 * image.PixelHeight];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        return (image, pixels);
    }

    private static (BitmapSource Image, byte[] Pixels) Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Read(stream);
    }

    private static List<SliderImageCheck.Features> LoadBase(string extraFolder)
    {
        var list = new List<SliderImageCheck.Features>();
        void Add((BitmapSource Image, byte[] Pixels) r) => list.Add(SliderImageCheck.Measure(r.Pixels, r.Image.PixelWidth, r.Image.PixelHeight));

        var assembly = typeof(SliderImageWatcher).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.Contains(".slider_base.")))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            Add(Read(stream));
        }
        try
        {
            if (extraFolder.Length > 0 && Directory.Exists(extraFolder))
                foreach (var path in Directory.EnumerateFiles(extraFolder, "*.png")) Add(Read(path));
        }
        catch (Exception ex) { ErrorTrap.Log("Slider base", ex); }
        return list;
    }

    /// <summary>Pinalaki (6x, walang blur) ang kuha para makita sa Excel; pangalan ayon sa EndorsementAutoImages.TryParse.</summary>
    private static void Save(AppSettings s, BitmapSource image, byte[] pixels, string title, DateTime at)
    {
        const int k = 6;
        int w = image.PixelWidth, h = image.PixelHeight;
        var big = new byte[w * k * h * k * 4];
        for (int y = 0; y < h * k; y++)
            for (int x = 0; x < w * k; x++)
                Array.Copy(pixels, ((y / k) * w + x / k) * 4, big, (y * w * k + x) * 4, 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w * k, h * k, 96, 96, PixelFormats.Bgra32, null, big, w * k * 4)));
        using var png = new MemoryStream();
        encoder.Save(png);
        var bytes = png.ToArray();

        var pc = SettingsRules.MachineFolderName;
        var shift = EndorsementReport.NameOf(ShiftAssigner.Assign(at, s.Shifts).Key);
        var fileName = $"{at:yyyyMMdd_HHmmss}__{pc}__{title}.png";
        foreach (var root in new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) })
        {
            if (root == null) continue;
            try
            {
                var folder = Path.Combine(root, shift, AutoCapture.Folder);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), bytes);
                // sariling limit: mga BAD SLIDER lang ang binubura
                foreach (var old in new DirectoryInfo(folder).EnumerateFiles("*.png")
                             .Where(f => EndorsementAutoImages.TryParse(f.Name, pc, out var t) && t.StartsWith(TitleStart, StringComparison.Ordinal))
                             .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(MaxKeep).ToList())
                    old.Delete();
            }
            catch (Exception ex) { ErrorTrap.Log("Slider image save", ex); }
        }
    }
}
