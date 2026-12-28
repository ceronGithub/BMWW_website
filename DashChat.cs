using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Dashboard;

// Chat ng mga Dashboard user. Isang file kada message: [Server path]\chat\yyyy-MM-dd\*.CMPCbmchat (walang overwrite kahit sabay mag-send).
public sealed class DashChat
{
    private sealed record Msg(string By, string Pc, string Text, DateTime At, string? ReplyBy = null, string? ReplyText = null);

    private const int Days = 30, Show = 200;

    // AES-256 key ng .CMPCbmchat (kapareho dapat ng nasa chat_notify.ps1). File = 16 bytes IV + naka-encrypt na JSON.
    private static readonly byte[] ChatKey = Convert.FromBase64String("c5jeb8ZWdnQul9isQSvAiXDgdAGyT8PPxI7QDAlvanY=");

    private static byte[] Encrypt(Msg msg)
    {
        using var aes = Aes.Create();
        aes.Key = ChatKey;
        var iv = RandomNumberGenerator.GetBytes(16);
        return iv.Concat(aes.EncryptCbc(JsonSerializer.SerializeToUtf8Bytes(msg), iv)).ToArray();
    }

    private static Msg? Decrypt(byte[] data)
    {
        if (data.Length < 32) return null;
        using var aes = Aes.Create();
        aes.Key = ChatKey;
        return JsonSerializer.Deserialize<Msg>(aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16)));
    }
    private static readonly string SeenFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "chat_seen.txt");

    private readonly Func<string?> _server;
    private SortedDictionary<string, Msg> _msgs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new();
    private string _loadedFrom = "";
    private bool _busy;

    private readonly Button _open = new() { Content = "CHAT", Padding = new Thickness(18, 8, 18, 8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 28, 36) };
    private readonly Border _panel = new() { Width = 360, HorizontalAlignment = HorizontalAlignment.Right, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(14), Visibility = Visibility.Collapsed };
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox _input = new() { MaxLength = 500, TextWrapping = TextWrapping.Wrap, MaxHeight = 90 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _send = new() { Content = "SEND", Margin = new Thickness(8, 0, 0, 0) };

    private Msg? _reply;   // message na sinasagot ngayon
    private readonly Button _replying = new() { Visibility = Visibility.Collapsed, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };

    private static string Short(string text)
    {
        text = text.ReplaceLineEndings(" ");
        return text.Length > 60 ? text[..60] + "..." : text;
    }

    private void SetReply(Msg? m)
    {
        _reply = m;
        _replying.Visibility = m == null ? Visibility.Collapsed : Visibility.Visible;
        if (m == null) return;
        _replying.Content = new TextBlock { Text = $"Reply kay {m.By}: {Short(m.Text)}  (pindutin para i-cancel)", TextWrapping = TextWrapping.Wrap };
        _input.Focus();
    }

    public static void Attach(Window window, Func<string?> server)
    {
        if (window.Content is Grid root) new DashChat(server).Build(window, root);
    }

    private DashChat(Func<string?> server) => _server = server;

    private void Build(Window window, Grid root)
    {
        try { if (File.Exists(SeenFile)) _seen.UnionWith(File.ReadAllLines(SeenFile)); }
        catch (Exception ex) { DashLog.Error("Chat seen read", ex); }

        _panel.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        _panel.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
        _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        var close = new Button { Content = "CLOSE", HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Toggle(false);
        _send.Click += async (_, _) => await Send(_input.Text);
        _input.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift) { e.Handled = true; await Send(_input.Text); }
        };

        var quick = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        foreach (var text in new[] { "Noted", "Paki-check ang machine", "OK na" })
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) };
            b.Click += async (_, _) => await Send(text);
            quick.Children.Add(b);
        }

        var entry = new DockPanel();
        DockPanel.SetDock(_send, Dock.Right);
        entry.Children.Add(_send);
        entry.Children.Add(_input);

        var dock = new DockPanel();
        DockPanel.SetDock(close, Dock.Top);
        dock.Children.Add(close);
        foreach (var el in new UIElement[] { entry, quick, _replying, _status })   // mula ibaba pataas
        {
            DockPanel.SetDock(el, Dock.Bottom);
            dock.Children.Add(el);
        }
        _scroll.Content = _list;
        dock.Children.Add(_scroll);
        _panel.Child = dock;

        _replying.Click += (_, _) => SetReply(null);
        _open.Click += (_, _) => Toggle(true);
        foreach (var el in new FrameworkElement[] { _open, _panel })
        {
            Grid.SetRowSpan(el, Math.Max(1, root.RowDefinitions.Count));
            Grid.SetColumnSpan(el, Math.Max(1, root.ColumnDefinitions.Count));
            Panel.SetZIndex(el, 900);
            root.Children.Add(el);
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += async (_, _) => await Refresh();
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    private void Toggle(bool show)
    {
        _panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _open.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (!show) return;
        Render();
        _input.Focus();
    }

    private async Task Refresh()
    {
        var server = (_server() ?? "").Trim();
        _send.IsEnabled = server.Length > 0 && !ViewerMode.BmwwViewer;
        if (_busy) return;
        if (server != _loadedFrom) { _msgs = new(StringComparer.Ordinal); _loadedFrom = server; Render(); }
        if (server.Length == 0) { _status.Text = "No Server path set"; return; }

        _busy = true;
        try
        {
            var known = new HashSet<string>(_msgs.Keys);
            var fresh = await Task.Run(() => ReadNew(server, known));   // hiwalay sa UI thread: puwedeng mabagal ang network
            foreach (var (k, m) in fresh) _msgs[k] = m;
            _status.Text = ViewerMode.BmwwViewer ? ViewerMode.ReadOnlyMessage : "";
            if (fresh.Count > 0) Render();
        }
        catch (Exception ex) { _status.Text = "Hindi mabasa ang chat sa Server path."; DashLog.Error("Chat read", ex); }
        finally { _busy = false; }
    }

    private static List<(string, Msg)> ReadNew(string server, HashSet<string> known)
    {
        var found = new List<(string, Msg)>();
        var root = Path.Combine(server, "chat");
        if (!Directory.Exists(server)) throw new DirectoryNotFoundException(server);
        for (var i = Days - 1; i >= 0; i--)
        {
            var dir = Path.Combine(root, DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd"));
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.CMPCbmchat"))
            {
                var key = Path.GetFileName(file);
                if (known.Contains(key)) continue;
                try
                {
                    if (Decrypt(File.ReadAllBytes(file)) is { } m) found.Add((key, m));
                }
                catch (Exception ex) when (ex is IOException or JsonException or CryptographicException or UnauthorizedAccessException) { }   // susubukan ulit sa susunod na ikot
            }
        }
        return found;
    }

    private async Task Send(string text)
    {
        text = text.Trim();
        var server = (_server() ?? "").Trim();
        if (text.Length == 0 || server.Length == 0 || ViewerMode.BmwwViewer) return;
        var reply = _reply;
        var msg = new Msg(Environment.UserName, Environment.MachineName, text, DateTime.Now, reply?.By, reply == null ? null : Short(reply.Text));
        try
        {
            await Task.Run(() =>
            {
                var dir = Path.Combine(server, "chat", msg.At.ToString("yyyy-MM-dd"));
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"{msg.At:yyyyMMddHHmmssfff}_{msg.Pc}_{Guid.NewGuid():N}.CMPCbmchat");
                File.WriteAllBytes(path + ".tmp", Encrypt(msg));
                File.Move(path + ".tmp", path);
            });
            if (_input.Text.Trim() == text) _input.Clear();
            if (ReferenceEquals(_reply, reply)) SetReply(null);
            await Refresh();
        }
        catch (Exception ex) { _status.Text = "Hindi na-send. Subukan ulit."; DashLog.Error("Chat send", ex); }
    }

    private void Render()
    {
        if (_panel.Visibility != Visibility.Visible)
        {
            var unread = _msgs.Keys.Count(k => !_seen.Contains(k));
            _open.Content = unread > 0 ? $"CHAT ({unread})" : "CHAT";
            return;
        }

        _list.Children.Clear();
        foreach (var m in _msgs.Values.TakeLast(Show))
        {
            var head = new TextBlock { Text = $"{m.By} ({m.Pc}), {m.At:MMM d h:mm tt}", FontSize = 11, Margin = new Thickness(0, 8, 0, 2), TextWrapping = TextWrapping.Wrap };
            head.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            var body = new TextBlock { Text = m.Text, TextWrapping = TextWrapping.Wrap };
            body.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
            _list.Children.Add(head);
            if (m.ReplyBy != null)
            {
                var quote = new TextBlock { Text = $"Sagot kay {m.ReplyBy}: {m.ReplyText}", FontSize = 11, FontStyle = FontStyles.Italic, Margin = new Thickness(8, 0, 0, 2), TextWrapping = TextWrapping.Wrap };
                quote.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                _list.Children.Add(quote);
            }
            _list.Children.Add(body);
            if (!ViewerMode.BmwwViewer)
            {
                var answer = new Button { Content = "Reply", FontSize = 11, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                answer.Click += (_, _) => SetReply(m);
                _list.Children.Add(answer);
            }
        }
        _scroll.ScrollToEnd();

        var before = _seen.Count;
        _seen.UnionWith(_msgs.Keys);
        _open.Content = "CHAT";
        if (_seen.Count == before) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SeenFile)!);
            File.WriteAllLines(SeenFile, _msgs.Keys);
        }
        catch (Exception ex) { DashLog.Error("Chat seen write", ex); }
    }
}
