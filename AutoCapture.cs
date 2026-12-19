using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace BMWW;

/// <summary>
/// Sheet 5: AUTO CAPTURE. Window na ang title ay nasa Settings > Auto capture (blangko = OFF) ay kinukunan ng picture nang isang beses
/// sa bawat pagbukas, at sine-save sa loob ng endorsement shift folder: [Saving / Server path]\endorsement\[petsa]-[shift]\auto_capture (ang shift ng oras ng capture). Walang pinipindot o binabago sa window.
/// </summary>
public sealed class AutoCapture
{
    public const string Folder = "auto_capture";
    private const int DelaySeconds = 1;     // hintaying matapos i-drawing ang window (bago pa ang Auto continue na 3 segundo)
    private const int MaxTries = 3;

    private readonly Dictionary<IntPtr, (DateTime First, int Tries, bool Done)> _seen = new();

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

    /// <summary>Tawagin kada scan (2 segundo).</summary>
    public void Run(AppSettings s)
    {
        var keys = UserInputProbe.Keywords(s.AutoCaptureWindows);
        var open = keys.Count == 0 ? new List<(IntPtr Window, string Title)>() : Find(keys);
        foreach (var gone in _seen.Keys.Where(k => !open.Any(w => w.Window == k)).ToList()) _seen.Remove(gone);

        var now = DateTime.Now;
        foreach (var (window, title) in open)
        {
            if (!_seen.TryGetValue(window, out var st)) { _seen[window] = (now, 0, false); continue; }
            if (st.Done || st.Tries >= MaxTries || (now - st.First).TotalSeconds < DelaySeconds || IsIconic(window)) continue;
            _seen[window] = (st.First, st.Tries + 1, false);
            Save(window, title, s, st.First);                // iisang pangalan kahit umulit dahil pumalya
            _seen[window] = (st.First, st.Tries + 1, true);
        }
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

    private static void Save(IntPtr window, string title, AppSettings s, DateTime at)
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
            bool ok = PrintWindow(window, memory, PrintFullContent);     // kahit natatakpan ng ibang window
            SelectObject(memory, old);
            if (!ok) throw new IOException("Capture failed: " + title);

            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));

            var safe = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
            if (safe.Length > 60) safe = safe[..60];
            using var png = new MemoryStream();
            encoder.Save(png);
            var shiftFolder = EndorsementReport.NameOf(ShiftAssigner.Assign(at, s.Shifts).Key);      // hal. 2026-12-19-Morning (kapareho ng folder ng Endorsement PDF)
            Write(s, shiftFolder, $"{at:yyyyMMdd_HHmmss}_{SettingsRules.MachineFolderName}_{safe}.png", png.ToArray());
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Isulat sa Saving at sa Server; kahit pumalya ang isa, sinusubukan pa rin ang isa.</summary>
    private static void Write(AppSettings s, string shiftFolder, string fileName, byte[] bytes)
    {
        var errors = new List<string>();
        foreach (var root in new[] { EndorsementReport.SavingRoot(s), EndorsementReport.ServerRoot(s) })
        {
            if (root == null) continue;              // walang naka-set na path
            try
            {
                var folder = Path.Combine(root, shiftFolder, Folder);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, fileName), bytes);
            }
            catch (Exception ex) { errors.Add(root + ": " + ex.Message); }
        }
        if (errors.Count > 0) throw new IOException(string.Join(" | ", errors));
    }
}
