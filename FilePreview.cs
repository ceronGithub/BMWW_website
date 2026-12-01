using System.Data;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Slider_lapping;

/// <summary>
/// Preview ng isang file sa Result (basa lang): text, CSV (talaan), larawan.
/// Port ng preview ng Search Files ng BMWW_website; ang PDF ay hindi kayang i-preview dito.
/// </summary>
public static class FilePreview
{
    private const int MaxBytes = 262144;          // 256 KB
    private const int MaxRows = 200;
    private const int MaxColumns = 40;
    private const long ImageMaxBytes = 20L * 1024 * 1024;

    private static readonly string[] TextExt = { "txt", "log", "json", "xml", "ini", "cfg", "md", "bat", "js", "html", "htm", "css" };
    private static readonly string[] CsvExt = { "csv" };
    private static readonly string[] ImageExt = { "png", "jpg", "jpeg", "gif", "bmp", "webp" };

    public static void Show(Window? owner, SearchItem item)
    {
        var win = new Window
        {
            Title = "Preview: " + item.Name,
            Width = 860,
            Height = 600,
            MinWidth = 520,
            MinHeight = 360,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false,
            Style = (Style)Application.Current.FindResource("AppWindow"),
        };
        if (owner != null) win.Owner = owner;

        var root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var meta = new TextBlock
        {
            Text = $"{item.FullPath}   |   {item.ModifiedText}   |   {item.SizeText}",
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 0, 10),
            ToolTip = item.FullPath,
        };
        root.Children.Add(meta);

        var note = new TextBlock
        {
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };
        Grid.SetRow(note, 2);
        root.Children.Add(note);

        var body = Build(item, note);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        win.Content = root;
        win.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        win.ShowDialog();
    }

    private static UIElement Message(string text) => new TextBlock
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
        VerticalAlignment = VerticalAlignment.Top,
    };

    private static UIElement Build(SearchItem item, TextBlock note)
    {
        var ext = Path.GetExtension(item.Name).TrimStart('.').ToLowerInvariant();
        try
        {
            if (!File.Exists(item.FullPath))
                return Message("The file could not be opened for preview. It may have been moved or deleted.");

            if (ImageExt.Contains(ext)) return BuildImage(item);
            if (CsvExt.Contains(ext)) return BuildCsv(item, note);
            if (TextExt.Contains(ext)) return BuildText(item, note);
            return Message("No preview for this type of file.");
        }
        catch (UnauthorizedAccessException)
        {
            return Message("Protected: no permission to open this file.");
        }
        catch (Exception)
        {
            return Message("The file could not be opened for preview. It may have been moved or deleted.");
        }
    }

    /// <summary>Binabasa ang unang MaxBytes lang; bukas pa rin ang file sa ibang program (FileShare.ReadWrite).</summary>
    private static (string text, bool partial, long total) ReadHead(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long total = fs.Length;
        var buf = new byte[Math.Min(total, MaxBytes)];
        int read = 0;
        while (read < buf.Length)
        {
            int n = fs.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return (Encoding.UTF8.GetString(buf, 0, read), total > MaxBytes, total);
    }

    private static UIElement BuildText(SearchItem item, TextBlock note)
    {
        var (text, partial, total) = ReadHead(item.FullPath);
        if (text.Length == 0) return Message("The file is empty.");
        if (text.Contains('\0')) return Message("This does not look like a text file, so there is no preview.");
        if (partial) note.Text = $"Showing the first {MaxBytes / 1024} KB of {total / 1024} KB.";

        return new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
    }

    private static UIElement BuildCsv(SearchItem item, TextBlock note)
    {
        var (text, partial, _) = ReadHead(item.FullPath);
        if (text.Length == 0) return Message("The file is empty.");
        if (text.Contains('\0')) return Message("This does not look like a text file, so there is no preview.");

        var rows = ParseCsv(text, MaxRows);
        int cols = Math.Min(MaxColumns, rows.Count == 0 ? 0 : rows.Max(r => r.Count));

        var table = new DataTable();
        for (int c = 0; c < cols; c++) table.Columns.Add("C" + (c + 1));
        foreach (var r in rows)
        {
            var row = table.NewRow();
            for (int c = 0; c < cols && c < r.Count; c++) row[c] = r[c];
            table.Rows.Add(row);
        }

        var noteList = new List<string> { $"Showing the first {rows.Count} row(s)." };
        if (rows.Any(r => r.Count > MaxColumns)) noteList.Add($"Only the first {MaxColumns} columns.");
        if (partial) noteList.Add($"Only the first {MaxBytes / 1024} KB was read.");
        note.Text = string.Join(" ", noteList);

        var grid = new DataGrid
        {
            ItemsSource = table.DefaultView,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.All,
            HorizontalGridLinesBrush = (Brush)Application.Current.FindResource("RuleBrush"),
            VerticalGridLinesBrush = (Brush)Application.Current.FindResource("RuleBrush"),
            BorderBrush = (Brush)Application.Current.FindResource("RuleBrush"),
            Background = (Brush)Application.Current.FindResource("PanelBrush"),
            RowBackground = (Brush)Application.Current.FindResource("PanelBrush"),
            FontFamily = new FontFamily("Consolas"),
            EnableRowVirtualization = true,
        };
        return grid;
    }

    /// <summary>Simpleng CSV parser (may quotes). Hanggang maxRows na row.</summary>
    private static List<List<string>> ParseCsv(string text, int maxRows)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;

        for (int i = 0; i < text.Length && rows.Count < maxRows; i++)
        {
            char ch = text[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(ch);
                continue;
            }

            switch (ch)
            {
                case '"': quoted = true; break;
                case ',': row.Add(cell.ToString()); cell.Clear(); break;
                case '\r': break;
                case '\n':
                    row.Add(cell.ToString()); cell.Clear();
                    rows.Add(row); row = new List<string>();
                    break;
                default: cell.Append(ch); break;
            }
        }
        if (rows.Count < maxRows && (cell.Length > 0 || row.Count > 0))
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }
        return rows;
    }

    private static UIElement BuildImage(SearchItem item)
    {
        var info = new FileInfo(item.FullPath);
        if (info.Length > ImageMaxBytes) return Message("The file is too big to preview.");

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;       // basahin agad para hindi naka-lock ang file
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bmp.UriSource = new Uri(item.FullPath);
        bmp.EndInit();
        bmp.Freeze();

        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Image { Source = bmp, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left },
        };
    }
}
