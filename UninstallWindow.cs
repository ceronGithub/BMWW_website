using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Slider_lapping;

/// <summary>
/// S4-26 - dialog ng TDK-TPC UNINSTALLER (gawa sa code, walang XAML). Mga hakbang:
///   1) i-scan at ipakita ang listahan ng buburahin (walang binubura pa)
///   2) i-type ang pangalan ng PC para ma-enable ang UNINSTALL (permanent ang pagbura)
///   3) loading bar habang nagbubura
///   4) hilingin sa user na isara ang app at burahin ang app folder (ang exe ay hindi mabubura habang tumatakbo)
/// </summary>
public class UninstallWindow : Window
{
    private readonly AppSettings _settings;
    private UninstallPlan? _plan;

    private readonly TextBlock _intro = new();
    private readonly TextBox _list = new();
    private readonly TextBlock _confirmLabel = new();
    private readonly TextBox _confirmBox = new();
    private readonly ProgressBar _bar = new();
    private readonly TextBlock _status = new();
    private readonly Button _go = new();
    private readonly Button _cancel = new();
    private readonly Button _closeApp = new();
    private readonly Button _openFolder = new();
    private bool _running;

    private readonly Func<bool>? _isMeasuring;

    public UninstallWindow(AppSettings settings, Func<bool>? isMeasuring = null)
    {
        _settings = settings;
        _isMeasuring = isMeasuring;
        Title = "TDK-TPC UNINSTALLER";
        Width = 760;
        Height = 640;
        MinWidth = 640;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Res("PanelBrush", Brushes.White);

        var root = new Grid { Margin = new Thickness(24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _intro.TextWrapping = TextWrapping.Wrap;
        _intro.Text = "This deletes every file TDK-TPC created for THIS PC (" + SettingsRules.MachineFolderName + ") in the Saving path and in the Server path, " +
                      "stops and removes the BATs, then asks you to finish removing the app. Deleting is permanent and cannot be undone. " +
                      "Do not run it while a measurement is ongoing. Other PCs / machines on the Server path and the Data sources are not touched.";
        Grid.SetRow(_intro, 0);
        root.Children.Add(_intro);

        _list.IsReadOnly = true;
        _list.TextWrapping = TextWrapping.NoWrap;
        _list.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _list.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        _list.FontFamily = new FontFamily("Consolas");
        _list.FontSize = 12;
        _list.Margin = new Thickness(0, 14, 0, 14);
        _list.Padding = new Thickness(10);
        _list.Text = "Scanning the Saving path and the Server path...";
        Grid.SetRow(_list, 1);
        root.Children.Add(_list);

        var confirm = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        _confirmLabel.Text = "To confirm, type the PC name:  " + SettingsRules.MachineFolderName;
        _confirmLabel.FontWeight = FontWeights.SemiBold;
        _confirmBox.Margin = new Thickness(0, 6, 0, 0);
        _confirmBox.Height = 32;
        _confirmBox.VerticalContentAlignment = VerticalAlignment.Center;
        _confirmBox.Padding = new Thickness(8, 0, 8, 0);
        _confirmBox.IsEnabled = false;
        _confirmBox.TextChanged += (_, _) => UpdateGo();
        confirm.Children.Add(_confirmLabel);
        confirm.Children.Add(_confirmBox);
        Grid.SetRow(confirm, 2);
        root.Children.Add(confirm);

        var progress = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        _bar.Height = 14;
        _bar.Minimum = 0;
        _bar.Maximum = 1;
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Margin = new Thickness(0, 6, 0, 0);
        _status.Foreground = Res("MutedBrush", Brushes.Gray);
        progress.Children.Add(_bar);
        progress.Children.Add(_status);
        Grid.SetRow(progress, 3);
        root.Children.Add(progress);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _go.Content = "UNINSTALL";
        _go.MinWidth = 130;
        _go.Height = 34;
        _go.IsEnabled = false;
        _go.Click += Go_Click;
        ApplyStyle(_go, "PrimaryButton");
        _cancel.Content = "Cancel";
        _cancel.MinWidth = 100;
        _cancel.Height = 34;
        _cancel.Margin = new Thickness(10, 0, 0, 0);
        _cancel.Click += (_, _) => { if (!_running) Close(); };
        ApplyStyle(_cancel, "GhostButton");
        _openFolder.Content = "Open app folder";
        _openFolder.MinWidth = 130;
        _openFolder.Height = 34;
        _openFolder.Visibility = Visibility.Collapsed;
        _openFolder.Click += OpenFolder_Click;
        ApplyStyle(_openFolder, "GhostButton");
        _closeApp.Content = "Close TDK-TPC";
        _closeApp.MinWidth = 130;
        _closeApp.Height = 34;
        _closeApp.Margin = new Thickness(10, 0, 0, 0);
        _closeApp.Visibility = Visibility.Collapsed;
        _closeApp.Click += (_, _) => Application.Current.Shutdown();
        ApplyStyle(_closeApp, "PrimaryButton");
        buttons.Children.Add(_openFolder);
        buttons.Children.Add(_go);
        buttons.Children.Add(_cancel);
        buttons.Children.Add(_closeApp);
        Grid.SetRow(buttons, 4);
        root.Children.Add(buttons);

        Content = root;
        Loaded += async (_, _) => await ScanAsync();
        Closing += (_, e) => { if (_running) e.Cancel = true; };
    }

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    private static void ApplyStyle(Button b, string key)
    {
        if (Application.Current.TryFindResource(key) is System.Windows.Style st) b.Style = st;
    }

    private async Task ScanAsync()
    {
        _plan = await Task.Run(() => Uninstaller.BuildPlan(_settings));
        _list.Text = Describe(_plan);
        if (_plan.Blocked != null)
        {
            _status.Text = _plan.Blocked;
            _status.Foreground = Res("BadBrush", Brushes.Red);
            return;
        }
        if (_plan.Items.Count == 0) _status.Text = "Nothing to delete was found for this PC.";
        _confirmBox.IsEnabled = true;
        _confirmBox.Focus();
        UpdateGo();
    }

    private static string Describe(UninstallPlan plan)
    {
        var sb = new System.Text.StringBuilder();
        if (plan.Blocked != null) return plan.Blocked;
        sb.AppendLine($"WILL BE DELETED  ({plan.TotalFiles:N0} files, {Size(plan.TotalBytes)})");
        sb.AppendLine();
        foreach (var g in plan.Items.GroupBy(i => i.Group))
        {
            sb.AppendLine($"[{g.Key}]");
            foreach (var i in g)
                sb.AppendLine($"  {(i.IsDirectory ? "folder" : "file  ")}  {i.Path}   ({i.Files:N0} files, {Size(i.Bytes)})");
            sb.AppendLine();
        }
        if (plan.Items.Count == 0) { sb.AppendLine("  (nothing found)"); sb.AppendLine(); }
        foreach (var n in plan.Notes) sb.AppendLine("- " + n);
        return sb.ToString();
    }

    private static string Size(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB" : $"{Math.Max(1, b / 1024)} KB";

    private void UpdateGo()
    {
        _go.IsEnabled = !_running && _plan != null && _plan.Blocked == null &&
                        string.Equals(_confirmBox.Text.Trim(), SettingsRules.MachineFolderName, StringComparison.OrdinalIgnoreCase);
    }

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        if (_plan == null || _running) return;
        if (_isMeasuring != null && _isMeasuring())
        {
            _status.Foreground = Res("BadBrush", Brushes.Red);
            _status.Text = "A measurement is still ongoing. Wait until it is done, then press UNINSTALL again.";
            return;
        }
        var ask = MessageBox.Show(this,
            $"Delete {_plan.TotalFiles:N0} files ({Size(_plan.TotalBytes)}) permanently?\n\nThis cannot be undone.",
            "TDK-TPC UNINSTALLER", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (ask != MessageBoxResult.Yes) return;

        _running = true;
        _go.IsEnabled = false;
        _cancel.IsEnabled = false;
        _confirmBox.IsEnabled = false;
        _bar.Value = 0;
        _status.Foreground = Res("MutedBrush", Brushes.Gray);

        var plan = _plan;
        var progress = new Progress<(int done, int total, string text)>(p =>
        {
            _bar.Maximum = Math.Max(1, p.total);
            _bar.Value = Math.Min(p.done, p.total);
            _status.Text = p.text;
        });

        UninstallResult result;
        try { result = await Task.Run(() => Uninstaller.Run(plan, progress)); }
        catch (Exception ex)
        {
            result = new UninstallResult();
            result.Errors.Add(ex.Message);
        }

        _running = false;
        _cancel.IsEnabled = true;
        _bar.Value = _bar.Maximum;

        if (result.Complete)
        {
            _status.Foreground = Res("OkBrush", Brushes.Green);
            _status.Text = $"Done. {result.Deleted:N0} files were deleted. To finish uninstalling, press Close TDK-TPC, then delete the app folder " +
                           $"({AppContext.BaseDirectory.TrimEnd('\\')}) and its Desktop shortcut if it is still there.";
            _go.Visibility = Visibility.Collapsed;
            _cancel.Visibility = Visibility.Collapsed;
            _openFolder.Visibility = Visibility.Visible;
            _closeApp.Visibility = Visibility.Visible;
        }
        else
        {
            _status.Foreground = Res("BadBrush", Brushes.Red);
            var first = string.Join("\n", result.Errors.Take(8));
            _status.Text = $"{result.Deleted:N0} files were deleted, but {result.Errors.Count:N0} could not be deleted (they may be open in another program). " +
                           "Close them and run the uninstaller again.\n" + first;
            _confirmBox.IsEnabled = true;
            UpdateGo();
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppContext.BaseDirectory.TrimEnd('\\')}\"") { UseShellExecute = true }); }
        catch { /* hindi mahalaga */ }
    }
}
