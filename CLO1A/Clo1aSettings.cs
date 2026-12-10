using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CLO1A;

/// <summary>Resulta ng pag-check ng settings sa isang Saving path (kapareho ng SettingsCheck ng BMWW).</summary>
public enum Clo1aSettingsCheck
{
    /// <summary>May settings na sa Saving path na ito.</summary>
    Found,
    /// <summary>Wala pang settings dito: gagawin ang settings subfolder at ang file sa unang Save.</summary>
    NotFound,
    /// <summary>May file pero hindi mabasa (sira ang JSON, walang access, atbp).</summary>
    Unreadable
}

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

    public const string SettingsFileName = "CLO1A_settings.json";
    public const string UpdateCfgName = "update.cfg";

    /// <summary>Pangalan ng subfolder sa loob ng Saving path kung saan nakalagay ang lahat ng settings.</summary>
    public const string SettingsSubfolder = "settings";

    /// <summary>[Saving path]\settings: dito nakalagay ang lahat ng settings (CLO1A_settings.json at kopya ng update.cfg). Ginagawa sa unang Save kung wala pa.</summary>
    public static string SettingsFolder => Path.Combine(Folder, SettingsSubfolder);

    public static string FilePath => Path.Combine(SettingsFolder, SettingsFileName);
    public static string UpdateCfgPath => Path.Combine(SettingsFolder, UpdateCfgName);
    public static string HeartbeatPath => Path.Combine(Folder, "heartbeat.txt");

    /// <summary>Lumang lugar ng settings file (bago ang settings subfolder): direkta sa Saving path. Binabasa pa rin kung wala pa ang bago, at inililipat sa unang Save.</summary>
    private static string LegacyFilePath => Path.Combine(Folder, SettingsFileName);

    /// <summary>Mga file (hindi settings) na ginagawa / ina-update ni CLO1A sa Saving path (nililipat kapag nagpalit ng path). Ang settings ay nasa settings subfolder.</summary>
    public static readonly string[] OwnedFiles = { "sent_state.txt", "sync.log", "detector.log", "status.txt" };

    /// <summary>Mga settings file sa settings subfolder (nililipat kapag nagpalit ng Saving path).</summary>
    public static readonly string[] SettingsFiles = { SettingsFileName, UpdateCfgName };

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
            // settings: mula sa settings subfolder ng lumang Saving path (o sa lumang lugar kung wala pa ito) papunta sa settings subfolder ng bago
            foreach (var name in SettingsFiles)
            {
                var src = Path.Combine(oldFolder, SettingsSubfolder, name);
                if (!File.Exists(src)) src = Path.Combine(oldFolder, name);
                var dst = Path.Combine(newFolder, SettingsSubfolder, name);
                var dstLegacy = Path.Combine(newFolder, name);     // may settings na ang bagong folder sa lumang lugar: huwag nang kopyahin ang sa dati
                try
                {
                    if (File.Exists(src) && !File.Exists(dst) && !File.Exists(dstLegacy))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                        File.Copy(src, dst);
                    }
                }
                catch { /* hindi nakopya: isusulat ulit ng Save */ }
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

    /// <summary>
    /// Checker: tingnan kung may naka-save nang settings sa ibinigay na Saving path ([Saving path]\settings\CLO1A_settings.json;
    /// tinitingnan din ang lumang lugar na direkta sa Saving path). Blangko = default folder.
    /// Walang binabago sa disk at hindi nag-ta-throw; ang error (kung meron) ay nasa <paramref name="error"/>.
    /// </summary>
    public static Clo1aSettingsCheck CheckAt(string savingPath, out Clo1aSettings? settings, out string? error)
    {
        settings = null;
        error = null;
        try
        {
            var dir = (savingPath ?? "").Trim().Trim('"');
            if (dir.Length == 0) dir = DefaultFolder;

            var path = Path.Combine(dir, SettingsSubfolder, SettingsFileName);
            if (!File.Exists(path)) path = Path.Combine(dir, SettingsFileName);     // lumang lugar
            if (!File.Exists(path)) return Clo1aSettingsCheck.NotFound;

            var s = JsonSerializer.Deserialize<Clo1aSettings>(File.ReadAllText(path));
            if (s == null)
            {
                error = "The file is empty.";
                return Clo1aSettingsCheck.Unreadable;
            }
            s.IntervalSeconds = 2;       // fixed: kada 2 segundo ang scan (kahit 30 ang nasa lumang settings file)
            settings = s;
            return Clo1aSettingsCheck.Found;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return Clo1aSettingsCheck.Unreadable;
        }
    }

    /// <summary>Kunin ang mga value mula sa settings ng kasalukuyang Saving path. Walang settings (o sira ang file) = blangko.</summary>
    public static Clo1aSettings Load()
    {
        // sira ang file: magsimula ulit sa blangko
        return CheckAt(Folder, out var s, out _) == Clo1aSettingsCheck.Found ? s! : new Clo1aSettings();
    }

    /// <summary>
    /// Gagawa ng settings subfolder kung wala pa. Kung wala pang settings file = gagawa ng bago; kung meron na = i-a-update lang
    /// (ang mga key na hindi kilala ng bersyong ito ay hindi nawawala). Isinusulat sa .tmp muna bago ipalit.
    /// </summary>
    public void Save()
    {
        Directory.CreateDirectory(SettingsFolder);

        var opt = new JsonSerializerOptions { WriteIndented = true };
        var node = JsonSerializer.SerializeToNode(this, opt)!.AsObject();
        if (File.Exists(FilePath))
        {
            try
            {
                if (JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject existing)
                {
                    foreach (var kv in node) existing[kv.Key] = kv.Value?.DeepClone();
                    node = existing;
                }
            }
            catch { /* sira ang dating file: papalitan na lang */ }
        }

        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, node.ToJsonString(opt));
        File.Move(tmp, FilePath, true);

        // nailipat na sa settings subfolder: alisin ang lumang kopya para walang dalawang settings file
        try { if (File.Exists(LegacyFilePath)) File.Delete(LegacyFilePath); } catch { /* ok lang kung hindi ma-delete */ }
    }
}
