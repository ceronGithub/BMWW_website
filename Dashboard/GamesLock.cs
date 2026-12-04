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
/// Ang tanging paraan para palitan ang password ng Games ay palitan ang lock file (games_lock.bat, hinihingi ang lock password).
/// Kapag wala pang lock file, ginagawa ito ng Dashboard gamit ang default password.
/// Paalala: nasa code ang lock password, kaya proteksyon ito laban sa kusang pagpalit / pagbasa, hindi laban sa taong may access sa source code.
/// </summary>
public static class GamesLock
{
    public const string DefaultPassword = "CeronMatthewCalsena@123456789";
    private const string LockPassword = "M@y121997";

    public const string Folder = "settings";
    public const string FileName = "games_password.lock";

    private const int Rounds = 100_000;

    public static string? FilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), Folder, FileName);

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
                // Wala pang lock file: gawin gamit ang default password. Kung hindi maisulat, default pa rin ang password.
                Write(path, DefaultPassword);
                stored = DefaultPassword;
            }
            else
            {
                if (!TryRead(path, out stored))
                {
                    error = "The Games password lock file is not valid (it was not made with the lock password). Games stays locked until the lock file is replaced.";
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Games lock", ex);
            if (File.Exists(path)) { error = "Cannot read the Games password lock file: " + ex.Message; return false; }
            stored = DefaultPassword;                         // hindi maisulat ang bagong file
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
        var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(LockPassword), salt, Rounds, HashAlgorithmName.SHA256, 64);
        return (k[..32], k[32..]);
    }

    private class LockFile
    {
        public int V { get; set; } = 1;
        public string Salt { get; set; } = "";
        public string Iv { get; set; } = "";
        public string Data { get; set; } = "";
        public string Mac { get; set; } = "";
    }

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    /// <summary>Isulat ang lock file (pansamantalang file muna, saka palitan).</summary>
    private static void Write(string path, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var iv = RandomNumberGenerator.GetBytes(16);
        var (encKey, macKey) = Keys(salt);

        using var aes = Aes.Create();
        aes.Key = encKey;
        var data = aes.EncryptCbc(Encoding.UTF8.GetBytes(password), iv, PaddingMode.PKCS7);
        var mac = HMACSHA256.HashData(macKey, iv.Concat(data).ToArray());

        var body = JsonSerializer.Serialize(new LockFile
        {
            Salt = Convert.ToBase64String(salt), Iv = Convert.ToBase64String(iv),
            Data = Convert.ToBase64String(data), Mac = Convert.ToBase64String(mac)
        }, Opt);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, body, new UTF8Encoding(false));
        File.Move(temp, path, true);
    }

    /// <summary>Basahin ang lock file. False kung sira o hindi ginawa gamit ang lock password.</summary>
    private static bool TryRead(string path, out string password)
    {
        password = "";
        try
        {
            var f = JsonSerializer.Deserialize<LockFile>(File.ReadAllText(path), Opt);
            if (f == null || f.V != 1) return false;
            var salt = Convert.FromBase64String(f.Salt);
            var iv = Convert.FromBase64String(f.Iv);
            var data = Convert.FromBase64String(f.Data);
            var mac = Convert.FromBase64String(f.Mac);
            var (encKey, macKey) = Keys(salt);

            var expected = HMACSHA256.HashData(macKey, iv.Concat(data).ToArray());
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
