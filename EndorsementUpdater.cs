using System.IO;
using System.Text;

namespace BMWW;

/// <summary>
/// "--endorsement-updater": walang window. Tuloy-tuloy na binabantayan ang Saving path, Server path at Data source 1, 2, 3.
/// Kapag may nabago (bagong / nabagong file) o nagpalit ang shift, ina-update ang Endorsement_[petsa]-[shift].xlsx ng shift ngayon
/// (EndorsementXlsx, parehong code ng app). Bagong shift = bagong file; ang katatapos na shift ay sine-save pa ng huling beses.
/// Binabasa lang ang mga folder. Ang nasusulatan lang ay ang endorsement\ folder (hindi ito binabantayan, para walang paulit-ulit).
/// Ang laman ng xlsx ay galing sa Server path (EndorsementLoader), kaya lumalabas ang bagong data kapag naiproseso at nasa Server path na.
/// Log: %APPDATA%\BMWW\endorsement_updater\updater.log, heartbeat.txt. Pinapatakbo ng endorsement_updater.bat.
/// </summary>
public static class EndorsementUpdater
{
    private const int IntervalSeconds = 15;
    private const int PendingIntervalSeconds = 5;       // habang naghihintay ng DashboardLeadSeconds: mas madalas ang tingin
    /// <summary>
    /// Ang Dashboard muna ang dapat ma-update bago ang Endorsement (Master / Calibration). Ang Dashboard ay nagbabasa sa lokal na kopya
    /// (BMWW_server_reader, kada ~2 segundo) habang ang updater na ito ay direkta sa Server path, kaya dati nauuna ang Endorsement.
    /// Kapag may nabago, maghihintay muna ng ganito karaming segundo bago i-save ang Endorsement.
    /// </summary>
    private const int DashboardLeadSeconds = 20;
    private const long MaxLogBytes = 512 * 1024;

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "endorsement_updater");
    private static readonly string LogFile = Path.Combine(Dir, "updater.log");
    private static readonly string BeatFile = Path.Combine(Dir, "heartbeat.txt");

    private static string _lastSig = "";
    private static string _lastKey = "";
    private static DateTime? _changeSeenAt;             // kailan unang nakita ang pagbabago na hinihintay pa ang Dashboard

    public static void Start()
    {
        new Thread(Loop) { IsBackground = false, Name = "EndorsementUpdater" }.Start();
    }

    private static void Loop()
    {
        Log("Started.");
        while (true)
        {
            try { Tick(); }
            catch (Exception ex) { ErrorTrap.Log("Endorsement updater", ex); Log("Error: " + ex.Message); }
            Thread.Sleep(TimeSpan.FromSeconds(_changeSeenAt.HasValue ? PendingIntervalSeconds : IntervalSeconds));
        }
    }

    private static void Tick()
    {
        Beat();
        var s = SettingsService.Load();               // kada tick, para masunod ang bagong Settings
        if (string.IsNullOrWhiteSpace(s.ServerPath) && string.IsNullOrWhiteSpace(s.SavingPath))
        {
            Log("Waiting: Saving path / Server path is not set in BMWW Settings.", true);
            return;
        }

        var key = ShiftClock.KeyNow(s.Shifts);
        var sig = key + "\n" + Signature(s) + EndorsementCapture.Signature(s, key);       // ang endorsement\ folder ay hindi binabantayan, kaya hiwalay ang capturing
        if (sig == _lastSig) { _changeSeenAt = null; return; }

        // DASHBOARD MUNA: hintayin munang makita ng Dashboard ang pagbabago bago i-update ang Endorsement.
        // Hindi nire-reset ng bagong pagbabago ang paghihintay (para hindi magutom ang Endorsement kapag tuloy-tuloy ang sulat sa server).
        // Unang takbo (wala pang nai-save) = walang hintay.
        if (_lastSig.Length > 0)
        {
            _changeSeenAt ??= DateTime.Now;
            if ((DateTime.Now - _changeSeenAt.Value).TotalSeconds < DashboardLeadSeconds)
            {
                Log($"Change seen: waiting {DashboardLeadSeconds}s so the Dashboard updates first.", true);
                return;
            }
        }

        var machines = EndorsementLoader.Load(s, out var reachable);
        if (!reachable) { Log("Waiting: the Server path cannot be reached. Will try again.", true); return; }
        if (machines.Count == 0) { Log("Waiting: no machine has sent anything to the Server path yet.", true); return; }

        var images = ReadImages(machines);

        // nagpalit ang shift: i-save muna ng huling beses ang katatapos, bago ang bago
        if (_lastKey.Length > 0 && _lastKey != key) Save(s, _lastKey, machines, images, "finished shift");
        Save(s, key, machines, images, "current shift");

        _lastKey = key;
        _lastSig = sig;
        _changeSeenAt = null;
    }

    private static void Save(AppSettings s, string key, List<EndorsementMachine> machines,
        Dictionary<string, (byte[]? Data, string Error)> images, string what)
    {
        var r = EndorsementXlsx.Save(s, key, machines, images);
        var file = r.SavingFile ?? r.ServerFile;
        if (file != null) Log($"Updated ({what}): {file}" + (r.Error != null ? "   (" + r.Error + ")" : ""));
        else Log($"Could not update the Excel ({what}): " + (r.Error ?? "no folder to save to."));
    }

    private static Dictionary<string, (byte[]? Data, string Error)> ReadImages(List<EndorsementMachine> machines)
    {
        var images = new Dictionary<string, (byte[]? Data, string Error)>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in machines)
        {
            if (m.MasterImage != null) images[m.MasterImage] = ImageLoader.ReadBytes(m.MasterImage);
            if (m.TrendImage != null) images[m.TrendImage] = ImageLoader.ReadBytes(m.TrendImage);
            if (m.TrendLatestImage != null) images[m.TrendLatestImage] = ImageLoader.ReadBytes(m.TrendLatestImage);
            foreach (var f in m.TrendMetricFiles.Concat(m.MasterTrendMetricFiles)) images[f.Path] = ImageLoader.ReadBytes(f.Path);
        }
        return images;
    }

    // ---------- bantay: bilang, pinakabagong oras at kabuuang laki ng mga file sa bawat folder ----------

    private static string Signature(AppSettings s)
    {
        var folders = new (string Label, string Path)[]
        {
            ("saving", s.SavingPath), ("server", s.ServerPath),
            ("ds1", s.DataSource1), ("ds2", s.DataSource2), ("ds3", s.DataSource3),
        };
        var sb = new StringBuilder();
        foreach (var (label, path) in folders)
            sb.Append(label).Append('=').Append(Scan(path)).Append('\n');
        return sb.ToString();
    }

    private static string Scan(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "-";
        try
        {
            var root = new DirectoryInfo(path.Trim());
            if (!root.Exists) return "missing";

            // ang sinusulatan ng updater (endorsement\) ay hindi binabantayan
            var skip = Path.GetFullPath(Path.Combine(root.FullName, EndorsementReport.Folder))
                .TrimEnd(Path.DirectorySeparatorChar);
            long count = 0, bytes = 0, newest = 0;
            var pending = new Stack<DirectoryInfo>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var dir = pending.Pop();
                try
                {
                    foreach (var f in dir.EnumerateFiles())
                    {
                        if (f.Name.StartsWith("~$", StringComparison.Ordinal)) continue;       // temp file ng Excel
                        count++;
                        bytes += f.Length;
                        var t = f.LastWriteTimeUtc.Ticks;
                        if (t > newest) newest = t;
                    }
                    foreach (var d in dir.EnumerateDirectories())
                    {
                        if (string.Equals(d.FullName.TrimEnd(Path.DirectorySeparatorChar), skip, StringComparison.OrdinalIgnoreCase)) continue;
                        pending.Push(d);
                    }
                }
                catch { /* hindi mabasa ang folder na ito; laktawan */ }
            }
            return $"{count}|{bytes}|{newest}";
        }
        catch { return "error"; }
    }

    // ---------- log at heartbeat ----------

    private static string _lastLogged = "";

    /// <summary>quiet = huwag ulitin kung pareho sa huling mensahe (para hindi lumaki ang log habang naghihintay).</summary>
    private static void Log(string message, bool quiet = false)
    {
        try
        {
            if (quiet && message == _lastLogged) return;
            _lastLogged = message;
            Directory.CreateDirectory(Dir);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > MaxLogBytes)
                File.Move(LogFile, LogFile + ".old", true);
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
        }
        catch { /* ang log ay hindi dapat magpatigil */ }
    }

    private static void Beat()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(BeatFile, DateTime.Now.ToString("O"));
        }
        catch { }
    }
}
