using System.Diagnostics;
using System.IO;

namespace BMWW;

/// <summary>Isang buburaing bagay (folder o file) sa listahan ng uninstaller.</summary>
public record UninstallItem(string Group, string Path, bool IsDirectory, int Files, long Bytes);

/// <summary>Listahan ng buburahin. Ginagawa muna ito at ipinapakita sa user bago magbura ng kahit ano.</summary>
public class UninstallPlan
{
    public List<UninstallItem> Items { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>Kung may laman, HINDI itutuloy ang uninstall (hal. delikadong path).</summary>
    public string? Blocked { get; set; }
    /// <summary>Ang Saving path (buong path); hindi ito kailanman binubura, mga laman lang.</summary>
    public string? SavingRoot { get; set; }
    public int TotalFiles => Items.Sum(i => i.Files);
    public long TotalBytes => Items.Sum(i => i.Bytes);
}

public class UninstallResult
{
    public int Deleted { get; set; }
    public List<string> Errors { get; } = new();
    public bool Complete => Errors.Count == 0;
}

/// <summary>
/// S4-26 - TDK-TPC UNINSTALLER. Binubura ang LAHAT ng ginawa ng app para sa PC na ito, para hindi na manual ang pagbura
/// bago i-uninstall ang app:
///   Saving path : [Saving]\...\[PC name]\ (lahat ng folder na ang pangalan ay ang PC name, hanggang 3 antas ang lalim)
///                 at ang [Saving]\BMWW_settings.json
///   Server path : [Server]\sender\[PC name]\[Sender name]\ (ang sender folder ng PC na ito lang; hindi ginagalaw ang ibang PC / machine)
///   PC          : %AppData%\BMWW (pointer, settings, BAT data), Startup / Desktop shortcut ng mga BAT at ng app
///   BAT         : Sender_Sync, machine_status_detector, endorsement_updater (huminto + inalis sa startup)
/// HINDI ginagalaw: ang Data sources, ang mga file sa labas ng mga nasa itaas, at [Server]\settings (shared ng lahat ng PC).
/// DELIKADO: permanent ang pagbura. Kaya may listahan muna at kailangang i-type ang pangalan ng PC (UninstallWindow).
/// </summary>
public static class Uninstaller
{
    private const string SettingsFileName = "BMWW_settings.json";

    /// <summary>True pagkatapos ng uninstall: wala nang sinusulat ang app (SettingsService.Save) para hindi mabuhay ulit ang mga file.</summary>
    public static bool Finished { get; private set; }

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW");

    private static string Machine => SettingsRules.MachineFolderName;

    // ---------------------------------------------------------------- PLAN

    public static UninstallPlan BuildPlan(AppSettings s)
    {
        var plan = new UninstallPlan();
        var protectedPaths = new[] { s.DataSource1, s.DataSource2, s.DataSource3, s.DataSource4 }
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(SafeFull).Where(p => p != null).Select(p => p!).ToList();

        // ---- Saving path
        var saving = (s.SavingPath ?? "").Trim();
        if (saving.Length > 0 && Directory.Exists(saving))
        {
            var root = SafeFull(saving)!;
            plan.SavingRoot = root;
            if (string.Equals(Path.GetPathRoot(root)?.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                plan.Blocked = "The Saving path is a drive root. The uninstaller will not run on it. Set a normal folder in Settings first.";
                return plan;
            }
            foreach (var dir in FindMachineFolders(root, 1))
            {
                if (Overlaps(dir, protectedPaths))
                {
                    plan.Notes.Add($"Skipped (it is, or contains, a Data source): {dir}");
                    continue;
                }
                var (files, bytes) = Measure(dir);
                plan.Items.Add(new UninstallItem("Saving path", dir, true, files, bytes));
            }
            var settingsFile = Path.Combine(root, SettingsFileName);
            if (File.Exists(settingsFile))
                plan.Items.Add(new UninstallItem("Saving path", settingsFile, false, 1, new FileInfo(settingsFile).Length));
        }
        else if (saving.Length > 0) plan.Notes.Add("The Saving path cannot be reached; nothing to delete there.");

        // ---- Server path (sender folder ng PC na ito lang)
        var sender = s.SenderFolder;
        if (!string.IsNullOrWhiteSpace(server(s)) && sender != null)
        {
            var full = SafeFull(sender);
            var pcName = full == null ? "" : Path.GetFileName(Path.GetDirectoryName(full) ?? "");
            if (full == null || !string.Equals(pcName, Machine, StringComparison.OrdinalIgnoreCase))
                plan.Notes.Add("Server path: the sender folder does not match this PC name, so it was not touched.");
            else if (Overlaps(full, protectedPaths))
                plan.Notes.Add($"Skipped (it is, or contains, a Data source): {full}");
            else if (Directory.Exists(full))
            {
                var (files, bytes) = Measure(full);
                plan.Items.Add(new UninstallItem("Server path", full, true, files, bytes));
            }
            else plan.Notes.Add("Server path: this PC has no sender folder (nothing to delete there).");
        }
        else if (!string.IsNullOrWhiteSpace(server(s))) plan.Notes.Add("Server path: no valid Sender name is set, so the sender folder cannot be found.");

        // ---- Sa PC na ito
        if (Directory.Exists(AppDataDir))
        {
            var (files, bytes) = Measure(AppDataDir);
            plan.Items.Add(new UninstallItem("This PC", AppDataDir, true, files, bytes));
        }
        foreach (var f in ShortcutFiles().Where(File.Exists))
            plan.Items.Add(new UninstallItem("This PC", f, false, 1, SafeLength(f)));

        plan.Notes.Add("BATs (Sender_Sync, machine_status_detector, endorsement_updater) are stopped and removed from Windows Startup.");
        plan.Notes.Add("Not touched: the Data sources, [Server path]\\settings (shared by all PCs), and other PCs / machines on the Server path.");
        return plan;

        static string server(AppSettings st) => (st.ServerPath ?? "").Trim();
    }

    private static IEnumerable<string> FindMachineFolders(string dir, int depth)
    {
        IEnumerable<string> children;
        try { children = Directory.EnumerateDirectories(dir).ToList(); }
        catch { yield break; }

        foreach (var c in children)
        {
            try { if ((File.GetAttributes(c) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
            var name = Path.GetFileName(c);
            if (depth >= 2 && string.Equals(name, Machine, StringComparison.OrdinalIgnoreCase))
            {
                yield return c;     // hindi na bababa sa loob
                continue;
            }
            if (depth < 3)
                foreach (var m in FindMachineFolders(c, depth + 1)) yield return m;
        }
    }

    private static IEnumerable<string> ShortcutFiles()
    {
        var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Path.Combine(startup, "TDK-TPC Status Detector.vbs");
        yield return Path.Combine(startup, "TDK-TPC Endorsement Updater.vbs");
        yield return Path.Combine(startup, "TDK-TPC Excel Restyle.vbs");
        yield return Path.Combine(startup, "TDK-TPC Monitor.vbs");
        yield return Path.Combine(startup, "TDK-TPC Update Watcher.vbs");
        yield return Path.Combine(startup, "Sender Sync.lnk");
        yield return Path.Combine(desktop, "Sender Sync.lnk");
        yield return Path.Combine(desktop, "TDK-TPC.lnk");
    }

    private static string? SafeFull(string? p)
    {
        try { return string.IsNullOrWhiteSpace(p) ? null : Path.GetFullPath(p.Trim()).TrimEnd('\\'); }
        catch { return null; }
    }

    private static long SafeLength(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

    /// <summary>True kung ang path ay data source, nasa loob nito, o naglalaman nito.</summary>
    private static bool Overlaps(string path, List<string> protectedPaths)
    {
        var p = path.TrimEnd('\\') + "\\";
        foreach (var d in protectedPaths)
        {
            var q = d.TrimEnd('\\') + "\\";
            if (p.StartsWith(q, StringComparison.OrdinalIgnoreCase) || q.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static (int files, long bytes) Measure(string dir)
    {
        int files = 0; long bytes = 0;
        foreach (var f in EnumerateFiles(dir))
        {
            files++;
            bytes += SafeLength(f);
        }
        return (files, bytes);
    }

    private static IEnumerable<string> EnumerateFiles(string dir)
    {
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try { return Directory.EnumerateFiles(dir, "*", opt); }
        catch { return Array.Empty<string>(); }
    }

    // ---------------------------------------------------------------- RUN

    /// <summary>
    /// Ibura ang lahat ng nasa plan. Ang progress ay (tapos, kabuuan, text). Hindi humihinto sa isang error: ang mga hindi nabura
    /// (hal. nakabukas ang file) ay nasa Errors at ang uninstall ay hindi ituturing na kumpleto.
    /// </summary>
    public static UninstallResult Run(UninstallPlan plan, IProgress<(int done, int total, string text)> progress)
    {
        var result = new UninstallResult();
        if (plan.Blocked != null) { result.Errors.Add(plan.Blocked); return result; }

        int total = Math.Max(1, plan.TotalFiles + plan.Items.Count + 2);
        int done = 0;
        void Step(string text) { done++; if (done % 20 == 0 || done == total) progress.Report((Math.Min(done, total), total, text)); }

        // 1) ihinto ang mga BAT at alisin sa startup, para hindi sila magsulat ulit habang nagbubura
        progress.Report((0, total, "Stopping the BATs..."));
        StopBatProcesses();
        done++;

        // 2) saving at server muna, pagkatapos ang local data ng PC (kasama ang pointer at BAT data) at ang mga shortcut
        foreach (var group in new[] { "Saving path", "Server path", "This PC" })
        {
            foreach (var item in plan.Items.Where(i => i.Group == group))
            {
                progress.Report((done, total, $"Deleting {item.Path}"));
                if (item.IsDirectory) DeleteDirectory(item.Path, result, Step);
                else DeleteFile(item.Path, result, Step);
                done++;

                if (group == "Saving path" && item.IsDirectory) RemoveEmptyParents(Path.GetDirectoryName(item.Path), plan, result);
                if (group == "Server path" && item.IsDirectory) RemoveEmptyParents(Path.GetDirectoryName(item.Path), plan, result, serverSide: true);
            }
        }

        progress.Report((total, total, result.Complete ? "Done." : "Finished with errors."));
        if (result.Complete) Finished = true;
        return result;
    }

    private static void DeleteDirectory(string dir, UninstallResult r, Action<string> step)
    {
        foreach (var f in EnumerateFiles(dir).ToList())
        {
            DeleteFile(f, r, step);
        }
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception ex) { r.Errors.Add($"{dir}: {ex.Message}"); }
    }

    private static void DeleteFile(string file, UninstallResult r, Action<string> step)
    {
        try
        {
            if (File.Exists(file))
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                r.Deleted++;
            }
        }
        catch (Exception ex) { r.Errors.Add($"{file}: {ex.Message}"); }
        step(file);
    }

    /// <summary>
    /// Alisin ang mga walang-laman na parent folder pagkatapos magbura (hal. [Saving]\Correlation\Master kapag walang ibang machine).
    /// Hindi kailanman ginagalaw ang mismong Saving path, ang Server path o ang folder na "sender"; ang walang-laman na [PC name]
    /// sa server lang ang inaalis. Directory.Delete na hindi recursive: kapag may laman pa, hindi mabubura (ligtas).
    /// </summary>
    private static void RemoveEmptyParents(string? dir, UninstallPlan plan, UninstallResult r, bool serverSide = false)
    {
        int guard = 0;
        while (!string.IsNullOrEmpty(dir) && guard++ < 4)
        {
            try
            {
                if (serverSide && string.Equals(Path.GetFileName(dir), "sender", StringComparison.OrdinalIgnoreCase)) break;
                if (!Directory.Exists(dir) || Directory.EnumerateFileSystemEntries(dir).Any()) break;
                if (!serverSide && IsSavingRoot(dir, plan)) break;
                Directory.Delete(dir, false);
                dir = Path.GetDirectoryName(dir);
            }
            catch { break; }
        }
    }

    private static bool IsSavingRoot(string dir, UninstallPlan plan) =>
        plan.SavingRoot == null || string.Equals(SafeFull(dir), plan.SavingRoot, StringComparison.OrdinalIgnoreCase);

    /// <summary>Ihinto ang mga BAT process (hindi ang app mismo) gamit ang command line nila.</summary>
    private static void StopBatProcesses()
    {
        try
        {
            var me = Environment.ProcessId;
            const string filter =
                "$_.ProcessId -ne {0} -and $_.ProcessId -ne $PID -and ($_.CommandLine -like '*machine_status_detector.ps1*' -or " +
                "$_.CommandLine -like '*Sender_Sync.bat*' -or $_.CommandLine -like '*SenderSyncHidden*' -or " +
                "$_.CommandLine -like '*endorsement_updater.bat*' -or $_.CommandLine -like '*--endorsement-updater*')";
            var script = "Get-CimInstance Win32_Process | Where-Object { " + string.Format(filter, me) +
                         " } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }";
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + script.Replace("\"", "\\\"") + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
        }
        catch { /* kung hindi maihinto, ang mga file na nakabukas ay lalabas sa errors */ }
    }
}
