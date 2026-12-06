using System.IO;

namespace Dashboard;

/// <summary>
/// Simpleng log file: %APPDATA%\Dashboard\dashboard.log (lumalaki lang hanggang 1 MB, tapos ililipat sa .old).
/// Hindi kailanman nagta-throw; ang log ay hindi dapat makasira sa app.
/// </summary>
public static class DashLog
{
    private static readonly object Gate = new();
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard");

    public static string FilePath => Path.Combine(Dir, "dashboard.log");

    public static void Info(string where, string message) => Write("INFO", where, message);

    public static void Error(string where, Exception ex) => Write("ERROR", where, ex.GetType().Name + ": " + ex.Message);

    private static void Write(string level, string where, string message)
    {
        if (DashUninstaller.Finished) return;       // S4-26: tapos na ang uninstall, wala nang isusulat
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) File.Move(FilePath, FilePath + ".old", true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} [{where}] {message}{Environment.NewLine}");
            }
        }
        catch { /* walang magagawa kung hindi makasulat ang log */ }
    }
}
