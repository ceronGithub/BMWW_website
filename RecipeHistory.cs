using System.IO;
using System.Text.Json;

namespace BMWW;

/// <summary>
/// Sheet5 #192: talaan kung anong recipe (HostRecipe sa Current.ini, Data source 5) ang ginagamit at kailan nagbago, para malaman
/// ang recipe ng bawat Master / Calibration na nasukat (ayon sa oras ng record niya).
///   [Saving path]\recipe\recipe_history.json
///   [Server path]\sender\[PC]\[Sender]\recipe\recipe_history.json
/// Ang unang nakita (wala pang talaan) ay itinatala sa oras ng Current.ini (hindi lalampas sa ngayon): ang mga record na NAUNA doon ay
/// BLANGKO ang recipe (dating daloy), hindi inaangkin ng kasalukuyang recipe (Recipe butas #2). Ang mga susunod na pagbabago ay itinatala ayon sa oras ng Current.ini.
/// Proteksyon (Recipe butas #1): atomic ang sulat (temp file, tapos palit), may kopyang .bak, ang laman ng file na nasa disk ay isinasama bago isulat
/// (para walang mawala kung may ibang process / PC na sumulat), at kapag hindi mabasa ang file hindi ito ino-overwrite (ang sirang file ay itinatabi bilang .corrupt-[oras]).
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
        /// <summary>true = hinulaan mula sa recipe na nakasulat sa DATA file ng mga lot (RESCAN ALL), hindi nabasa sa Current.ini. Mga oras na NAUNA sa unang tunay na talaan lang ito.</summary>
        public bool Inferred { get; set; }
    }

    private enum ReadStatus { Missing, Ok, Corrupt, Locked }

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static List<Entry>? _list;
    private static string _loadedKey = "";
    private static bool _loadFailed;      // may file na umiiral pero hindi mabasa (naka-lock) at wala tayong ibang nabasa: huwag munang magsulat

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

    private static bool Same(Entry a, Entry b) => a.Time == b.Time && string.Equals(a.Recipe, b.Recipe, StringComparison.Ordinal);

    /// <summary>Basahin ang isang file ng talaan. Missing = wala; Corrupt = hindi valid na JSON; Locked = hindi mabuksan (naka-lock / hindi maabot).</summary>
    private static ReadStatus ReadFile(string f, out List<Entry> items)
    {
        items = new List<Entry>();
        try
        {
            if (!File.Exists(f)) return ReadStatus.Missing;
            using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var read = JsonSerializer.Deserialize<List<Entry>>(fs, Opt);
            if (read == null) return ReadStatus.Corrupt;
            items = read;
            return ReadStatus.Ok;
        }
        catch (JsonException ex) { ErrorTrap.Log("Recipe history corrupt " + f, ex); return ReadStatus.Corrupt; }
        catch (Exception ex) { ErrorTrap.Log("Recipe history read " + f, ex); return ReadStatus.Locked; }
    }

    private static void EnsureLoaded(AppSettings s)
    {
        var files = Files(s);
        var key = string.Join("|", files);
        if (_list != null && _loadedKey == key && !_loadFailed) return;

        var merged = new List<Entry>();
        bool lockedAny = false;
        DateTime? firstSeen = null;                       // pinakamaagang gawa ng file ng talaan = kailan unang nakita ng BMWW ang recipe
        foreach (var f in files)
        {
            var st = ReadFile(f, out var items);
            if (st == ReadStatus.Corrupt)
            {
                st = ReadFile(f + ".bak", out items);                       // subukan ang kopya
                if (st != ReadStatus.Ok)
                {
                    try { File.Move(f, f + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); }   // itabi ang sira para hindi ma-overwrite nang walang bakas
                    catch (Exception ex) { ErrorTrap.Log("Recipe history set aside " + f, ex); lockedAny = true; }
                    items = new List<Entry>();
                }
            }
            else if (st == ReadStatus.Locked) lockedAny = true;

            foreach (var e in items)
                if (!merged.Any(x => Same(x, e))) merged.Add(e);
            try { if (File.Exists(f)) { var c = File.GetCreationTime(f); if (firstSeen == null || c < firstSeen) firstSeen = c; } } catch { }
        }
        merged.Sort((a, b) => a.Time.CompareTo(b.Time));

        // Lumang talaan na may Time = MinValue (dating gawi): ang unang recipe ay hindi dapat umangkin ng lahat ng nauna.
        // Itakda ang simula sa kailan unang nakita (gawa ng file), hindi lalampas sa susunod na pagbabago o sa ngayon.
        bool migrated = false;
        if (merged.Count > 0 && merged[0].Time == DateTime.MinValue)
        {
            var seen = firstSeen ?? DateTime.Now;
            if (seen > DateTime.Now) seen = DateTime.Now;
            if (merged.Count > 1 && merged[1].Time < seen) seen = merged[1].Time;
            merged[0].Time = seen;
            migrated = true;
        }

        _list = merged;
        _loadedKey = key;
        _loadFailed = lockedAny && merged.Count == 0;
        if (migrated && !_loadFailed) Save(s, merged);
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
                if (_loadFailed) return;                                          // hindi mabasa ang file: huwag mag-overwrite ng hindi nakikita
                var list = _list!;
                var last = list.LastOrDefault(e => !e.Inferred);                  // ang hinulaan (Inferred) ay hindi batayan ng "huling nakita"
                if (last != null && string.Equals(last.Recipe, info.HostRecipe, StringComparison.Ordinal)) return;

                var now = DateTime.Now;
                var fileTime = info.FileTime < now ? info.FileTime : now;
                DateTime time;
                if (last == null) time = fileTime;                                // unang nakita: ang mga record na nauna rito ay blangko ang recipe
                else time = fileTime > last.Time ? fileTime : now;                // oras ng pagbabago ng Current.ini
                list.RemoveAll(e => e.Inferred && e.Time >= time);                 // ang tunay na talaan ang nasusunod mula sa oras na ito
                list.Add(new Entry { Time = time, Recipe = info.HostRecipe });
                Save(s, list, true);
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Recipe history record", ex); }
    }

    private static void Save(AppSettings s, List<Entry> list, bool dropDiskInferred = false)
    {
        foreach (var f in Files(s))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f)!);

                // isama ang nasa disk (ibang process / PC) para walang mawala
                var st = ReadFile(f, out var onDisk);
                if (st == ReadStatus.Locked) continue;                            // hindi nabasa: huwag ipalit; susubukan ulit sa susunod na pagbabago
                var all = new List<Entry>(list);
                if (st == ReadStatus.Ok)
                    foreach (var e in onDisk)
                        if (e.Time != DateTime.MinValue && !(dropDiskInferred && e.Inferred) && !all.Any(x => Same(x, e))) all.Add(e);       // ang lumang MinValue ay napalitan na ng migration; ang hinulaang nasa disk ay pinapalitan ng laman ng memory
                all.Sort((a, b) => a.Time.CompareTo(b.Time));

                var tmp = f + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(all, Opt));
                if (st == ReadStatus.Ok)
                {
                    try { File.Copy(f, f + ".bak", true); }                       // kopya ng huling magandang file
                    catch (Exception ex) { ErrorTrap.Log("Recipe history backup " + f, ex); }
                }
                File.Move(tmp, f, true);                                          // atomic na palit
            }
            catch (Exception ex) { ErrorTrap.Log("Recipe history save " + f, ex); }          // hal. offline ang server; susubukan ulit sa susunod na pagbabago
        }
    }

    /// <summary>
    /// RESCAN ALL: hulaan ang recipe ng mga panahong WALANG tunay na talaan (bago unang nabasa ang Current.ini, Data source 5) mula sa recipe na nakasulat
    /// sa DATA file ng mga lot (oras ng Start ng lot + recipe). Ginagamit ito ng Master, Calibration at Trend (RecipeHistory.At) para sa lumang record.
    /// Patakaran: (1) ang unang lot ang simula; (2) kapag nagbago ang recipe ng sumunod na lot, ang pagbabago ay sa END ng huling lot ng naunang recipe
    /// (ang Master / Calibration na nasa pagitan ay ituturing na bagong recipe, dahil karaniwang bago magsimula ang bagong recipe ito sinusukat); (3) ang lot na
    /// nagsimula sa o pagkatapos ng unang TUNAY na talaan ay hindi ginagamit; ang tunay na talaan ang nasusunod. Ang hinulaan ay may Inferred = true at
    /// kinukuwenta ulit sa bawat RESCAN (napapalitan, hindi dumarami). Walang binabago sa tunay na talaan. Ibabalik ang bilang ng hinulaang entry; -1 kung hindi natuloy.
    /// </summary>
    public static int BackfillFromLots(AppSettings s, IEnumerable<(DateTime Start, DateTime? End, string Recipe)> lots)
    {
        try
        {
            lock (Gate)
            {
                EnsureLoaded(s);
                if (_loadFailed) return -1;                                       // hindi mabasa ang file: huwag mag-overwrite
                var list = _list!;
                var real = list.Where(e => !e.Inferred).ToList();
                var oldInferred = list.Where(e => e.Inferred).OrderBy(e => e.Time).ToList();
                DateTime? realFirst = real.Count > 0 ? (DateTime?)real.Min(e => e.Time) : null;

                var ordered = lots
                    .Where(l => l.Start != default && (l.Recipe ?? "").Trim().Length > 0 && (realFirst == null || l.Start < realFirst.Value))
                    .OrderBy(l => l.Start).ToList();

                var added = new List<Entry>();
                string last = "";
                DateTime lastStart = default;
                DateTime? lastEnd = null;
                foreach (var l in ordered)
                {
                    var recipe = l.Recipe.Trim();
                    if (last.Length == 0)
                        added.Add(new Entry { Time = l.Start, Recipe = recipe, Inferred = true });
                    else if (!string.Equals(last, recipe, StringComparison.Ordinal))
                    {
                        var t = lastEnd ?? lastStart;                             // END ng huling lot ng naunang recipe
                        if (t < lastStart) t = lastStart;
                        if (t > l.Start) t = l.Start;
                        added.Add(new Entry { Time = t, Recipe = recipe, Inferred = true });
                    }
                    last = recipe;
                    lastStart = l.Start;
                    lastEnd = l.End.HasValue && l.End.Value > l.Start ? l.End : null;
                }

                var newInferred = added.OrderBy(e => e.Time).ToList();
                bool same = oldInferred.Count == newInferred.Count && oldInferred.Zip(newInferred, Same).All(x => x);
                if (same) return newInferred.Count;                               // walang nabago

                list.Clear();
                list.AddRange(real);
                list.AddRange(newInferred);
                list.Sort((a, b) => a.Time.CompareTo(b.Time));
                Save(s, list, true);
                return newInferred.Count;
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Recipe history backfill", ex);
            return -1;
        }
    }

    /// <summary>True kung ang recipe sa oras na ito ay hinulaan mula sa mga lot (hindi tunay na nabasa sa Current.ini).</summary>
    public static bool IsInferredAt(AppSettings s, DateTime time)
    {
        try
        {
            lock (Gate)
            {
                EnsureLoaded(s);
                Entry? found = null;
                foreach (var e in _list!)
                {
                    if (e.Time <= time) found = e; else break;
                }
                return found != null && found.Inferred;
            }
        }
        catch { return false; }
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

    /// <summary>Ang recipe na ginagamit sa oras na ito. Blangko kung wala pang talaan, o kung mas maaga ito kaysa sa unang nakita (dating daloy).</summary>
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
