using System.IO;
using System.Text.Json;

namespace Slider_lapping;

public class AppSettings
{
    public string ServerPath { get; set; } = "";
    public string SavingPath { get; set; } = "";
    public string SendToPath { get; set; } = "";
    public string DataSource1 { get; set; } = "";
    public string DataSource2 { get; set; } = "";
    public string DataSource3 { get; set; } = "";

    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(ServerPath) &&
        !string.IsNullOrWhiteSpace(SavingPath) &&
        !string.IsNullOrWhiteSpace(SendToPath) &&
        !string.IsNullOrWhiteSpace(DataSource1) &&
        !string.IsNullOrWhiteSpace(DataSource2) &&
        !string.IsNullOrWhiteSpace(DataSource3);
}

/// <summary>
/// Ang settings file ay naka-save sa loob ng Saving Path:  [SavingPath]\Slider_lapping_settings.json
/// Para malaman ng app kung nasaan ang Saving Path pag bukas, may maliit na pointer file
/// sa %AppData%\Slider_lapping\location.txt na ang laman lang ay ang Saving Path.
/// </summary>
public static class SettingsService
{
    private const string SettingsFileName = "Slider_lapping_settings.json";

    private static readonly string AppDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping");
    private static readonly string PointerFile = Path.Combine(AppDataDir, "location.txt");
    private static readonly string LegacyFile = Path.Combine(AppDataDir, "settings.json"); // lumang location

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    /// <summary>Full path ng settings file na kasalukuyang ginagamit (null kung wala pa).</summary>
    public static string? CurrentFilePath { get; private set; }

    public static AppSettings Load()
    {
        try
        {
            // 1) hanapin sa Saving Path
            if (File.Exists(PointerFile))
            {
                var dir = File.ReadAllText(PointerFile).Trim();
                var path = Path.Combine(dir, SettingsFileName);
                if (dir.Length > 0 && File.Exists(path))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                    if (s != null) { CurrentFilePath = path; return s; }
                }
            }

            // 2) lumang location (%AppData%) - para hindi mawala ang dating settings
            if (File.Exists(LegacyFile))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(LegacyFile));
                if (s != null) { CurrentFilePath = LegacyFile; return s; }
            }
        }
        catch { /* corrupt file -> blank settings */ }

        CurrentFilePath = null;
        return new AppSettings();
    }

    public static void Save(AppSettings s)
    {
        Directory.CreateDirectory(s.SavingPath);
        var path = Path.Combine(s.SavingPath, SettingsFileName);
        File.WriteAllText(path, JsonSerializer.Serialize(s, Opt));

        // tandaan kung nasaan ang Saving Path para mahanap pag bukas ulit
        Directory.CreateDirectory(AppDataDir);
        File.WriteAllText(PointerFile, s.SavingPath);

        // kung lumipat ng location, alisin ang lumang kopya para walang dalawang settings file
        var previous = CurrentFilePath;
        CurrentFilePath = path;
        if (previous != null && !string.Equals(previous, path, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(previous); } catch { /* ok lang kung hindi ma-delete */ }
        }
    }
}
