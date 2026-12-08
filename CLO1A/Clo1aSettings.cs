using System.IO;
using System.Text.Json;

namespace CLO1A;

/// <summary>Isang path field sa CLO1A window.</summary>
public sealed record PathField(string Key, string Label, string Hint);

/// <summary>
/// Settings ng CLO1A: Machine name + 6 paths (5 source + Server). %APPDATA%\CLO1A\CLO1A_settings.json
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
        new("ServerPath", "SERVER", "Destination ng lahat. Gagawa ng <Server>\\CLO1A\\<PTR|FS|PROFILE|MASTER|CLO1A>\\ dito. Kailangan ito para may maipasa.")
    };

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CLO1A");
    public static string FilePath => Path.Combine(Folder, "CLO1A_settings.json");
    public static string HeartbeatPath => Path.Combine(Folder, "heartbeat.txt");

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
