using System.Runtime.InteropServices;
using System.Text;

namespace Slider_lapping;

/// <summary>
/// ALARM: hinahanap kung may bukas na window sa PC na ito na ang title ay naglalaman ng alinman sa tinype ng user sa
/// Settings > Alarm (hal. ang window na humihingi ng user input bago magpatuloy ang measurement).
/// Binabasa lang ang listahan ng window (title); wala itong pinipindot, binabago o sinasara.
/// </summary>
public static class UserInputProbe
{
    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr hWnd, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);

    /// <summary>
    /// S6-06: tumatakbo na ang machine (bago pa isulat ang CSV): sa window na "Production Mode" ang Stop button ay naka-enable
    /// (ang Start ay naka-disable habang tumatakbo). Binabasa lang ang title / text ng mga control; wala itong pinipindot.
    /// ASSUMPTION: ang text ng button ay "Stop"; kung iba sa machine, hindi ito mag-iindicate (walang epekto sa dating detection).
    /// </summary>
    public static bool IsMachineRunning()
    {
        uint self = (uint)Environment.ProcessId;
        bool running = false;
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindowVisible(h)) return true;
                int len = GetWindowTextLength(h);
                if (len <= 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == self) return true;
                var sb = new StringBuilder(len + 1);
                GetWindowText(h, sb, sb.Capacity);
                if (!sb.ToString().TrimStart().StartsWith("Production Mode", StringComparison.OrdinalIgnoreCase)) return true;
                EnumChildWindows(h, (c, __) =>
                {
                    int l = GetWindowTextLength(c);
                    if (l <= 0 || l > 16) return true;
                    var t = new StringBuilder(l + 1);
                    GetWindowText(c, t, t.Capacity);
                    if (t.ToString().Trim().Equals("Stop", StringComparison.OrdinalIgnoreCase) && IsWindowEnabled(c)) { running = true; return false; }
                    return true;
                }, IntPtr.Zero);
                if (running) return false;
            }
            catch { /* laktawan */ }
            return true;
        }, IntPtr.Zero);
        return running;
    }

    /// <summary>Hatiin ang tinype ng user: ; o bagong linya. Blangko = wala.</summary>
    public static List<string> Keywords(string? raw)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        foreach (var part in raw.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var k = part.Trim();
            if (k.Length > 0) list.Add(k);
        }
        return list;
    }

    /// <summary>Ibabalik ang title ng unang bukas na window na tumutugma; blangko kung wala (o walang naka-set).</summary>
    public static string Find(string? raw)
    {
        var keys = Keywords(raw);
        if (keys.Count == 0) return "";

        uint self = (uint)Environment.ProcessId;      // hindi isinasama ang sariling window ng TDK-TPC
        string found = "";
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindowVisible(h)) return true;
                int len = GetWindowTextLength(h);
                if (len <= 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == self) return true;
                var sb = new StringBuilder(len + 1);
                GetWindowText(h, sb, sb.Capacity);
                var title = sb.ToString();
                foreach (var k in keys)
                    if (title.Contains(k, StringComparison.OrdinalIgnoreCase)) { found = title; return false; }
            }
            catch { /* laktawan ang window na hindi mabasa */ }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
