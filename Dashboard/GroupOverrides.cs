using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Manual na group ng Lot tracking (Create group / Add to group / Remove from group). Ito ang tanging sinusulat ng Dashboard sa server:
///   [Sender folder]\lot_tracking\group_overrides.json   { "overrides": { "[row Id]": "[group]" } }   (kada machine; binabasa ng BMWW)
///   [Server path]\lot_groups\group_titles.json          { "titles": [ "[group]", ... ] }               (mga ginawang group)
/// Ang BMWW ang naglalapat ng override sa lot_tracking.json (LotTracker.ApplyGroupOverrides), kaya lumilitaw din ito sa BMWW.
/// Walang override = awtomatikong group (Wafer).
/// </summary>
public static class GroupOverrideStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static string PathOf(string senderDir) => Path.Combine(senderDir, "lot_tracking", "group_overrides.json");

    public static string TitlesPath(string serverPath) => Path.Combine(serverPath.Trim(), "lot_groups", "group_titles.json");

    public static Dictionary<string, string> Read(string senderDir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = PathOf(senderDir);
            if (!File.Exists(path)) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!top.Name.Equals("overrides", StringComparison.OrdinalIgnoreCase) || top.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var p in top.Value.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                        map[p.Name] = p.Value.GetString()!.Trim();
            }
        }
        catch (Exception ex) { DashLog.Error("Group overrides read", ex); }
        return map;
    }

    /// <summary>Ilagay (group = pangalan) o alisin (group = null / blangko) ang mga row sa group. Mga row ay ng iisang machine (senderDir).</summary>
    public static void Set(string senderDir, IEnumerable<string> rowIds, string? group)
    {
        ViewerMode.ThrowIfViewer();                         // VW-03
        var map = Read(senderDir);
        foreach (var id in rowIds)
        {
            if (string.IsNullOrWhiteSpace(group)) map.Remove(id);
            else map[id] = group.Trim();
        }
        var body = JsonSerializer.Serialize(new { overrides = map }, Opt);
        WriteAtomic(PathOf(senderDir), body);
        // ang reader (BMWW_server_reader.bat) ay kokopya nito sa lokal na cache sa susunod na ikot; para agad makita ang pagbabago, isinusulat din dito
        try
        {
            var cached = PathOf(ServerCache.SenderDirInCache(senderDir));
            if (File.Exists(cached)) WriteAtomic(cached, body);
        }
        catch (Exception ex) { DashLog.Error("Group overrides cache", ex); }
    }

    public static List<string> ReadTitles(string? serverPath)
    {
        var list = new List<string>();
        try
        {
            if (string.IsNullOrWhiteSpace(serverPath)) return list;
            var path = TitlesPath(serverPath);
            if (!File.Exists(path)) return list;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            foreach (var top in doc.RootElement.EnumerateObject())
            {
                if (!top.Name.Equals("titles", StringComparison.OrdinalIgnoreCase) || top.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var t in top.Value.EnumerateArray())
                    if (t.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(t.GetString())) list.Add(t.GetString()!.Trim());
            }
        }
        catch (Exception ex) { DashLog.Error("Group titles read", ex); }
        return list;
    }

    /// <summary>Idagdag ang bagong group title. False kung pareho na ang pangalan.</summary>
    public static bool AddTitle(string serverPath, string title)
    {
        ViewerMode.ThrowIfViewer();                         // VW-03
        var titles = ReadTitles(serverPath);
        if (titles.Any(t => string.Equals(t, title, StringComparison.OrdinalIgnoreCase))) return false;
        titles.Add(title);
        WriteAtomic(TitlesPath(serverPath), JsonSerializer.Serialize(new { titles }, Opt));
        return true;
    }

    private static void WriteAtomic(string path, string body)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, body, new UTF8Encoding(false));
        File.Move(temp, path, true);
        DashSaving.Copy(path);
    }

    /// <summary>Invalid na pangalan ng group (para ligtas sa file name ng CSV: ang group = subfolder).</summary>
    public static string? Validate(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Type a group title.";
        if (title.Trim().Length > 40) return "The group title is too long (40 characters at most).";
        if (title.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "The group title cannot have these characters:  \\ / : * ? \" < > |";
        return null;
    }
}

/// <summary>Maliit na dialog: ilagay ang title ng bagong group.</summary>
public sealed class GroupTitleWindow : Window
{
    private readonly TextBox _box = new() { Height = 32, FontSize = 14, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 40 };
    private readonly TextBlock _err = new()
    {
        Foreground = (Brush)Application.Current.FindResource("BadBrush"), FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed
    };

    public string Title_ => _box.Text.Trim();

    public GroupTitleWindow()
    {
        Title = "Create group";
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = "Group title", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(_box);
        panel.Children.Add(_err);

        var ok = new Button { Content = "CREATE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 100, IsDefault = true };
        ok.Click += (_, _) =>
        {
            var error = GroupOverrideStore.Validate(_box.Text);
            if (error != null) { _err.Text = error; _err.Visibility = Visibility.Visible; return; }
            DialogResult = true;
        };
        var cancel = new Button { Content = "Cancel", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0),
            Children = { ok, cancel }
        });
        Content = panel;
        Loaded += (_, _) => _box.Focus();
    }
}
