using System.IO;
using System.Text.Json;

namespace BMWW;

/// <summary>
/// Sheet5 #192: talaan kung anong recipe (HostRecipe sa Current.ini, Data source 5) ang ginagamit at kailan nagbago, para malaman
/// ang recipe ng bawat Master / Calibration na nasukat (ayon sa oras ng record niya).
///   [Saving path]\recipe\recipe_history.json
///   [Server path]\sender\[PC]\[Sender]\recipe\recipe_history.json
/// Ang unang nakita (wala pang talaan) ay itinatala na Time = MinValue (hindi alam kung kailan nagsimula), kaya ang lahat ng naunang
/// record ay kumukuha ng recipe na iyon. Ang mga susunod na pagbabago ay itinatala ayon sa oras ng Current.ini.
/// Walang sinusulat sa Current.ini; ang tinatalaan lang ay ang sariling folder na "recipe" sa Saving path at Server path.
/// </summary>
public static class RecipeHistory
{
    public const string Folder = "recipe";
    public const string FileNameJson = "recipe_history.json";

    public sealed class Entry
    {
        public DateTime Time { get; set; }
        public string Recipe { get; set; } = "";
    }

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static List<Entry>? _list;
    private static string _loadedKey = "";

    /// <summary>Mga file ng talaan: Saving path at ang sender folder ng Server path (walang blangko, walang doble).</summary>
    private static List<string> Files(AppSettings s)
    {
        var files = new List<string>();
        var saving = (s.SavingPath ?? "").Trim();
        if (saving.Length > 0) files.Add(Path.Combine(saving, Folder, FileNameJson));
        string? sender = null;
        try { sender = s.SenderFolder; } catch { }
        if (!string.IsNullOrWhiteSpace(sender))
        {
            var p = Path.Combine(sender!, Folder, FileNameJson);
            if (!files.Contains(p, StringComparer.OrdinalIgnoreCase)) files.Add(p);
        }
        return files;
    }

    private static void EnsureLoaded(AppSettings s)
    {
        var files = Files(s);
        var key = string.Join("|", files);
        if (_list != null && _loadedKey == key) return;

        var merged = new List<Entry>();
        foreach (var f in files)
        {
            try
            {
                if (!File.Exists(f)) continue;
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var items = JsonSerializer.Deserialize<List<Entry>>(fs, Opt);
                if (items == null) continue;
                foreach (var e in items)
                    if (!merged.Any(x => x.Time == e.Time && string.Equals(x.Recipe, e.Recipe, StringComparison.Ordinal)))
                        merged.Add(e);
            }
            catch (Exception ex) { ErrorTrap.Log("Recipe history read " + f, ex); }
        }
        merged.Sort((a, b) => a.Time.CompareTo(b.Time));
        _list = merged;
        _loadedKey = key;
    }

    /// <summary>
    /// Itala ang kasalukuyang recipe kung iba ito sa huling nakatala. Tinatawag ng RecipeReader.Refresh kapag may nabasang recipe.
    /// Ligtas tawagin sa background thread; hindi nagta-throw.
    /// </summary>
    public static void Record(AppSettings s, RecipeInfo info)
    {
        try
        {
            if (!info.HasRecipe) return;
            lock (Gate)
            {
                EnsureLoaded(s);
                var list = _list!;
                var last = list.Count > 0 ? list[^1] : null;
                if (last != null && string.Equals(last.Recipe, info.HostRecipe, StringComparison.Ordinal)) return;

                DateTime time;
                if (last == null) time = DateTime.MinValue;                                  // unang nakita: hindi alam kung kailan nagsimula
                else time = info.FileTime > last.Time ? info.FileTime : DateTime.Now;        // oras ng pagbabago ng Current.ini
                list.Add(new Entry { Time = time, Recipe = info.HostRecipe });
                Save(s, list);
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Recipe history record", ex); }
    }

    private static void Save(AppSettings s, List<Entry> list)
    {
        foreach (var f in Files(s))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                File.WriteAllText(f, JsonSerializer.Serialize(list, Opt));
            }
            catch (Exception ex) { ErrorTrap.Log("Recipe history save " + f, ex); }          // hal. offline ang server; susubukan ulit sa susunod na pagbabago
        }
    }

    /// <summary>Lahat ng recipe na nakatala (walang doble), pinakabago muna. Pang-dropdown ng recipe.</summary>
    public static List<string> All(AppSettings s)
    {
        try
        {
            lock (Gate)
            {
                EnsureLoaded(s);
                var result = new List<string>();
                foreach (var e in _list!.OrderByDescending(x => x.Time))
                    if (e.Recipe.Trim().Length > 0 && !result.Contains(e.Recipe, StringComparer.Ordinal)) result.Add(e.Recipe);
                return result;
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Recipe history list", ex);
            return new List<string>();
        }
    }

    /// <summary>Ang recipe na ginagamit sa oras na ito. Blangko kung wala pang talaan (hal. walang Data source 5).</summary>
    public static string At(AppSettings s, DateTime time)
    {
        try
        {
            lock (Gate)
            {
                EnsureLoaded(s);
                var list = _list!;
                string found = "";
                foreach (var e in list)
                {
                    if (e.Time <= time) found = e.Recipe; else break;
                }
                return found;
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Recipe history lookup", ex);
            return "";
        }
    }
}
