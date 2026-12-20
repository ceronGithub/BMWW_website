using System.IO;
using System.Text.Json;

namespace BMWW;

/// <summary>Isang file na nabasa ng GetFileData: ang CSV ay naka-rows; ang text file ay naka-Text; ang iba ay metadata lang.</summary>
public class GetFileEntry
{
    public string Name { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public long Bytes { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime ModifiedUtc { get; set; }
    /// <summary>csv / text / other / skipped (masyadong malaki o hindi mabasa).</summary>
    public string Kind { get; set; } = "other";
    public List<string[]>? Rows { get; set; }
    public string? Text { get; set; }
    public string? Note { get; set; }
}

public class GetFileDataResult
{
    public string Source { get; set; } = "";
    public DateTime ReadAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Ang bagong file (top level ng source) at ang bagong folder (isang level sa ilalim ng source). Null kung wala.</summary>
    public GetFileEntry? NewFile { get; set; }
    public string? NewFolder { get; set; }
    public DateTime? NewFolderCreatedUtc { get; set; }
    public List<GetFileEntry> FolderFiles { get; set; } = new();
    /// <summary>True kung ang pinakabagong sulat sa file at folder ay mas luma na sa settleSeconds (tapos nang sulatan ng machine).</summary>
    public bool Settled { get; set; }
    public string? Error { get; set; }
    public bool Found => NewFile != null || NewFolder != null;
}

/// <summary>
/// get_file_data: sa isang source folder (hal. Data source 1) kunin ang BAGONG FILE at ang BAGONG FOLDER, at basahin
/// ang laman ng file at ng buong folder. Basa lang (FileShare.ReadWrite), walang binabago sa source.
/// Hindi pa nakakabit sa kahit anong screen o bat; tawagin ito (GetFileData.Run) kung saan kailangan.
/// </summary>
public static class GetFileData
{
    private static readonly string[] TextExt = { ".txt", ".ini", ".log", ".json", ".xml" };

    /// <param name="source">Folder na babantayan (hal. AppSettings.DataSource1).</param>
    /// <param name="sinceUtc">Kung may halaga, ang file / folder na na-create LANG pagkatapos nito ang bago; kung wala, ang pinakabago.</param>
    /// <param name="filePattern">Pattern ng bagong file sa top level ng source.</param>
    /// <param name="settleSeconds">Ilang segundo na walang sulat bago ituring na tapos na (Settled).</param>
    public static GetFileDataResult Run(string source, DateTime? sinceUtc = null, string filePattern = "*.csv", int settleSeconds = 10)
    {
        var res = new GetFileDataResult { Source = source ?? "" };
        try
        {
            if (string.IsNullOrWhiteSpace(source) || !Directory.Exists(source)) { res.Error = "The source folder cannot be found."; return res; }
            var root = new DirectoryInfo(source);

            FileInfo? newFile = null;
            foreach (var f in root.EnumerateFiles(filePattern))
                if ((sinceUtc == null || f.CreationTimeUtc > sinceUtc) && (newFile == null || f.CreationTimeUtc > newFile.CreationTimeUtc)) newFile = f;

            DirectoryInfo? newDir = null;
            foreach (var d in root.EnumerateDirectories())
                if ((sinceUtc == null || d.CreationTimeUtc > sinceUtc) && (newDir == null || d.CreationTimeUtc > newDir.CreationTimeUtc)) newDir = d;

            var latestWrite = DateTime.MinValue;
            if (newFile != null)
            {
                res.NewFile = Read(newFile, newFile.Name);
                latestWrite = newFile.LastWriteTimeUtc;
            }
            if (newDir != null)
            {
                res.NewFolder = newDir.FullName;
                res.NewFolderCreatedUtc = newDir.CreationTimeUtc;
                if (newDir.LastWriteTimeUtc > latestWrite) latestWrite = newDir.LastWriteTimeUtc;
                foreach (var f in newDir.EnumerateFiles("*", SearchOption.AllDirectories).OrderBy(x => x.CreationTimeUtc).ThenBy(x => x.Name))
                {
                    res.FolderFiles.Add(Read(f, Path.GetRelativePath(newDir.FullName, f.FullName)));
                    if (f.LastWriteTimeUtc > latestWrite) latestWrite = f.LastWriteTimeUtc;
                }
            }
            res.Settled = res.Found && latestWrite <= DateTime.UtcNow.AddSeconds(-Math.Max(0, settleSeconds));
        }
        catch (UnauthorizedAccessException) { res.Error = "No permission to read the source folder."; }
        catch (Exception ex) { res.Error = ex.Message; }
        return res;
    }

    private static GetFileEntry Read(FileInfo f, string rel)
    {
        var e = new GetFileEntry
        {
            Name = f.Name, RelativePath = rel, Bytes = f.Length,
            CreatedUtc = f.CreationTimeUtc, ModifiedUtc = f.LastWriteTimeUtc,
        };
        try
        {
            var ext = f.Extension.ToLowerInvariant();
            if (ext == ".csv")
            {
                if (f.Length > MasterConfig.CsvMaxBytes) { e.Kind = "skipped"; e.Note = "File is too large."; return e; }
                e.Kind = "csv";
                e.Rows = MasterCsv.ReadRows(f.FullName);
            }
            else if (TextExt.Contains(ext))
            {
                if (f.Length > MasterConfig.CsvMaxBytes) { e.Kind = "skipped"; e.Note = "File is too large."; return e; }
                e.Kind = "text";
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, true);
                e.Text = sr.ReadToEnd();
            }
        }
        catch (Exception ex) { e.Kind = "skipped"; e.Note = ex.Message; }
        return e;
    }

    /// <summary>Isulat ang resulta bilang JSON (hal. sa Saving o Server path) para mabasa ng ibang program.</summary>
    public static void ExportJson(GetFileDataResult result, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }
}
