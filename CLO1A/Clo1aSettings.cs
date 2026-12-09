using System.IO;
using System.Text.Json;

namespace CLO1A;

/// <summary>Isang path field sa CLO1A window.</summary>
public sealed record PathField(string Key, string Label, string Hint);

/// <summary>
/// Settings ng CLO1A: Machine name + 6 paths (5 source + Server). Naka-save sa Saving path (user ang nagse-set; default %APPDATA%\CLO1A): CLO1A_settings.json
/// Blangko ang isang source = hindi babasahin ng clo1a_sync. Ang pangalan ng property ay kapareho ng key na binabasa ng clo1a_sync.ps1.
/// </summary>
public sealed class Clo1aSettings
{
    /// <summary>Pangalan ng machine ng PC na ito (hal. AP07). Required: lahat ng ipapasa ay nasa loob ng <Server>\CLO1A\<MachineName>\.</summary>
    public string MachineName { get; set; } = "";
    public string PtrPath { get; set; } = "";
    public string FsPath { get; set; } = "";
    public string ProfilePath { get; set; } = "";
    public string MasterPath { get; set; } = "";
    public string Clo1aPath { get; set; } = "";
    public string ServerPath { get; set; } = "";

    /// <summary>Gaano kadalas (segundo) babasahin ng clo1a_sync ang mga path. Fixed na 2 segundo.</summary>
    public int IntervalSeconds { get; set; } = 2;

    public static readonly PathField[] Fields =
    {
        new("PtrPath", "PTR", "Folder na naglalaman ng year folders (hal. ...\\2.0 PTR DATA MONITORING). Kusang kinukuha ang pinakabagong Year \\ Month folder (ayon sa date modified, kaya okay lang ang typo sa pangalan)."),
        new("FsPath", "FS (Finescan)", "Folder na naglalaman ng year folders (hal. ...\\2.0 FINESCAN DATA MONITORING). Pinakabagong Year \\ Month folder din ang kinukuha."),
        new("ProfilePath", "PROFILE", "Folder ng profile data (hal. \\\\phlsvr209.saeph.biz\\WYKO\\DATA). Hindi kasama ang subfolders."),
        new("MasterPath", "MASTER", "C:\\CLO1A2\\dat  (ang folder mismo lang, hindi kasama ang subfolders)."),
        new("Clo1aPath", "CLO1A", "C:\\CLO1A2\\dat\\ALL FOLDER  (kasama ang lahat ng subfolder)."),
        new("ServerPath", "SERVER", "Destination ng lahat. Gagawa ng <Server>\\CLO1A\\<Machine name>\\<PTR|FS|PROFILE|MASTER|CLO1A>\\<date>\\ dito. Kailangan ito para may maipasa.")
    };

    /// <summary>Default na folder (%AppData%\CLO1A). Dito lang laging nakalagay ang maliit na pointer file (saving_path.txt) para malaman kung nasaan ang Saving path.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CLO1A");

    /// <summary>Pointer file: isang linya = ang Saving path na itinakda ng user. Binabasa rin ito ng clo1a_sync.bat at clo1a_sync.ps1.</summary>
    public static string LocatorPath => Path.Combine(DefaultFolder, "saving_path.txt");

    /// <summary>Saving path na itinakda ng user ("" = wala, gamitin ang default folder).</summary>
    public static string SavingPathSetting
    {
        get
        {
            try
            {
                if (File.Exists(LocatorPath))
                    foreach (var line in File.ReadAllLines(LocatorPath))
                        if (line.Trim().Length > 0) return line.Trim().Trim('"');
            }
            catch { /* hindi mabasa ang pointer: default folder */ }
            return "";
        }
    }

    /// <summary>
    /// Ang folder kung saan sine-save at ina-update ni CLO1A ang LAHAT: CLO1A_settings.json, sent_state.txt, sync.log, heartbeat.txt.
    /// Ang Saving path ng user; kung blangko, ang default folder.
    /// </summary>
    public static string Folder
    {
        get
        {
            var s = SavingPathSetting;
            return s.Length > 0 ? s : DefaultFolder;
        }
    }

    public static string FilePath => Path.Combine(Folder, "CLO1A_settings.json");
    public static string HeartbeatPath => Path.Combine(Folder, "heartbeat.txt");

    /// <summary>Mga file na ginagawa / ina-update ni CLO1A sa Saving path (nililipat kapag nagpalit ng path).</summary>
    public static readonly string[] OwnedFiles = { "CLO1A_settings.json", "sent_state.txt", "sync.log", "update.cfg", "detector.log", "status.txt" };

    /// <summary>Mensahe kung may mali sa Saving path (blangko = okay, gagamitin ang default folder). Sinusubukan ding gumawa ng folder at magsulat ng test file.</summary>
    public static string? SavingPathProblem(string path)
    {
        path = (path ?? "").Trim().Trim('"');
        if (path.Length == 0) return null;
        if (!Path.IsPathRooted(path)) return "Saving path: use a full path, for example D:\\CLO1A_data or \\\\server\\share\\CLO1A_data.";
        try
        {
            Directory.CreateDirectory(path);
            var test = Path.Combine(path, ".clo1a_write_test");
            File.WriteAllText(test, "ok");
            File.Delete(test);
        }
        catch (Exception ex) { return "Saving path: cannot create or write in this folder.\n" + ex.Message; }
        return null;
    }

    /// <summary>
    /// Ilipat ang Saving path: kinokopya ang mga file ni CLO1A sa bagong folder (hindi ino-overwrite ang nandoon na, hindi binubura ang luma),
    /// tapos isinusulat ang pointer. Blangko = bumalik sa default folder.
    /// </summary>
    public static void ChangeSavingPath(string newPath)
    {
        newPath = (newPath ?? "").Trim().Trim('"');
        var oldFolder = Folder;
        var newFolder = newPath.Length > 0 ? newPath : DefaultFolder;
        Directory.CreateDirectory(newFolder);
        if (!string.Equals(Path.GetFullPath(oldFolder).TrimEnd('\\'), Path.GetFullPath(newFolder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            foreach (var name in OwnedFiles)
            {
                var src = Path.Combine(oldFolder, name);
                var dst = Path.Combine(newFolder, name);
                try { if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst); }
                catch { /* hindi nakopya: gagawa ulit si CLO1A / clo1a_sync ng bago */ }
            }
        }
        Directory.CreateDirectory(DefaultFolder);
        if (newPath.Length > 0)
        {
            var tmp = LocatorPath + ".tmp";
            File.WriteAllText(tmp, newPath);
            File.Move(tmp, LocatorPath, true);
        }
        else if (File.Exists(LocatorPath)) File.Delete(LocatorPath);
    }

    public string Get(string key) => key switch
    {
        "PtrPath" => PtrPath,
        "FsPath" => FsPath,
        "ProfilePath" => ProfilePath,
        "MasterPath" => MasterPath,
        "Clo1aPath" => Clo1aPath,
        "ServerPath" => ServerPath,
        _ => ""
    };

    public void Set(string key, string value)
    {
        switch (key)
        {
            case "PtrPath": PtrPath = value; break;
            case "FsPath": FsPath = value; break;
            case "ProfilePath": ProfilePath = value; break;
            case "MasterPath": MasterPath = value; break;
            case "Clo1aPath": Clo1aPath = value; break;
            case "ServerPath": ServerPath = value; break;
        }
    }

    public static Clo1aSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Clo1aSettings>(File.ReadAllText(FilePath)) ?? new Clo1aSettings();
                s.IntervalSeconds = 2;       // fixed: kada 2 segundo ang scan (kahit 30 ang nasa lumang settings file)
                return s;
            }
        }
        catch { /* sira ang file: magsimula ulit sa blangko */ }
        return new Clo1aSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, true);
    }
}
