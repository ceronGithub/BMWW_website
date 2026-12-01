using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Slider_lapping;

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
        Search.ChangeSendToPathRequested += (_, _) => OpenChangeDialog("Send to path");
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = SettingsService.Load();
        RefreshHome(250);
        SettingsInfo.Show(_settings);
        NotifyShortcut();                           // kumpleto na ang paths -> shortcut sa Desktop

        // first run / kulang ang settings: buksan agad ang popup para makapag-setup
        if (!_settings.IsComplete)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => OpenChangeDialog()));
    }

    // ---------- change settings (popup dialog) ----------
    // Ang Settings page ay read-only. Dito lang nag-e-edit: sa popup.
    private void OpenChangeDialog(string? highlightLabel = null)
    {
        var dlg = new SettingsDialog(_settings, highlightLabel) { Owner = this };
        if (dlg.ShowDialog() != true) return;       // Cancel / Esc: walang pagbabago

        _settings = SettingsService.Load();         // na-save na: basahin ulit
        RefreshHome(0);                             // Search Files tab
        SettingsInfo.Show(_settings);               // Settings page
        NotifyShortcut();                           // kakatapos lang mag-setup -> gawin ang shortcut
    }

    // gumawa ng TDK-TPC shortcut sa Desktop (kung kailangan) at mag-prompt kapag nagawa na
    private void NotifyShortcut()
    {
        if (!DesktopShortcut.EnsureCreated(_settings)) return;
        MessageBox.Show(this, "The TDK-TPC shortcut was created on your Desktop.",
            "TDK-TPC", MessageBoxButton.OK, MessageBoxImage.Information);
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
        else RefreshHome(240);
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

    // ---------- Search Files tab at footer ----------
    private void RefreshHome(double baseDelayMs)
    {
        Search.Refresh(_settings, baseDelayMs);

        FooterText.Text = SettingsService.CurrentFilePath is { } f
            ? $"Settings file: {f}"
            : "Settings file: not saved yet";
    }
}
