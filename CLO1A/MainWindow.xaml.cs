using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CLO1A;

/// <summary>
/// CLO1A window: Machine name + 6 path field (PTR, FS, PROFILE, MASTER, CLO1A, SERVER). Walang ibang ginagawa dito:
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
    private readonly DispatcherTimer _settingsCheckTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };   // hintay muna na matapos mag-type sa Saving path
    private string _lastSettingsChecked = "";
    private TextBox _machineBox = null!;
    private TextBlock _machineMark = null!;
    private TextBox _savingBox = null!;
    private TextBlock _savingMark = null!;

    public MainWindow()
    {
        InitializeComponent();
        BuildRows();
        _lastSettingsChecked = SavingKey();      // ang settings ng kasalukuyang Saving path ay na-load na ng Clo1aSettings.Load()
        _settingsCheckTimer.Tick += async (_, _) => { _settingsCheckTimer.Stop(); await CheckSavingSettingsAsync(); };
        _savingBox.TextChanged += (_, _) => { _settingsCheckTimer.Stop(); _settingsCheckTimer.Start(); };
        var upd = TdkTpc.Update.UpdateSource.Load();
        UpdatePathBox.Text = upd.Path;
        UpdateFolderBox.Text = upd.Folder;
        UpdateScanBox.Text = upd.Scan.ToString();
        _timer.Tick += (_, _) => UpdateSyncStatus();
        _timer.Start();
        UpdateSyncStatus();
        Loaded += async (_, _) => await CheckAsync();
    }

    private void BuildRows()
    {
        // Machine name: hinihingi muna; lahat ng ipapasa ay nasa loob ng <Server>\\CLO1A\\<Machine name>\\
        var head = new DockPanel();
        _machineMark = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
        DockPanel.SetDock(_machineMark, Dock.Right);
        head.Children.Add(_machineMark);
        head.Children.Add(new TextBlock { Text = "🖥  MACHINE NAME", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        MachineHost.Children.Add(head);
        MachineHost.Children.Add(new TextBlock
        {
            Text = "Pangalan ng machine ng PC na ito (hal. AP07). Lahat ng file na ipapasa ay mapupunta sa loob ng folder na ito sa SERVER: <Server>\\CLO1A\\<Machine name>\\<PTR|FS|PROFILE|MASTER|CLO1A>\\<date>.",
            Foreground = MutedBrush, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8)
        });
        _machineBox = new TextBox { Text = _settings.MachineName, Padding = new Thickness(6, 5, 6, 5), MaxLength = 40 };
        _machineBox.TextChanged += (_, _) => CheckMachine();
        MachineHost.Children.Add(_machineBox);
        CheckMachine();

        // Saving path: ang user ang nagse-set. Dito sine-save at ina-update ni CLO1A ang LAHAT (settings, sent state, log, heartbeat).
        var shead = new DockPanel();
        _savingMark = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
        DockPanel.SetDock(_savingMark, Dock.Right);
        shead.Children.Add(_savingMark);
        shead.Children.Add(new TextBlock { Text = "💾  SAVING PATH", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        SavingHost.Children.Add(shead);
        SavingHost.Children.Add(new TextBlock
        {
            Text = "Dito sine-save at ina-update ni CLO1A ang lahat ng settings at file niya. Ang settings (CLO1A_settings.json: Machine name at lahat ng path, at update.cfg) ay nasa subfolder na " + Clo1aSettings.SettingsSubfolder + " (gagawin sa unang Save kung wala pa; kung meron na, ia-update lang); sent_state.txt, sync.log at heartbeat.txt ay nasa mismong Saving path. Ikaw ang nagse-set ng path na ito. Blangko = default (" + Clo1aSettings.DefaultFolder + "). Kapag nagpalit ka at nag-Save, kokopyahin ang mga file sa bagong folder at susundan ito ng clo1a_sync.bat.",
            Foreground = MutedBrush, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8)
        });
        _savingBox = new TextBox { Text = Clo1aSettings.SavingPathSetting, Padding = new Thickness(6, 5, 6, 5) };
        var savingBrowse = new Button { Content = "📂 Browse", Margin = new Thickness(8, 0, 0, 0) };
        savingBrowse.Click += BrowseSaving_Click;
        var srow = new DockPanel();
        DockPanel.SetDock(savingBrowse, Dock.Right);
        srow.Children.Add(savingBrowse);
        srow.Children.Add(_savingBox);
        SavingHost.Children.Add(srow);
        SavingHost.Children.Add(new TextBlock
        {
            Text = "Ang maliit na pointer file lang (saving_path.txt) ang laging nasa " + Clo1aSettings.DefaultFolder + ", para malaman ng CLO1A at ng BAT kung nasaan ang Saving path.",
            Foreground = MutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
        });

        // Path cards (2 columns): folder icon + kind, status, hint, path box, Browse
        foreach (var f in Clo1aSettings.Fields)
        {
            var mark = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
            var head2 = new DockPanel();
            DockPanel.SetDock(mark, Dock.Right);
            head2.Children.Add(mark);
            head2.Children.Add(new TextBlock { Text = "📁  " + f.Label, FontWeight = FontWeights.SemiBold, FontSize = 14 });

            var hint = new TextBlock { Text = f.Hint, Foreground = MutedBrush, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8) };
            var box = new TextBox { Text = _settings.Get(f.Key), Padding = new Thickness(6, 5, 6, 5) };
            var browse = new Button { Content = "📂 Browse", Margin = new Thickness(8, 0, 0, 0), Tag = f.Key };
            browse.Click += Browse_Click;
            var row = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(browse);
            row.Children.Add(box);       // huling child = pumupuno sa natitirang lapad

            var stack = new StackPanel();
            stack.Children.Add(head2);
            stack.Children.Add(hint);
            stack.Children.Add(row);
            var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 8, 10), Child = stack };

            _boxes[f.Key] = box;
            _marks[f.Key] = mark;
            PathsHost.Children.Add(card);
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

    private void BrowseSaving_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select the Saving path folder", Multiselect = false };
        var current = _savingBox.Text.Trim().Trim('"');
        if (current.Length > 0) dlg.InitialDirectory = current;
        if (dlg.ShowDialog(this) == true) _savingBox.Text = dlg.FolderName;
    }

    private string ValueOf(string key) => _boxes[key].Text.Trim().Trim('"');

    private static readonly char[] BadNameChars = "\\/:*?\"<>|".ToCharArray();

    /// <summary>Machine name: required; hindi puwede ang \ / : * ? " < > | (folder name ito sa server).</summary>
    private string? MachineProblem()
    {
        var m = _machineBox.Text.Trim();
        if (m.Length == 0) return "required";
        if (m.IndexOfAny(BadNameChars) >= 0 || m.EndsWith('.')) return "invalid name";
        return null;
    }

    private void CheckMachine()
    {
        var p = MachineProblem();
        Mark(_machineMark, p ?? "ok", p == null ? OkBrush : BadBrush);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var problem = MachineProblem();
        if (problem != null)
        {
            MessageBox.Show(this, problem == "required"
                ? "Enter the machine name first (for example AP07)."
                : "The machine name cannot contain \\ / : * ? \" < > | (it is a folder name on the server).", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            _machineBox.Focus();
            return;
        }
        var savingProblem = Clo1aSettings.SavingPathProblem(_savingBox.Text);
        if (savingProblem != null)
        {
            MessageBox.Show(this, savingProblem, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            _savingBox.Focus();
            return;
        }
        var updProblem = TdkTpc.Update.UpdateSource.Problem(UpdatePathBox.Text, UpdateFolderBox.Text, UpdateScanBox.Text, out var updScan);
        if (updProblem != null)
        {
            MessageBox.Show(this, updProblem, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            UpdatePathBox.Focus();
            return;
        }
        try { TdkTpc.Update.UpdateSource.Save(UpdatePathBox.Text, UpdateFolderBox.Text, updScan); }
        catch (Exception ex) { MessageBox.Show(this, "Cannot save the update path:\n" + ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _settings.MachineName = _machineBox.Text.Trim();
        foreach (var f in Clo1aSettings.Fields) _settings.Set(f.Key, ValueOf(f.Key));
        try
        {
            Clo1aSettings.ChangeSavingPath(_savingBox.Text);   // kopya ng mga file + pointer; pagkatapos nito, ang Folder ay ang bagong Saving path
            _settings.Save();
            MirrorUpdateCfg();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _lastSettingsChecked = SavingKey();
        SavedText.Text = "Saved in " + Clo1aSettings.SettingsFolder + ". clo1a_sync will pick it up within " + _settings.IntervalSeconds + " seconds.";
        await CheckAsync();
    }

    /// <summary>
    /// Kopya ng update.cfg (Update path / Folder name / Scan) sa Saving path, para kumpleto ang lahat ng settings sa iisang folder.
    /// Ang orihinal ay nananatili sa %AppData%\BMWW-Update (shared ito ng BMWW, Dashboard at Update_From_Folder.bat), kaya hindi ginagalaw.
    /// </summary>
    private static void MirrorUpdateCfg()
    {
        try
        {
            if (File.Exists(TdkTpc.Update.UpdateSource.FilePath))
            {
                Directory.CreateDirectory(Clo1aSettings.SettingsFolder);
                File.Copy(TdkTpc.Update.UpdateSource.FilePath, Clo1aSettings.UpdateCfgPath, true);
                var legacy = Path.Combine(Clo1aSettings.Folder, Clo1aSettings.UpdateCfgName);     // lumang kopya (bago ang settings subfolder)
                if (File.Exists(legacy)) File.Delete(legacy);
            }
        }
        catch { /* kopya lang ito: huwag harangin ang Save */ }
    }

    private string SavingKey()
    {
        var d = _savingBox.Text.Trim().Trim('"');
        return d.Length == 0 ? Clo1aSettings.DefaultFolder : d;
    }

    /// <summary>
    /// Checker (kapareho ng BMWW): kapag binago ang Saving path, tingnan kung may settings na doon.
    /// May settings = i-load sa form. Wala pa = gagawin sa unang Save ang settings subfolder at ang file.
    /// </summary>
    private async Task CheckSavingSettingsAsync()
    {
        var key = SavingKey();
        if (string.Equals(key, _lastSettingsChecked, StringComparison.OrdinalIgnoreCase)) return;
        _lastSettingsChecked = key;

        var res = await Task.Run(() =>
        {
            var r = Clo1aSettings.CheckAt(key, out var f, out var e);
            return (Result: r, Found: f, Error: e);
        });
        if (!string.Equals(key, SavingKey(), StringComparison.OrdinalIgnoreCase)) return;     // nagbago ulit habang nagche-check

        switch (res.Result)
        {
            case Clo1aSettingsCheck.Found:
                await ApplyFoundSettingsAsync(res.Found!);
                break;
            case Clo1aSettingsCheck.NotFound:
                SavedText.Text = "No settings in this Saving path yet. Fill in the fields, then Save to create the \"" + Clo1aSettings.SettingsSubfolder + "\" folder and " + Clo1aSettings.SettingsFileName + ".";
                break;
            case Clo1aSettingsCheck.Unreadable:
                SavedText.Text = "A settings file exists in this Saving path but could not be read (" + res.Error + "). Saving will replace it.";
                break;
        }
    }

    private async Task ApplyFoundSettingsAsync(Clo1aSettings found)
    {
        // kung may tinype na ang user at iba ito sa nakita, tanungin muna bago palitan
        bool differs = _machineBox.Text.Trim() != (found.MachineName ?? "").Trim()
                       || Clo1aSettings.Fields.Any(f => ValueOf(f.Key) != (found.Get(f.Key) ?? "").Trim());
        bool hasTyped = _machineBox.Text.Trim().Length > 0 || Clo1aSettings.Fields.Any(f => ValueOf(f.Key).Length > 0);
        if (differs && hasTyped)
        {
            var r = MessageBox.Show(this,
                "May naka-save nang settings sa Saving path na ito.\n\nGamitin ba ito? (Papalitan nito ang mga nasa form ngayon.)",
                "CLO1A", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes)
            {
                SavedText.Text = "Existing settings ignored. Saving will overwrite them.";
                return;
            }
        }

        _machineBox.Text = found.MachineName ?? "";
        foreach (var f in Clo1aSettings.Fields) _boxes[f.Key].Text = found.Get(f.Key) ?? "";
        SavedText.Text = "Existing settings found in this Saving path and loaded. Press Save to use them on this PC.";
        await CheckAsync();
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await CheckAsync();

    private async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var sp = _savingBox.Text.Trim().Trim('"');
            if (sp.Length == 0) Mark(_savingMark, "default folder", MutedBrush);
            else
            {
                Mark(_savingMark, "checking...", MutedBrush);
                var sok = await ExistsAsync(sp);
                Mark(_savingMark, sok ? "found" : "not found (will be created on Save)", sok ? OkBrush : BadBrush);
            }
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
        UpdateDetectorStatus(running);
        UpdateWatcherStatus();
    }

    /// <summary>Status ng update watcher ng CLO1A (Update_From_Folder.bat /clo1a /watch): heartbeat ng BAT + Startup .vbs.</summary>
    private void UpdateWatcherStatus()
    {
        var w = TdkTpc.Update.UpdateSource.WatcherStatus("CLO1A.exe");
        UpdateStatus.Text = "Update watcher: " + (w.Running ? "running" : "not running") + "   |   Auto-start at login: " + (w.Installed ? "installed" : "not installed");
        UpdateStatus.Foreground = w.Running ? OkBrush : MutedBrush;
    }

    /// <summary>Status ng clo1a_status_detector: tumatakbo ba (detector_heartbeat.txt sa Saving path), at ang huling nakita niyang Sync (status.txt).</summary>
    private void UpdateDetectorStatus(bool syncRunning)
    {
        bool detRunning = false;
        string sync = "";
        try
        {
            var beat = Path.Combine(Clo1aSettings.Folder, "detector_heartbeat.txt");
            detRunning = File.Exists(beat) && (DateTime.Now - File.GetLastWriteTime(beat)).TotalSeconds < 30;
            var st = Path.Combine(Clo1aSettings.Folder, "status.txt");
            if (detRunning && File.Exists(st))
                foreach (var line in File.ReadAllLines(st))
                    if (line.StartsWith("Sync=", StringComparison.Ordinal)) sync = line.Substring(5).Trim();
        }
        catch { /* ignore */ }

        var startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Start Menu", "Programs", "Startup", "CLO1A Status Detector.vbs");
        DetectorStatus.Text = "Detector: " + (detRunning ? "running" : "not running")
            + (detRunning && sync.Length > 0 ? "   |   Sync status: " + sync : "")
            + "   |   Auto-start at login: " + (File.Exists(startup) ? "installed" : "not installed");
        DetectorStatus.Foreground = detRunning ? (sync.Equals("Stopped", StringComparison.OrdinalIgnoreCase) ? BadBrush : OkBrush) : MutedBrush;
    }

    private void OpenDetector_Click(object sender, RoutedEventArgs e) => RunDetectorBat("");

    /// <summary>Install BAT: clo1a_status_detector.bat install (start ngayon + sa bawat Windows login, hidden).</summary>
    private void InstallDetector_Click(object sender, RoutedEventArgs e) => RunDetectorBat("install");

    private void RunDetectorBat(string args)
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var bat = Path.Combine(dir, "clo1a_status_detector.bat");
        if (!File.Exists(bat))
        {
            MessageBox.Show(this, "clo1a_status_detector.bat was not found next to CLO1A.exe.", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(bat, args) { UseShellExecute = true, WorkingDirectory = dir });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenSync_Click(object sender, RoutedEventArgs e) => RunSyncBat("");

    /// <summary>Install BAT: clo1a_sync.bat install (start ngayon + sa bawat Windows login, hidden).</summary>
    private void InstallSync_Click(object sender, RoutedEventArgs e) => RunSyncBat("install");

    private void RunSyncBat(string args)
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
            Process.Start(new ProcessStartInfo(bat, args) { UseShellExecute = true, WorkingDirectory = dir });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BrowseUpdate_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the folder that holds the new builds" };
        if (Directory.Exists(UpdatePathBox.Text.Trim())) dlg.InitialDirectory = UpdatePathBox.Text.Trim();
        if (dlg.ShowDialog(this) == true) UpdatePathBox.Text = dlg.FolderName;
    }

    private void RunUpdateBat(string args)
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var bat = Path.Combine(dir, "Update_From_Folder.bat");
        if (!File.Exists(bat))
        {
            MessageBox.Show(this, "Update_From_Folder.bat was not found next to CLO1A.exe.", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(bat, args) { UseShellExecute = true, WorkingDirectory = dir });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Menu ng Update_From_Folder.bat para sa CLO1A (Install / Uninstall / Start / Stop / Status / Check now). Dati "/clo1a" lang = diretsong check.</summary>
    private void OpenUpdate_Click(object sender, RoutedEventArgs e) => RunUpdateBat("/clo1a /menu");

    /// <summary>Tuloy-tuloy na pag-scan ng folder name sa path.</summary>
    private void StartUpdateWatcher_Click(object sender, RoutedEventArgs e) => RunUpdateBat("/clo1a /watch");

    /// <summary>Install BAT: Update_From_Folder.bat /clo1a /install (hidden watcher, start ngayon + sa bawat Windows login).</summary>
    private void InstallUpdate_Click(object sender, RoutedEventArgs e) => RunUpdateBat("/clo1a /install");
}
