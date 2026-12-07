using System.IO;

namespace Dashboard;

/// <summary>Resulta ng pag-check / paggawa ng shortcut ng Dashboard sa Desktop.</summary>
public enum DashShortcutState { NotReady, Created, Updated, AlreadyExists, Failed }

public record DashShortcutResult(DashShortcutState State, string Message = "");

/// <summary>
/// Kapag naka-set na ang Server path, kusang gumagawa ng "TDK-TPC Dashboard" shortcut (may logo ng exe) sa Desktop.
/// - Pagkatapos mag-save ng Settings (force = true): laging may resulta (Created / Updated / AlreadyExists / Failed) para may message.
/// - Pagbukas ng Dashboard (force = false): tahimik; gagawa lang kung hindi pa kailanman nagawa para sa exe na ito.
///   Kung sadyang na-delete ng user ang shortcut, hindi na ito uulitin sa pagbukas (uulitin kapag nag-save ulit ng Settings).
/// Kapareho ng DesktopShortcut ng TDK-TPC. Binubura ito ng Uninstall Dashboard.
/// </summary>
public static class DashShortcut
{
    public const string ShortcutName = "TDK-TPC Dashboard.lnk";
    private const string ExeName = "TDK-TPC-Dashboard.exe";

    private static readonly string MarkerFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "desktop_shortcut.txt");

    public static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    /// <summary>Hindi nag-ta-throw. Tingnan ang State ng resulta.</summary>
    public static DashShortcutResult Ensure(DashSettings settings, bool force)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(settings.ServerPath)) return new(DashShortcutState.NotReady);

            // exe lang ng Dashboard; hindi kasama kapag "dotnet run" (dotnet.exe ang process)
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !string.Equals(Path.GetFileName(exe), ExeName, StringComparison.OrdinalIgnoreCase))
                return new(DashShortcutState.Failed,
                    "The shortcut was not created because the Dashboard is not running from " + ExeName + " (for example, it was started with dotnet run).");

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
                return new(DashShortcutState.Failed, "The shortcut was not created because the Desktop folder cannot be found.");

            var lnk = Path.Combine(desktop, ShortcutName);
            bool lnkExists = File.Exists(lnk);
            var done = File.Exists(MarkerFile) ? File.ReadAllText(MarkerFile).Trim() : "";
            bool markedDone = string.Equals(done, exe, StringComparison.OrdinalIgnoreCase);

            // pagbukas lang ng app: huwag ulitin kung nagawa na dati (baka sadyang na-delete ng user)
            if (!force && markedDone) return new(DashShortcutState.AlreadyExists);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                return new(DashShortcutState.Failed, "The shortcut was not created because Windows Script Host is not available on this PC.");
            dynamic shell = Activator.CreateInstance(shellType)!;

            if (lnkExists)
            {
                string target = "";
                try { target = (string)shell.CreateShortcut(lnk).TargetPath; } catch { /* sira ang .lnk: gagawing ulit */ }
                if (string.Equals(target, exe, StringComparison.OrdinalIgnoreCase))
                {
                    WriteMarker(exe);
                    return new(DashShortcutState.AlreadyExists);
                }
            }

            dynamic link = shell.CreateShortcut(lnk);
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            link.IconLocation = exe + ",0";           // logo mula sa exe
            link.Description = "TDK-TPC Dashboard";
            link.Save();

            WriteMarker(exe);
            return new(lnkExists ? DashShortcutState.Updated : DashShortcutState.Created);
        }
        catch (Exception ex)
        {
            DashLog.Error("Desktop shortcut", ex);
            return new(DashShortcutState.Failed, "The shortcut could not be created on the Desktop: " + ex.Message);
        }
    }

    private static void WriteMarker(string exe)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerFile)!);
            File.WriteAllText(MarkerFile, exe);
        }
        catch { /* ok lang kung hindi ma-save ang marker */ }
    }
}
