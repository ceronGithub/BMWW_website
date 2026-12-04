using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Games password ng Dashboard, ginagawa / pinapalitan mula sa Slider_lapping Settings.
/// Ang file ay [Server path]\settings\games_password.lock, kapareho ng format ng Dashboard\GamesLock.cs
/// (PBKDF2-SHA256 100000 rounds, AES-256-CBC, HMAC-SHA256; ang key ay galing sa LOCK password).
/// Ang Dashboard ang bumabasa nito kapag binubuksan ang Games.
/// </summary>
public static class GamesLockFile
{
    /// <summary>Default na password para ma-access ang Games sa Dashboard (kapareho ng Dashboard\GamesLock.DefaultPassword).</summary>
    public const string DefaultGamesPassword = "CeronMatthewCalsena@123456789";

    /// <summary>Lock password: kailangan para mapalitan ang Games password (kapareho ng Dashboard\GamesLock.LockPassword).</summary>
    public const string LockPassword = "M@y121997";

    public const int MinLength = 4;

    private const int Rounds = 100_000;
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string? FilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), "settings", "games_password.lock");

    private class LockFile
    {
        public int V { get; set; } = 1;
        public string Salt { get; set; } = "";
        public string Iv { get; set; } = "";
        public string Data { get; set; } = "";
        public string Mac { get; set; } = "";
    }

    private static (byte[] Enc, byte[] Mac) Keys(string lockPassword, byte[] salt)
    {
        var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(lockPassword), salt, Rounds, HashAlgorithmName.SHA256, 64);
        return (k[..32], k[32..]);
    }

    /// <summary>
    /// Basahin ang kasalukuyang Games password gamit ang lock password.
    /// Exists = may file; Unlocked = tama ang lock password (o walang file pa); Password = laman ng file.
    /// </summary>
    public static (bool Exists, bool Unlocked, string Password) Read(string? serverPath, string lockPassword)
    {
        var path = FilePath(serverPath);
        if (path == null || !File.Exists(path)) return (false, true, DefaultGamesPassword);
        try
        {
            var f = JsonSerializer.Deserialize<LockFile>(File.ReadAllText(path), Opt);
            if (f == null || f.V != 1) return (true, false, "");
            var salt = Convert.FromBase64String(f.Salt);
            var iv = Convert.FromBase64String(f.Iv);
            var data = Convert.FromBase64String(f.Data);
            var mac = Convert.FromBase64String(f.Mac);
            var (encKey, macKey) = Keys(lockPassword, salt);

            var expected = HMACSHA256.HashData(macKey, iv.Concat(data).ToArray());
            if (!CryptographicOperations.FixedTimeEquals(expected, mac)) return (true, false, "");

            using var aes = Aes.Create();
            aes.Key = encKey;
            return (true, true, Encoding.UTF8.GetString(aes.DecryptCbc(data, iv, PaddingMode.PKCS7)));
        }
        catch (IOException) { throw; }
        catch { return (true, false, ""); }
    }

    /// <summary>Isulat ang lock file (pansamantalang file muna, saka palitan).</summary>
    public static void Write(string serverPath, string gamesPassword, string lockPassword)
    {
        var path = FilePath(serverPath) ?? throw new InvalidOperationException("Server path is not set.");
        var salt = RandomNumberGenerator.GetBytes(16);
        var iv = RandomNumberGenerator.GetBytes(16);
        var (encKey, macKey) = Keys(lockPassword, salt);

        using var aes = Aes.Create();
        aes.Key = encKey;
        var data = aes.EncryptCbc(Encoding.UTF8.GetBytes(gamesPassword), iv, PaddingMode.PKCS7);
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
}
