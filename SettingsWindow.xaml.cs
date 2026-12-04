using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Dashboard;

/// <summary>
/// Settings ng Dashboard. Walang sinusulat dito: ibinabalik lang ang bagong settings (Result);
/// ang MainWindow ang nagse-save. Tinitiyak na tama ang mga path at saklaw ng mga numero bago isara.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Bagong settings kapag Save ang pinindot (kopya; hindi ginagalaw ang orihinal).</summary>
    public DashSettings Result { get; private set; }

    public SettingsWindow(DashSettings current)
    {
        InitializeComponent();

        ServerBox.Text = current.ServerPath;
        DataSourceBox.Text = current.DataSource;
        IntervalBox.Text = current.ReaderIntervalSeconds.ToString();
        LookbackBox.Text = current.LookbackDays.ToString();
        ShowGamesBox.IsChecked = current.ShowGames;

        Result = new DashSettings
        {
            ServerPath = current.ServerPath,
            DataSource = current.DataSource,
            ReaderIntervalSeconds = current.ReaderIntervalSeconds,
            LookbackDays = current.LookbackDays,
            AutoRefresh = current.AutoRefresh,
            ShowGames = current.ShowGames,
            GamesPasswordSalt = current.GamesPasswordSalt,
            GamesPasswordHash = current.GamesPasswordHash,
        };
        UpdatePasswordText();
    }

    private void UpdatePasswordText()
    {
        PasswordText.Text = "Games password: your Windows (SINET) password";
        PasswordBtn.Visibility = Visibility.Collapsed;      // walang sine-save; ang Windows ang nagbe-verify
    }

    /// <summary>Palitan (hinihingi ang kasalukuyan) o gumawa ng password. Nasa Result lang ito; mase-save kapag pinindot ang Save.</summary>
    private void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var mode = Result.HasGamesPassword ? GamesPasswordWindow.Mode.Change : GamesPasswordWindow.Mode.Create;
        if (new GamesPasswordWindow(Result, mode) { Owner = this }.ShowDialog() == true) UpdatePasswordText();
    }

    private void BrowseServer_Click(object sender, RoutedEventArgs e) => Browse(ServerBox, "Choose the Server path");

    private void BrowseDataSource_Click(object sender, RoutedEventArgs e) => Browse(DataSourceBox, "Choose the Data source folder");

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
        var source = DataSourceBox.Text.Trim();

        if (!CheckFolder(server, "Server path") || !CheckFolder(source, "Data source")) return;

        if (!int.TryParse(IntervalBox.Text.Trim(), out var interval) ||
            interval < DashSettings.MinInterval || interval > DashSettings.MaxInterval)
        {
            ShowError($"Check every must be a number from {DashSettings.MinInterval} to {DashSettings.MaxInterval} seconds.");
            return;
        }
        if (!int.TryParse(LookbackBox.Text.Trim(), out var days) ||
            days < DashSettings.MinLookback || days > DashSettings.MaxLookback)
        {
            ShowError($"Keep files must be a number from {DashSettings.MinLookback} to {DashSettings.MaxLookback} days.");
            return;
        }

        Result.ServerPath = server;
        Result.DataSource = source;
        Result.ReaderIntervalSeconds = interval;
        Result.LookbackDays = days;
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
}
