using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// S4-26 - BMWW-DASHBOARD UNINSTALLER (kapareho ng BMWW\Uninstaller.cs, pero para sa Dashboard).
/// Ang Dashboard ay may isinusulat na maliliit na file sa Server path (edit ng user: row_edits.json, group_overrides.json, group_titles.json, names.json,
/// wafer_limits.json at games_password.lock). Pag-aari ang mga iyon ng lahat ng PC / user at ng BMWW ng machine, kaya HINDI binubura ng uninstaller.
/// Ang mga Excel na na-export (EXPORT TO EXCEL) ay nasa lugar na pinili ng user, kaya hindi rin ginagalaw.
/// Ang binubura ay ang mga ginawa nito sa PC na ito:
///   %AppData%\Dashboard  (dashboard_settings.json, dashboard.log, Reader, ServerReader, ServerCache, CLO1AReader)
///   Startup: "BMWW Dashboard Reader.vbs", "BMWW Dashboard Server Reader.vbs" at "BMWW Dashboard CLO1A Reader.vbs"
///   Hinihinto: dashboard_reader at BMWW_server_reader (ang mga BAT)
/// HINDI ginagalaw: ang Server path (kasama ang shared na settings at Games password), ang Data sources, at ang data ng BMWW
/// (%AppData%\BMWW; iyon ay ang uninstaller ng BMWW). DELIKADO: permanent; may listahan muna at kailangang i-type ang pangalan ng PC.
/// </summary>
public static class DashUninstaller
{
    /// <summary>True pagkatapos ng uninstall: wala nang isinusulat ang Dashboard (log, settings) para hindi mabuhay ulit ang mga file.</summary>
    public static bool Finished { get; private set; }

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard");

    public record Item(string Path, bool IsDirectory, int Files, long Bytes);

    public class Plan
    {
        public List<Item> Items { get; } = new();
        public int TotalFiles => Items.Sum(i => i.Files);
        public long TotalBytes => Items.Sum(i => i.Bytes);
    }

    public class Result
    {
        public int Deleted { get; set; }
        public List<string> Errors { get; } = new();
        public bool Complete => Errors.Count == 0;
    }

    public static Plan BuildPlan()
    {
        var plan = new Plan();
        if (Directory.Exists(AppDataDir))
        {
            int files = 0; long bytes = 0;
            foreach (var f in EnumerateFiles(AppDataDir)) { files++; bytes += Len(f); }
            plan.Items.Add(new Item(AppDataDir, true, files, bytes));
        }
        foreach (var f in StartupFiles().Where(File.Exists))
            plan.Items.Add(new Item(f, false, 1, Len(f)));
        return plan;
    }

    private static IEnumerable<string> StartupFiles()
    {
        var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard Reader.vbs");
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard Receiver Reader.vbs");
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard Server Reader.vbs");
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard CLO1A Reader.vbs");
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard Excel Restyle.vbs");
        yield return System.IO.Path.Combine(startup, "BMWW Dashboard Update Watcher.vbs");
        yield return DashShortcut.DesktopLink;          // shortcut sa Desktop
    }

    private static long Len(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

    private static IEnumerable<string> EnumerateFiles(string dir)
    {
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try { return Directory.EnumerateFiles(dir, "*", opt); }
        catch { return Array.Empty<string>(); }
    }

    public static Result Run(Plan plan, IProgress<(int done, int total, string text)> progress)
    {
        var result = new Result();
        int total = Math.Max(1, plan.TotalFiles + plan.Items.Count + 1);
        int done = 0;

        progress.Report((0, total, "Stopping the Dashboard BATs..."));
        StopBatProcesses();
        done++;

        foreach (var item in plan.Items)
        {
            progress.Report((done, total, "Deleting " + item.Path));
            if (item.IsDirectory)
            {
                foreach (var f in EnumerateFiles(item.Path).ToList())
                {
                    DeleteFile(f, result);
                    done++;
                    if (done % 20 == 0) progress.Report((Math.Min(done, total), total, "Deleting " + f));
                }
                try { if (Directory.Exists(item.Path)) Directory.Delete(item.Path, true); }
                catch (Exception ex) { result.Errors.Add($"{item.Path}: {ex.Message}"); }
            }
            else
            {
                DeleteFile(item.Path, result);
                done++;
            }
        }

        progress.Report((total, total, result.Complete ? "Done." : "Finished with errors."));
        if (result.Complete) Finished = true;
        return result;
    }

    private static void DeleteFile(string file, Result r)
    {
        try
        {
            if (!File.Exists(file)) return;
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
            r.Deleted++;
        }
        catch (Exception ex) { r.Errors.Add($"{file}: {ex.Message}"); }
    }

    /// <summary>Ihinto ang mga BAT process (hindi ang Dashboard mismo) gamit ang command line nila.</summary>
    private static void StopBatProcesses()
    {
        try
        {
            var script = "Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne " + Environment.ProcessId +
                         " -and $_.ProcessId -ne $PID -and ($_.CommandLine -like '*dashboard_reader.ps1*' -or " +
                         "$_.CommandLine -like '*BMWW_server_reader.ps1*' -or $_.CommandLine -like '*dashboard_reader.bat*' -or " +
                         "$_.CommandLine -like '*BMWW_server_reader.bat*' -or $_.CommandLine -like '*CLO1A_server_reader.ps1*' -or $_.CommandLine -like '*CLO1A_server_reader.bat*') } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }";
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + script + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
        }
        catch { /* kung hindi maihinto, ang file na nakabukas ay lalabas sa errors */ }
    }
}

/// <summary>Dialog ng uninstaller ng Dashboard (gawa sa code): listahan muna, i-type ang pangalan ng PC, loading bar, tapos isara ang app.</summary>
public class DashUninstallWindow : Window
{
    private DashUninstaller.Plan? _plan;
    private readonly TextBox _list = new();
    private readonly TextBox _confirmBox = new();
    private readonly ProgressBar _bar = new();
    private readonly TextBlock _status = new();
    private readonly Button _go = new();
    private readonly Button _cancel = new();
    private readonly Button _closeApp = new();
    private readonly Button _openFolder = new();
    private bool _running;

    public DashUninstallWindow()
    {
        Title = "BMWW DASHBOARD UNINSTALLER";
        Width = 720;
        Height = 560;
        MinWidth = 600;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Res("PanelBrush", Brushes.White);

        var root = new Grid { Margin = new Thickness(24) };
        for (int i = 0; i < 5; i++)
            root.RowDefinitions.Add(new RowDefinition { Height = i == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        var intro = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "This deletes every file the Dashboard created on THIS PC (" + Environment.MachineName + "): its settings, log and the local copy of the " +
                   "server files, and it stops and removes the Dashboard BATs from Windows Startup. Deleting is permanent. " +
                   "Nothing on the Server path is deleted: the edits you made in the Dashboard (Operator, Bar type, Tag, group names, wafer limits, Games password) " +
                   "are shared with the other PCs and stay there. Excel files you exported are not touched, and the BMWW data is not touched.",
        };
        Grid.SetRow(intro, 0);
        root.Children.Add(intro);

        _list.IsReadOnly = true;
        _list.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _list.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        _list.FontFamily = new FontFamily("Consolas");
        _list.FontSize = 12;
        _list.Margin = new Thickness(0, 14, 0, 14);
        _list.Padding = new Thickness(10);
        _list.Text = "Scanning...";
        Grid.SetRow(_list, 1);
        root.Children.Add(_list);

        var confirm = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        confirm.Children.Add(new TextBlock { Text = "To confirm, type the PC name:  " + Environment.MachineName, FontWeight = FontWeights.SemiBold });
        _confirmBox.Margin = new Thickness(0, 6, 0, 0);
        _confirmBox.Height = 32;
        _confirmBox.VerticalContentAlignment = VerticalAlignment.Center;
        _confirmBox.Padding = new Thickness(8, 0, 8, 0);
        _confirmBox.IsEnabled = false;
        _confirmBox.TextChanged += (_, _) => UpdateGo();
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
        Setup(_openFolder, "Open app folder", 130, "GhostButton", 0);
        _openFolder.Visibility = Visibility.Collapsed;
        _openFolder.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppContext.BaseDirectory.TrimEnd('\\')}\"") { UseShellExecute = true }); }
            catch { /* hindi mahalaga */ }
        };
        Setup(_go, "UNINSTALL", 130, "PrimaryButton", 10);
        _go.IsEnabled = false;
        _go.Click += Go_Click;
        Setup(_cancel, "Cancel", 100, "GhostButton", 10);
        _cancel.Click += (_, _) => { if (!_running) Close(); };
        Setup(_closeApp, "Close Dashboard", 140, "PrimaryButton", 10);
        _closeApp.Visibility = Visibility.Collapsed;
        _closeApp.Click += (_, _) => Application.Current.Shutdown();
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

    private static void Setup(Button b, string text, double minWidth, string styleKey, double leftMargin)
    {
        b.Content = text;
        b.MinWidth = minWidth;
        b.Height = 34;
        b.Margin = new Thickness(leftMargin, 0, 0, 0);
        if (Application.Current.TryFindResource(styleKey) is System.Windows.Style st) b.Style = st;
    }

    private async Task ScanAsync()
    {
        _plan = await Task.Run(DashUninstaller.BuildPlan);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"WILL BE DELETED  ({_plan.TotalFiles:N0} files, {Size(_plan.TotalBytes)})");
        sb.AppendLine();
        foreach (var i in _plan.Items)
            sb.AppendLine($"  {(i.IsDirectory ? "folder" : "file  ")}  {i.Path}   ({i.Files:N0} files, {Size(i.Bytes)})");
        if (_plan.Items.Count == 0) sb.AppendLine("  (nothing found)");
        sb.AppendLine();
        sb.AppendLine("- The Dashboard BATs (dashboard_reader, BMWW_server_reader, CLO1A_server_reader) are stopped and removed from Windows Startup.");
        sb.AppendLine("- Not touched: the Server path (including your Dashboard edits: row_edits, group names, wafer limits, group overrides), the Games password,");
        sb.AppendLine("  the Excel files you exported, the Data sources and the BMWW data.");
        _list.Text = sb.ToString();
        _confirmBox.IsEnabled = true;
        _confirmBox.Focus();
        UpdateGo();
    }

    private static string Size(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.0} GB" : b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB" : $"{Math.Max(1, b / 1024)} KB";

    private void UpdateGo() =>
        _go.IsEnabled = !_running && _plan != null &&
                        string.Equals(_confirmBox.Text.Trim(), Environment.MachineName, StringComparison.OrdinalIgnoreCase);

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        if (_plan == null || _running) return;
        var ask = MessageBox.Show(this, $"Delete {_plan.TotalFiles:N0} files ({Size(_plan.TotalBytes)}) permanently?\n\nThis cannot be undone.",
            "BMWW DASHBOARD UNINSTALLER", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (ask != MessageBoxResult.Yes) return;

        _running = true;
        _go.IsEnabled = false;
        _cancel.IsEnabled = false;
        _confirmBox.IsEnabled = false;
        _bar.Value = 0;

        var plan = _plan;
        var progress = new Progress<(int done, int total, string text)>(p =>
        {
            _bar.Maximum = Math.Max(1, p.total);
            _bar.Value = Math.Min(p.done, p.total);
            _status.Text = p.text;
        });

        DashUninstaller.Result result;
        try { result = await Task.Run(() => DashUninstaller.Run(plan, progress)); }
        catch (Exception ex)
        {
            result = new DashUninstaller.Result();
            result.Errors.Add(ex.Message);
        }

        _running = false;
        _cancel.IsEnabled = true;
        _bar.Value = _bar.Maximum;

        if (result.Complete)
        {
            _status.Foreground = Res("OkBrush", Brushes.Green);
            _status.Text = $"Done. {result.Deleted:N0} files were deleted. To finish uninstalling, press Close Dashboard, then delete the app folder " +
                           $"({AppContext.BaseDirectory.TrimEnd('\\')}) and its shortcut if it is still there.";
            _go.Visibility = Visibility.Collapsed;
            _cancel.Visibility = Visibility.Collapsed;
            _openFolder.Visibility = Visibility.Visible;
            _closeApp.Visibility = Visibility.Visible;
        }
        else
        {
            _status.Foreground = Res("BadBrush", Brushes.Red);
            _status.Text = $"{result.Deleted:N0} files were deleted, but {result.Errors.Count:N0} could not be deleted (they may be open in another program). " +
                           "Close them and run the uninstaller again.\n" + string.Join("\n", result.Errors.Take(8));
            _confirmBox.IsEnabled = true;
            UpdateGo();
        }
    }
}
