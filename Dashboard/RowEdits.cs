using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>S4-16: pagbabago ng user sa isang lot row (Operator, Bar type, Tag). Null = walang pagbabago sa field na iyon; Tag "" = alisin ang tag.</summary>
public class RowEdit
{
    public string? Operator { get; set; }
    public string? BarType { get; set; }
    public string? Tag { get; set; }
    public string? Remarks { get; set; }        // Remarks (Note) na itinakda sa Dashboard (MODIFY); "" = blangko
    public string? Barcode { get; set; }         // BARCODE-05 (#3): barcode na inilagay sa Dashboard (Fix); ilalapat ng BMWW
    public string? OverrideReason { get; set; }  // BARCODE-05 (#3): OVERRIDE na itinakda sa Dashboard (Fix); ilalapat ng BMWW
    public string? By { get; set; }              // BARCODE-05 (#3): user@PC na gumawa ng Fix
}

/// <summary>S5: sino ang huling nagtakda ng TAG ng row. Nananatili ito kahit nailapat na ng BMWW ang edit (ang "rows" lang ang inaalis nito). Version = bilang ng pagbabago ng TAG ng row.</summary>
public class TagStamp
{
    public string Tag { get; set; } = "";
    public string By { get; set; } = "";
    public string Instance { get; set; } = "";
    public int Version { get; set; }
    public DateTime At { get; set; }
}

/// <summary>S5: may ibang Dashboard na nagpalit ng TAG ng row mula nang makita mo ito.</summary>
public sealed class TagConflict
{
    public TagStamp Theirs { get; init; } = new();
}

public class RowEditData
{
    public Dictionary<string, RowEdit> Rows { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Operator ng shift ng isang machine ("[petsa]|[Shift]" -> pangalan). Isang beses lang hinihingi; iyon na ang operator ng shift na iyon.</summary>
    public Dictionary<string, string> ShiftOperators { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>S5: huling nagtakda ng TAG kada row (multi-user). Hindi ginagalaw ng BMWW (ang "rows" lang ang inaalis nito).</summary>
    public Dictionary<string, TagStamp> TagStamps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public RowEdit Row(string id)
    {
        if (!Rows.TryGetValue(id, out var e)) Rows[id] = e = new RowEdit();
        return e;
    }
}

/// <summary>
/// Isinusulat ng Dashboard (kasama ng group_overrides.json): [Sender folder]\lot_tracking\row_edits.json
///   { "rows": { "[row Id]": { "operator": "...", "barType": "LB", "tag": "..." } }, "shiftOperators": { "2026-12-05|Morning": "..." } }
/// Ang BMWW ng machine (LotTracker.ApplyRowEdits) ang naglalapat ng "rows" sa lot_tracking.json at nag-aalis ng mga nailapat na.
/// Ang "shiftOperators" ay nananatili (para sa mga bagong row ng parehong shift; display lang sa Dashboard).
/// </summary>
public static class RowEditStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    public static string PathOf(string senderDir) => Path.Combine(senderDir, "lot_tracking", "row_edits.json");

    public static RowEditData Read(string senderDir)
    {
        try
        {
            var path = PathOf(senderDir);
            if (!File.Exists(path)) return new RowEditData();
            var data = JsonSerializer.Deserialize<RowEditData>(File.ReadAllText(path, Encoding.UTF8), Opt) ?? new RowEditData();
            data.Rows = new Dictionary<string, RowEdit>(data.Rows ?? new(), StringComparer.OrdinalIgnoreCase);
            data.ShiftOperators = new Dictionary<string, string>(data.ShiftOperators ?? new(), StringComparer.OrdinalIgnoreCase);
            data.TagStamps = new Dictionary<string, TagStamp>(data.TagStamps ?? new(), StringComparer.OrdinalIgnoreCase);
            return data;
        }
        catch (Exception ex)
        {
            DashLog.Error("Row edits read", ex);
            return new RowEditData();
        }
    }

    /// <summary>Basahin, baguhin, at isulat ulit (atomic). Mga row ay ng iisang machine (senderDir).</summary>
    public static void Update(string senderDir, Action<RowEditData> change)
    {
        ViewerMode.ThrowIfViewer();                         // VW-03
        var data = Read(senderDir);
        change(data);
        var body = JsonSerializer.Serialize(data, Opt);
        WriteAtomic(PathOf(senderDir), body);
        // ang reader (BMWW_server_reader.bat) ay kokopya nito sa lokal na cache sa susunod na ikot; para agad makita, isinusulat din dito
        try
        {
            var cached = PathOf(ServerCache.SenderDirInCache(senderDir));
            if (Directory.Exists(Path.GetDirectoryName(cached))) WriteAtomic(cached, body);
        }
        catch (Exception ex) { DashLog.Error("Row edits cache", ex); }
    }

    // ---------- S5: multi-user TAG ----------

    /// <summary>Natatanging id ng Dashboard na ito (bawat bukas na window); para malaman kung ibang Dashboard ang nagpalit ng TAG.</summary>
    public static readonly string InstanceId = Guid.NewGuid().ToString("N");

    /// <summary>Pangalang ipinapakita sa babala: user@PC.</summary>
    public static string Who => Environment.UserName + "@" + Environment.MachineName;

    private static bool SameTag(string? a, string? b) =>
        string.Equals(string.IsNullOrWhiteSpace(a) ? "NO TAG" : a.Trim(), string.IsNullOrWhiteSpace(b) ? "NO TAG" : b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Tulad ng Update, pero isinusulat lang kapag true ang ibinalik ng change (walang sinusulat kapag may conflict).</summary>
    private static void UpdateIf(string senderDir, Func<RowEditData, bool> change)
    {
        ViewerMode.ThrowIfViewer();                         // VW-03
        var data = Read(senderDir);
        if (!change(data)) return;
        var body = JsonSerializer.Serialize(data, Opt);
        WriteAtomic(PathOf(senderDir), body);
        try
        {
            var cached = PathOf(ServerCache.SenderDirInCache(senderDir));
            if (Directory.Exists(Path.GetDirectoryName(cached))) WriteAtomic(cached, body);
        }
        catch (Exception ex) { DashLog.Error("Row edits cache", ex); }
    }

    /// <summary>
    /// Itakda ang TAG ng row ("" = alisin). Binabasa muna ang pinakabagong row_edits.json sa server: kung ibang Dashboard ang nagpalit ng TAG ng row na ito
    /// mula nang mabasa mo ito (iba ang Version) at iba ang itatakda mo, ibabalik ang TagConflict at WALANG isusulat (maliban kung force = true).
    /// expectedVersion = ang TagVersion ng row sa screen mo. version = bagong Version pagkatapos isulat.
    /// </summary>
    public static TagConflict? SetTag(string senderDir, string rowId, string newTag, int expectedVersion, bool force, out int version)
    {
        TagConflict? conflict = null;
        int written = expectedVersion;
        UpdateIf(senderDir, d =>
        {
            d.TagStamps.TryGetValue(rowId, out var stamp);
            if (!force && stamp != null && stamp.Version != expectedVersion && stamp.Instance != InstanceId && !SameTag(stamp.Tag, newTag))
            {
                conflict = new TagConflict { Theirs = stamp };
                return false;
            }
            d.Row(rowId).Tag = newTag;
            written = (stamp?.Version ?? 0) + 1;
            d.TagStamps[rowId] = new TagStamp { Tag = newTag, By = Who, Instance = InstanceId, Version = written, At = DateTime.Now };
            // huwag lumaki nang walang hanggan: alisin ang stamp na mahigit 30 araw na
            foreach (var old in d.TagStamps.Where(k => DateTime.Now - k.Value.At > TimeSpan.FromDays(30)).Select(k => k.Key).ToList()) d.TagStamps.Remove(old);
            return true;
        });
        version = written;
        return conflict;
    }

    private static void WriteAtomic(string path, string body)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, body, new UTF8Encoding(false));
        File.Move(temp, path, true);
        DashSaving.Copy(path);
    }
}

/// <summary>S4-16: maliit na dialog na humihingi ng OPERATOR ng shift (isang beses lang kada shift kada machine).</summary>
public sealed class OperatorWindow : Window
{
    private readonly TextBox _box = new() { Height = 32, FontSize = 14, Padding = new Thickness(10, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 60 };
    private readonly TextBlock _err = new()
    {
        Foreground = (Brush)Application.Current.FindResource("BadBrush"), FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed
    };

    public string OperatorName => _box.Text.Trim();

    public OperatorWindow(string machine, string shiftTitle)
    {
        Title = "Operator";
        Width = 400;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = "Who is the operator of this shift?", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock
        {
            Text = $"{machine}  \u00B7  {shiftTitle}\nAsked only once. This operator is used for every lot of this shift on this machine.",
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        panel.Children.Add(_box);
        panel.Children.Add(_err);

        var ok = new Button { Content = "SAVE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 100, IsDefault = true };
        ok.Click += (_, _) =>
        {
            if (OperatorName.Length == 0) { _err.Text = "Type the operator name."; _err.Visibility = Visibility.Visible; return; }
            DialogResult = true;
        };
        var cancel = new Button { Content = "Not now", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0),
            Children = { ok, cancel }
        });
        Content = panel;
        Loaded += (_, _) => _box.Focus();
    }
}
