using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Dashboard;

/// <summary>
/// Settings ng Dashboard (Server path, Games, Server reader BAT na may status). Walang sinusulat dito: ibinabalik lang ang bagong settings (Result);
/// ang MainWindow ang nagse-save. Tinitiyak na tama ang mga path at saklaw ng mga numero bago isara.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Bagong settings kapag Save ang pinindot (kopya; hindi ginagalaw ang orihinal).</summary>
    public DashSettings Result { get; private set; }

    public SettingsWindow(DashSettings current)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 20;     // hindi lalampas sa screen; ang laman ay nag-i-scroll
        Loaded += (_, _) => { try { Slider_lapping.ButtonIcons.Apply(this); } catch { /* icon lang; ligtas laktawan */ } };   // S4-29

        ServerBox.Text = current.ServerPath;
        ShowGamesBox.IsChecked = current.ShowGames;

        Result = new DashSettings
        {
            ServerPath = current.ServerPath,
            AutoRefresh = current.AutoRefresh,
            ShowGames = current.ShowGames,
            GamesPasswordSalt = current.GamesPasswordSalt,
            GamesPasswordHash = current.GamesPasswordHash,
        };
        UpdatePasswordText();

        // Status ng dashboard_server_reader.bat: lokal na file lang ang tinitingnan (magaan), kada 2 segundo habang bukas ang window
        RefreshReaderStatus();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => RefreshReaderStatus();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    /// <summary>Berde = tumatakbo ang reader; amber = naghihintay / walang abot sa server; pula = hindi tumatakbo o hindi naka-install.</summary>
    private void RefreshReaderStatus()
    {
        string brush, text;
        try
        {
            var info = ServerCache.Check(ServerBox.Text.Trim());
            var last = info.Status?.LastOkAt?.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) ?? "-";
            switch (info.State)
            {
                case ServerReaderState.Running when info.UseCache && info.Status is { Reachable: false }:
                    brush = "WarnBrush"; text = $"Running, but the server cannot be reached now. The Dashboard shows the last data (copied {last}).";
                    break;
                case ServerReaderState.Running when info.UseCache:
                    brush = "OkBrush"; text = $"Running. The Dashboard reads its local copy (last full copy {last}).";
                    break;
                case ServerReaderState.Running:
                    brush = "WarnBrush"; text = "Running, waiting for the first copy (or the reader uses a different Server path than the one above).";
                    break;
                case ServerReaderState.NotRunning:
                    brush = "BadBrush"; text = "Installed but NOT running. Press Open BAT and choose [3] Start.";
                    break;
                default:
                    brush = "BadBrush"; text = "NOT installed. Press Open BAT and choose [1] Install.";
                    break;
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Settings reader status", ex);
            brush = "WarnBrush"; text = "Cannot read the reader status: " + ex.Message;
        }
        ReaderDot.Fill = Palette.Get(brush);
        ReaderStatusText.Text = text;
    }

    /// <summary>Buksan ang menu ng dashboard_server_reader.bat (Install / Uninstall / Start / Stop / Status / Watch live).</summary>
    private void OpenReaderBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = ServerCache.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_server_reader.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open reader bat (settings)", ex);
            ShowError("Cannot open the reader BAT: " + ex.Message);
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya sa ibang PC).</summary>
    private void OpenReaderLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = ServerCache.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_server_reader.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open reader bat location", ex);
            ShowError("Cannot open the folder: " + ex.Message);
        }
    }

    private static string RestyleBat => Path.Combine(AppContext.BaseDirectory, "dashboard_excel_restyle.bat");

    /// <summary>Buksan ang menu ng dashboard_excel_restyle.bat (Restyle now / Install / Uninstall / Show log).</summary>
    private void OpenRestyleBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = RestyleBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_excel_restyle.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open restyle bat (settings)", ex);
            ShowError("Cannot open the restyle BAT: " + ex.Message);
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya sa ibang PC).</summary>
    private void OpenRestyleLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = RestyleBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_excel_restyle.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open restyle bat location", ex);
            ShowError("Cannot open the folder: " + ex.Message);
        }
    }

    private void UpdatePasswordText()
    {
        PasswordText.Text = "Games password: saved in the Server path (locked file)";
        PasswordBtn.Visibility = Visibility.Collapsed;      // walang palitan dito; ang Slider_lapping Settings lang ang makakapagpalit
    }

    /// <summary>Palitan (hinihingi ang kasalukuyan) o gumawa ng password. Nasa Result lang ito; mase-save kapag pinindot ang Save.</summary>
    private void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var mode = Result.HasGamesPassword ? GamesPasswordWindow.Mode.Change : GamesPasswordWindow.Mode.Create;
        if (new GamesPasswordWindow(Result, mode) { Owner = this }.ShowDialog() == true) UpdatePasswordText();
    }

    private void BrowseServer_Click(object sender, RoutedEventArgs e) => Browse(ServerBox, "Choose the Server path");

    private void Browse(System.Windows.Controls.TextBox box, string title)
    {
        var dlg = new OpenFolderDialog { Title = title };
        if (Directory.Exists(box.Text.Trim())) dlg.InitialDirectory = box.Text.Trim();
        if (dlg.ShowDialog(this) == true) box.Text = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var server = ServerBox.Text.Trim();

        if (!CheckFolder(server, "Server path")) return;

        Result.ServerPath = server;
        Result.ShowGames = ShowGamesBox.IsChecked == true;
        DialogResult = true;
    }

    /// <summary>Blangko = okay (hindi pa naka-set). Kapag may laman, dapat buong path at nahahanap na folder.</summary>
    private bool CheckFolder(string path, string label)
    {
        if (path.Length == 0) return true;
        if (!Path.IsPathRooted(path) || !Directory.Exists(path))
        {
            ShowError($"{label}: the folder was not found. Use a full path, for example D:\\Data or \\\\server\\share.");
            return false;
        }
        return true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    // S4-26: TDK-TPC DASHBOARD UNINSTALLER
    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        new DashUninstallWindow { Owner = this }.ShowDialog();
    }
}
