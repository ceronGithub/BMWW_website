using System.IO;
using System.Text.Json;

namespace Dashboard;

/// <summary>Laman ng ServerReader\status.json (isinusulat ng dashboard_server_reader.ps1 kada ikot).</summary>
public class ServerReaderStatusJson
{
    public DateTime? UpdatedAt { get; set; }
    public string ServerPath { get; set; } = "";
    public bool Reachable { get; set; }              // nakita ng reader ang [Server]\sender sa huling ikot
    public DateTime? LastOkAt { get; set; }          // huling matagumpay na ikot
    public bool Busy { get; set; }                   // may ikot na tumatakbo (puwedeng matagal kapag mabagal ang network)
    public DateTime? CycleStartedAt { get; set; }
    public int Copied { get; set; }
    public string GamesLock { get; set; } = "";     // SET / NOT_SET / UNKNOWN (S4-25: NOT_SET = LOCKED ang Games)
    public string Error { get; set; } = "";
}

public enum ServerReaderState { Running, NotRunning, NotInstalled }

public class ServerReaderInfo
{
    public ServerReaderState State { get; set; } = ServerReaderState.NotInstalled;
    public ServerReaderStatusJson? Status { get; set; }

    /// <summary>True = babasahin ng Dashboard ang lokal na kopya (ServerCache) sa halip na ang server.</summary>
    public bool UseCache { get; set; }

    public string Signature => State + "|" + UseCache + "|" + (Status?.Reachable ?? false) + "|" + (Status?.Error ?? "");
}

/// <summary>
/// Ang tuloy-tuloy na pagbasa sa server ay ginagawa ng dashboard_server_reader.bat (background): kinokopya nito ang maliliit na file na kailangan
/// ng Dashboard sa %APPDATA%\Dashboard\ServerCache, kapareho ng folder sa server. Ang Dashboard ang lokal na kopya na lang ang binabasa, kaya
/// hindi na nagla-lag o nag-e-error ang window kapag mabagal o putol ang network.
/// Kapag hindi tumatakbo ang BAT: may pulang indication sa Dashboard at direkta pa ring binabasa ang server (tulad ng dati).
/// Read-only ang BAT sa server; ang Dashboard ay sa lokal na kopya lang nagbabasa.
/// </summary>
public static class ServerCache
{
    public const int HeartbeatSeconds = 30;      // mas luma rito ang heartbeat = hindi tumatakbo
    public const int BusySeconds = 90;           // habang may ikot na tumatakbo (hal. mabagal ang network), tumatakbo pa rin ang reader

    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string CacheDir = Path.Combine(AppData, "Dashboard", "ServerCache");
    public static readonly string ReaderDir = Path.Combine(AppData, "Dashboard", "ServerReader");
    private static readonly string BeatFile = Path.Combine(ReaderDir, "heartbeat.txt");
    private static readonly string StatusFile = Path.Combine(ReaderDir, "status.json");
    private static readonly string StartupVbs =
        Path.Combine(AppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "TDK-TPC Dashboard Server Reader.vbs");

    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Ang dashboard_server_reader.bat katabi ng exe (kasama sa build at publish).</summary>
    public static string ReaderBat => Path.Combine(AppContext.BaseDirectory, "dashboard_server_reader.bat");

    /// <summary>Ang sender folder ng machine sa lokal na kopya (kapareho ng [Server]\sender\[PC]\[Sender]).</summary>
    public static string SenderDirInCache(string senderDir)
    {
        var sender = Path.GetFileName(senderDir.TrimEnd('\\', '/'));
        var pc = Path.GetFileName(Path.GetDirectoryName(senderDir.TrimEnd('\\', '/')) ?? "");
        return Path.Combine(CacheDir, "sender", pc, sender);
    }

    /// <summary>Tinitingnan kung tumatakbo ang reader (heartbeat) at kung puwedeng gamitin ang lokal na kopya. Magaan: lokal na file lang.</summary>
    public static ServerReaderInfo Check(string serverPath)
    {
        var info = new ServerReaderInfo();
        try
        {
            info.Status = ReadStatus();
            var beat = new FileInfo(BeatFile);
            bool fresh = beat.Exists && (DateTime.Now - beat.LastWriteTime).TotalSeconds < HeartbeatSeconds;
            var st = info.Status;
            // may ikot na tumatakbo pa (mabagal ang network): hindi pa ito patay
            bool busy = st != null && st.Busy && st.CycleStartedAt.HasValue && (DateTime.Now - st.CycleStartedAt.Value).TotalSeconds < BusySeconds;

            if (fresh || busy) info.State = ServerReaderState.Running;
            else if (beat.Exists || File.Exists(StartupVbs)) info.State = ServerReaderState.NotRunning;
            else info.State = ServerReaderState.NotInstalled;

            // lokal na kopya = ang Server path ng reader ay ang Server path ng Dashboard, at may nakopya nang kahit isang beses
            bool samePath = st != null && string.Equals((st.ServerPath ?? "").Trim().TrimEnd('\\'), (serverPath ?? "").Trim().TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
            info.UseCache = info.State == ServerReaderState.Running && st != null && samePath && st.LastOkAt.HasValue
                            && Directory.Exists(Path.Combine(CacheDir, "sender"));
        }
        catch (Exception ex)
        {
            DashLog.Error("Server reader check", ex);
        }
        return info;
    }

    private static ServerReaderStatusJson? ReadStatus()
    {
        var f = new FileInfo(StatusFile);
        if (!f.Exists) return null;
        using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<ServerReaderStatusJson>(fs, Opt);
    }
}
