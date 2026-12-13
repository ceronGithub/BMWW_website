using System.IO;

namespace Dashboard;

/// <summary>Resulta ng pag-check / paggawa ng shortcut ng Dashboard sa Desktop.</summary>
public enum DashShortcutState { NotReady, Created, Updated, AlreadyExists, Failed }

public record DashShortcutResult(DashShortcutState State, string Message = "");

/// <summary>
/// Kapag naka-set na ang Server path, kusang gumagawa ng "TPC-TDK DASHBOARD" shortcut (may logo ng exe) sa Desktop.
/// - Pagkatapos mag-save ng Settings (force = true): laging may resulta (Created / Updated / AlreadyExists / Failed) para may message.
/// - Pagbukas ng Dashboard (force = false): tahimik; gagawa lang kung hindi pa kailanman nagawa para sa exe na ito.
///   Kung sadyang na-delete ng user ang shortcut, hindi na ito uulitin sa pagbukas (uulitin kapag nag-save ulit ng Settings).
/// Kapareho ng DesktopShortcut ng BMWW. Binubura ito ng Uninstall Dashboard.
/// </summary>
public static class DashShortcut
{
    public const string ShortcutName = "TPC-TDK DASHBOARD.lnk";
    private const string LegacyShortcutName = "BMWW Dashboard.lnk";      // dating pangalan: ni-rename sa bago (2026-12-13)
    private const string ExeName = "BMWW-Dashboard.exe";

    private static readonly string MarkerFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "desktop_shortcut.txt");

    public static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    /// <summary>Hindi nag-ta-throw. Tingnan ang State ng resulta.</summary>
    public static DashShortcutResult Ensure(DashSettings settings, bool force, string? altServerPath = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.ServerPath) && string.IsNullOrWhiteSpace(altServerPath)) return new(DashShortcutState.NotReady);      // altServerPath = Server path ng CLO1A Settings

            // exe lang ng Dashboard; hindi kasama kapag "dotnet run" (dotnet.exe ang process)
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !string.Equals(Path.GetFileName(exe), ExeName, StringComparison.OrdinalIgnoreCase))
                return new(DashShortcutState.Failed,
                    "The shortcut was not created because the Dashboard is not running from " + ExeName + " (for example, it was started with dotnet run).");

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
                return new(DashShortcutState.Failed, "The shortcut was not created because the Desktop folder cannot be found.");

            var lnk = Path.Combine(desktop, ShortcutName);
            // 2026-12-13: ni-rename ang shortcut mula "BMWW Dashboard" papuntang "TPC-TDK DASHBOARD". Ang dating shortcut (kung mayroon) ay ni-re-rename lang,
            // hindi gagawa ng doble. Kung sadyang na-delete ng user ang dati, walang gagawin dito.
            try
            {
                var legacy = Path.Combine(desktop, LegacyShortcutName);
                if (File.Exists(legacy) && !File.Exists(lnk)) File.Move(legacy, lnk);
            }
            catch (Exception ex) { DashLog.Error("Desktop shortcut (rename)", ex); }

            bool lnkExists = File.Exists(lnk);

            // Sheet 4 #12: ang shortcut ay ang exe mismo (kapareho ng BMWW): bubuksan lang ang app.
            // Ang dating shortcut na tumuturo sa BAT ay kusang aayusin dito.
            var exeDir = Path.GetDirectoryName(exe) ?? "";
            var wantTarget = exe;
            var wantArgs = "";
            var state = exe;

            var done = File.Exists(MarkerFile) ? File.ReadAllText(MarkerFile).Trim() : "";
            bool markedDone = string.Equals(done, state, StringComparison.OrdinalIgnoreCase);
            bool sameExe = string.Equals(done.Split('|')[0], exe, StringComparison.OrdinalIgnoreCase);

            // pagbukas lang ng app: huwag ulitin kung walang nagbago (at kung sadyang na-delete ng user ang shortcut, huwag ibalik).
            // Kapag bagong detect ang BAT (nagbago ang state), ia-update ang umiiral na shortcut.
            if (!force && markedDone) return new(DashShortcutState.AlreadyExists);
            if (!force && sameExe && !lnkExists) return new(DashShortcutState.AlreadyExists);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                return new(DashShortcutState.Failed, "The shortcut was not created because Windows Script Host is not available on this PC.");
            dynamic shell = Activator.CreateInstance(shellType)!;

            if (lnkExists)
            {
                string target = "", args = "";
                try { var cur = shell.CreateShortcut(lnk); target = (string)cur.TargetPath; args = (string)cur.Arguments; } catch { /* sira ang .lnk: gagawing ulit */ }
                if (string.Equals(target, wantTarget, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(args.Trim(), wantArgs, StringComparison.OrdinalIgnoreCase))
                {
                    WriteMarker(state);
                    return new(DashShortcutState.AlreadyExists);
                }
            }

            dynamic link = shell.CreateShortcut(lnk);
            link.TargetPath = wantTarget;
            link.Arguments = wantArgs;
            link.WorkingDirectory = exeDir;
            link.WindowStyle = 1;
            link.IconLocation = exe + ",0";           // logo mula sa exe
            link.Description = "TPC-TDK DASHBOARD";
            link.Save();

            WriteMarker(state);
            return new(lnkExists ? DashShortcutState.Updated : DashShortcutState.Created);
        }
        catch (Exception ex)
        {
            DashLog.Error("Desktop shortcut", ex);
            return new(DashShortcutState.Failed, "The shortcut could not be created on the Desktop: " + ex.Message);
        }
    }

    private static void WriteMarker(string state)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerFile)!);
            File.WriteAllText(MarkerFile, state);
        }
        catch { /* ok lang kung hindi ma-save ang marker */ }
    }
}
