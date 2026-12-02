using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Slider_lapping;

/// <summary>
/// Ang Settings page: ipinapakita lang ang kasalukuyang settings (hindi puwedeng i-edit dito).
/// Ang "Change settings" button ay nagpapadala ng <see cref="ChangeRequested"/>; ang MainWindow ang nagbubukas ng dialog.
/// </summary>
public partial class SettingsInfoView : UserControl
{
    public event EventHandler? ChangeRequested;

    public SettingsInfoView()
    {
        InitializeComponent();

        // Sender Sync checker: i-refresh habang nakikita ang Settings page
        _syncTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _syncTimer.Tick += (_, _) => RefreshSyncStatus();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { RefreshSyncStatus(); _syncTimer.Start(); }
            else _syncTimer.Stop();
        };
    }

    // ---------- Sender Sync checker ----------

    private readonly System.Windows.Threading.DispatcherTimer _syncTimer;

    private static readonly string SyncDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping", "SenderSync");

    private void SyncRefresh_Click(object sender, RoutedEventArgs e) => RefreshSyncStatus();

    private void SetSyncStatus(string brushKey, string text)
    {
        SyncDot.Fill = (System.Windows.Media.Brush)FindResource(brushKey);
        SyncStatusText.Text = text;
    }

    /// <summary>
    /// Tinitingnan kung talagang tumatakbo ang Sender_Sync.bat. Ang BAT ay nag-a-update ng heartbeat.txt
    /// sa %AppData%\Slider_lapping\SenderSync tuwing check; kapag sariwa pa ang file, tumatakbo ito.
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
            ShortcutState.Created => "The TDK-TPC shortcut (exe) was created on your Desktop.",
            ShortcutState.Updated => "The TDK-TPC shortcut on your Desktop already existed, so it was updated to point to this app.",
            ShortcutState.AlreadyExists => "The TDK-TPC shortcut (exe) already exists on your Desktop. Nothing was created.",
            ShortcutState.Failed => r.Message,
            _ => "The shortcut was not created.",
        };
        MessageBox.Show(Window.GetWindow(this), text, "TDK-TPC", MessageBoxButton.OK,
            r.State == ShortcutState.Failed ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    // Open Path Directory: buksan sa Explorer ang folder ng row na pinindot
    private void OpenPath_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CheckedPathVm row) return;

        var path = (row.CheckPath ?? row.Value ?? "").Trim();
        if (path.Length == 0 || path == "\u2014")
        {
            MessageBox.Show(Window.GetWindow(this), $"{row.Label} is not set. Press Change settings to set it.", "TDK-TPC",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            if (!Directory.Exists(path))
            {
                MessageBox.Show(Window.GetWindow(this), $"The folder cannot be found:\n{path}", "TDK-TPC",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{path}\n\n{ex.Message}", "TDK-TPC",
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
                    $"Sender_Sync.bat cannot be found next to the app:\n{bat}\n\nCopy Sender_Sync.bat into the same folder as TDK-TPC.exe.",
                    "TDK-TPC", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{bat}\n\n{ex.Message}", "TDK-TPC",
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
        var sources = new List<CheckedPathVm>
        {
            new() { Label = "Data source 1", Value = Or(s.DataSource1), CheckPath = s.DataSource1 },
            new() { Label = "Data source 2", Value = Or(s.DataSource2), CheckPath = s.DataSource2 },
            new() { Label = "Data source 3", Value = Or(s.DataSource3), CheckPath = s.DataSource3 },
            new() { Label = "Data source 4", Value = Or(s.DataSource4), CheckPath = s.DataSource4 },
        };

        Motion.FadeIn(HeadText, baseDelayMs);
        Motion.Reload(LocationList, locations, baseDelayMs);
        Motion.Reload(SourceList, sources, baseDelayMs + 3 * 55);
        TrendShift.Show(s, baseDelayMs + 6 * 55);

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
