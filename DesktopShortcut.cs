using System.IO;

namespace Slider_lapping;

/// <summary>Resulta ng pag-check / paggawa ng TDK-TPC shortcut sa Desktop.</summary>
public enum ShortcutState
{
    /// <summary>Hindi pa kumpleto ang paths; wala pang gagawin.</summary>
    NotReady,
    /// <summary>Bagong ginawa ang shortcut.</summary>
    Created,
    /// <summary>May shortcut na pero ibang exe ang tinuturo; in-update ito.</summary>
    Updated,
    /// <summary>May shortcut na sa Desktop at tama ang tinuturo.</summary>
    AlreadyExists,
    /// <summary>Hindi nagawa (Message ang dahilan).</summary>
    Failed
}

public record ShortcutResult(ShortcutState State, string Message = "");

/// <summary>
/// Kapag kumpleto na ang mga path sa Settings, gumagawa ng TDK-TPC shortcut (may TDK logo) sa Desktop.
/// - Pagkatapos ng setup (force = true): laging may resulta (Created / Updated / AlreadyExists / Failed) para may message.
/// - Pagbukas ng app (force = false): tahimik; gagawa lang kung wala pa at hindi pa kailanman nagawa para sa exe na ito.
///   Kung na-delete ng user ang shortcut, hindi na ito uulitin sa pagbukas (pero uulitin kapag nag-setup ulit).
/// </summary>
public static class DesktopShortcut
{
    private const string ShortcutName = "TDK-TPC.lnk";

    private const string UpdateBatName = "Update_From_Folder.bat";
    private const string UpdateBatArgs = "/auto";

    private static readonly string MarkerFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Slider_lapping", "desktop_shortcut.txt");

    /// <summary>Hindi nag-ta-throw. Tingnan ang State ng resulta.</summary>
    public static ShortcutResult Ensure(AppSettings settings, bool force) => Run(settings, force, requireComplete: true);

    /// <summary>
    /// Para sa "Create desktop shortcut" button sa Settings: tingnan ang Desktop; gumawa kung wala pa, AlreadyExists kung meron na.
    /// Hindi kailangang kumpleto ang paths.
    /// </summary>
    public static ShortcutResult CreateOrCheck() => Run(null, force: true, requireComplete: false);

    private static ShortcutResult Run(AppSettings? settings, bool force, bool requireComplete)
    {
        try
        {
            if (requireComplete && (settings == null || !settings.IsComplete)) return new(ShortcutState.NotReady);

            // exe lang ng TDK-TPC; hindi kasama kapag "dotnet run" (dotnet.exe ang process)
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) ||
                !string.Equals(Path.GetFileName(exe), "TDK-TPC.exe", StringComparison.OrdinalIgnoreCase))
                return new(ShortcutState.Failed,
                    "The shortcut was not created because the app is not running from TDK-TPC.exe (for example, it was started with dotnet run).");

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
                return new(ShortcutState.Failed, "The shortcut was not created because the Desktop folder cannot be found.");

            var lnk = Path.Combine(desktop, ShortcutName);
            bool lnkExists = File.Exists(lnk);

            // Kapag nandiyan sa tabi ng exe ang Update_From_Folder.bat, ang shortcut ay ang BAT (/auto: titingnan muna ang bagong build,
            // tapos bubuksan ang app, kapareho ng exe ang logo). Kapag wala ang BAT, ang exe mismo ang tinuturo.
            var exeDir = Path.GetDirectoryName(exe) ?? "";
            var bat = Path.Combine(exeDir, UpdateBatName);
            bool hasBat = File.Exists(bat);
            var wantTarget = hasBat ? bat : exe;
            var wantArgs = hasBat ? UpdateBatArgs : "";
            var state = exe + (hasBat ? "|bat" : "");

            var done = File.Exists(MarkerFile) ? File.ReadAllText(MarkerFile).Trim() : "";
            bool markedDone = string.Equals(done, state, StringComparison.OrdinalIgnoreCase);
            bool sameExe = string.Equals(done.Split('|')[0], exe, StringComparison.OrdinalIgnoreCase);

            // pagbukas lang ng app: huwag ulitin kung walang nagbago (at kung sadyang na-delete ng user ang shortcut, huwag ibalik).
            // Kapag bagong detect ang BAT (nagbago ang state), ia-update ang umiiral na shortcut.
            if (!force && markedDone) return new(ShortcutState.AlreadyExists);
            if (!force && sameExe && !lnkExists) return new(ShortcutState.AlreadyExists);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
                return new(ShortcutState.Failed, "The shortcut was not created because Windows Script Host is not available on this PC.");
            dynamic shell = Activator.CreateInstance(shellType)!;

            // may shortcut na: tama ba ang tinuturo?
            if (lnkExists)
            {
                string target = "", args = "";
                try { var cur = shell.CreateShortcut(lnk); target = (string)cur.TargetPath; args = (string)cur.Arguments; } catch { /* sira ang .lnk: gagawing ulit */ }
                if (string.Equals(target, wantTarget, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(args.Trim(), wantArgs, StringComparison.OrdinalIgnoreCase))
                {
                    WriteMarker(state);
                    return new(ShortcutState.AlreadyExists);
                }
            }

            dynamic link = shell.CreateShortcut(lnk);
            link.TargetPath = wantTarget;
            link.Arguments = wantArgs;
            link.WorkingDirectory = exeDir;
            link.WindowStyle = hasBat ? 7 : 1;         // BAT: naka-minimize ang maliit na window habang nagche-check
            link.IconLocation = exe + ",0";           // TDK logo mula sa exe
            link.Description = "TDK-TPC";
            link.Save();

            WriteMarker(state);
            return new(lnkExists ? ShortcutState.Updated : ShortcutState.Created);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Desktop shortcut", ex);
            return new(ShortcutState.Failed, "The shortcut could not be created on the Desktop: " + ex.Message);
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
