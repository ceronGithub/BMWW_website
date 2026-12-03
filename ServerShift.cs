using System.IO;
using System.Text;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Shift times sa Server path, para mabasa ng Dashboard (read-only) at pareho ang shift na ipinapakita sa Endorsement.
///   [Server path]\settings\shift_times.json     (iisang file para sa lahat ng machine; ang TDK-TPC lang ang sumusulat)
/// Isinusulat kapag nag-Save sa Settings at kapag nagsimula ang Endorsement tab. Hindi nagsusulat kung pareho pa ang laman.
/// Kapag hindi maabot ang server, walang mangyayari (susubukan ulit sa susunod).
/// </summary>
public static class ServerShift
{
    public const string Folder = "settings";
    public const string FileName = "shift_times.json";

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static string? FilePath(string? serverPath) =>
        string.IsNullOrWhiteSpace(serverPath) ? null : Path.Combine(serverPath.Trim(), Folder, FileName);

    /// <summary>Isulat ang shift times. Ibabalik ang null kung ok (o walang Server path); text ng error kung pumalpak.</summary>
    public static string? Write(AppSettings s)
    {
        var path = FilePath(s.ServerPath);
        if (path == null) return null;
        try
        {
            var t = s.Shifts ?? new ShiftTimes();
            var body = JsonSerializer.Serialize(new { t.DayStart, t.DayEnd, t.NightStart, t.NightEnd }, Opt);

            // pareho pa ang laman: huwag nang galawin (hindi nag-iiba ang date modified, walang ingay sa server)
            if (File.Exists(path))
            {
                try { if (Normalize(File.ReadAllText(path)) == Normalize(body)) return null; }
                catch { /* sira o naka-lock: susubukang palitan */ }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, body, new UTF8Encoding(false));
            File.Move(temp, path, true);
            return null;
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Server shift times", ex);
            return ex.Message;
        }
    }

    private static string Normalize(string json)
    {
        try
        {
            var t = JsonSerializer.Deserialize<ShiftTimes>(json) ?? new ShiftTimes();
            return $"{t.DayStart}|{t.DayEnd}|{t.NightStart}|{t.NightEnd}";
        }
        catch { return json; }
    }
}
