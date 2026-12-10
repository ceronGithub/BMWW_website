using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BMWW;

/// <summary>
/// Ang Settings page: ipinapakita lang ang kasalukuyang settings (hindi puwedeng i-edit dito).
/// Ang "Change settings" button ay nagpapadala ng <see cref="ChangeRequested"/>; ang MainWindow ang nagbubukas ng dialog.
/// </summary>
public partial class SettingsInfoView : UserControl
{
    /// <summary>Icon rail (layout 6): isang page lang ang nakikita.</summary>
    private void Rail_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.RadioButton { Parent: System.Windows.Controls.Panel rail }) return;
        foreach (var b in rail.Children.OfType<System.Windows.Controls.RadioButton>())
            if (b.Tag is UIElement page) page.Visibility = b.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    public event EventHandler? ChangeRequested;

    public SettingsInfoView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };       // S4-09 / S4-29: icon, smooth hover, lalim, fade-in
        BuildBatSections();

        // Sender Sync checker: i-refresh habang nakikita ang Settings page
        _syncTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _syncTimer.Tick += (_, _) => { RefreshSyncStatus(); RefreshBatStatuses(); };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { RefreshSyncStatus(); RefreshBatStatuses(); _syncTimer.Start(); }
            else _syncTimer.Stop();
        };
    }

    // ---------- Sender Sync checker ----------

    private readonly System.Windows.Threading.DispatcherTimer _syncTimer;

    private static readonly string SyncDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "SenderSync");

    private void SyncRefresh_Click(object sender, RoutedEventArgs e) { RefreshSyncStatus(); RefreshBatStatuses(); }

    private void SetSyncStatus(string brushKey, string text)
    {
        SyncDot.Fill = (System.Windows.Media.Brush)FindResource(brushKey);
        SyncStatusText.Text = text;
    }

    /// <summary>
    /// Tinitingnan kung talagang tumatakbo ang Sender_Sync.bat. Ang BAT ay nag-a-update ng heartbeat.txt
    /// sa %AppData%\BMWW\SenderSync tuwing check; kapag sariwa pa ang file, tumatakbo ito.
    /// </summary>
    private void RefreshSyncStatus()
    {
        try
        {
            var cfg = Path.Combine(SyncDir, "installed.cfg");
            var beat = Path.Combine(SyncDir, "heartbeat.txt");

            if (!File.Exists(cfg))
            {
                SetSyncStatus("WarnBrush", "Not installed. Run Sender_Sync.bat and choose [1] Install.");
                return;
            }

            int interval = 30;
            foreach (var line in File.ReadAllLines(cfg))
                if (line.StartsWith("INTERVAL=", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(line.AsSpan(9), out var n) && n > 0) interval = n;

            if (!File.Exists(beat))
            {
                SetSyncStatus("BadBrush", "Not running. Run Sender_Sync.bat and choose [3] Start.");
                return;
            }

            var last = File.GetLastWriteTime(beat);
            var age = DateTime.Now - last;
            if (age > TimeSpan.FromSeconds(interval * 2 + 60))
            {
                SetSyncStatus("BadBrush",
                    $"Not running. The last check was at {last:HH:mm:ss} ({(int)age.TotalMinutes} min ago). Run Sender_Sync.bat and choose [3] Start.");
                return;
            }

            string state;
            using (var fs = new FileStream(beat, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
                state = (reader.ReadLine() ?? "").Trim();

            if (state.StartsWith("WAITING", StringComparison.OrdinalIgnoreCase))
                SetSyncStatus("WarnBrush", $"Running, but waiting. {state.Substring(7).TrimStart(':', ' ')} Last check {last:HH:mm:ss}.");
            else
                SetSyncStatus("OkBrush", $"Running. Last check {last:HH:mm:ss}. Checks every {interval} seconds.");
        }
        catch (Exception ex)
        {
            SetSyncStatus("WarnBrush", $"Cannot read the Sender Sync status: {ex.Message}");
        }
    }

    private void Change_Click(object sender, RoutedEventArgs e) => ChangeRequested?.Invoke(this, EventArgs.Empty);

    // Create desktop shortcut: i-check ang Desktop; gumawa kung wala pa, message kung meron na
    private void Shortcut_Click(object sender, RoutedEventArgs e)
    {
        var r = DesktopShortcut.CreateOrCheck();
        string text = r.State switch
        {
            ShortcutState.Created => "The BMWW shortcut (exe) was created on your Desktop.",
            ShortcutState.Updated => "The BMWW shortcut on your Desktop already existed, so it was updated to point to this app.",
            ShortcutState.AlreadyExists => "The BMWW shortcut (exe) already exists on your Desktop. Nothing was created.",
            ShortcutState.Failed => r.Message,
            _ => "The shortcut was not created.",
        };
        MessageBox.Show(Window.GetWindow(this), text, "BMWW", MessageBoxButton.OK,
            r.State == ShortcutState.Failed ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    // Open Path Directory: buksan sa Explorer ang folder ng row na pinindot
    private void OpenPath_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CheckedPathVm row) return;

        var path = (row.CheckPath ?? row.Value ?? "").Trim();
        if (path.Length == 0 || path == "\u2014")
        {
            MessageBox.Show(Window.GetWindow(this), $"{row.Label} is not set. Press Change settings to set it.", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            if (!Directory.Exists(path))
            {
                MessageBox.Show(Window.GetWindow(this), $"The folder cannot be found:\n{path}", "BMWW",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{path}\n\n{ex.Message}", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Open Sender_Sync.bat location: buksan sa Explorer ang folder ng BAT (naka-select ang file)
    private void SenderSync_Click(object sender, RoutedEventArgs e)
    {
        var bat = Path.Combine(AppContext.BaseDirectory, "Sender_Sync.bat");
        try
        {
            if (!File.Exists(bat))
            {
                MessageBox.Show(Window.GetWindow(this),
                    $"Sender_Sync.bat cannot be found next to the app:\n{bat}\n\nCopy Sender_Sync.bat into the same folder as BMWW.exe.",
                    "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{bat}\n\n{ex.Message}", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------- Ibang BAT: machine_status_detector, BMWW_monitor, dashboard_reader ----------

    /// <param name="Probe">Para sa BAT na walang heartbeat sa DataDir (Monitor, Update watcher): sariling check ng Running / Installed.</param>
    private sealed record BatGuide(string Title, string File, string? DataDir, int FreshSeconds, string? StartupVbs,
                                   (string Label, string Text)[] Rows,
                                   Func<(bool Running, bool Installed, DateTime? Last)>? Probe = null);

    /// <summary>Monitor (BMWW.exe --monitor): may sariling mutex (App.xaml.cs), kaya iyon ang tanda na bukas ito.</summary>
    private static (bool Running, bool Installed, DateTime? Last) MonitorProbe()
    {
        bool running = false, installed = false;
        try
        {
            if (System.Threading.Mutex.TryOpenExisting(@"Local\BMWW.Monitor", out var m)) { running = true; m.Dispose(); }
        }
        catch { /* walang access: tingnan na lang na hindi bukas */ }
        try { installed = File.Exists(Path.Combine(StartupFolder, "BMWW Monitor.vbs")); } catch { }
        return (running, installed, null);
    }

    private static readonly BatGuide[] BatGuides =
    {
        new("Machine Status Detector (BAT)", "machine_status_detector.bat",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "StatusDetector"),
            60, "BMWW Status Detector.vbs", new[]
            {
                ("Purpose", "machine_status_detector.bat watches Data source 1 to 4 (set in these Settings) and checks them every 15 seconds. When a new or changed CSV appears while BMWW is closed, it opens BMWW by itself. If BMWW is already open, BMWW brings itself to the front, updates the machine status and runs the auto correl. It only reads files; it never writes or deletes anything in the data sources."),
                ("Install", "1. Press Open machine_status_detector.bat location (below).\n2. Double-click machine_status_detector.bat and choose [1] Install.\nIt starts now, hidden in the background, and adds itself to Windows Startup so it starts at every login. machine_status_detector.ps1 must stay in the same folder as the BAT."),
                ("Start", "To start it by hand for this session only, choose [3] Start. To stop it, choose [4] Stop. To watch it work in the BAT window, choose [6] Watch live. Only one detector can run at a time."),
                ("Uninstall", "Double-click machine_status_detector.bat and choose [2] Uninstall. It stops the detector and removes it from Windows Startup. Nothing in the data sources is deleted."),
                ("Good to know", "The detector reads the Data sources from the settings file in your Saving path, so after you change them here it uses the new paths on its next check. Choose [5] Status in the BAT to see if it is running and the last log lines. The log is in %AppData%\\BMWW\\StatusDetector\\detector.log."),
            }),
        new("Monitor (BAT)", "BMWW_monitor.bat", null, 0, "BMWW Monitor.vbs", new[]
            {
                ("Purpose", "BMWW_monitor.bat opens the BMWW Monitor (project monitoring): the latest status, master, trend and lot monitoring of every machine, read from the Server path. It is read-only."),
                ("Install", "1. Press Open BMWW_monitor.bat location (below).\n2. Double-click BMWW_monitor.bat and choose [1] Install.\nIt opens the Monitor now and again at every Windows login. BMWW.exe must be in the same folder as the BAT. If it is not, the BAT shows the path where it looked."),
                ("Start", "To open the Monitor by hand, choose [3] Start. To close it, choose [4] Stop (it closes the Monitor only, not BMWW). Choose [5] Status to see if it is open. Only one Monitor can be open at a time."),
                ("Uninstall", "Double-click BMWW_monitor.bat and choose [2] Uninstall. It closes the Monitor and removes it from Windows Startup. Nothing on the Server path is touched."),
                ("Good to know", "The Monitor window checks the Server path by itself and updates when something changes, so just leave it open. Make sure the Server path is set in these Settings first."),
            }, MonitorProbe),
        new("Dashboard Reader (BAT)", "dashboard_reader.bat",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "Reader"),
            30, "BMWW Dashboard Reader.vbs", new[]
            {
                ("Purpose", "dashboard_reader.bat keeps reading the Data source set in the BMWW Dashboard Settings and writes the result to %AppData%\\Dashboard\\Reader\\feed.json. The Dashboard shows it in its Data source tab, together with the reader status. It only reads the Data source; it never writes or deletes anything there."),
                ("Install", "1. Press Open dashboard_reader.bat location (below).\n2. Double-click dashboard_reader.bat and choose [1] Install.\nIt starts now, hidden in the background, and starts again at every Windows login. dashboard_reader.ps1 must stay in the same folder as the BAT (next to the Dashboard exe)."),
                ("Start", "To start it by hand for this session only, choose [3] Start. To stop it, choose [4] Stop. To watch it work in the BAT window, choose [6] Watch live. The Open reader button in the Dashboard opens the same menu."),
                ("Uninstall", "Double-click dashboard_reader.bat and choose [2] Uninstall. It stops the reader and removes it from Windows Startup. The data source files are not touched."),
                ("Good to know", "The Data source path, reader interval and lookback days are set in the Dashboard Settings, not here. Choose [5] Status in the BAT to see if it is running and the last log lines. The log is in %AppData%\\Dashboard\\Reader\\reader.log."),
            }),
        new("Dashboard Server Reader (BAT)", "BMWW_server_reader.bat",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "ServerReader"),
            30, "BMWW Dashboard Server Reader.vbs", new[]
            {
                ("Purpose", "BMWW_server_reader.bat keeps reading the Server path of the BMWW Dashboard in the background and keeps a local copy of the small files the Dashboard needs in %AppData%\\Dashboard\\ServerCache. The Dashboard reads that local copy, so a slow or broken network can no longer make it lag or show errors. It only reads the server; it never writes or deletes anything there."),
                ("Install", "1. Press Open BMWW_server_reader.bat location (below).\n2. Double-click BMWW_server_reader.bat and choose [1] Install.\nIt starts now, hidden in the background, and starts again at every Windows login. BMWW_server_reader.ps1 must stay in the same folder as the BAT (next to the Dashboard exe). Do this on the PC where the Dashboard is used."),
                ("Start", "To start it by hand for this session only, choose [3] Start. To stop it, choose [4] Stop. To watch it work in the BAT window, choose [6] Watch live. The Reader button in the Dashboard header opens the same menu."),
                ("Uninstall", "Double-click BMWW_server_reader.bat and choose [2] Uninstall. It stops the reader and removes it from Windows Startup. Nothing on the server is touched."),
                ("Good to know", "The Dashboard header shows Reader running (green) or Reader NOT running (red). When the reader is not running, the Dashboard reads the server directly (the old way) and may lag. The Server path is the one set in the Dashboard Settings. Choose [5] Status in the BAT to see if it is running and the last log lines. The log is in %AppData%\\Dashboard\\ServerReader\\reader.log."),
            }),
        new("Excel Restyle (BAT)", "excel_restyle.bat", null, 0, null, new[]
            {
                ("Purpose", "excel_restyle.bat updates the Excel files that already exist (created before the new style) so they look like the new ones: white background, colored headers, centered wrapped text, auto fit and Table Style Dark 10. Tables with merged cells get the Dark 10 look, because Excel does not allow merged cells inside a real table."),
                ("Files", "It looks in the Saving path and in [Server path]\\sender: group_lot_monitoring\\*.xlsx, lot_monitoring.xlsx, and the Correlation and Repeatability exports. It does not touch Endorsement_*.xlsx (the Endorsement Auto Updater rebuilds the current shift) or the trend files (rebuilt on the next Run Trend / Update Master Trend), and never a file that has a chart."),
                ("Use", "1. Press Open excel_restyle.bat location (below).\n2. Double-click excel_restyle.bat and choose [1] Restyle now to update the old files once, or [2] Install to run it hidden at every Windows login.\nEach file is marked when it is done, so running it again only touches the files that are not updated yet."),
                ("Good to know", "A file that is open in Excel is skipped and tried again the next time. Choose [4] Show log in the BAT to see what was updated. The log is in %AppData%\\BMWW\\excel_restyle\\restyle.log. BMWW.exe must be in the same folder as the BAT."),
            }),
        new("Dashboard Excel Restyle (BAT)", "dashboard_excel_restyle.bat", null, 0, null, new[]
            {
                ("Purpose", "dashboard_excel_restyle.bat does the same for the Dashboard: it updates the group Excel files that already exist ([Server path]\\sender\\...\\group_lot_monitoring\\*.xlsx) to the new style. The Dashboard already updates these files when a group is renamed; this brings the older ones to the new look."),
                ("Use", "1. Press Open dashboard_excel_restyle.bat location (below).\n2. Double-click dashboard_excel_restyle.bat and choose [1] Restyle now, or [2] Install to run it hidden at every Windows login. BMWW-Dashboard.exe must be in the same folder as the BAT. Do this on the PC where the Dashboard is used."),
                ("Good to know", "The Server path is the one set in the Dashboard Settings. A file open in Excel is skipped and tried again the next time. Choose [4] Show log in the BAT to see what was updated (%AppData%\\Dashboard\\excel_restyle\\restyle.log). Uninstalling the Dashboard removes it from Windows Startup."),
            }),
        new("Update From Folder (BAT)", "Update_From_Folder.bat", null, 0, "BMWW Update Watcher.vbs", new[]
            {
                ("Purpose", "Update_From_Folder.bat updates BMWW, the Dashboard and CLO1A without internet. It looks for the Folder name you set inside the Update path you set, and copies only the files that are newer. It never deletes anything in the app folder and does not touch the settings."),
                ("Settings", "You set the Update path and the Folder name yourself: press Change settings and fill in Update from folder (the same fields are in the Dashboard and CLO1A Settings). They are saved on this PC (%AppData%\\BMWW-Update\\update.cfg), and the BAT always reads them from there. The folder name can use * (for example BMWW_*); the newest match is used. Nothing is searched until you set them."),
                ("Install", "1. Press Open Update_From_Folder.bat location (below).\n2. Double-click Update_From_Folder.bat and choose [1] Install.\nThe update watcher starts now, hidden in the background, and again at every Windows login. It keeps scanning the Folder name in the Update path; when there is a newer file it closes the apps, copies, and opens the app again."),
                ("Start", "To start the watcher by hand for this session only, choose [3] Start. To stop it, choose [4] Stop. Choose [5] Status to see if it is running, or [6] Check for update now to check once (it asks Y/N)."),
                ("Uninstall", "Double-click Update_From_Folder.bat and choose [2] Uninstall. It stops the watcher and removes it from Windows Startup. Nothing in the app folder or the Update path is deleted."),
                ("Good to know", "Each app has its own watcher: BMWW (this one), the Dashboard and CLO1A (Open BAT in their Settings opens the same menu for that app), and Stop or Uninstall here does not stop the others. Update_From_Folder.bat /auto does not ask. The apps are closed while the files are copied, so do not update in the middle of a measurement."),
            }, () => TdkTpc.Update.UpdateSource.WatcherStatus("BMWW.exe")),
    };

    private readonly List<(BatGuide Guide, System.Windows.Shapes.Rectangle Dot, TextBlock Text)> _batStatus = new();

    private static string StartupFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Microsoft", "Windows", "Start Menu", "Programs", "Startup");

    private void BuildBatSections()
    {
        var labelStyle = (Style)FindResource("SyncLabel");
        var textStyle = (Style)FindResource("SyncText");

        foreach (var g in BatGuides)
        {
            BatSections.Children.Add(new TextBlock { Text = g.Title, Style = (Style)FindResource("SectionTitle"), Margin = new Thickness(0, 24, 0, 8) });

            var stack = new StackPanel();
            var rows = new List<UIElement>();

            if (g.DataDir != null || g.Probe != null)
            {
                var dot = new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = (Brush)FindResource("WarnBrush"), VerticalAlignment = VerticalAlignment.Center };
                var txt = new TextBlock { Text = "Checking...", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0) };
                var inner = new Grid();
                inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                inner.Children.Add(dot);
                Grid.SetColumn(txt, 1);
                inner.Children.Add(txt);
                rows.Add(MakeBatRow(new TextBlock { Text = "Status", Style = labelStyle, VerticalAlignment = VerticalAlignment.Center }, inner));
                _batStatus.Add((g, dot, txt));
            }

            if (g.File == "Update_From_Folder.bat")
            {
                _updPathText = new TextBlock { Style = textStyle };
                _updFolderText = new TextBlock { Style = textStyle };
                rows.Add(MakeBatRow(new TextBlock { Text = "Update path", Style = labelStyle }, _updPathText));
                rows.Add(MakeBatRow(new TextBlock { Text = "Folder name", Style = labelStyle }, _updFolderText));
                RefreshUpdateSource();
            }

            foreach (var (label, text) in g.Rows)
                rows.Add(MakeBatRow(new TextBlock { Text = label, Style = labelStyle },
                                    new TextBlock { Text = text, Style = textStyle }));

            for (int i = 0; i < rows.Count; i++)
            {
                if (i == rows.Count - 1) ((Border)rows[i]).BorderThickness = new Thickness(0);
                stack.Children.Add(rows[i]);
            }
            BatSections.Children.Add(new Border { Style = (Style)FindResource("Sheet"), Child = stack });

            var btn = new Button
            {
                Content = $"Open {g.File} location", Style = (Style)FindResource("GhostButton"),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0), Tag = g.File
            };
            btn.Click += OpenBat_Click;
            BatSections.Children.Add(btn);
        }
    }

    private TextBlock? _updPathText, _updFolderText;

    /// <summary>Ipakita ang kasalukuyang Update path / Folder name na nase-set ng user (Change settings).</summary>
    private void RefreshUpdateSource()
    {
        if (_updPathText == null || _updFolderText == null) return;
        var u = TdkTpc.Update.UpdateSource.Load();
        _updPathText.Text = string.IsNullOrWhiteSpace(u.Path) ? "Not set - press Change settings > Update from folder" : u.Path;
        _updFolderText.Text = string.IsNullOrWhiteSpace(u.Folder) ? "Not set" : u.Folder;
    }

    private Border MakeBatRow(UIElement label, UIElement content)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(label);
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return new Border
        {
            BorderBrush = (Brush)FindResource("RuleBrush"), BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 13, 16, 13), Child = grid
        };
    }

    /// <summary>Heartbeat check ng detector at dashboard reader (kapareho ng Status [5] ng kanilang BAT).</summary>
    private void RefreshBatStatuses()
    {
        RefreshUpdateSource();
        foreach (var (g, dot, text) in _batStatus)
        {
            string brush, msg;
            try
            {
                bool installed, running;
                DateTime? last;
                if (g.Probe != null)
                    (running, installed, last) = g.Probe();
                else
                {
                    installed = g.StartupVbs != null && File.Exists(Path.Combine(StartupFolder, g.StartupVbs));
                    var beat = Path.Combine(g.DataDir!, "heartbeat.txt");
                    running = File.Exists(beat) && (DateTime.Now - File.GetLastWriteTime(beat)).TotalSeconds < g.FreshSeconds;
                    last = running ? File.GetLastWriteTime(beat) : null;
                }
                if (running)
                {
                    brush = "OkBrush";
                    msg = "Running. " + (last is DateTime t ? $"Last check {t:HH:mm:ss}. " : "")
                          + (installed ? "Starts at every login." : "Not installed: it will not start at login.");
                }
                else if (installed)
                {
                    brush = "BadBrush";
                    msg = $"Installed but not running. Run {g.File} and choose [3] Start.";
                }
                else
                {
                    brush = "WarnBrush";
                    msg = $"Not installed. Run {g.File} and choose [1] Install.";
                }
            }
            catch (Exception ex)
            {
                brush = "WarnBrush";
                msg = $"Cannot read the status: {ex.Message}";
            }
            dot.Fill = (Brush)FindResource(brush);
            text.Text = msg;
        }
    }

    /// <summary>Hanapin ang BAT: katabi ng exe, sa Dashboard subfolder, o pataas sa mga parent folder (source folder).</summary>
    private static string? FindBat(string name)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && d != null; i++, d = d.Parent)
            foreach (var dir in new[] { d.FullName, Path.Combine(d.FullName, "Dashboard") })
            {
                var p = Path.Combine(dir, name);
                if (File.Exists(p)) return p;
            }
        return null;
    }

    private void OpenBat_Click(object sender, RoutedEventArgs e)
    {
        var name = (sender as FrameworkElement)?.Tag as string ?? "";
        var bat = FindBat(name);
        try
        {
            if (bat == null)
            {
                MessageBox.Show(Window.GetWindow(this),
                    $"{name} cannot be found next to the app or in its parent folders:\n{AppContext.BaseDirectory}\n\nCopy {name} into the same folder as BMWW.exe.",
                    "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{bat}\n\n{ex.Message}", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v;

    private int _showVersion;

    public void Show(AppSettings s, double baseDelayMs = 0)
    {
        var folder = s.SenderFolder;

        var locations = new List<CheckedPathVm>
        {
            new() { Label = "Server path",   Value = Or(s.ServerPath),  CheckPath = s.ServerPath },
            new() { Label = "Saving path",   Value = Or(s.SavingPath),  CheckPath = s.SavingPath },
            new() { Label = "Send to path",  Value = Or(s.SendToPath),  CheckPath = s.SendToPath },
            new() { Label = "Sender name",   Value = Or(s.SenderName), ShowStatus = false },
            new() { Label = "Sender folder", Value = Or(folder),        CheckPath = folder },
        };
        // master_unit subfolder: gawin agad sa Saving path at Server path (Sender folder); wala nang hiwalay na row sa Settings
        Mirror.EnsureFolders(s, MasterUnitConfig.Folder);
        var sources = new List<CheckedPathVm>
        {
            new() { Label = "Data source 1", Value = Or(s.DataSource1), CheckPath = s.DataSource1 },
            new() { Label = "Data source 2", Value = Or(s.DataSource2), CheckPath = s.DataSource2 },
            new() { Label = "Data source 3", Value = Or(s.DataSource3), CheckPath = s.DataSource3 },
            new() { Label = "Data source 4", Value = Or(s.DataSource4), CheckPath = s.DataSource4 },
        };

        Motion.FadeIn(HeadText, baseDelayMs);
        Motion.Reload(LocationList, locations, baseDelayMs);
        Motion.Reload(SourceList, sources, baseDelayMs + 5 * 55);
        TrendShift.Show(s, baseDelayMs + 8 * 55);

        _ = RunChecksAsync(locations.Concat(sources).Where(r => r.ShowStatus).ToList());
    }

    /// <summary>I-check ang lahat ng path (sabay-sabay, sa background) at ilagay ang buod sa taas.</summary>
    private async Task RunChecksAsync(List<CheckedPathVm> rows)
    {
        var my = ++_showVersion;

        await Task.WhenAll(rows.Select(r => r.RecheckAsync()));
        if (my != _showVersion) return;      // may mas bagong Show na

        int total = rows.Count;
        int ok = rows.Count(r => r.State == PathState.Found);
        bool anyProblem = rows.Any(r => PathChecker.IsProblem(r.State));

        string brushKey;
        if (ok == total)
        {
            SummaryText.Text = $"All {total} paths found.";
            brushKey = "OkBrush";
        }
        else
        {
            SummaryText.Text = $"{total - ok} of {total} paths need attention. Press Change settings to fix them.";
            brushKey = anyProblem ? "BadBrush" : "WarnBrush";
        }

        SummaryText.Foreground = (System.Windows.Media.Brush)FindResource(brushKey);
        SummaryText.Visibility = Visibility.Visible;
        Motion.FadeIn(SummaryText);
    }
}
