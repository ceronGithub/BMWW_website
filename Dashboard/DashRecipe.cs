using System.Globalization;
using System.IO;

namespace Dashboard;

/// <summary>
/// Sheet5 #182: ang recipe na pinili sa Dashboard (blangko = Latest recipe, ang dating daloy). Ang BMWW ay may sariling subfolder kada recipe:
/// [Server]\sender\[PC]\[Sender]\trend\trend\[recipe]\ at trend\master_trend\[recipe]\, at ang recipe ay nasa pangalan ng
/// Master / Calibration file (...@[Recipe].xlsx / .png). Binabasa lang ito dito; walang sinusulat sa Server.
/// </summary>
public static class DashRecipe
{
    /// <summary>Ang piniling recipe; blangko = Latest recipe.</summary>
    public static string Chosen { get; set; } = "";

    private static bool IsDated(string name) =>
        DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>Recipe sa dulo ng pangalan ng file (...@[Recipe].xlsx / .png); blangko kung walang @.</summary>
    public static string FromFileName(string fileName)
    {
        var b = Path.GetFileNameWithoutExtension(fileName);
        var i = b.LastIndexOf('@');
        return i >= 0 ? b[(i + 1)..] : "";
    }

    /// <summary>True kung ang file ay sa piniling recipe (Latest recipe = lahat).</summary>
    public static bool Matches(string fileName) =>
        Chosen.Length == 0 || string.Equals(FromFileName(fileName), Chosen, StringComparison.OrdinalIgnoreCase);

    /// <summary>Mga recipe na nakita sa machine na ito: subfolder ng trend at ng master trend, at ang @recipe ng mga Master / Calibration file.</summary>
    public static List<string> Find(string senderDir)
    {
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var sub in new[] { Path.Combine("trend", "trend"), Path.Combine("trend", "master_trend") })
            {
                var dir = Path.Combine(senderDir, sub);
                if (!Directory.Exists(dir)) continue;
                foreach (var d in new DirectoryInfo(dir).EnumerateDirectories())
                    if (!IsDated(d.Name)) found.Add(d.Name);
            }
            foreach (var kind in new[] { "Master", "Calibration" })
            {
                var dir = Path.Combine(senderDir, "Correlation", kind);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.xlsx", SearchOption.AllDirectories))
                {
                    if (f.Name.StartsWith("~$", StringComparison.Ordinal)) continue;
                    var r = FromFileName(f.Name);
                    if (r.Length > 0) found.Add(r);
                }
            }
        }
        catch (Exception ex) { DashLog.Error("Find recipes " + senderDir, ex); }
        return found.ToList();
    }
}
