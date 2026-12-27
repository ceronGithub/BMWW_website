using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Sheet 5: AUTO CAPTURE. Window na ang title ay nasa Settings > Auto capture (blangko = OFF) ay kinukunan ng picture nang isang beses
/// sa bawat pagbukas (ayon sa rule: title + target, tingnan ang AutoCaptureRules.cs), at sine-save sa loob ng endorsement shift folder: [Saving / Server path]\endorsement\[petsa]-[shift]\auto_capture (ang shift ng oras ng capture). Walang pinipindot o binabago sa window.
/// </summary>
public sealed class AutoCapture
{
    public const string Folder = "auto_capture";
    private const int DelaySeconds = 1;         // unang kuha: hintaying matapos i-drawing ang window (bago pa ang Auto continue na 3 segundo)
    private const int SecondShotSeconds = 4;    // ikalawang kuha: pumapalit sa una (parehong pangalan ng file) kapag hindi blangko; kapag blangko, nananatili ang una
    private const int MaxTries = 6;
    private const int MaxKeep = 20;             // pinakabagong kuha kada machine kada target kada shift; ang mas luma ay binubura

    private readonly Dictionary<IntPtr, (DateTime First, int Tries, int Shots)> _seen = new();

    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr dc, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    private const uint PrintFullContent = 2;

    private const int MeasuredHoldMinutes = 5;   // ang result window ay puwedeng lumabas pagkatapos ng sukat
    private string _measured = "";
    private DateTime _measuredAt;
    private readonly Dictionary<IntPtr, string> _kindOf = new();     // ano ang sinusukat noong lumabas ang window

    /// <summary>Tawagin kada scan (2 segundo).</summary>
    public void Run(AppSettings s, MeasureKind ongoing = MeasureKind.None)
    {
        if (ongoing != MeasureKind.None) { _measured = ongoing.ToString(); _measuredAt = DateTime.Now; }
        var recent = (DateTime.Now - _measuredAt).TotalMinutes < MeasuredHoldMinutes ? _measured : "";
        var rules = AutoCaptureRule.Parse(s.AutoCaptureWindows);
        var open = rules.Count == 0 ? new List<(IntPtr Window, string Title)>() : Find(rules.Select(r => r.Title).ToList());
        foreach (var gone in _seen.Keys.Where(k => !open.Any(w => w.Window == k)).ToList()) _seen.Remove(gone);
        foreach (var gone in _kindOf.Keys.Where(k => !open.Any(w => w.Window == k)).ToList()) _kindOf.Remove(gone);

        var now = DateTime.Now;
        foreach (var (window, title) in open)
        {
            if (!_kindOf.TryGetValue(window, out var kind) || kind.Length == 0) _kindOf[window] = kind = recent;
            if (!_seen.TryGetValue(window, out var st)) { _seen[window] = (now, 0, 0); continue; }
            if (st.Shots >= 2 || st.Tries >= MaxTries || IsIconic(window)) continue;
            if ((now - st.First).TotalSeconds < (st.Shots == 0 ? DelaySeconds : SecondShotSeconds)) continue;
            // kung tumugma sa dalawang rule: isang kuha, nakalagay sa bawat target (iisang target = isang beses lang)
            var targets = rules.Where(r => AutoCaptureRule.Matches(r, title) && r.Allows(kind)).Select(r => r.Target).Distinct().ToList();
            if (targets.Count == 0) continue;                 // hindi ito ang sukat na naka-set sa rule
            _seen[window] = (st.First, st.Tries + 1, st.Shots);
            bool saved = Save(window, title, s, st.First, targets);       // iisang pangalan kahit umulit o ikalawang kuha
            _seen[window] = (st.First, st.Tries + 1, saved ? st.Shots + 1 : st.Shots);
        }
    }

    /// <summary>
    /// Button na "Test rule": may bukas bang window na tumutugma sa title, saan mapupunta ang kuha, at totoong kuha (preview, hindi sine-save)
    /// para makita kung gumagana ang pagkuha sa window na iyon (hindi itim o blangko).
    /// </summary>
    public static string Test(string title, string target, out BitmapSource? preview)
    {
        preview = null;
        title = (title ?? "").Trim();
        if (title.Length == 0) return "Type the window title first.";
        var open = Find(new List<string> { title });
        var where = Describe(target);
        if (open.Count == 0)
            return "No open window matches \"" + title + "\" right now. When one opens, the picture goes to: " + where + ".";

        var sb = new StringBuilder();
        sb.AppendLine(open.Count == 1 ? "1 open window matches:" : open.Count + " open windows match (the first is captured below):");
        foreach (var (_, wt) in open.Take(8)) sb.AppendLine("  - " + wt);
        sb.AppendLine("The picture goes to: " + where + ".");
        try
        {
            if (IsIconic(open[0].Window)) sb.Append("The window is minimized, so it cannot be captured now. Restore it and test again.");
            else
            {
                preview = Grab(open[0].Window, open[0].Title);
                sb.Append(IsBlank(preview)
                    ? "WARNING: the picture is blank or black. This window may not be capturable (PrintWindow)."
                    : "The preview below is what BMWW will save.");
            }
        }
        catch (Exception ex) { sb.Append("Capture failed: " + ex.Message); }
        return sb.ToString();
    }

    public static string Describe(string target)
    {
        var key = AutoCaptureRule.NormalizeTarget(target);
        foreach (var (k, label) in EndorsementCapture.Targets) if (k == key) return label + " (of the machine that took it)";
        return "Images sheet";
    }

    private static List<(IntPtr Window, string Title)> Find(List<string> keys)
    {
        var list = new List<(IntPtr, string)>();
        uint self = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == self) return true;
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.Length > 0 && keys.Any(k => title.Contains(k, StringComparison.OrdinalIgnoreCase))) list.Add((h, title));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>Kumuha ng picture ng window (kahit natatakpan ng ibang window). Nagta-throw kapag pumalya.</summary>
    private static BitmapSource Grab(IntPtr window, string title)
    {
        if (!GetWindowRect(window, out var r)) throw new IOException("Window size not available: " + title);
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        if (width <= 0 || height <= 0) throw new IOException("Window has no size: " + title);

        IntPtr screen = GetDC(IntPtr.Zero), memory = IntPtr.Zero, bitmap = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, width, height);
            var old = SelectObject(memory, bitmap);
            bool ok = PrintWindow(window, memory, PrintFullContent);
            SelectObject(memory, old);
            if (!ok) throw new IOException("Capture failed: " + title);
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Isang kulay lang ang buong picture (itim o puti = hindi nakuha ang laman ng window).</summary>
    private static bool IsBlank(BitmapSource image)
    {
        try
        {
            if (image.Format.BitsPerPixel != 32) return false;
            int stride = image.PixelWidth * 4;
            var px = new byte[stride * image.PixelHeight];
            image.CopyPixels(px, stride, 0);
            for (int i = 4; i + 2 < px.Length; i += 4 * 61)
                if (px[i] != px[0] || px[i + 1] != px[1] || px[i + 2] != px[2]) return false;
            return true;
        }
        catch { return false; }
    }

    /// <summary>I-save ang kuha. Ibinabalik false kapag blangko (hindi sine-save, para hindi mapalitan ng itim ang magandang kuha).</summary>
    private static bool Save(IntPtr window, string title, AppSettings s, DateTime at, List<string> targets)
    {
        var image = Grab(window, title);
        if (IsBlank(image)) return false;

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        var safe = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safe.Length > 60) safe = safe[..60];
        using var png = new MemoryStream();
        encoder.Save(png);
        var shiftFolder = EndorsementReport.NameOf(ShiftAssigner.Assign(at, s.Shifts).Key);      // hal. 2026-12-19-Morning (kapareho ng folder ng Endorsement PDF)
        var bytes = png.ToArray();
        var pc = SettingsRules.MachineFolderName;
        foreach (var target in targets.Count == 0 ? new List<string> { "" } : targets)
            Write(s, shiftFolder, target, pc, $"{at:yyyyMMdd_HHmmss}__{pc}__{safe}.png", bytes);      // dobleng underscore: tingnan ang EndorsementAutoImages.TryParse
        return true;
    }

    /// <summary>Isulat sa Saving at sa Server; kahit pumalya ang isa, sinusubukan pa rin ang isa.</summary>
    private static void Write(AppSettings s, string shiftFolder, string target, string pc, string fileName, byte[] bytes)
    {
        var errors = new List<string>();
        foreach (var root in new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) })
        {
            if (root == null) continue;              // walang naka-set na path
            try
            {
                var folder = Path.Combine(root, shiftFolder, Folder);
                if (target.Length > 0) folder = Path.Combine(folder, target);     // Images sheet = auto_capture mismo; ang iba = auto_capture\[target]
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), bytes);
                Prune(folder, pc);
            }
            catch (Exception ex) { errors.Add(root + ": " + ex.Message); }
        }
        if (errors.Count > 0) throw new IOException(string.Join(" | ", errors));
    }

    /// <summary>Panatilihin ang pinakabagong MaxKeep kuha ng PC na ito sa folder; burahin ang mas luma (nasa pangalan ang petsa at oras).</summary>
    private static void Prune(string folder, string pc)
    {
        try
        {
            var mine = new DirectoryInfo(folder).EnumerateFiles("*.png")
                .Where(f => EndorsementAutoImages.TryParse(f.Name, pc, out _))
                .OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(MaxKeep).ToList();
            foreach (var old in mine) { try { old.Delete(); } catch { /* naka-lock; sa susunod */ } }
        }
        catch { /* hindi mabasa ang folder; laktawan */ }
    }
}
