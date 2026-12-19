using System.IO;

namespace BMWW;

/// <summary>
/// Sheet5 FOCUS: Data source 5 = folder ng Current.ini (puwede ring buong path ng .ini) ng machine software.
/// Ang recipe (key sa Settings, default HostRecipe, hal. U_Pemto3_Middle_1100HWY_M12) ay hinahati para sa Project, Project model at Bar type (Long / Middle).
/// BASA LANG: walang sinusulat o binabago sa Current.ini.
/// </summary>
public sealed record RecipeInfo(string RecipeNo, string HostRecipe, string PadNo, string HostPad,
                                string Project, string ProjectModel, string ProjectName, string BarType, DateTime FileTime)
{
    public bool HasRecipe => HostRecipe.Length > 0;
}

/// <summary>Mga patakaran ng paghahati ng recipe. Galing sa Settings (BMWW > Settings > Recipe), kaya hindi nakasulat sa code.</summary>
public sealed record RecipeRules(string Key, string Separator, IReadOnlyList<(string Word, string Bar)> BarTypes)
{
    public static readonly RecipeRules Default = From("HostRecipe", "_", "Long=LB;Middle=MB");

    public static RecipeRules From(AppSettings s) => From(s.RecipeKey, s.RecipeSeparator, s.RecipeBarTypes);

    public static RecipeRules From(string? key, string? separator, string? barTypes)
    {
        var k = string.IsNullOrWhiteSpace(key) ? "HostRecipe" : key.Trim();
        var sep = string.IsNullOrEmpty(separator) ? "_" : separator;
        return new RecipeRules(k, sep, ParseBarTypes(barTypes, out _));
    }

    /// <summary>[salita]=[bar type] na pinaghihiwalay ng ; , o bagong linya. Ang walang = ay ibinabalik sa error.</summary>
    public static List<(string Word, string Bar)> ParseBarTypes(string? text, out string error)
    {
        error = "";
        var list = new List<(string, string)>();
        foreach (var raw in (text ?? "").Split(new[] { ';', ',', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var item = raw.Trim();
            if (item.Length == 0) continue;
            int eq = item.IndexOf('=');
            var word = eq > 0 ? item[..eq].Trim() : "";
            var bar = eq > 0 ? item[(eq + 1)..].Trim() : "";
            if (word.Length == 0 || bar.Length == 0) { if (error.Length == 0) error = item; continue; }
            list.Add((word, bar));
        }
        return list;
    }

    public string Signature => Key + "\u0001" + Separator + "\u0001" + string.Join("|", BarTypes.Select(b => b.Word + "=" + b.Bar));
}

public static class RecipeReader
{
    public const string FileName = "Current.ini";

    /// <summary>Pinakabagong nabasang recipe (null = wala pang nabasa / blangko ang Data source 5). Hindi binubura kapag hindi mabasa ang file saglit.</summary>
    public static volatile RecipeInfo? Latest;

    /// <summary>Patakaran ng paghahati na ginamit sa huling Refresh (galing sa Settings).</summary>
    public static volatile RecipeRules Rules = RecipeRules.Default;

    // Sheet5 butas #3: ang Settings na huling ginamit sa Refresh, para magamit ng Stamp sa RecipeHistory.At (talaan ng recipe kada oras)
    private static volatile AppSettings? _settings;

    private static string _cachePath = "";
    private static DateTime _cacheTime;
    private static long _cacheLen;
    private static string _cacheRules = "";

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
    /// Basahin ulit ang Current.ini (kung nagbago ang laki, oras o patakaran sa Settings) at itakda ang Latest.
    /// Ibabalik ang true kung nagbago ang recipe. Ligtas tawagin sa background thread.
    /// </summary>
    public static bool Refresh(AppSettings s)
    {
        try
        {
            _settings = s;
            var rules = RecipeRules.From(s);
            Rules = rules;
            var file = ResolveFile(s.DataSource5);
            if (file == null) return false;                         // hindi maabot / wala: itago ang huling nabasa
            var fi = new FileInfo(file);
            var time = fi.LastWriteTime;
            if (Latest != null && string.Equals(_cachePath, file, StringComparison.OrdinalIgnoreCase) && _cacheTime == time
                && _cacheLen == fi.Length && _cacheRules == rules.Signature)
                return false;

            var info = Parse(ReadText(file), time, rules);
            _cachePath = file; _cacheTime = time; _cacheLen = fi.Length; _cacheRules = rules.Signature;
            var old = Latest;
            Latest = info;
            RecipeHistory.Record(s, info);                                  // Sheet5 #192: talaan ng recipe kada oras (para sa Master / Calibration)
            return old == null || !string.Equals(old.HostRecipe, info.HostRecipe, StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Recipe reader (Data source 5)", ex);
            return false;
        }
    }

    /// <summary>
    /// RESCAN: basahin ulit ang Current.ini kahit hindi nagbago ang laki / oras ng file (binubura ang cache). Ligtas tawagin sa background thread.
    /// Hindi nagdodoble ng entry sa RecipeHistory (ang Record ay may sariling tingin kung pareho pa ang huling recipe).
    /// </summary>
    public static bool ForceRefresh(AppSettings s)
    {
        _cachePath = ""; _cacheTime = default; _cacheLen = -1; _cacheRules = "";
        return Refresh(s);
    }

    // binabasa kahit bukas ang file sa ibang program (Notepad, machine software)
    private static string ReadText(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, System.Text.Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    /// <summary>Ang key ng recipe (Settings) ay hinahanap muna sa [General], tapos sa kahit anong section. RecipeNo, PadNo, HostPad ay impormasyon lang.</summary>
    public static RecipeInfo Parse(string text, DateTime fileTime, RecipeRules rules)
    {
        string recipeNo = "", padNo = "", hostPad = "", hostGeneral = "", hostAny = "";
        bool general = false;
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
            if (line[0] == '[') { general = line.Equals("[General]", StringComparison.OrdinalIgnoreCase); continue; }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (key.Equals(rules.Key, StringComparison.OrdinalIgnoreCase))
            {
                if (general && hostGeneral.Length == 0) hostGeneral = val;
                else if (hostAny.Length == 0) hostAny = val;
            }
            if (!general) continue;
            if (key.Equals("RecipeNo", StringComparison.OrdinalIgnoreCase)) recipeNo = val;
            else if (key.Equals("PadNo", StringComparison.OrdinalIgnoreCase)) padNo = val;
            else if (key.Equals("HostPad", StringComparison.OrdinalIgnoreCase)) hostPad = val;
        }
        var host = hostGeneral.Length > 0 ? hostGeneral : hostAny;
        var (project, model, name, bar) = Split(host, rules);
        return new RecipeInfo(recipeNo, host, padNo, hostPad, project, model, name, bar, fileTime);
    }

    /// <summary>
    /// Hatiin ang pangalan ng recipe ayon sa Settings (default: [U_Pemto3]_[Long|Middle]_[1100HWY]_[M12], separator _, Long=LB, Middle=MB).
    /// PROJECT = lahat ng nasa unahan ng salita ng bar type (U_Pemto3); PROJECT MODEL = huling bahagi (M12); PROJECT NAME = buong recipe; BAR TYPE = ayon sa salita.
    /// Kung walang nakitang salita ng bar type, blangko ang Project, Model at Bar type (buo pa rin ang Project name): magdagdag ng salita sa Settings.
    /// </summary>
    public static (string Project, string ProjectModel, string ProjectName, string BarType) Split(string hostRecipe, RecipeRules rules)
    {
        var host = (hostRecipe ?? "").Trim();
        if (host.Length == 0) return ("", "", "", "");
        var parts = host.Split(rules.Separator, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string bar = "";
            foreach (var (word, b) in rules.BarTypes)
                if (parts[i].Equals(word, StringComparison.OrdinalIgnoreCase)) { bar = b; break; }
            if (bar.Length == 0) continue;
            var project = string.Join(rules.Separator, parts.Take(i));
            var model = i + 1 < parts.Length ? parts[^1] : "";
            return (project, model, host, bar);
        }
        return ("", "", host, "");
    }

    /// <summary>Para sa Test button sa Settings: ano ang mababasa at paano hahatiin ng kasalukuyang patakaran.</summary>
    public static string Test(string? ds5, RecipeRules rules)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(ds5)) return "Data source 5 is not set.";
            var file = ResolveFile(ds5);
            if (file == null) return $"{FileName} was not found in: {ds5!.Trim()}";
            var info = Parse(ReadText(file), File.GetLastWriteTime(file), rules);
            if (!info.HasRecipe) return $"The key \"{rules.Key}\" was not found in {file}.";
            if (info.BarType.Length == 0)
                return $"{rules.Key} = {info.HostRecipe}\nNo bar type word was found in it. Add the word (for example Short=SB) to Bar types. PROJECT NAME = {info.ProjectName}";
            return $"{rules.Key} = {info.HostRecipe}\nPROJECT = {info.Project}   |   PROJECT MODEL = {info.ProjectModel}   |   PROJECT NAME = {info.ProjectName}   |   BAR TYPE = {info.BarType}";
        }
        catch (Exception ex) { return "Cannot read: " + ex.Message; }
    }

    /// <summary>
    /// Ilagay ang recipe sa row na walang recipe, ayon sa RecipeHistory.At(Start): ang recipe na ginagamit nang magsimula ang row (iisang pinagkukunan
    /// kasama ng Master / Calibration / Trend). Kasama na ang DONE na row at ang mga row na nasimulan habang sarado ang BMWW (backfill), at tama
    /// ang row na nagsimula bago magpalit ng recipe. Row na mas maaga sa unang nakitang recipe = blangko (hindi hinuhulaan).
    /// Ang row na may recipe na ay hindi na nagpapalit ng recipe; ang hati lang (Project, Model, Bar type) ang kinukuwenta ulit kapag nagbago ang patakaran sa Settings.
    /// </summary>
    public static bool Stamp(LotRow row)
    {
        var rules = Rules;
        if (row.Recipe.Length > 0)
        {
            var (p, m, n, b) = Split(row.Recipe, rules);
            if (row.ProjectModel == m && row.Project == p && row.ProjectName == n && row.RecipeBar == b) return false;
            row.Project = p; row.ProjectModel = m; row.ProjectName = n; row.RecipeBar = b;
            return true;
        }
        var s = _settings;
        if (s == null || row.Start == default) return false;
        var recipe = RecipeHistory.At(s, row.Start);
        if (recipe.Length == 0) return false;
        var (project, model, name, bar) = Split(recipe, rules);
        row.Recipe = recipe;
        row.Project = project;
        row.ProjectModel = model;
        row.ProjectName = name;
        row.RecipeBar = bar;
        return true;
    }
}
