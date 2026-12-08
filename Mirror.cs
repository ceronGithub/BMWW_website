using System.IO;
using System.Text;

namespace Slider_lapping;

/// <summary>Resulta ng pagsulat sa saving path at server path.</summary>
public record MirrorResult(bool SavingOk, bool ServerOk, string? Error)
{
    public bool AllOk => SavingOk && ServerOk;
}

/// <summary>
/// Golden rule (Sec 1.3): kung anong sinusulat sa Saving path ay sinusulat din sa Server path na may parehong istruktura.
///   Saving path: [Saving path]\[folder]\[Machine name]\[file]
///   Server path: [Server path]\sender\[PC name]\[Sender name]\[folder]\[file]   (ang sender folder na ang may pangalan ng PC)
/// Kapag hindi maabot ang Server path, nasa Saving path pa rin ang file; Resync() ang magkokopya nito sa server sa susunod.
/// </summary>
public static class Mirror
{
    public static string? SavingDir(AppSettings s, string folder)
    {
        var root = (s.SavingPath ?? "").Trim();
        return root.Length == 0 ? null : Path.Combine(root, folder, SettingsRules.MachineFolderName);
    }

    public static string? ServerDir(AppSettings s, string folder)
    {
        var sender = s.SenderFolder;
        return string.IsNullOrWhiteSpace(sender) ? null : Path.Combine(sender, folder);
    }

    /// <summary>
    /// Gumawa agad ng subfolder (hal. master_unit) sa Saving path at sa Sender folder ng Server path, kahit wala pang result.
    /// Gumagawa lang kapag naka-set ang path; hindi nagbabago ng laman. Ibabalik ang mga folder na bagong ginawa.
    /// </summary>
    public static int EnsureFolders(AppSettings s, params string[] folders)
    {
        int made = 0;
        foreach (var folder in folders)
        {
            foreach (var dir in new[] { SavingDir(s, folder), ServerDir(s, folder) })
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    if (Directory.Exists(dir)) continue;
                    Directory.CreateDirectory(dir);
                    made++;
                }
                catch { /* hindi maabot ngayon (hal. offline ang server): susubukan ulit sa susunod na scan */ }
            }
        }
        return made;
    }

    /// <summary>Isulat ang buong text sa saving at server (papalitan ang laman).</summary>
    public static MirrorResult Write(AppSettings s, string folder, string fileName, string text)
        => Apply(s, folder, fileName, p => File.WriteAllText(p, text, new UTF8Encoding(false)));

    /// <summary>Isulat ang binary (hal. .xlsx) sa saving at server; sa .tmp muna bago ipalit.</summary>
    public static MirrorResult WriteBytes(AppSettings s, string folder, string fileName, byte[] bytes)
        => Apply(s, folder, fileName, p => { var tmp = p + ".tmp"; File.WriteAllBytes(tmp, bytes); File.Move(tmp, p, true); });

    /// <summary>Gaya ng Write, pero sa .tmp muna isinusulat bago ipalit, para hindi masira ang file kapag naputol ang pagsulat.</summary>
    public static MirrorResult WriteSafe(AppSettings s, string folder, string fileName, string text)
        => Apply(s, folder, fileName, p =>
        {
            var temp = p + ".tmp";
            var bytes = new UTF8Encoding(false).GetBytes(text);
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            File.Move(temp, p, true);
        });

    /// <summary>Ikopya ang isang file (hal. larawan) sa saving at server sa ilalim ng folder, sa ibinigay na pangalan.</summary>
    public static MirrorResult CopyFile(AppSettings s, string folder, string fileName, string sourcePath)
        => Apply(s, folder, fileName, p =>
        {
            if (string.Equals(Path.GetFullPath(p), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase)) return;
            File.Copy(sourcePath, p, true);
        });

    /// <summary>Dagdagan ng isang linya ang dulo ng file sa saving at server.</summary>
    public static MirrorResult AppendLine(AppSettings s, string folder, string fileName, string line)
        => Apply(s, folder, fileName, p => File.AppendAllText(p, line + Environment.NewLine, new UTF8Encoding(false)));

    private static MirrorResult Apply(AppSettings s, string folder, string fileName, Action<string> write)
    {
        if (Uninstaller.Finished) return new MirrorResult(true, true, null);        // S4-26: tapos na ang uninstall
        bool savingOk = false, serverOk = false;
        string? error = null;

        var saving = SavingDir(s, folder);
        if (saving != null)
        {
            try
            {
                Directory.CreateDirectory(saving);
                write(Path.Combine(saving, fileName));
                savingOk = true;
            }
            catch (Exception ex) { error = "Saving path: " + ex.Message; }
        }

        var server = ServerDir(s, folder);
        if (server != null)
        {
            try
            {
                Directory.CreateDirectory(server);
                write(Path.Combine(server, fileName));
                serverOk = true;
            }
            catch (Exception ex) { error = (error == null ? "" : error + " | ") + "Server path: " + ex.Message; }
        }
        else
        {
            serverOk = true;    // walang Server path na naka-set = walang kailangang i-sync
        }

        return new MirrorResult(savingOk, serverOk, error);
    }

    /// <summary>
    /// Sec 1.4: ikopya sa Server path ang mga file ng Saving path na wala pa o mas luma sa server
    /// (kapag nabigo ang server dati). Hindi nagbubura. Ibabalik ang bilang na nakopya.
    /// </summary>
    public static int Resync(AppSettings s, params string[] folders)
    {
        int copied = 0;
        foreach (var folder in folders)
        {
            var from = SavingDir(s, folder);
            var to = ServerDir(s, folder);
            if (from == null || to == null || !Directory.Exists(from)) continue;

            try
            {
                Directory.CreateDirectory(to);
                foreach (var file in Directory.EnumerateFiles(from))
                {
                    var target = Path.Combine(to, Path.GetFileName(file));
                    if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(file)) continue;
                    File.Copy(file, target, true);
                    copied++;
                }
            }
            catch { /* hindi pa maabot ang server; subukan ulit sa susunod */ }
        }
        return copied;
    }
}
