using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Slider_lapping;

/// <summary>
/// Port ng Search Files ng BMWW_website (branch developerOne): js/core/file-scanner.js, file-sender.js, send-log.js.
/// Basa lang ang paghahanap; ang pagpapadala ay kopya lang (hindi binubura o ginagalaw ang source).
/// </summary>
public static class FileSearchConfig
{
    public const int MaxDepth = 6;
    public const int MaxResults = 5000;
    public const int MaxScanned = 200000;
    public const int YieldEvery = 100;
    public const int NameMax = 100;
    public const int LatestDays = 2;          // ngayon at kahapon
    public const int RangeDefaultDays = 7;
    public const int MinSearchMs = 700;       // para hindi biglang mawala ang "Searching..."
    public const string IgnoredPrefix = "~$";
    public const string LogFolder = "logs";
    public const string LogFile = "send-log.txt";
    public const string LogSeparator = " | ";

    public const string TypeFile = "File";
    public const string TypeFolder = "Folder";

    public const string Pending = "PENDING";
    public const string Sent = "SENT";
    public const string Replaced = "REPLACED";
    public const string Failed = "FAILED";
    public const string Exists = "EXISTS";
}

/// <summary>Isang file o folder sa resulta. Nagbabago ang Status at IsChecked, kaya may INotifyPropertyChanged.</summary>
public class SearchItem : INotifyPropertyChanged
{
    private bool _isChecked;
    private string _status = FileSearchConfig.Pending;

    public string Name { get; set; } = "";
    public string Type { get; set; } = FileSearchConfig.TypeFile;
    public DateTime Modified { get; set; }
    public long? SizeBytes { get; set; }
    public string SourceLabel { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public string FullPath { get; set; } = "";

    public bool IsFile => Type == FileSearchConfig.TypeFile;
    public bool IsFolder => Type == FileSearchConfig.TypeFolder;
    public Visibility PreviewVisibility => IsFile ? Visibility.Visible : Visibility.Collapsed;
    public string ModifiedText => Modified.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public string SizeText
    {
        get
        {
            if (SizeBytes is not { } bytes) return "-";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double v = bytes;
            int i = 0;
            while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString("0.0", CultureInfo.InvariantCulture)) + " " + units[i];
        }
    }

    public bool IsChecked
    {
        get => _isChecked;
        set { _isChecked = value; Raise(nameof(IsChecked)); }
    }

    private bool _isOpened;
    /// <summary>True kapag na-click na ang Open ng row na ito (naka-green ang row).</summary>
    public bool IsOpened
    {
        get => _isOpened;
        set { _isOpened = value; Raise(nameof(IsOpened)); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; Raise(nameof(Status)); Raise(nameof(StatusBrush)); }
    }

    public Brush StatusBrush => (Brush)Application.Current.FindResource(_status switch
    {
        FileSearchConfig.Sent => "OkBrush",
        FileSearchConfig.Replaced => "AccentBrush",
        FileSearchConfig.Exists => "WarnBrush",
        FileSearchConfig.Failed => "BadBrush",
        _ => "MutedBrush"
    });

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class SearchSource
{
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";
}

public class SearchOptions
{
    public Func<string, bool>? NameMatcher { get; set; }
    public long FromTicks { get; set; }
    public long ToTicks { get; set; } = long.MaxValue;
    public bool IncludeFolders { get; set; }
    public bool MatchFolderNames { get; set; }
}

public class SearchResult
{
    public List<SearchItem> Items { get; set; } = new();
    public int Scanned { get; set; }
    public int Skipped { get; set; }
    public bool IsStopped { get; set; }
    public bool IsResultLimited { get; set; }
    public bool IsScanLimited { get; set; }
}

public class SendSummary
{
    public int Sent, Replaced, Exists, Failed;
    public bool IsStopped;
}

public static class FileSearchEngine
{
    // ---------- tulong sa petsa at pangalan ----------

    public static DateTime StartOfDay(DateTime d) => d.Date;

    /// <summary>00:00 ng (LatestDays - 1) araw bago ang ngayon (2 = ngayon at kahapon).</summary>
    public static DateTime GetLatestStart(DateTime now) => now.Date.AddDays(-(FileSearchConfig.LatestDays - 1));

    /// <summary>Mula 00:00 ng Start hanggang 23:59:59.999 ng End.</summary>
    public static (long fromTicks, long toTicks) GetRange(DateTime start, DateTime end)
        => (start.Date.Ticks, end.Date.AddDays(1).AddTicks(-1).Ticks);

    /// <summary>
    /// Hindi sensitibo sa laki ng letra. Walang * o ? = "naglalaman ng";
    /// may * o ? = wildcard na kailangang tumugma sa buong pangalan.
    /// </summary>
    public static Func<string, bool> BuildNameMatcher(string text)
    {
        var needle = (text ?? "").Trim().ToLowerInvariant();
        if (needle.Length == 0) return _ => false;
        if (needle.IndexOfAny(new[] { '*', '?' }) < 0)
            return name => name.ToLowerInvariant().Contains(needle, StringComparison.Ordinal);

        var sb = new StringBuilder("^");
        foreach (var c in needle)
        {
            if (c == '*') sb.Append(".*");
            else if (c == '?') sb.Append('.');
            else sb.Append(Regex.Escape(c.ToString()));
        }
        sb.Append('$');
        var rx = new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return name => rx.IsMatch(name);
    }

    // ---------- paghahanap ----------

    private class Ctx
    {
        public SearchSource Source = new();
        public SearchOptions Opt = new();
        public List<SearchItem> Items = new();
        public int Scanned, Skipped;
        public bool ResultLimited, ScanLimited;
        public CancellationToken Token;
        public IProgress<int>? Progress;
        public bool Stopped => Token.IsCancellationRequested;
    }

    /// <summary>Hinahanap sa lahat ng source. Ang pinakabago ang nauuna sa resulta. Tumatakbo sa background thread.</summary>
    public static SearchResult Scan(IEnumerable<SearchSource> sources, SearchOptions opt, CancellationToken token, IProgress<int>? progress)
    {
        var c = new Ctx { Opt = opt, Token = token, Progress = progress };
        foreach (var src in sources)
        {
            if (c.Stopped || c.ResultLimited || c.ScanLimited) break;
            c.Source = src;
            Walk(new DirectoryInfo(src.Path), new List<string>(), 0, c);
        }

        c.Items.Sort((a, b) =>
        {
            int byDate = b.Modified.CompareTo(a.Modified);
            return byDate != 0 ? byDate : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        });

        return new SearchResult
        {
            Items = c.Items,
            Scanned = c.Scanned,
            Skipped = c.Skipped,
            IsStopped = c.Stopped,
            IsResultLimited = c.ResultLimited,
            IsScanLimited = c.ScanLimited
        };
    }

    private static long Walk(DirectoryInfo dir, List<string> segments, int depth, Ctx c)
    {
        long newest = 0;
        try
        {
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (c.Stopped || c.ResultLimited || c.ScanLimited) break;
                c.Scanned++;
                if (c.Scanned > FileSearchConfig.MaxScanned) { c.ScanLimited = true; break; }
                if (c.Scanned % FileSearchConfig.YieldEvery == 0) c.Progress?.Report(c.Scanned);

                if (entry is FileInfo file)
                {
                    if (file.Name.StartsWith(FileSearchConfig.IgnoredPrefix, StringComparison.Ordinal)) continue;
                    // By name: salain muna ang pangalan bago basahin ang petsa (mas mabilis)
                    if (c.Opt.NameMatcher != null && !c.Opt.NameMatcher(file.Name)) continue;

                    long ticks = file.LastWriteTime.Ticks;
                    if (ticks > newest) newest = ticks;
                    if (ticks < c.Opt.FromTicks || ticks > c.Opt.ToTicks) continue;
                    Add(c, file.Name, FileSearchConfig.TypeFile, file.LastWriteTime, file.Length, segments, file.FullName);
                }
                else if (entry is DirectoryInfo sub && depth < FileSearchConfig.MaxDepth)
                {
                    // huwag sundan ang shortcut/junction papunta sa ibang lugar (iwas paulit-ulit na loop)
                    if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                    var subSegments = new List<string>(segments) { sub.Name };
                    long subNewest = Walk(sub, subSegments, depth + 1, c);
                    if (subNewest > newest) newest = subNewest;

                    // Folder ay kasama sa Latest at Search Date: kung ang pinakabagong file sa loob ay nasa range,
                    // o kung ang Date Modified mismo ng folder ay nasa range (kasama ang walang laman na folder)
                    if (c.Opt.IncludeFolders)
                    {
                        long folderTicks = 0;
                        if (subNewest > 0 && subNewest >= c.Opt.FromTicks && subNewest <= c.Opt.ToTicks) folderTicks = subNewest;
                        else
                        {
                            long own = sub.LastWriteTime.Ticks;
                            if (own >= c.Opt.FromTicks && own <= c.Opt.ToTicks) folderTicks = own;
                        }
                        if (folderTicks > 0)
                            Add(c, sub.Name, FileSearchConfig.TypeFolder, new DateTime(folderTicks), null, segments, sub.FullName);
                    }

                    // By name: ang folder na tugma ang pangalan ay kasama rin (anuman ang petsa)
                    if (c.Opt.MatchFolderNames && c.Opt.NameMatcher != null && c.Opt.NameMatcher(sub.Name))
                    {
                        long matched = FindNewest(sub, depth + 1, c);
                        Add(c, sub.Name, FileSearchConfig.TypeFolder, matched > 0 ? new DateTime(matched) : sub.LastWriteTime, null, segments, sub.FullName);
                    }
                }
            }
        }
        catch (Exception)
        {
            // Hindi mabasa ang folder (walang access o naputol ang network): laktawan, tuloy ang iba
            c.Skipped++;
        }
        return newest;
    }

    private static long FindNewest(DirectoryInfo dir, int depth, Ctx c)
    {
        long newest = 0;
        try
        {
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (c.Stopped || c.ScanLimited) break;
                c.Scanned++;
                if (c.Scanned > FileSearchConfig.MaxScanned) { c.ScanLimited = true; break; }

                if (entry is FileInfo f)
                {
                    if (f.Name.StartsWith(FileSearchConfig.IgnoredPrefix, StringComparison.Ordinal)) continue;
                    if (f.LastWriteTime.Ticks > newest) newest = f.LastWriteTime.Ticks;
                }
                else if (entry is DirectoryInfo d && depth < FileSearchConfig.MaxDepth
                         && !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    long inner = FindNewest(d, depth + 1, c);
                    if (inner > newest) newest = inner;
                }
            }
        }
        catch (Exception) { c.Skipped++; }
        return newest;
    }

    private static void Add(Ctx c, string name, string type, DateTime modified, long? size, List<string> segments, string fullPath)
    {
        if (c.Items.Count >= FileSearchConfig.MaxResults) { c.ResultLimited = true; return; }
        c.Items.Add(new SearchItem
        {
            Name = name,
            Type = type,
            Modified = modified,
            SizeBytes = size,
            SourceLabel = c.Source.Label,
            FolderPath = System.IO.Path.Combine(new[] { c.Source.Path }.Concat(segments).ToArray()),
            FullPath = fullPath
        });
    }

    // ---------- pagpapadala (kopya lang) ----------

    /// <summary>Ang destination ba ay mismong source folder o nasa loob nito? Para hindi magkopya sa sarili.</summary>
    public static bool IsInsideSource(string destination, IEnumerable<string> sourcePaths)
    {
        var dest = Normalize(destination);
        foreach (var src in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(src)) continue;
            var s = Normalize(src);
            if (dest.Equals(s, StringComparison.OrdinalIgnoreCase)) return true;
            if (dest.StartsWith(s + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string Normalize(string p)
        => System.IO.Path.GetFullPath(p.Trim()).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);

    /// <summary>Ilan sa mga item ang may kapangalan na sa destination (file lang).</summary>
    public static int CountExisting(IEnumerable<SearchItem> items, string destination)
        => items.Count(i => i.IsFile ? File.Exists(System.IO.Path.Combine(destination, i.Name))
                         : i.IsFolder && Directory.Exists(System.IO.Path.Combine(destination, i.Name)));

    private static string CopyOne(SearchItem item, string destination, bool overwrite)
    {
        if (item.IsFolder) return CopyFolder(item, destination, overwrite);
        if (!item.IsFile) return FileSearchConfig.Failed;

        var target = System.IO.Path.Combine(destination, item.Name);
        bool hasExisting = File.Exists(target);
        if (hasExisting && !overwrite) return FileSearchConfig.Exists;

        // kopya muna sa pansamantalang file, saka ililipat; ang luma ay napapalitan lang kapag natapos ang kopya
        var temp = System.IO.Path.Combine(destination, "." + Guid.NewGuid().ToString("N") + ".sending");
        try
        {
            File.Copy(item.FullPath, temp, overwrite: false);
            File.Move(temp, target, overwrite: true);
            return hasExisting ? FileSearchConfig.Replaced : FileSearchConfig.Sent;
        }
        catch (Exception)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* walang magagawa */ }
            return FileSearchConfig.Failed;
        }
    }

    /// <summary>Kopyahin ang buong folder (kasama ang laman) papunta sa [destination]\[pangalan ng folder].</summary>
    private static string CopyFolder(SearchItem item, string destination, bool overwrite)
    {
        var sep = System.IO.Path.DirectorySeparatorChar.ToString();
        var source = item.FullPath.TrimEnd('\\', '/');
        var target = System.IO.Path.Combine(destination, item.Name);
        bool hasExisting = Directory.Exists(target);
        if (hasExisting && !overwrite) return FileSearchConfig.Exists;

        // bawal kopyahin ang folder papunta sa loob ng sarili nito (walang katapusang kopya)
        var dest = destination.TrimEnd('\\', '/') + sep;
        if (dest.StartsWith(source + sep, StringComparison.OrdinalIgnoreCase)) return FileSearchConfig.Failed;

        try
        {
            if (hasExisting)
            {
                CopyDirectory(new DirectoryInfo(source), target);      // pinapalitan ang kapangalang file
                return FileSearchConfig.Replaced;
            }

            // bago: kopya muna sa pansamantalang folder, saka ililipat ang pangalan kapag tapos na
            var temp = System.IO.Path.Combine(destination, "." + Guid.NewGuid().ToString("N") + ".sending");
            try
            {
                CopyDirectory(new DirectoryInfo(source), temp);
                Directory.Move(temp, target);
                return FileSearchConfig.Sent;
            }
            catch
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { /* walang magagawa */ }
                throw;
            }
        }
        catch (Exception)
        {
            return FileSearchConfig.Failed;
        }
    }

    private static void CopyDirectory(DirectoryInfo from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in from.EnumerateFileSystemInfos())
        {
            var path = System.IO.Path.Combine(to, entry.Name);
            if (entry is FileInfo f)
            {
                if (f.Name.StartsWith(FileSearchConfig.IgnoredPrefix, StringComparison.Ordinal)) continue;
                f.CopyTo(path, overwrite: true);
            }
            else if (entry is DirectoryInfo d && !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                CopyDirectory(d, path);
            }
        }
    }

    /// <summary>
    /// Ipinapadala ang listahan. Kung dalawang napiling file ang magkapareho ang pangalan,
    /// ang una lang ang kokopyahin (EXISTS ang pangalawa), para walang magpatong.
    /// </summary>
    public static SendSummary Send(IReadOnlyList<SearchItem> items, string destination, bool overwrite,
                                   CancellationToken token, Action<SearchItem, int> onItem)
    {
        var summary = new SendSummary();
        var copiedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int done = 0;

        foreach (var item in items)
        {
            if (token.IsCancellationRequested) { summary.IsStopped = true; break; }

            string status = copiedNames.Contains(item.Name)
                ? FileSearchConfig.Exists
                : CopyOne(item, destination, overwrite);

            if (status is FileSearchConfig.Sent or FileSearchConfig.Replaced) copiedNames.Add(item.Name);

            switch (status)
            {
                case FileSearchConfig.Sent: summary.Sent++; break;
                case FileSearchConfig.Replaced: summary.Replaced++; break;
                case FileSearchConfig.Exists: summary.Exists++; break;
                default: summary.Failed++; break;
            }

            item.Status = status;
            done++;
            onItem(item, done);
        }
        return summary;
    }

    /// <summary>Dagdag lang sa dulo ng [Saving path]\logs\send-log.txt: [oras] | sender | status | file | galing | destination</summary>
    public static string AppendLog(string savingPath, string senderName, IEnumerable<SearchItem> processed, string destination)
    {
        var lines = processed.Select(i =>
            "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "]" + FileSearchConfig.LogSeparator +
            string.Join(FileSearchConfig.LogSeparator, new[] { senderName, i.Status, i.Name, i.FolderPath, destination }.Select(Clean)))
            .ToList();
        if (lines.Count == 0) return "";

        var folder = System.IO.Path.Combine(savingPath, FileSearchConfig.LogFolder);
        Directory.CreateDirectory(folder);
        var file = System.IO.Path.Combine(folder, FileSearchConfig.LogFile);
        File.AppendAllText(file, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
        return file;
    }

    private static string Clean(string? v)
        => (v ?? "").Replace("\r", " ").Replace("\n", " ").Replace(FileSearchConfig.LogSeparator.Trim(), "/");
}
