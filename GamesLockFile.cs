using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Games password ng Dashboard at ang LOCK password nito. Ang Slider_lapping Settings lang ang makakapag-set ng dalawa.
/// File: [Server path]\settings\games_password.lock (V2; ang V1 na lumang file ay tinatanggap at ginagawang V2 sa unang pagsulat).
///  - Ang Games password ay naka-encrypt (AES-256-CBC + HMAC-SHA256, key galing sa AppKey) para mabasa ng Dashboard (Dashboard\GamesLock.cs).
///  - Ang lock password ay hindi naka-save mismo: LockSalt + LockHash (PBKDF2-SHA256). Kasama ito sa MAC. Ang Dashboard ay hindi ginagamit ito.
///  - Para magpalit ng Games password o lock password, kailangang tama ang kasalukuyang lock password.
///  - Kapag walang LockHash (walang file o lumang V1), ang lock password ay ang DefaultLockPassword.
/// </summary>
public static class GamesLockFile
{
    /// <summary>Default na password para ma-access ang Games sa Dashboard (kapareho ng Dashboard\GamesLock.DefaultPassword).</summary>
    public const string DefaultGamesPassword = "CeronMatthewCalsena@123456789";

    /// <summary>Lock password hangga't hindi pa napapalitan sa Settings.</summary>
    public const string DefaultLockPassword = "M@y121997";

    /// <summary>Panloob na susi ng file (kapareho ng Dashboard\GamesLock.AppKey). Hindi ito ang lock password.</summary>
    private const string AppKey = "M@y121997";

    public const int MinLength = 4;

    private const int Rounds = 100_000;
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string? FilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), "settings", "games_password.lock");

    private class LockFile
    {
        public int V { get; set; } = 2;
        public string Salt { get; set; } = "";
        public string Iv { get; set; } = "";
        public string Data { get; set; } = "";
        public string Mac { get; set; } = "";
        public string LockSalt { get; set; } = "";
        public string LockHash { get; set; } = "";
    }

    /// <summary>Exists = may file; Valid = nabasa at tama ang MAC; Password = Games password sa file; LockSalt / LockHash = ng lock password (blangko = default).</summary>
    public record State(bool Exists, bool Valid, string Password, string LockSalt, string LockHash);

    private static (byte[] Enc, byte[] Mac) Keys(byte[] salt)
    {
        var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(AppKey), salt, Rounds, HashAlgorithmName.SHA256, 64);
        return (k[..32], k[32..]);
    }

    private static string HashLock(string lockPassword, string saltB64) =>
        Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(lockPassword), Convert.FromBase64String(saltB64), Rounds, HashAlgorithmName.SHA256, 32));

    private static IEnumerable<byte> Signed(byte[] iv, byte[] data, LockFile f)
    {
        var s = iv.Concat(data);
        return f.V == 2 ? s.Concat(Encoding.UTF8.GetBytes(f.LockSalt + "|" + f.LockHash)) : s;
    }

    /// <summary>Basahin ang file. Walang file = (false, true, default, "", ""). Ang IOException (hindi maabot ang server) ay ibinabato.</summary>
    public static State Read(string? serverPath)
    {
        var path = FilePath(serverPath);
        if (path == null || !File.Exists(path)) return new State(false, true, DefaultGamesPassword, "", "");
        try
        {
            var f = JsonSerializer.Deserialize<LockFile>(File.ReadAllText(path), Opt);
            if (f == null || (f.V != 1 && f.V != 2)) return new State(true, false, "", "", "");
            var salt = Convert.FromBase64String(f.Salt);
            var iv = Convert.FromBase64String(f.Iv);
            var data = Convert.FromBase64String(f.Data);
            var mac = Convert.FromBase64String(f.Mac);
            var (encKey, macKey) = Keys(salt);

            var expected = HMACSHA256.HashData(macKey, Signed(iv, data, f).ToArray());
            if (!CryptographicOperations.FixedTimeEquals(expected, mac)) return new State(true, false, "", "", "");

            using var aes = Aes.Create();
            aes.Key = encKey;
            var pw = Encoding.UTF8.GetString(aes.DecryptCbc(data, iv, PaddingMode.PKCS7));
            return f.V == 2 ? new State(true, true, pw, f.LockSalt, f.LockHash) : new State(true, true, pw, "", "");
        }
        catch (IOException) { throw; }
        catch { return new State(true, false, "", "", ""); }
    }

    /// <summary>True kung tama ang lock password (walang LockHash = DefaultLockPassword).</summary>
    public static bool CheckLock(State state, string entered)
    {
        entered ??= "";
        if (state.LockHash.Length == 0 || state.LockSalt.Length == 0) return entered == DefaultLockPassword;
        var a = Convert.FromBase64String(HashLock(entered, state.LockSalt));
        var b = Convert.FromBase64String(state.LockHash);
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>Isulat ang file (V2): Games password + hash ng lock password. Pansamantalang file muna, saka palitan.</summary>
    public static void Write(string serverPath, string gamesPassword, string lockPassword)
    {
        var path = FilePath(serverPath) ?? throw new InvalidOperationException("Server path is not set.");
        var salt = RandomNumberGenerator.GetBytes(16);
        var iv = RandomNumberGenerator.GetBytes(16);
        var (encKey, macKey) = Keys(salt);

        using var aes = Aes.Create();
        aes.Key = encKey;
        var data = aes.EncryptCbc(Encoding.UTF8.GetBytes(gamesPassword), iv, PaddingMode.PKCS7);

        var f = new LockFile
        {
            V = 2,
            Salt = Convert.ToBase64String(salt), Iv = Convert.ToBase64String(iv), Data = Convert.ToBase64String(data),
            LockSalt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)),
        };
        f.LockHash = HashLock(lockPassword, f.LockSalt);
        f.Mac = Convert.ToBase64String(HMACSHA256.HashData(macKey, Signed(iv, data, f).ToArray()));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(f, Opt), new UTF8Encoding(false));
        File.Move(temp, path, true);
    }
}
