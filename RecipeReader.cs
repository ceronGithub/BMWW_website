using System.IO;

namespace BMWW;

/// <summary>
/// Sheet5 FOCUS: Data source 5 = folder ng Current.ini (puwede ring buong path ng .ini) ng machine software.
/// Ang HostRecipe (hal. U_Pemto3_Middle_1100HWY_M12) ang kasalukuyang recipe: dito kinukuha ang Project, Project name at Bar type (Long / Middle).
/// BASA LANG: walang sinusulat o binabago sa Current.ini.
/// </summary>
public sealed record RecipeInfo(string RecipeNo, string HostRecipe, string PadNo, string HostPad,
                                string Project, string ProjectModel, string ProjectName, string BarType, DateTime FileTime)
{
    public bool HasRecipe => HostRecipe.Length > 0;
}

public static class RecipeReader
{
    public const string FileName = "Current.ini";

    /// <summary>Pinakabagong nabasang recipe (null = wala pang nabasa / blangko ang Data source 5). Hindi binubura kapag hindi mabasa ang file saglit.</summary>
    public static volatile RecipeInfo? Latest;

    private static string _cachePath = "";
    private static DateTime _cacheTime;
    private static long _cacheLen;

    /// <summary>Ang Current.ini file mula sa Data source 5 (folder o mismong .ini). Null kung wala.</summary>
    public static string? ResolveFile(string? ds5)
    {
        var p = (ds5 ?? "").Trim();
        if (p.Length == 0) return null;
        try
        {
            if (File.Exists(p)) return p;
            if (Directory.Exists(p))
            {
                var f = Path.Combine(p, FileName);
                return File.Exists(f) ? f : null;
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Basahin ulit ang Current.ini (kung nagbago lang ang laki o oras) at itakda ang Latest.
    /// Ibabalik ang true kung nagbago ang HostRecipe. Ligtas tawagin sa background thread.
    /// </summary>
    public static bool Refresh(AppSettings s)
    {
        try
        {
            var file = ResolveFile(s.DataSource5);
            if (file == null) return false;                         // hindi maabot / wala: itago ang huling nabasa
            var fi = new FileInfo(file);
            var time = fi.LastWriteTime;
            if (Latest != null && string.Equals(_cachePath, file, StringComparison.OrdinalIgnoreCase) && _cacheTime == time && _cacheLen == fi.Length)
                return false;

            var info = Parse(ReadText(file), time);
            _cachePath = file; _cacheTime = time; _cacheLen = fi.Length;
            var old = Latest;
            Latest = info;
            return old == null || !string.Equals(old.HostRecipe, info.HostRecipe, StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Recipe reader (Data source 5)", ex);
            return false;
        }
    }

    // binabasa kahit bukas ang file sa ibang program (Notepad, machine software)
    private static string ReadText(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, System.Text.Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    /// <summary>[General] section lang: RecipeNo, HostRecipe, PadNo, HostPad (may space sa paligid ng =).</summary>
    public static RecipeInfo Parse(string text, DateTime fileTime)
    {
        string recipeNo = "", host = "", padNo = "", hostPad = "";
        bool general = false;
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[') { general = line.Equals("[General]", StringComparison.OrdinalIgnoreCase); continue; }
            if (!general) continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (key.Equals("RecipeNo", StringComparison.OrdinalIgnoreCase)) recipeNo = val;
            else if (key.Equals("HostRecipe", StringComparison.OrdinalIgnoreCase)) host = val;
            else if (key.Equals("PadNo", StringComparison.OrdinalIgnoreCase)) padNo = val;
            else if (key.Equals("HostPad", StringComparison.OrdinalIgnoreCase)) hostPad = val;
        }
        var (project, model, name, bar) = Split(host);
        return new RecipeInfo(recipeNo, host, padNo, hostPad, project, model, name, bar, fileTime);
    }

    /// <summary>
    /// HostRecipe = [U_Pemto3]_[Long|Middle]_[1100HWY]_[M12]. Sagot ni Ceron:
    /// PROJECT = lahat ng nasa unahan ng Long / Middle (U_Pemto3); PROJECT MODEL = huling bahagi (M12);
    /// PROJECT NAME = buong HostRecipe; BAR TYPE = Long -> LB, Middle -> MB.
    /// Kung walang Long / Middle sa pangalan, blangko ang Project, Model at Bar type pero buo pa rin ang Project name.
    /// </summary>
    public static (string Project, string ProjectModel, string ProjectName, string BarType) Split(string hostRecipe)
    {
        var host = (hostRecipe ?? "").Trim();
        if (host.Length == 0) return ("", "", "", "");
        var parts = host.Split('_', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string bar = parts[i].Equals("Long", StringComparison.OrdinalIgnoreCase) ? "LB"
                       : parts[i].Equals("Middle", StringComparison.OrdinalIgnoreCase) ? "MB" : "";
            if (bar.Length == 0) continue;
            var project = string.Join("_", parts.Take(i));
            var model = i + 1 < parts.Length ? parts[^1] : "";
            return (project, model, host, bar);
        }
        return ("", "", host, "");
    }

    /// <summary>
    /// Ilagay ang recipe sa row na ONGOING pa at walang recipe, kung nagsimula ito pagkatapos magbago ang Current.ini
    /// (para ang mga lumang lote na sinukat sa ibang recipe ay hindi mamarkahan ng kasalukuyang recipe).
    /// </summary>
    public static bool Stamp(LotRow row)
    {
        // row na may recipe na pero luma ang hati (walang Project model): kuwentahin ulit mula sa recipe ng row mismo
        if (row.Recipe.Length > 0)
        {
            var (p, m, n, b) = Split(row.Recipe);
            if (row.ProjectModel == m && row.Project == p && row.ProjectName == n && row.RecipeBar == b) return false;
            row.Project = p; row.ProjectModel = m; row.ProjectName = n; row.RecipeBar = b;
            return true;
        }
        var info = Latest;
        if (info == null || !info.HasRecipe) return false;
        if (row.Status != LotConfig.Ongoing) return false;
        if (row.Start < info.FileTime.AddMinutes(-2)) return false;
        row.Recipe = info.HostRecipe;
        row.Project = info.Project;
        row.ProjectModel = info.ProjectModel;
        row.ProjectName = info.ProjectName;
        row.RecipeBar = info.BarType;
        return true;
    }
}
