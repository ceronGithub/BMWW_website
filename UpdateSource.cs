using System.IO;

namespace TdkTpc.Update;

/// <summary>
/// Path at folder name ng bagong build para sa Update_From_Folder.bat. Ang USER ang nagse-set nito sa Settings
/// (BMWW, Dashboard o CLO1A); isa lang ito sa PC (%AppData%\BMWW-Update\update.cfg), kaya iisa ang nababasa ng .bat.
/// Format: path=..., folder=..., scan=... (isang linya bawat isa).
/// </summary>
public static class UpdateSource
{
    public const int DefaultScan = 30;

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW-Update", "update.cfg");

    public static (string Path, string Folder, int Scan) Load()
    {
        string path = "", folder = ""; int scan = DefaultScan;
        try
        {
            if (File.Exists(FilePath))
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    var key = line[..i].Trim().ToLowerInvariant();
                    var val = line[(i + 1)..].Trim();
                    if (key == "path") path = val;
                    else if (key == "folder") folder = val;
                    else if (key == "scan" && int.TryParse(val, out var n)) scan = n;
                }
        }
        catch { /* walang cfg o hindi mabasa: blangko */ }
        return (path, folder, scan < 5 ? DefaultScan : scan);
    }

    public static void Save(string path, string folder, int scan)
    {
        if (scan < 5 || scan > 3600) scan = DefaultScan;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllLines(FilePath, new[] { "path=" + path.Trim(), "folder=" + folder.Trim(), "scan=" + scan });
    }

    /// <summary>
    /// Status ng update watcher (Update_From_Folder.bat /watch) ng isang app: BMWW.exe, BMWW-Dashboard.exe o CLO1A.exe.
    /// Running = sariwa ang heartbeat ng BAT (%AppData%\BMWW-Update\watch_&lt;app&gt;\heartbeat.txt; laman = scan seconds, isinusulat bawat ikot);
    /// Installed = nasa Windows Startup ang .vbs ng app na iyon. Lokal na file lang ang binabasa (magaan).
    /// </summary>
    public static (bool Running, bool Installed, DateTime? LastBeat) WatcherStatus(string exeName)
    {
        var app = System.IO.Path.GetFileNameWithoutExtension(exeName);
        var vbs = app.Equals("BMWW-Dashboard", StringComparison.OrdinalIgnoreCase) ? "BMWW Dashboard Update Watcher.vbs"
                : app.Equals("CLO1A", StringComparison.OrdinalIgnoreCase) ? "CLO1A Update Watcher.vbs"
                : "BMWW Update Watcher.vbs";
        bool installed = false, running = false;
        DateTime? last = null;
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            installed = File.Exists(System.IO.Path.Combine(appData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", vbs));
            var beat = System.IO.Path.Combine(appData, "BMWW-Update", "watch_" + app, "heartbeat.txt");
            if (File.Exists(beat))
            {
                last = File.GetLastWriteTime(beat);
                int scan = DefaultScan;
                try { if (int.TryParse(File.ReadAllText(beat).Trim(), out var n) && n >= 5) scan = n; } catch { /* habang sinusulat */ }
                running = (DateTime.Now - last.Value).TotalSeconds < scan * 2 + 60;   // may palugit para sa pag-copy (robocopy)
            }
        }
        catch { /* hindi mabasa: hindi tumatakbo */ }
        return (running, installed, last);
    }

    /// <summary>Mensahe kung may mali sa input (blangko = okay, hindi pa naka-set).</summary>
    public static string? Problem(string path, string folder, string scanText, out int scan)
    {
        scan = DefaultScan;
        path = path.Trim(); folder = folder.Trim();
        if (path.Length > 0 && !Path.IsPathRooted(path)) return "Update path: use a full path, for example D:\\Builds or \\\\server\\share.";
        if (folder.IndexOfAny(new[] { '\\', '/', ':', '"', '<', '>', '|' }) >= 0) return "Update folder name: only the folder name (no path). You can use * (for example BMWW_*).";
        if (path.Length > 0 && folder.Length == 0) return "Update folder name: type the name of the folder to look for inside the path.";
        if (!string.IsNullOrWhiteSpace(scanText) && (!int.TryParse(scanText.Trim(), out scan) || scan < 5 || scan > 3600))
        { scan = DefaultScan; return "Update scan seconds: a number from 5 to 3600."; }
        return null;
    }
}
