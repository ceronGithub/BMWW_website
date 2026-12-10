// FILE:    Dashboard\Clo1aSaving.cs
// PURPOSE: Saving path ng CLO1A Dashboard (hiwalay sa Saving path ng BMWW Dashboard): dito ang master_standard (at correlation sa susunod na task).
// DEPENDS: DashLog
// VERSION: v1 | 2026-12-10 | bago (CM-1: hiwalay na Saving path ng CLO1A)
using System.IO;

namespace Dashboard;

/// <summary>
/// Saving path na para lang sa CLO1A. Nasa %APPDATA%\Dashboard\clo1a_saving_path.txt (isang linya = ang folder).
/// Hindi ginagalaw ang DashSaving (receiver_paths.txt) ng BMWW Dashboard.
/// </summary>
public static class Clo1aSaving
{
    private static string ConfigFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "clo1a_saving_path.txt");

    /// <summary>Ang naka-save na Saving path ng CLO1A; blangko kung wala pa o hindi mabasa.</summary>
    public static string Load()
    {
        try
        {
            return File.Exists(ConfigFile) ? (File.ReadLines(ConfigFile).FirstOrDefault()?.Trim() ?? "") : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DashLog.Error("Read CLO1A saving path", ex);
            return "";
        }
    }

    /// <summary>I-save ang Saving path (temp muna, saka rename). Blangko = burahin ang setting.</summary>
    /// <exception cref="IOException">Hindi masulatan ang %APPDATA%\Dashboard.</exception>
    public static void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
        var temp = ConfigFile + ".tmp";
        File.WriteAllText(temp, path.Trim());
        File.Move(temp, ConfigFile, true);
    }
}
