using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Dashboard;

/// <summary>
/// Password ng Games. Naka-save sa Server path, sa naka-lock na file:
///   [Server path]\settings\games_password.lock
/// Ang laman ng file ay naka-encrypt (AES-256-CBC + HMAC-SHA256) gamit ang lock password, kaya hindi ito mababasa o mapapalitan ng kamay.
/// Kapag palitan ng ibang file na hindi gawa gamit ang lock password, hindi ito tatanggapin (hindi mabubuksan ang Games).
/// Ang Slider_lapping (TDK-TPC) Settings lang ang makakapag-set ng Games password at ng lock password (kailangan ang lock password).
/// Ang Dashboard ay bumabasa lang: wala itong lock password; ang AppKey ay panloob na susi lang para mabasa ang file (hindi ang lock password).
/// V2 ng file: may LockSalt / LockHash (hash ng lock password; para sa Slider_lapping lang) na kasama sa MAC.
/// Kapag WALA pang lock file, LOCKED ang Games (S4-25): hindi na ito gumagawa ng default na file. Ang Slider_lapping Settings > Dashboard Games password ang gumagawa nito.
/// Paalala: nasa code ang lock password, kaya proteksyon ito laban sa kusang pagpalit / pagbasa, hindi laban sa taong may access sa source code.
/// </summary>
public static class GamesLock
{
    public const string DefaultPassword = "CeronMatthewCalsena@123456789";
    private const string AppKey = "M@y121997";       // panloob na susi ng file (hindi ang lock password; pareho sa Slider_lapping\GamesLockFile.AppKey)

    public const string Folder = "settings";
    public const string FileName = "games_password.lock";

    private const int Rounds = 100_000;

    public static string? FilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), Folder, FileName);

    public const string NotSetMessage =
        "Games is LOCKED: no Games password has been set yet. Set it in Slider_lapping > Settings > Dashboard Games password " +
        "(use \"Reset Games password to default\" for the default password), then try again.";

    /// <summary>True kung may lock file na sa Server path. False = LOCKED ang Games. Walang ibinabato (hindi maabot = false).</summary>
    public static bool HasLockFile(string? serverPath)
    {
        try { var p = FilePath(serverPath); return p != null && File.Exists(p); }
        catch { return false; }
    }

    /// <summary>True kung tama ang password. Kapag mali o hindi ma-verify, nasa error ang dahilan.</summary>
    public static bool TryUnlock(string? serverPath, string? entered, out string error)
    {
        error = "";
        entered ??= "";
        var path = FilePath(serverPath);
        if (path == null || !Directory.Exists(serverPath!.Trim()))
        {
            error = "Cannot check the Games password: the Server path is not set or cannot be reached. Set it in Settings.";
            return false;
        }

        string stored;
        try
        {
            if (!File.Exists(path))
            {
                error = NotSetMessage;
                return false;                               // walang lock file = LOCKED ang Games
            }
            if (!TryRead(path, out stored))
            {
                error = "The Games password lock file is not valid (it was not made by Slider_lapping Settings). Games stays locked until the lock file is replaced.";
                return false;
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Games lock", ex);
            error = "Cannot read the Games password lock file: " + ex.Message;
            return false;
        }

        if (Same(entered, stored)) return true;
        error = "Wrong password.";
        return false;
    }

    private static bool Same(string a, string b)
    {
        var ha = SHA256.HashData(Encoding.UTF8.GetBytes(a));
        var hb = SHA256.HashData(Encoding.UTF8.GetBytes(b));
        return CryptographicOperations.FixedTimeEquals(ha, hb);
    }

    private static (byte[] Enc, byte[] Mac) Keys(byte[] salt)
    {
        var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(AppKey), salt, Rounds, HashAlgorithmName.SHA256, 64);
        return (k[..32], k[32..]);
    }

    private class LockFile
    {
        public int V { get; set; } = 1;
        public string Salt { get; set; } = "";
        public string Iv { get; set; } = "";
        public string Data { get; set; } = "";
        public string Mac { get; set; } = "";
        public string LockSalt { get; set; } = "";     // V2: salt ng lock password hash
        public string LockHash { get; set; } = "";     // V2: PBKDF2 hash ng lock password (ang Slider_lapping lang ang gumagamit)
    }

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>Basahin ang lock file. False kung sira o hindi ginawa gamit ang lock password.</summary>
    private static bool TryRead(string path, out string password)
    {
        password = "";
        try
        {
            var f = JsonSerializer.Deserialize<LockFile>(File.ReadAllText(path), Opt);
            if (f == null || (f.V != 1 && f.V != 2)) return false;
            var salt = Convert.FromBase64String(f.Salt);
            var iv = Convert.FromBase64String(f.Iv);
            var data = Convert.FromBase64String(f.Data);
            var mac = Convert.FromBase64String(f.Mac);
            var (encKey, macKey) = Keys(salt);

            var signed = iv.Concat(data);
            if (f.V == 2) signed = signed.Concat(Encoding.UTF8.GetBytes(f.LockSalt + "|" + f.LockHash));
            var expected = HMACSHA256.HashData(macKey, signed.ToArray());
            if (!CryptographicOperations.FixedTimeEquals(expected, mac)) return false;

            using var aes = Aes.Create();
            aes.Key = encKey;
            password = Encoding.UTF8.GetString(aes.DecryptCbc(data, iv, PaddingMode.PKCS7));
            return true;
        }
        catch (IOException) { throw; }                         // naka-lock / hindi maabot ang file: hindi ito "sira"
        catch (Exception ex)
        {
            DashLog.Error("Games lock read", ex);
            return false;
        }
    }
}
