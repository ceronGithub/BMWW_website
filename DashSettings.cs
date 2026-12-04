using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dashboard;

/// <summary>
/// Settings ng Dashboard: Server path lang (+ auto-refresh). %APPDATA%\Dashboard\dashboard_settings.json
/// Kung wala pang Server path, kinukuha muna ang nasa monitor_settings.json ng TDK-TPC (binabasa lang, hindi binabago).
/// </summary>
public class DashSettings
{
    public string ServerPath { get; set; } = "";

    /// <summary>Folder na tuloy-tuloy na binabasa ng dashboard_reader.bat ([BARCODE]_[yyMMddHHmmss].csv at ..._Time.csv).</summary>
    public string DataSource { get; set; } = "";

    /// <summary>Gaano kadalas (segundo) tumitingin ang reader sa Data source. 5 hanggang 120.</summary>
    public int ReaderIntervalSeconds { get; set; } = 15;

    /// <summary>Mga file na mas luma rito (araw) ay hindi na isinasama ng reader. 1 hanggang 90.</summary>
    public int LookbackDays { get; set; } = 7;

    public bool AutoRefresh { get; set; } = true;

    /// <summary>Layout ng dashboard: 0 = Classic (dati), 1 hanggang 5 = bagong layout. Nasa sidebar ang button na nagpapalit.</summary>
    public int Layout { get; set; } = 0;

    /// <summary>Ipakita ang Games button (Dama). Naka-on bilang default; puwedeng patayin sa Settings.</summary>
    public bool ShowGames { get; set; } = true;

    /// <summary>Password ng Games: hash (PBKDF2) at salt lang ang sine-save, hindi ang mismong password.</summary>
    public string GamesPasswordSalt { get; set; } = "";

    public string GamesPasswordHash { get; set; } = "";

    [JsonIgnore]
    public bool HasGamesPassword => !string.IsNullOrEmpty(GamesPasswordSalt) && !string.IsNullOrEmpty(GamesPasswordHash);

    private const int HashBytes = 32, HashRounds = 100_000;

    public void SetGamesPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password ?? "", salt, HashRounds, HashAlgorithmName.SHA256, HashBytes);
        GamesPasswordSalt = Convert.ToBase64String(salt);
        GamesPasswordHash = Convert.ToBase64String(hash);
    }

    public bool CheckGamesPassword(string password)
    {
        if (!HasGamesPassword) return false;
        try
        {
            var expected = Convert.FromBase64String(GamesPasswordHash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password ?? "", Convert.FromBase64String(GamesPasswordSalt), HashRounds, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }

    public const int MinInterval = 5, MaxInterval = 120, MinLookback = 1, MaxLookback = 90;

    /// <summary>Ayusin ang mga value na wala sa saklaw (lumang file, o sinira ng kamay).</summary>
    public void Normalize()
    {
        ServerPath = (ServerPath ?? "").Trim();
        DataSource = (DataSource ?? "").Trim();
        GamesPasswordSalt ??= "";
        GamesPasswordHash ??= "";
        if (Layout < 0 || Layout > 5) Layout = 0;
        if (ReaderIntervalSeconds < MinInterval || ReaderIntervalSeconds > MaxInterval) ReaderIntervalSeconds = 15;
        if (LookbackDays < MinLookback || LookbackDays > MaxLookback) LookbackDays = 7;
    }

    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "dashboard_settings.json");

    private static readonly string TdkMonitorFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping", "monitor_settings.json");

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private class TdkMonitor { public string ServerPath { get; set; } = ""; }

    public static DashSettings Load()
    {
        var s = new DashSettings();
        try
        {
            if (File.Exists(FilePath))
                s = JsonSerializer.Deserialize<DashSettings>(File.ReadAllText(FilePath), Opt) ?? new DashSettings();
        }
        catch (Exception ex) { DashLog.Error("Settings load", ex); }

        if (string.IsNullOrWhiteSpace(s.ServerPath))
        {
            try
            {
                if (File.Exists(TdkMonitorFile))
                    s.ServerPath = JsonSerializer.Deserialize<TdkMonitor>(File.ReadAllText(TdkMonitorFile), Opt)?.ServerPath ?? "";
            }
            catch (Exception ex) { DashLog.Error("Settings fallback", ex); }
        }
        s.Normalize();
        return s;
    }

    /// <summary>True kung na-save; ang error ay nasa log.</summary>
    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opt));
            return true;
        }
        catch (Exception ex)
        {
            DashLog.Error("Settings save", ex);
            return false;
        }
    }
}
