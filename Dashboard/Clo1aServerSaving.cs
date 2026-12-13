// FILE:    Dashboard\Clo1aServerSaving.cs
// PURPOSE: SRV-01: kinokopya ang master_standard at correlation ng CLO1A Saving path papunta sa [Server]\CLO1A\_saving\[PC]\ (isang direksyon: Saving -> Server).
// DEPENDS: DashLog, Clo1aSaving, Clo1aMasterStandard.FolderName
// VERSION: v1 | 2026-12-13 | bago (SRV-01: CLO1A Saving -> Server, option B)
using System.IO;

namespace Dashboard;

/// <summary>
/// Mirror ng CLO1A Saving path sa Server, para makita ng viewer PC (Server path lang ang itinakda) ang master standard at ang correlation Excel.
/// Layout (option B, kapareho ng Saving path):
///   [Server]\CLO1A\_saving\[PC]\master_standard\...
///   [Server]\CLO1A\_saving\[PC]\correlation\[petsa]\[petsa]_[DS|NS]_master_correlation.xlsx  (kasama ang _data\[DS|NS]\[machine].json)
/// Mga patakaran:
///  - Isang direksyon lang: Saving -> Server. Hindi ginagalaw ang Saving.
///  - Isinusulat muna sa [pangalan].[6 letra].part sa mismong folder ng destination, saka File.Move (atomic); hindi kailanman nababasa ang kalahating file.
///  - Bago o nagbago lang ang kokopyahin (laki + date modified); ang kopya ay may parehong date modified ng source, kaya walang dobleng kopya.
///  - Walang binubura sa Server.
///  - Hindi nagka-crash: kapag hindi maabot ang Server, ilo-log (isang beses kada pagbabago ng estado) at uulitin sa susunod na ikot.
///  - Excel na bukas (may ~$ lock file sa tabi, o sharing violation): lalaktawan at uulitin sa susunod na ikot.
///  - Ang pangalan ng PC ay ang pangalan ng folder (galing saan ang kopya).
/// Ang viewer PC ay walang CLO1A Saving path, kaya walang ginagawa ang klaseng ito roon.
/// </summary>
public static class Clo1aServerSaving
{
    /// <summary>Subfolder sa [Server]\CLO1A kung saan nakalagay ang mirror ng Saving path ng bawat PC.</summary>
    public const string FolderName = "_saving";

    private const string CorrelationFolder = "correlation";
    private const string AutoMutexName = @"Local\BMWW-Dashboard.Clo1aServerSaving";
    private const int MinSeconds = 15;                      // hindi mas madalas sa 15 segundo (maraming tumatawag: watcher at Dashboard window)
    private const int ModifiedToleranceSeconds = 2;         // SMB / FAT ay hindi eksakto ang oras

    private static readonly object Gate = new();
    private static DateTime _lastRun = DateTime.MinValue;
    private static string _lastState = "";                  // para hindi paulit-ulit ang log

    /// <summary>Pangalan ng PC na ginagamit sa folder (ligtas sa Windows path).</summary>
    public static string PcName
    {
        get
        {
            var name = Environment.MachineName;
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length == 0 ? "PC" : name;
        }
    }

    /// <summary>Ang destination ng PC na ito: [Server]\CLO1A\_saving\[PC].</summary>
    public static string DestinationRoot(string server) => Path.Combine(server, "CLO1A", FolderName, PcName);

    /// <summary>Tawag mula sa UI thread (hindi hinaharangan ang UI).</summary>
    public static void RunInBackground(string server)
    {
        if (string.IsNullOrWhiteSpace(server)) return;
        _ = Task.Run(() => Run(server));
    }

    /// <summary>
    /// Isang ikot ng pagkokopya. Ibinabalik ang bilang ng file na naisulat sa Server. Walang itinatapon na exception.
    /// Walang ginagawa kung walang CLO1A Saving path (viewer PC), walang Server path, o kapag may ibang proseso na kumokopya.
    /// </summary>
    public static int Run(string server)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(server)) return 0;
            var saving = Clo1aSaving.Load();
            if (saving.Length == 0) return 0;                // viewer PC: walang Saving path, walang kokopyahin

            lock (Gate)
            {
                if ((DateTime.Now - _lastRun).TotalSeconds < MinSeconds) return 0;
                _lastRun = DateTime.Now;
            }

            using var mutex = new System.Threading.Mutex(false, AutoMutexName);
            bool got;
            try { got = mutex.WaitOne(0); }
            catch (System.Threading.AbandonedMutexException) { got = true; }
            if (!got) return 0;                              // ibang proseso (watcher / window) ang kumokopya
            try { return Mirror(saving, server); }
            finally { try { mutex.ReleaseMutex(); } catch { /* hindi hawak */ } }
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A saving to server", ex);
            return 0;
        }
    }

    private static int Mirror(string saving, string server)
    {
        // Ang Server path mismo ay hindi gagawin dito; kapag hindi maabot, ituloy sa susunod na ikot.
        bool reachable;
        try { reachable = Directory.Exists(server) && Directory.Exists(saving); }
        catch { reachable = false; }
        if (!reachable)
        {
            State("unreachable", "Server path or Saving path is not reachable; will retry. Server: " + server + " | Saving: " + saving);
            return 0;
        }

        var dest = DestinationRoot(server);
        int copied = 0, skippedOpen = 0, failed = 0;
        try { Directory.CreateDirectory(dest); }
        catch (Exception ex)
        {
            State("nodest", "Cannot create " + dest + ": " + ex.Message);
            return 0;
        }

        foreach (var folder in new[] { Clo1aMasterStandard.FolderName, CorrelationFolder })
        {
            var srcDir = Path.Combine(saving, folder);
            if (!Directory.Exists(srcDir)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
                DashLog.Error("CLO1A saving to server (list " + folder + ")", ex);
                continue;
            }

            foreach (var src in files)
            {
                var name = Path.GetFileName(src);
                if (IsTemporary(name)) continue;             // ~$ lock file, .tmp / .part
                var rel = Path.GetRelativePath(saving, src);
                var target = Path.Combine(dest, rel);
                switch (CopyIfNew(src, target))
                {
                    case Outcome.Copied: copied++; break;
                    case Outcome.Busy: skippedOpen++; break;
                    case Outcome.Failed: failed++; break;
                }
            }
        }

        if (copied > 0) DashLog.Info("CLO1A saving to server", copied + " file(s) copied to " + dest);
        if (skippedOpen > 0 || failed > 0) State("partial", skippedOpen + " file(s) open in Excel and " + failed + " failed; will retry.");
        else State("ok", "");
        return copied;
    }

    private enum Outcome { Same, Copied, Busy, Failed }

    private static bool IsTemporary(string name)
        => name.StartsWith("~$", StringComparison.Ordinal)
           || name.Contains(".tmp", StringComparison.OrdinalIgnoreCase)
           || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);

    /// <summary>May ~$ lock file ng Excel sa tabi (ang pangalan ay "~$" + pangalan ng file; maaaring putol ang simula kapag mahaba).</summary>
    private static bool HasExcelLock(string src)
    {
        try
        {
            var name = Path.GetFileName(src);
            foreach (var lk in Directory.EnumerateFiles(Path.GetDirectoryName(src)!, "~$*"))
            {
                var rest = Path.GetFileName(lk)[2..];
                if (rest.Length > 0 && name.EndsWith(rest, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* hindi mabasa ang folder: ituloy sa copy, ang IOException doon ang bahala */ }
        return false;
    }

    /// <summary>Kopyahin ang source kung wala pa sa destination o iba na ang laki / date modified. Temp muna, saka rename.</summary>
    private static Outcome CopyIfNew(string src, string target)
    {
        string? part = null;
        try
        {
            // Excel na bukas sa PC na ito: may ~$ file sa tabi. Laktawan at ulitin.
            if (HasExcelLock(src)) return Outcome.Busy;

            var info = new FileInfo(src);
            if (!info.Exists) return Outcome.Same;
            var existing = new FileInfo(target);
            if (existing.Exists && existing.Length == info.Length
                && Math.Abs((existing.LastWriteTimeUtc - info.LastWriteTimeUtc).TotalSeconds) <= ModifiedToleranceSeconds)
                return Outcome.Same;

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            part = target + "." + Guid.NewGuid().ToString("N")[..6] + ".part";
            using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                input.CopyTo(output);
            File.SetLastWriteTimeUtc(part, info.LastWriteTimeUtc);
            File.Move(part, target, true);                   // atomic rename; pinapalitan ang lumang bersyon ng parehong pangalan (hindi pagbura ng ibang file)
            part = null;
            return Outcome.Copied;
        }
        catch (IOException) { return Outcome.Busy; }          // sharing violation / Server na naputol: ulitin sa susunod
        catch (UnauthorizedAccessException) { return Outcome.Busy; }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A saving to server (copy " + Path.GetFileName(src) + ")", ex);
            return Outcome.Failed;
        }
        finally
        {
            if (part != null) { try { File.Delete(part); } catch { /* iiwan; hindi binabasa ang .part */ } }
        }
    }

    private static void State(string state, string message)
    {
        if (state == _lastState) return;
        _lastState = state;
        if (message.Length > 0) DashLog.Info("CLO1A saving to server", message);
    }
}
