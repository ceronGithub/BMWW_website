using System.IO;

namespace Dashboard;

/// <summary>Saving path at Receiver path ng Dashboard (user ang pipili). Nasa receiver_paths.txt (linya 1 = Saving, 2 = Receiver),
/// binabasa rin ng dashboard_receiver_reader.ps1. Bawat file na sinusulat ng Dashboard ay may kopya sa [Saving]\dashboard.</summary>
public static class DashSaving
{
    private static string ConfigFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "receiver_paths.txt");

    public static (string Saving, string Receiver) Load()
    {
        try
        {
            var l = File.Exists(ConfigFile) ? File.ReadAllLines(ConfigFile) : Array.Empty<string>();
            return (l.ElementAtOrDefault(0)?.Trim() ?? "", l.ElementAtOrDefault(1)?.Trim() ?? "");
        }
        catch (Exception ex) { DashLog.Error("Read receiver paths", ex); return ("", ""); }
    }

    public static void Save(string saving, string receiver)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
        File.WriteAllLines(ConfigFile, new[] { saving, receiver });
    }

    /// <summary>Kopya ng bagong sulat na file sa tamang subfolder ng Saving path.
    /// Hindi pinipigilan ang orihinal na pag-save kapag pumalpak.</summary>
    public static void Copy(string file)
    {
        var name = Path.GetFileName(file);
        var ext = Path.GetExtension(file).ToLowerInvariant();
        var sub = file.Contains("endorsement", StringComparison.OrdinalIgnoreCase) ? "endorsement"
                : name.Contains("targeting", StringComparison.OrdinalIgnoreCase) || file.Contains(Path.DirectorySeparatorChar + "targeting" + Path.DirectorySeparatorChar) ? "targeting"
                : ext == ".xlsx" ? "excel"
                : "lot_tracking";
        CopyTo(sub, file);
    }

    private static DateTime _lastSync;
    private static int _syncing;

    /// <summary>Settings, log at endorsement: kinokopya ang bago o nagbago (background, hindi mas madalas sa 30 segundo).</summary>
    public static Task SyncAsync(string server)
    {
        if (DateTime.UtcNow - _lastSync < TimeSpan.FromSeconds(30) || Interlocked.Exchange(ref _syncing, 1) == 1) return Task.CompletedTask;
        _lastSync = DateTime.UtcNow;
        return Task.Run(() =>
        {
            try
            {
                var data = Path.GetDirectoryName(ConfigFile)!;
                CopyTo("settings", Path.Combine(data, "dashboard_settings.json"));
                CopyTo("settings", ConfigFile);
                CopyTo("settings", TdkTpc.Update.UpdateSource.FilePath);
                if (Directory.Exists(data))
                    foreach (var log in Directory.GetFiles(data, "*.log")) CopyTo("logs", log);

                if (server.Length == 0) return;
                var root = Path.Combine(server, "endorsement");
                if (!Directory.Exists(root)) return;
                foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    var n = Path.GetFileName(f);
                    if (n.StartsWith("~$") || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    CopyTo("endorsement", f, Path.GetRelativePath(root, f));
                }
            }
            catch (Exception ex) { DashLog.Error("Sync to Saving path", ex); }
            finally { Interlocked.Exchange(ref _syncing, 0); }
        });
    }

    private static void CopyTo(string sub, string file, string? rel = null)
    {
        try
        {
            var saving = Load().Saving;
            if (saving.Length == 0 || !Directory.Exists(saving) || !File.Exists(file)) return;
            var full = Path.GetFullPath(file);
            if (rel == null)
            {
                // May PC\Sender folder kapag galing sa sender para hindi magpatungan ang magkakapangalan
                var parts = full.Split(Path.DirectorySeparatorChar);
                var at = Array.FindLastIndex(parts, p => p.Equals("sender", StringComparison.OrdinalIgnoreCase));
                rel = at >= 0 && at + 3 < parts.Length
                    ? Path.Combine(parts[at + 1], parts[at + 2], Path.GetFileName(full))
                    : Path.GetFileName(full);
            }
            var target = Path.Combine(saving, sub, rel);
            var old = new FileInfo(target);
            var now = new FileInfo(full);
            if (old.Exists && old.Length == now.Length && old.LastWriteTimeUtc >= now.LastWriteTimeUtc) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(full, target, true);
        }
        catch (Exception ex) { if (sub != "logs") DashLog.Error("Copy to Saving path", ex); }
    }
}
