using System.IO;
using System.Text;
using System.Text.Json;

namespace Dashboard;

// ================= feed.json (isinusulat ng dashboard_reader.ps1) =================

/// <summary>Isang run sa Data source: data file + ang kapares nitong _Time file.</summary>
public class FeedEntryJson
{
    public string Barcode { get; set; } = "";
    public string Stamp { get; set; } = "";
    public DateTime? Time { get; set; }
    public string File { get; set; } = "";
    public bool Complete { get; set; }          // may _Time file = DONE
    public double? Average { get; set; }        // average ng L18, L19, L20 ng data file
    public double SizeKb { get; set; }
    public DateTime? Modified { get; set; }
}

public class FeedJson
{
    public DateTime? UpdatedAt { get; set; }
    public string DataSource { get; set; } = "";
    public bool Reachable { get; set; }
    public int Count { get; set; }
    public List<FeedEntryJson> Entries { get; set; } = new();
}

public enum ReaderState { Running, NotRunning, NotInstalled }

public class ReaderSnapshot
{
    public FeedJson? Feed { get; set; }
    public ReaderState State { get; set; } = ReaderState.NotInstalled;

    /// <summary>Oras ng feed.json; kapag nagbago, may bago sa feed.</summary>
    public string Signature { get; set; } = "";
}

/// <summary>
/// Binabasa ang lokal na output ng dashboard_reader.bat (%APPDATA%\Dashboard\Reader):
///   feed.json       - ang nabasa sa Data source
///   heartbeat.txt   - ina-update ng reader kada 5 segundo; kung luma na, hindi tumatakbo ang reader
/// Read-only; tinatawag sa background thread.
/// </summary>
public static class ReaderFeed
{
    public const int HeartbeatSeconds = 30;

    private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static readonly string Dir = Path.Combine(AppData, "Dashboard", "Reader");
    private static readonly string FeedFile = Path.Combine(Dir, "feed.json");
    private static readonly string BeatFile = Path.Combine(Dir, "heartbeat.txt");
    private static readonly string StartupVbs =
        Path.Combine(AppData, "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "TDK-TPC Dashboard Reader.vbs");

    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Ang dashboard_reader.bat na nakalagay katabi ng exe (kasama sa build at publish).</summary>
    public static string ReaderBat => Path.Combine(AppContext.BaseDirectory, "dashboard_reader.bat");

    public static ReaderSnapshot Load()
    {
        var snap = new ReaderSnapshot();
        try
        {
            var beat = new FileInfo(BeatFile);
            if (beat.Exists && (DateTime.Now - beat.LastWriteTime).TotalSeconds < HeartbeatSeconds)
                snap.State = ReaderState.Running;
            else if (beat.Exists || File.Exists(StartupVbs))
                snap.State = ReaderState.NotRunning;
            else
                snap.State = ReaderState.NotInstalled;

            var feed = new FileInfo(FeedFile);
            if (feed.Exists)
            {
                snap.Signature = feed.LastWriteTimeUtc.Ticks.ToString();
                using var fs = new FileStream(feed.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                snap.Feed = JsonSerializer.Deserialize<FeedJson>(fs, Opt);
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Reader feed", ex);       // naka-lock o sira ang file: susubukan ulit sa susunod na refresh
        }
        return snap;
    }
}
