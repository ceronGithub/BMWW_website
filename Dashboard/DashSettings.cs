using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dashboard;

/// <summary>
/// Settings ng Dashboard: Server path lang (+ auto-refresh). %APPDATA%\Dashboard\dashboard_settings.json
/// Kung wala pang Server path, kinukuha muna ang nasa monitor_settings.json ng BMWW (binabasa lang, hindi binabago).
/// </summary>
public class DashSettings
{
    public string ServerPath { get; set; } = "";

    public bool AutoRefresh { get; set; } = true;

    /// <summary>Layout ng dashboard: 0 = Classic (dati), 1 hanggang 5 = bagong layout. Nasa sidebar ang button na nagpapalit.</summary>
    public int Layout { get; set; } = 0;

    /// <summary>S5: babala (banner) para sa out-of-limit, machine na tumigil / UNDER-MAINT, at TAG conflict.</summary>
    public bool AlertsEnabled { get; set; } = true;

    /// <summary>S5: tunog ng Windows kapag may bagong babala (kumikislap din ang taskbar kapag hindi aktibo ang window).</summary>
    public bool AlertSound { get; set; } = true;
    public bool AlertVoice { get; set; } = true;

    /// <summary>S5: ilang minutong walang bagong data bago ituring na tumigil ang machine.</summary>
    public int StaleMinutes { get; set; } = 60;

    /// <summary>S5: ang lot na ONGOING nang lampas sa (karaniwang oras ng machine x numerong ito) ay naka-highlight na OVER TIME.</summary>
    public double OverdueFactor { get; set; } = 1.5;

    /// <summary>Ipakita ang Games button (Dama). Naka-on bilang default; puwedeng patayin sa Settings.</summary>
    public bool ShowGames { get; set; } = true;

    /// <summary>DC-01: kusang gumagawa at nag-a-update ng all_machines_lot_monitoring.xlsx sa Desktop (lahat ng measured lot ng lahat ng machine). Naka-on bilang default; ilagay ang false sa dashboard_settings.json para patayin.</summary>
    public bool DesktopLotCopy { get; set; } = true;

    /// <summary>FOCUS-01: "Off" | "BMWW" | "CLO1A". Kapag may bagong ongoing measurement (BMWW o CLO1A), lilipat ang Dashboard sa napiling bookmark. Puwede pa ring lumipat ang user pagkatapos.</summary>
    public string Focus { get; set; } = "Off";

    /// <summary>NOPOPUP-01: kapag true, hindi lalabas sa harap ang Dashboard (hindi ibabalik kung naka-minimize at walang Activate / agaw ng focus) kapag may bagong ongoing. Lilipat pa rin ang tab / bookmark sa loob. Para sa naka-minimize na Dashboard (hal. VIEWER PC).</summary>
    public bool NoPopup { get; set; } = false;

    /// <summary>RECIPE dropdown: ang huling piniling recipe (blangko = All recipes). Binabalik pagbukas ng Dashboard.</summary>
    public string Recipe { get; set; } = "";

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

    /// <summary>Ayusin ang mga value na wala sa saklaw (lumang file, o sinira ng kamay).</summary>
    public void Normalize()
    {
        ServerPath = (ServerPath ?? "").Trim();
        if (Focus != "BMWW" && Focus != "CLO1A") Focus = "Off";
        GamesPasswordSalt ??= "";
        GamesPasswordHash ??= "";
        if (Layout < 0 || Layout > 5) Layout = 0;
        if (StaleMinutes < 5 || StaleMinutes > 1440) StaleMinutes = 60;
        if (double.IsNaN(OverdueFactor) || OverdueFactor < 1.1 || OverdueFactor > 10) OverdueFactor = 1.5;
    }

    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "dashboard_settings.json");

    private static readonly string TdkMonitorFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "monitor_settings.json");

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
        if (DashUninstaller.Finished) return false;     // S4-26: tapos na ang uninstall, wala nang isusulat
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
