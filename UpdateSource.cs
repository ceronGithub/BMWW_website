using System.IO;

namespace TdkTpc.Update;

/// <summary>
/// Path at folder name ng bagong build para sa Update_From_Folder.bat. Ang USER ang nagse-set nito sa Settings
/// (TDK-TPC, Dashboard o CLO1A); isa lang ito sa PC (%AppData%\TDK-TPC-Update\update.cfg), kaya iisa ang nababasa ng .bat.
/// Format: path=..., folder=..., scan=... (isang linya bawat isa).
/// </summary>
public static class UpdateSource
{
    public const int DefaultScan = 30;

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TDK-TPC-Update", "update.cfg");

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

    /// <summary>Mensahe kung may mali sa input (blangko = okay, hindi pa naka-set).</summary>
    public static string? Problem(string path, string folder, string scanText, out int scan)
    {
        scan = DefaultScan;
        path = path.Trim(); folder = folder.Trim();
        if (path.Length > 0 && !Path.IsPathRooted(path)) return "Update path: use a full path, for example D:\\Builds or \\\\server\\share.";
        if (folder.IndexOfAny(new[] { '\\', '/', ':', '"', '<', '>', '|' }) >= 0) return "Update folder name: only the folder name (no path). You can use * (for example TDK-TPC_*).";
        if (path.Length > 0 && folder.Length == 0) return "Update folder name: type the name of the folder to look for inside the path.";
        if (!string.IsNullOrWhiteSpace(scanText) && (!int.TryParse(scanText.Trim(), out scan) || scan < 5 || scan > 3600))
        { scan = DefaultScan; return "Update scan seconds: a number from 5 to 3600."; }
        return null;
    }
}
