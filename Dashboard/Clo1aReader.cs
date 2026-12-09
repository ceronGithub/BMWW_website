using System.IO;
using System.Text.Json;

namespace Dashboard;

/// <summary>Laman ng CLO1AReader\status.json (isinusulat ng CLO1A_server_reader.ps1 kada ikot, kada 2 segundo).</summary>
public class Clo1aReaderStatusJson
{
    public DateTime? UpdatedAt { get; set; }
    public string ServerPath { get; set; } = "";
    public bool Reachable { get; set; }          // nakita ng reader ang Server path
    public bool HasRoot { get; set; }            // may CLO1A folder sa Server path
    public DateTime? LastOkAt { get; set; }
    public int Copied { get; set; }
    public string Error { get; set; } = "";
}

public enum Clo1aReaderState { Running, NotRunning, NotInstalled }

public class Clo1aReaderInfo
{
    public Clo1aReaderState State { get; set; } = Clo1aReaderState.NotInstalled;
    public Clo1aReaderStatusJson? Status { get; set; }

    /// <summary>True = babasahin ng CLO1A tab ang lokal na kopya (Cache) sa halip na ang server.</summary>
    public bool UseCache { get; set; }
}

/// <summary>
/// CLO1A_server_reader.bat (background): kada 2 segundo ini-scan ang [Server]\CLO1A at kinokopya ang _log at _status sa
/// %APPDATA%\Dashboard\CLO1AReader\Cache (kapareho ng folder sa server). Ang CLO1A tab ang lokal na kopya na lang ang binabasa.
/// Kapag hindi tumatakbo ang BAT, direkta pa ring binabasa ang server (tulad ng dati). Read-only ang BAT sa server.
/// </summary>
public static class Clo1aReader
{
    public const int HeartbeatSeconds = 30;      // mas luma rito ang heartbeat = hindi tumatakbo

    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string ReaderDir = Path.Combine(AppData, "Dashboard", "CLO1AReader");
    public static readonly string CacheDir = Path.Combine(ReaderDir, "Cache");
    private static readonly string BeatFile = Path.Combine(ReaderDir, "heartbeat.txt");
    private static readonly string StatusFile = Path.Combine(ReaderDir, "status.json");
    private static readonly string StartupVbs =
        Path.Combine(AppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "TDK-TPC Dashboard CLO1A Reader.vbs");
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Ang CLO1A_server_reader.bat katabi ng exe (kasama sa build at publish).</summary>
    public static string ReaderBat => Path.Combine(AppContext.BaseDirectory, "CLO1A_server_reader.bat");

    /// <summary>server_path.txt: ang Server path ng CLO1A (parehong file na ginagamit ng CLO1A_server_reader.bat; [7] Change Server path).</summary>
    public static string ServerPathFile => Path.Combine(ReaderDir, "server_path.txt");

    /// <summary>Server path na itinakda para sa CLO1A (server_path.txt). Blangko kung wala.</summary>
    public static string GetOwnServerPath()
    {
        try
        {
            if (File.Exists(ServerPathFile))
            {
                var first = File.ReadLines(ServerPathFile).FirstOrDefault() ?? "";
                return first.Trim().Trim('"');
            }
        }
        catch { /* hindi mabasa: ituring na blangko */ }
        return "";
    }

    /// <summary>Ang Server path na gagamitin ng CLO1A: server_path.txt; kung blangko, ang Server path ng Dashboard Settings (parehong rule ng CLO1A_server_reader.ps1).</summary>
    public static string GetServerPath(string? dashboardFallback)
    {
        var own = GetOwnServerPath();
        return own.Length > 0 ? own : (dashboardFallback ?? "").Trim();
    }

    /// <summary>I-save ang Server path ng CLO1A (naririnig ito ng reader BAT sa susunod na scan, loob ng 2 segundo). Blangko = burahin, kaya ang Dashboard Settings na ang susundin.</summary>
    public static void SetServerPath(string? path)
    {
        path = (path ?? "").Trim().Trim('"');
        Directory.CreateDirectory(ReaderDir);
        if (path.Length == 0)
        {
            if (File.Exists(ServerPathFile)) File.Delete(ServerPathFile);
            return;
        }
        var tmp = ServerPathFile + ".tmp";
        File.WriteAllText(tmp, path);
        File.Move(tmp, ServerPathFile, true);
    }

    /// <summary>Tinitingnan kung tumatakbo ang reader (heartbeat). Magaan: lokal na file lang.</summary>
    public static Clo1aReaderInfo Check()
    {
        var info = new Clo1aReaderInfo();
        try
        {
            info.Status = ReadStatus();
            var beat = new FileInfo(BeatFile);
            bool fresh = beat.Exists && (DateTime.Now - beat.LastWriteTime).TotalSeconds < HeartbeatSeconds;
            if (fresh) info.State = Clo1aReaderState.Running;
            else if (beat.Exists || File.Exists(StartupVbs)) info.State = Clo1aReaderState.NotRunning;
            else info.State = Clo1aReaderState.NotInstalled;

            info.UseCache = info.State == Clo1aReaderState.Running && info.Status is { Reachable: true, HasRoot: true, LastOkAt: not null }
                            && Directory.Exists(CacheDir);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A reader check", ex);
        }
        return info;
    }

    private static Clo1aReaderStatusJson? ReadStatus()
    {
        var f = new FileInfo(StatusFile);
        if (!f.Exists) return null;
        using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<Clo1aReaderStatusJson>(fs, Opt);
    }
}
