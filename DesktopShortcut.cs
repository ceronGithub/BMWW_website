using System.IO;

namespace Slider_lapping;

/// <summary>
/// Kapag kumpleto na ang mga path sa Settings, gumagawa ng TDK-TPC shortcut (may TDK logo) sa Desktop.
/// Isang beses lang gagawin; kung nilipat ang exe sa ibang folder, ia-update ang shortcut.
/// Kung na-delete ng user ang shortcut, hindi na ito uulitin (maliban kung nilipat ang exe).
/// </summary>
public static class DesktopShortcut
{
    private const string ShortcutName = "TDK-TPC.lnk";

    private static readonly string MarkerFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Slider_lapping", "desktop_shortcut.txt");

    /// <summary>Tawagin pagkatapos mag-load o mag-save ng settings. Hindi nag-ta-throw.</summary>
    public static void EnsureCreated(AppSettings settings)
    {
        try
        {
            if (!settings.IsComplete) return;

            // exe lang ng TDK-TPC; hindi kasama kapag "dotnet run" (dotnet.exe ang process)
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) ||
                !string.Equals(Path.GetFileName(exe), "TDK-TPC.exe", StringComparison.OrdinalIgnoreCase))
                return;

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)) return;

            var lnk = Path.Combine(desktop, ShortcutName);

            var done = File.Exists(MarkerFile) ? File.ReadAllText(MarkerFile).Trim() : "";
            if (string.Equals(done, exe, StringComparison.OrdinalIgnoreCase)) return;

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic link = shell.CreateShortcut(lnk);
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe) ?? "";
            link.IconLocation = exe + ",0";           // TDK logo mula sa exe
            link.Description = "TDK-TPC";
            link.Save();

            Directory.CreateDirectory(Path.GetDirectoryName(MarkerFile)!);
            File.WriteAllText(MarkerFile, exe);
        }
        catch { /* ok lang kung hindi magawa; hindi dapat makasira sa app */ }
    }
}
