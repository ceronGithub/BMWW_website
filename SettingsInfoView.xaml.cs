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
