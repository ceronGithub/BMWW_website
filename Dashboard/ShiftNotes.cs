using System.IO;
using System.Text.Json;

namespace Dashboard;

/// <summary>Isang note para sa susunod na shift (BH9). Key = shift kung saan isinulat ("2026-12-08|Night").</summary>
public class ShiftNoteJson
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public string By { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>
/// BH9: [Server path]\endorsement\shift_notes.json = listahan ng notes (isa kada shift, pinakabago ang nasa dulo; hanggang 60).
/// Ang Dashboard ang sumusulat (user ang nag-type); ang sumunod na shift ang nakakakita ng note ng nakaraang shift.
/// Walang ibang file na ginagalaw.
/// </summary>
public static class ShiftNoteStore
{
    private const int Keep = 60;
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static string PathOf(string server) => Path.Combine(server.Trim(), "endorsement", "shift_notes.json");

    public static List<ShiftNoteJson> Load(string server)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(server)) return new();
            var path = PathOf(server);
            if (!File.Exists(path)) return new();
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<List<ShiftNoteJson>>(fs, Opt) ?? new();
        }
        catch (Exception ex)
        {
            DashLog.Error("Shift notes read", ex);
            return new();
        }
    }

    /// <summary>Note na isinulat sa mismong shift na ito (blangko kung wala).</summary>
    public static ShiftNoteJson? Own(List<ShiftNoteJson> all, string key) => all.LastOrDefault(n => n.Key == key);

    /// <summary>Pinakabagong note ng ibang (nakaraang) shift na may laman.</summary>
    public static ShiftNoteJson? FromPrevious(List<ShiftNoteJson> all, string key) =>
        all.Where(n => n.Key != key && !string.IsNullOrWhiteSpace(n.Text)).OrderBy(n => n.At).LastOrDefault();

    /// <summary>Isulat ang note ng shift na ito (pinapalitan ang dating note ng parehong shift). Ibabalik ang error text, blangko kung ok.</summary>
    public static string Save(string server, string key, string text)
    {
        if (ViewerMode.BmwwViewer) return ViewerMode.ReadOnlyMessage;       // VW-03
        try
        {
            if (string.IsNullOrWhiteSpace(server)) return "Set the Server path in Settings first.";
            var all = Load(server);
            all.RemoveAll(n => n.Key == key);
            if (!string.IsNullOrWhiteSpace(text))
                all.Add(new ShiftNoteJson { Key = key, Text = text.Trim(), By = Environment.UserName, At = DateTime.Now });
            if (all.Count > Keep) all = all.OrderBy(n => n.At).Skip(all.Count - Keep).ToList();
            var path = PathOf(server);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(all, Opt));
            File.Move(temp, path, true);
            DashSaving.Copy(path);
            return "";
        }
        catch (Exception ex)
        {
            DashLog.Error("Shift notes save", ex);
            return "Cannot save the note: " + ex.Message;
        }
    }
}
