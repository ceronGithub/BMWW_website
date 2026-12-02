using System.Runtime.InteropServices;
using System.Windows;

namespace Slider_lapping;

/// <summary>
/// Sec 1.5 / 4.3 - isang TDK-TPC lang ang tumatakbo. Kapag may nagbukas ulit (halimbawa ang machine_status_detector.bat
/// o ang shortcut), hindi na ito magbubukas ng bago: ang tumatakbo na ang ilalabas sa harap (un-minimize / un-hide / focus).
/// </summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\TDK-TPC.SingleInstance";
    private const string ShowEventName = @"Local\TDK-TPC.Show";

    private static Mutex? _mutex;
    private static EventWaitHandle? _showEvent;

    /// <summary>True kung ito ang unang instance. False = may tumatakbo na.</summary>
    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out bool created);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        return created;
    }

    /// <summary>Sabihan ang tumatakbong app na lumabas sa harap.</summary>
    public static void SignalExisting() => _showEvent?.Set();

    /// <summary>Sa unang instance: tuwing may signal, tatawagin ang onShow (sa background thread).</summary>
    public static void ListenForShow(Action onShow)
    {
        var ev = _showEvent;
        if (ev == null) return;
        new Thread(() =>
        {
            while (true)
            {
                try { ev.WaitOne(); onShow(); }
                catch { return; }
            }
        }) { IsBackground = true, Name = "TDK-TPC show listener" }.Start();
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>
    /// Ilabas sa harap ang window: naka-hide -> Show, naka-minimize -> un-minimize, saka focus.
    /// (Ang Topmost on/off ay para hindi lang mag-flash sa taskbar ang app kapag may ibang program na naka-focus.)
    /// </summary>
    public static void BringToFront(Window w)
    {
        if (!w.IsVisible) w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        w.Topmost = true;
        w.Topmost = false;
        var handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (handle != IntPtr.Zero) SetForegroundWindow(handle);
        w.Focus();
    }
}
