using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Slider_lapping;

/// <summary>Sariling settings ng Monitor (Sec 12.2): Server path lang. %APPDATA%\Slider_lapping\monitor_settings.json</summary>
public class MonitorSettings
{
    public string ServerPath { get; set; } = "";

    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping", "monitor_settings.json");

    public static MonitorSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<MonitorSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* sira ang file: parang bago */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { ErrorTrap.Log("Monitor settings", ex); }
    }
}

/// <summary>
/// Sec 12 - project monitoring: binubuksan ng "TDK-TPC.exe --monitor" (o ng slider_monitor.bat). Ipinapakita ang parehong laman ng
/// Endorsement (status, master, trend, lot monitoring ng bawat machine), galing sa Server path lang, read-only. Kusang nag-a-update
/// kapag may nabago sa server (tingnan ang EndorsementView).
/// </summary>
public partial class MonitorWindow : Window
{
    private MonitorSettings _settings = new();

    public MonitorWindow()
    {
        InitializeComponent();
        Board.ReadOnly = true;        // Monitor = read-only: walang isusulat sa server
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = MonitorSettings.Load();
        Apply();
        if (string.IsNullOrWhiteSpace(_settings.ServerPath))
            Dispatcher.BeginInvoke(new Action(() => Change_Click(this, new RoutedEventArgs())));
    }

    private void Apply()
    {
        PathText.Text = string.IsNullOrWhiteSpace(_settings.ServerPath) ? "Server path: not set" : "Server path: " + _settings.ServerPath;
        Board.UpdateSettings(new AppSettings { ServerPath = _settings.ServerPath });
    }

    private void Change_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Choose the Server path (the folder that holds the \"sender\" folder)",
            InitialDirectory = _settings.ServerPath,
        };
        if (dlg.ShowDialog(this) != true) return;

        _settings.ServerPath = dlg.FolderName;
        _settings.Save();
        Apply();
    }
}
