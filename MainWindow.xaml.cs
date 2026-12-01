using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Slider_lapping;

public class FolderRowVm
{
    public string Label { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public string StatusText { get; set; } = "";
    public Brush StatusBrush { get; set; } = Brushes.Gray;
}

public partial class MainWindow : Window
{
    private const double NavWidth = 130;   // dapat pareho sa Width ng nav columns sa XAML
    private const double SlideDistance = 40;

    private AppSettings _settings = new();
    private bool _onSettings;

    public MainWindow()
    {
        InitializeComponent();
        SettingsInfo.ChangeRequested += (_, _) => OpenChangeDialog();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = SettingsService.Load();
        RefreshView(250);
        SettingsInfo.Show(_settings);

        // first run / kulang ang settings: buksan agad ang popup para makapag-setup
        if (!_settings.IsComplete)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(OpenChangeDialog));
    }

    // ---------- change settings (popup dialog) ----------
    // Ang Settings page ay read-only. Dito lang nag-e-edit: sa popup.
    private void OpenChangeDialog()
    {
        var dlg = new SettingsDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() != true) return;       // Cancel / Esc: walang pagbabago

        _settings = SettingsService.Load();         // na-save na: basahin ulit
        RefreshView(0);                             // Overview
        SettingsInfo.Show(_settings);               // Settings page
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => Navigate(false);
    private void NavSettings_Click(object sender, RoutedEventArgs e) => Navigate(true);

    // ---------- page transition ----------
    private void Navigate(bool toSettings)
    {
        if (_onSettings == toSettings) return;
        _onSettings = toSettings;

        MoveNav(toSettings ? 1 : 0);

        int dir = toSettings ? 1 : -1;
        FrameworkElement outView = toSettings ? HomeView : SettingsHost;
        TranslateTransform outShift = toSettings ? HomeShift : SettingsShift;
        FrameworkElement inView = toSettings ? SettingsHost : HomeView;
        TranslateTransform inShift = toSettings ? SettingsShift : HomeShift;

        Motion.SwapOut(outView, outShift, -dir * SlideDistance, () =>
        {
            if (_onSettings == toSettings)         // hindi pa bumalik ang user sa view na ito
                outView.Visibility = Visibility.Collapsed;
        });
        Motion.SwapIn(inView, inShift, dir * SlideDistance, 140);

        if (toSettings) SettingsInfo.Show(_settings, 220);
        else RefreshView(240);
    }

    private void MoveNav(int index)
    {
        IndicatorShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(index * NavWidth, TimeSpan.FromMilliseconds(380)) { EasingFunction = Motion.EaseOut });

        NavHome.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 0 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavSettings.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 1 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
    }

    // ---------- overview ----------
    private void RefreshView(double baseDelayMs)
    {
        var ok = (SolidColorBrush)FindResource("OkBrush");
        var warn = (SolidColorBrush)FindResource("WarnBrush");
        var bad = (SolidColorBrush)FindResource("BadBrush");

        int found = 0, missing = 0;

        FolderRowVm Row(string label, string path)
        {
            var vm = new FolderRowVm { Label = label };
            if (string.IsNullOrWhiteSpace(path))
            {
                vm.FolderPath = "—";
                vm.StatusText = "Not set";
                vm.StatusBrush = warn;
            }
            else if (Directory.Exists(path))
            {
                vm.FolderPath = path;
                vm.StatusText = "Found";
                vm.StatusBrush = ok;
                found++;
            }
            else
            {
                vm.FolderPath = path;
                vm.StatusText = "Missing";
                vm.StatusBrush = bad;
                missing++;
            }
            return vm;
        }

        var locations = new List<FolderRowVm>
        {
            Row("Server path",  _settings.ServerPath),
            Row("Saving path",  _settings.SavingPath),
            Row("Send to path", _settings.SendToPath),
        };
        var sources = new List<FolderRowVm>
        {
            Row("Data source 1", _settings.DataSource1),
            Row("Data source 2", _settings.DataSource2),
            Row("Data source 3", _settings.DataSource3),
        };

        Motion.Reload(LocationList, locations, baseDelayMs);
        Motion.Reload(SourceList, sources, baseDelayMs + 3 * 55);
        OverviewTrendShift.Show(_settings, baseDelayMs + 6 * 55);

        // status text: fade in + smooth color change
        SolidColorBrush target;
        if (found == 6)
        {
            StatusText.Text = "All 6 folders found";
            target = ok;
        }
        else
        {
            StatusText.Text = $"{6 - found} of 6 folders need attention. Open Settings and press Change settings to fix them.";
            target = missing > 0 ? bad : warn;
        }
        var from = (StatusText.Foreground as SolidColorBrush)?.Color ?? target.Color;
        var animated = new SolidColorBrush(from);
        StatusText.Foreground = animated;
        animated.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(target.Color, TimeSpan.FromMilliseconds(450)));
        Motion.FadeIn(StatusText, baseDelayMs);

        FooterText.Text = SettingsService.CurrentFilePath is { } f
            ? $"Settings file: {f}"
            : "Settings file: not saved yet";
    }
}
