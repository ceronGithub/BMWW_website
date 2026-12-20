using System.Globalization;
using System.IO;

namespace Dashboard;

/// <summary>
/// Sheet5 #182: ang recipe na pinili sa Dashboard (default = All recipes; wala nang "Latest recipe" na pagpipilian). Ang BMWW ay may sariling subfolder kada recipe:
/// [Server]\sender\[PC]\[Sender]\trend\trend\[recipe]\ at trend\master_trend\[recipe]\, at ang recipe ay nasa pangalan ng
/// Master / Calibration file (...@[Recipe].xlsx / .png). Binabasa lang ito dito; walang sinusulat sa Server.
/// </summary>
public static class DashRecipe
{
    /// <summary>Ang piniling recipe; default ay All recipes.</summary>
    public static string Chosen { get; set; } = All;

    /// <summary>Mga nasukat BAGO nagkaroon ng recipe (Data source 5). Folder ito sa loob ng master_trend ([master_trend]\\(no recipe)\\), kaya lumalabas ito sa Recipe box.</summary>
    public const string Legacy = "(no recipe)";

    /// <summary>Lahat ng recipe sa isang chart (Master trend): pinagsama ang bawat recipe ayon sa oras, may patayong linya sa bawat pagpalit ng recipe.</summary>
    public const string All = "All recipes";

    /// <summary>Ang recipe na ginagamit sa paghahanap ng file / folder: ang All ay gumagana gaya ng Latest recipe (blangko); ang pinagsama ay sa Master trend lang.</summary>
    public static string Effective => string.Equals(Chosen, All, StringComparison.Ordinal) ? "" : Chosen;

    /// <summary>True kung ang file ay sa recipe na ito. Blangko = lahat; Legacy = mga file na walang @recipe sa pangalan.</summary>
    public static bool FileIs(string fileName, string recipe) =>
        recipe.Length == 0
        || (string.Equals(recipe, Legacy, StringComparison.Ordinal)
            ? FromFileName(fileName).Length == 0
            : string.Equals(FromFileName(fileName), recipe, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ang master_trend.xlsx ng bawat recipe folder ([master_trend]\\[recipe]\\, kasama ang (no recipe)). Para sa All recipes (combined).</summary>
    public static List<(string Recipe, FileInfo File)> MasterTrendFiles(string trendDir)
    {
        var list = new List<(string, FileInfo)>();
        try
        {
            var dir = Path.Combine(trendDir, "master_trend");
            if (!Directory.Exists(dir)) return list;
            foreach (var d in new DirectoryInfo(dir).EnumerateDirectories())
            {
                if (IsDated(d.Name)) continue;
                var f = new FileInfo(Path.Combine(d.FullName, "master_trend.xlsx"));
                if (f.Exists) list.Add((d.Name, f));
            }
        }
        catch (Exception ex) { DashLog.Error("Master trend files " + trendDir, ex); }
        return list;
    }

    private static bool IsDated(string name) =>
        DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>Recipe sa dulo ng pangalan ng file (...@[Recipe].xlsx / .png); blangko kung walang @.</summary>
    public static string FromFileName(string fileName)
    {
        var b = Path.GetFileNameWithoutExtension(fileName);
        var i = b.LastIndexOf('@');
        return i >= 0 ? b[(i + 1)..] : "";
    }

    /// <summary>"Recipe: [pangalan]" galing sa pangalan ng file (...@[Recipe]); blangko kung walang recipe sa pangalan.</summary>
    public static string Label(string fileName)
    {
        var r = FromFileName(fileName ?? "");
        return r.Length > 0 ? "Recipe: " + r : "";
    }

    /// <summary>True kung ang file ay sa piniling recipe (All recipes = lahat).</summary>
    public static bool Matches(string fileName) => FileIs(fileName, Effective);

    /// <summary>Mga recipe na nakita sa machine na ito: subfolder ng trend at ng master trend, at ang @recipe ng mga Master / Calibration file.</summary>
    public static List<string> Find(string senderDir)
    {
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        bool anyNoRecipeFile = false;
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
                    if (r.Length > 0) found.Add(r); else anyNoRecipeFile = true;
                }
            }
            // may mga Master / Calibration na walang recipe (bago ang Data source 5) at may recipe na rin: puwedeng piliin ang (no recipe)
            if (anyNoRecipeFile && found.Count > 0) found.Add(Legacy);
        }
        catch (Exception ex) { DashLog.Error("Find recipes " + senderDir, ex); }
        return found.ToList();
    }
}
