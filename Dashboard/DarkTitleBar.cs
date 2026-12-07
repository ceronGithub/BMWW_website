using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Dashboard;

/// <summary>
/// Madilim na title bar para sa LAHAT ng window ng Dashboard (Main, Settings, Games, dialogs).
/// Gumagamit ng DWM (Windows 10 20H1 pataas / Windows 11). Sa mas lumang Windows, walang epekto (mananatiling light ang title bar, walang error).
/// Isang beses lang ire-register sa App startup; hindi na kailangang galawin ang bawat window.
/// </summary>
public static class DarkTitleBar
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;       // Windows 10 20H1+ / 11
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;   // Windows 10 1903 / 1909

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Register()
    {
        try
        {
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded));
        }
        catch (Exception ex) { DashLog.Error("Dark title bar register", ex); }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not Window w) return;
            var handle = new WindowInteropHelper(w).Handle;
            if (handle == IntPtr.Zero) return;

            int on = 1;
            if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
        }
        catch (Exception ex) { DashLog.Error("Dark title bar", ex); }
    }
}
