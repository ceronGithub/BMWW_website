// FILE:    Dashboard\Clo1aAutoWatcher.cs
// PURPOSE: Status at pagsisimula ng background watcher ng CLO1A auto correlate (BMWW-Dashboard.exe --clo1a-autocorrel, CLO1A_auto_correlate.bat).
// DEPENDS: DashLog
// VERSION: v1 | 2026-12-11 | bago (Sheet3 #6: auto correlate kahit sarado ang Dashboard)
using System.Diagnostics;
using System.IO;

namespace Dashboard;

public enum Clo1aAutoState { Running, NotRunning, NotInstalled }

/// <summary>
/// Ang watcher ay ang mismong BMWW-Dashboard.exe na may argument na --clo1a-autocorrel (walang window). Ini-install ito ng CLO1A_auto_correlate.bat
/// (Startup .vbs), kaya tumatakbo ito sa bawat Windows login kahit hindi binubuksan ang Dashboard.
/// </summary>
public static class Clo1aAutoWatcher
{
    public const string Arg = "--clo1a-autocorrel";
    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static string Bat => Path.Combine(AppContext.BaseDirectory, "CLO1A_auto_correlate.bat");
    public static string HeartbeatFile => Path.Combine(AppData, "Dashboard", "Clo1aAutoCorrel", "heartbeat.txt");
    public static string StartupVbs => Path.Combine(AppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "BMWW Dashboard CLO1A Auto Correlate.vbs");

    public static bool Installed => File.Exists(StartupVbs);

    /// <summary>Running = may heartbeat sa nakaraang 60 segundo (ang watcher ay sumusulat kada 15 segundo).</summary>
    public static Clo1aAutoState Check()
    {
        try
        {
            if (File.Exists(HeartbeatFile) && (DateTime.Now - File.GetLastWriteTime(HeartbeatFile)).TotalSeconds < 60) return Clo1aAutoState.Running;
        }
        catch { /* hindi mabasa: ituring na hindi tumatakbo */ }
        return Installed ? Clo1aAutoState.NotRunning : Clo1aAutoState.NotInstalled;
    }

    /// <summary>
    /// Kapag naka-install pero hindi tumatakbo (hal. pinatay ng Update_From_Folder.bat habang nag-a-update), simulan ulit.
    /// Tinatawag pagkabukas ng Dashboard. Walang ginagawa kapag hindi naka-install.
    /// </summary>
    public static void EnsureRunning()
    {
        try
        {
            if (!Installed || Check() == Clo1aAutoState.Running) return;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            Process.Start(new ProcessStartInfo(exe, Arg) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
            DashLog.Info("CLO1A auto correlation", "Watcher was installed but not running; started again.");
        }
        catch (Exception ex) { DashLog.Error("CLO1A auto correlation (start watcher)", ex); }
    }
}
