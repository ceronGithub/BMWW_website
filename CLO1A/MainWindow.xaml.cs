using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CLO1A;

/// <summary>
/// CLO1A window: 6 path field lang (PTR, FS, PROFILE, MASTER, CLO1A, SERVER). Walang ibang ginagawa dito:
/// ang pagbasa at pagpasa ng files ay gawa ng clo1a_sync.bat (katabi ng exe), na binabasa ang mga path na ito.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly Brush OkBrush = new SolidColorBrush(Color.FromRgb(0x16, 0x8F, 0x86));
    private static readonly Brush BadBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x5B, 0x6F, 0x86));

    private readonly Clo1aSettings _settings = Clo1aSettings.Load();
    private readonly Dictionary<string, TextBox> _boxes = new();
    private readonly Dictionary<string, TextBlock> _marks = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _checking;

    public MainWindow()
    {
        InitializeComponent();
        BuildRows();
        _timer.Tick += (_, _) => UpdateSyncStatus();
        _timer.Start();
        UpdateSyncStatus();
        Loaded += async (_, _) => await CheckAsync();
    }

    private void BuildRows()
    {
        foreach (var f in Clo1aSettings.Fields)
        {
            var label = new TextBlock { Text = f.Label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) };
            var hint = new TextBlock { Text = f.Hint, Foreground = MutedBrush, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 4) };
            var box = new TextBox { Text = _settings.Get(f.Key), Padding = new Thickness(6, 5, 6, 5) };
            var browse = new Button { Content = "Browse...", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), Tag = f.Key };
            browse.Click += Browse_Click;
            var mark = new TextBlock { Width = 130, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 11.5 };

            var row = new DockPanel();
            DockPanel.SetDock(mark, Dock.Right);
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(mark);
            row.Children.Add(browse);
            row.Children.Add(box);       // huling child = pumupuno sa natitirang lapad

            _boxes[f.Key] = box;
            _marks[f.Key] = mark;
            PathsHost.Children.Add(label);
            PathsHost.Children.Add(hint);
            PathsHost.Children.Add(row);
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string key) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select folder", Multiselect = false };
        var current = _boxes[key].Text.Trim().Trim('"');
        if (current.Length > 0) dlg.InitialDirectory = current;
        if (dlg.ShowDialog(this) == true) _boxes[key].Text = dlg.FolderName;
    }

    private string ValueOf(string key) => _boxes[key].Text.Trim().Trim('"');

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in Clo1aSettings.Fields) _settings.Set(f.Key, ValueOf(f.Key));
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        SavedText.Text = "Saved. clo1a_sync will pick it up within " + _settings.IntervalSeconds + " seconds.";
        await CheckAsync();
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            foreach (var f in Clo1aSettings.Fields)
            {
                var mark = _marks[f.Key];
                var p = ValueOf(f.Key);
                if (p.Length == 0)
                {
                    var required = f.Key == "ServerPath";
                    Mark(mark, required ? "required" : "blank - skipped", required ? BadBrush : MutedBrush);
                    continue;
                }
                Mark(mark, "checking...", MutedBrush);
                var ok = await ExistsAsync(p);
                Mark(mark, ok ? "found" : "not found", ok ? OkBrush : BadBrush);
            }
        }
        finally { _checking = false; }
    }

    private static void Mark(TextBlock t, string text, Brush brush)
    {
        t.Text = text;
        t.Foreground = brush;
    }

    /// <summary>Directory.Exists sa network path ay puwedeng matagalan: may 4 segundong limit.</summary>
    private static async Task<bool> ExistsAsync(string path)
    {
        var t = Task.Run(() => Directory.Exists(path));
        var done = await Task.WhenAny(t, Task.Delay(4000));
        return done == t && t.Result;
    }

    private void UpdateSyncStatus()
    {
        bool running = false;
        try
        {
            running = File.Exists(Clo1aSettings.HeartbeatPath)
                      && (DateTime.Now - File.GetLastWriteTime(Clo1aSettings.HeartbeatPath)).TotalSeconds < 60;
        }
        catch { /* ignore */ }

        var startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "CLO1A Sync.vbs");
        SyncStatus.Text = "Sync: " + (running ? "running" : "not running") + "   |   Auto-start at login: " + (File.Exists(startup) ? "installed" : "not installed");
        SyncStatus.Foreground = running ? OkBrush : MutedBrush;
    }

    private void OpenSync_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var bat = Path.Combine(dir, "clo1a_sync.bat");
        if (!File.Exists(bat))
        {
            MessageBox.Show(this, "clo1a_sync.bat was not found next to CLO1A.exe.", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = dir });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
