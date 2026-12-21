using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace BMWW;

public partial class MainWindow : Window
{
    private const double NavHeight = 44;   // dapat pareho sa Height ng SideNavItem sa XAML
    private const double SlideDistance = 40;

    private AppSettings _settings = new();
    private int _page;                      // 0 = Search Files, 1 = Master, 2 = Calibration, 3 = Trend, 4 = Lot Tracking, 5 = Settings, 6 = Endorsement, 7 = Master Unit (huling tab)
    private readonly FrameworkElement[] _views;
    private readonly TranslateTransform[] _shifts;

    private readonly MachineStatusDetector _detector = new();   // Sec 4: bantay sa Data source 1 at 4
    private DispatcherTimer? _cleanupTimer;     // Sec 10: scheduled cleanup (kapag naka-on sa Settings)
    private int _cleanupRunning;
    private int _repeatRunning;                         // S4-06a: auto repeatability
    private readonly Dictionary<string, int> _repeatTries = new();
    private DispatcherTimer? _shiftTimer;   // nagche-check kada segundo kung bagong shift na
    private string _shiftKey = "";

    // ONGOING MEASUREMENT: naka-lock ang tab, naka-disable ang X, may indication sa tabs, taskbar at Endorsement
    private MeasureKind _ongoing = MeasureKind.None;

    /// <summary>S4-26: True kung may ongoing na Master / Calibration / Master Unit / Lot (hindi puwede ang uninstall).</summary>
    public bool IsMeasuring => OngoingProbe.Locks(_ongoing);
    private readonly Dictionary<Grid, Border> _overlays = new();
    private Border? _endorsementBanner;
    private TextBlock? _endorsementBannerText;

    public MainWindow()
    {
        InitializeComponent();
        _views = new FrameworkElement[] { HomeView, MasterHost, CalibrationHost, TrendHost, LotHost, SettingsHost, EndorsementHost, MasterUnitHost };
        _shifts = new[] { HomeShift, MasterShift, CalibrationShift, TrendShift, LotShift, SettingsShift, EndorsementShift, MasterUnitShift };
        SettingsInfo.ChangeRequested += (_, _) => OpenChangeDialog();
        Search.ChangeSendToPathRequested += (_, _) => OpenChangeDialog("Send to path");
        Master.CorrelExported += async (_, _) =>      // Sec 6.4: master correl export -> auto trend at master trend
        {
            try { await Trend.AutoGenerateAsync(); }
            catch (Exception ex) { ErrorTrap.Log("Auto trend", ex); }
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = SettingsService.Load();
        RefreshHome(250);
        SettingsInfo.Show(_settings);
        Master.Refresh(_settings);
        Calibration.Refresh(_settings);
        Trend.Refresh(_settings);
        Master.FollowCurrentShift();                // shift dropdown = kasalukuyang shift (Shift settings)
        Calibration.FollowCurrentShift();
        NotifyShortcut();                           // kumpleto na ang paths -> shortcut sa Desktop
        StartPersistence();                         // ibalik ang result ng shift na ito + bantay sa bagong shift
        StartDetector();                            // machine status + auto focus + auto correl (Sec 4)
        Lot.Start(_settings);                       // Sec 9: lot tracking (DS2 at DS3), tuloy-tuloy ang bantay
        Endorsement.Start(_settings);               // Sec 11: read-only mula sa Server path
        StartShiftHandover();                       // note ng nakaraang shift + recommendation: lockdown dialog sa simula ng shift (ShiftHandover.cs)
        MasterUnit.Start(_settings);                // Master Unit tab: binabasa ang resulta ng awtomatikong compute (Data source 4)
        StartCleanup();                             // Sec 10: scheduled cleanup ng lumang export files

        // first run / kulang ang settings: buksan agad ang popup para makapag-setup
        if (!_settings.IsComplete)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => OpenChangeDialog()));
    }

    // ---------- persistence ng result at bagong shift ----------

    private async void StartPersistence()
    {
        _shiftKey = ShiftClock.KeyNow(_settings.Shifts);
        _shiftTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _shiftTimer.Tick += (_, _) => CheckNewShift();
        _shiftTimer.Start();

        try
        {
            // isa-isa para hindi sabay-sabay ang pagbasa sa Data source 1
            await Master.RestoreAsync(_settings);
            await Calibration.RestoreAsync(_settings);
            await Trend.RestoreAsync(_settings);
            await Trend.ShowExistingMasterAsync(_settings);     // Sec 6.3: ipakita ang umiiral na master_trend
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Restore results", ex);
        }
    }

    // ---------- scheduled cleanup (Sec 10) ----------

    private void StartCleanup()
    {
        _cleanupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _cleanupTimer.Tick += async (_, _) => await RunCleanupIfDueAsync();
        _cleanupTimer.Start();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            await Task.Delay(TimeSpan.FromMinutes(1));      // huwag sabayan ang pagbukas ng app
            await RunCleanupIfDueAsync();
        }));
    }

    /// <summary>S4-10: banner 2 araw bago ang cleanup, at isulat sa Server ang susunod na cleanup para mabasa ng Dashboard.</summary>
    private void RefreshCleanupBanner()
    {
        try
        {
            var s = _settings;
            CleanupBannerView.Update(CleanupService.WarningText(s, DateTime.Now));
            _ = Task.Run(() => CleanupService.WriteNext(s));
        }
        catch (Exception ex) { ErrorTrap.Log("Cleanup banner", ex); }
    }

    private async Task RunCleanupIfDueAsync()
    {
        RefreshCleanupBanner();
        if (Interlocked.Exchange(ref _cleanupRunning, 1) == 1) return;
        try
        {
            var s = _settings;
            if (!CleanupService.IsDue(s, DateTime.Now)) return;
            if (Master.IsBusy || Calibration.IsBusy || Trend.IsBusy) return;       // subukan ulit mamaya
            var result = await Task.Run(() => CleanupService.Run(s, DateTime.Now));
            foreach (var err in result.Errors) ErrorTrap.Log("Cleanup", new Exception(err));
            var pruned = await Lot.PruneAsync(s, DateTime.Now);          // lot tracking: DONE rows na lampas sa retention
            if (!result.ServerSkipped && pruned >= 0) CleanupService.MarkRun(s, DateTime.Now);    // kung hindi, ulit pagkalipas ng 10 minuto
        }
        catch (Exception ex) { ErrorTrap.Log("Cleanup", ex); }
        finally { Interlocked.Exchange(ref _cleanupRunning, 0); RefreshCleanupBanner(); }
    }

    // ---------- machine status detector + auto focus (Sec 4) ----------

    private void StartDetector()
    {
        // may ibang nagbukas ulit ng app (shortcut / .bat): ilabas sa harap ang tumatakbo na
        SingleInstance.ListenForShow(() => Dispatcher.BeginInvoke(new Action(BringToFront)));
        Closed += (_, _) => _detector.Dispose();

        _detector.Detected += ev => Dispatcher.BeginInvoke(new Action(async () =>
        {
            try { await OnDetectedAsync(ev); }
            catch (Exception ex) { ErrorTrap.Log("Auto correl", ex); }
        }));
        _detector.OngoingChanged += kind => Dispatcher.BeginInvoke(new Action(() => SetOngoing(kind)));
        _detector.AutoLotRequested += req => Dispatcher.BeginInvoke(new Action(() => OnAutoLotRequested(req)));
        _detector.Start(_settings);
    }

    // ---------- AUTO LOT TRACKING (Settings > Auto lot tracking) ----------

    private AutoLotWindow? _autoLotWin;
    private AutoLotRequest? _autoLotWaiting;    // naghihintay na masara ang Shift handover dialog

    /// <summary>
    /// Lumabas ang window ng machine software na nasa Settings > Auto lot tracking: ilabas sa harap ang Lot tracking at ang prompt.
    /// Pagkatapos masagutan, itala ang sagot (ilalapat ng Lot tracking sa bagong row) at pindutin ang button ng machine window (kung may naka-set).
    /// </summary>
    private void OnAutoLotRequested(AutoLotRequest req)
    {
        try
        {
            if (_autoLotWin != null) return;                 // may bukas nang prompt
            if (_handover?.IsLocked == true)                 // huwag magsabay ang dalawang lockdown (mag-aagawan ng focus)
            {
                bool retrying = _autoLotWaiting != null;
                _autoLotWaiting = req;
                if (!retrying) _ = ShowAutoLotAfterHandoverAsync();
                return;
            }
            BringToFront();
            Navigate(4);                                     // Lot tracking
            var settings = _settings;
            var win = new AutoLotWindow(settings, req.Title, result =>
            {
                AutoLotSession.Resolve(settings, result);
                if (req.Button != IntPtr.Zero) UserInputProbe.Click(req.Button);    // ituloy ang machine software (hal. OK)
            }, Lot.AutoLotUsedWarning, Lot.AutoLotOpenInfo);
            win.Closed += (_, _) => _autoLotWin = null;
            Closed += (_, _) => { try { win.ForceClose(); } catch { /* sarado na */ } };
            _autoLotWin = win;
            win.Show();
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot tracking", ex); _autoLotWin = null; }
    }

    private async Task ShowAutoLotAfterHandoverAsync()
    {
        while (_handover?.IsLocked == true) await Task.Delay(500);
        var req = _autoLotWaiting;
        _autoLotWaiting = null;
        if (req != null) OnAutoLotRequested(req);
    }

    // ---------- ongoing measurement ----------

    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);
    [DllImport("user32.dll")] private static extern bool EnableMenuItem(IntPtr hMenu, uint uIDEnableItem, uint uEnable);
    private const uint ScClose = 0xF060, MfByCommand = 0, MfEnabled = 0, MfGrayed = 1;

    /// <summary>I-gray ang X button (title bar) habang may ongoing measurement. Puwede pa ring i-minimize.</summary>
    private void SetCloseEnabled(bool on)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        var menu = GetSystemMenu(h, false);
        if (menu != IntPtr.Zero) EnableMenuItem(menu, ScClose, MfByCommand | (on ? MfEnabled : MfGrayed));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (OngoingProbe.Locks(_ongoing))
        {
            e.Cancel = true;
            MessageBox.Show(this, "A measurement is still ongoing. BMWW can be minimized, but it cannot be closed until the measurement is done.",
                "Ongoing measurement", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        base.OnClosing(e);
    }

    private Grid? HostFor(MeasureKind k) => k switch
    {
        MeasureKind.Master or MeasureKind.MasterOrCalibration => MasterHost,
        MeasureKind.Calibration => CalibrationHost,
        MeasureKind.MasterUnit => MasterUnitHost,
        MeasureKind.Lot => LotHost,
        _ => null,
    };

    private static string KindName(MeasureKind k) => k switch
    {
        MeasureKind.Master => "Master",
        MeasureKind.MasterOrCalibration => "Master or Calibration",
        MeasureKind.Calibration => "Calibration",
        MeasureKind.MasterUnit => "Master Unit",
        MeasureKind.Lot => "Lot",
        _ => "",
    };

    private Button? NavFor(MeasureKind k) => k switch
    {
        MeasureKind.Master or MeasureKind.MasterOrCalibration => NavMaster,
        MeasureKind.Calibration => NavCalibration,
        MeasureKind.MasterUnit => NavMasterUnit,
        MeasureKind.Lot => NavLot,
        _ => null,
    };

    private static int PageFor(MeasureKind k) => k switch
    {
        MeasureKind.Master or MeasureKind.MasterOrCalibration => 1,
        MeasureKind.Calibration => 2,
        MeasureKind.MasterUnit => 7,
        MeasureKind.Lot => 4,
        _ => -1,
    };

    /// <summary>Dialog na nasa ibabaw ng tab page. Walang X: nawawala lang kapag tapos na ang measurement.</summary>
    private Border BuildOverlay(string kindName)
    {
        var card = new StackPanel { Width = 420 };
        card.Children.Add(new TextBlock
        {
            Text = "\u25CF  ONGOING MEASUREMENT",
            FontSize = 20, FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("BadBrush"),
        });
        card.Children.Add(new TextBlock
        {
            Text = $"{kindName} measurement is running. This tab is locked until it is finished; it will unlock and update by itself.",
            Margin = new Thickness(0, 10, 0, 16), TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("InkBrush"),
        });
        card.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 6 });

        var overlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(205, 20, 24, 32)),
            Visibility = Visibility.Collapsed,
            Child = new Border
            {
                Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(28),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = card,
            },
        };
        Panel.SetZIndex(overlay, 100);
        return overlay;
    }

    private void ClearOngoingUi()
    {
        foreach (var (host, overlay) in _overlays)
        {
            overlay.Visibility = Visibility.Collapsed;
            if (host.Children.Count > 0 && host.Children[0] is FrameworkElement view) view.IsEnabled = true;
        }
        NavMaster.Content = "Master";
        NavCalibration.Content = "Calibration";
        NavLot.Content = "Lot Tracking";
        NavMasterUnit.Content = "Master Unit";
        if (_endorsementBanner != null) _endorsementBanner.Visibility = Visibility.Collapsed;
        TaskbarItemInfo = null;
        SetCloseEnabled(true);
    }

    private void SetOngoing(MeasureKind kind)
    {
        if (kind == _ongoing) return;
        var wasIdle = _ongoing == MeasureKind.None;
        _ongoing = kind;
        ClearOngoingUi();
        if (kind == MeasureKind.None) return;

        // Master at Calibration: iisang lock (parehong tab), dahil puwedeng ma-detect na Master ang tumatakbong Calibration
        bool pair = kind is MeasureKind.Master or MeasureKind.Calibration or MeasureKind.MasterOrCalibration;
        var name = KindName(pair ? MeasureKind.MasterOrCalibration : kind);

        // tab indication
        foreach (var nav in pair ? new[] { NavMaster, NavCalibration } : new[] { NavFor(kind)! })
            if (nav != null) nav.Content = nav.Content + "  \u25CF";

        // Endorsement indication
        if (_endorsementBanner == null)
        {
            _endorsementBannerText = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
            _endorsementBanner = new Border
            {
                Background = (Brush)FindResource("BadBrush"), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false, Child = _endorsementBannerText,
            };
            Panel.SetZIndex(_endorsementBanner, 100);
            EndorsementHost.Children.Add(_endorsementBanner);
        }
        _endorsementBannerText!.Text = $"\u25CF ONGOING MEASUREMENT: {name}";
        _endorsementBanner.Visibility = Visibility.Visible;

        if (!OngoingProbe.Locks(kind)) return;

        // lock ang tab page + dialog (Master o Calibration: parehong tab ang naka-lock)
        var hosts = pair ? new[] { MasterHost, CalibrationHost } : new[] { HostFor(kind)! };
        foreach (var host in hosts)
        {
            if (!_overlays.TryGetValue(host, out var overlay))
            {
                overlay = BuildOverlay(name);
                _overlays[host] = overlay;
                host.Children.Add(overlay);
            }
            overlay.Visibility = Visibility.Visible;
            if (host.Children[0] is FrameworkElement view) view.IsEnabled = false;
        }

        // X disabled, taskbar icon nagiging pula (puwede pa ring i-minimize)
        SetCloseEnabled(false);
        TaskbarItemInfo = new TaskbarItemInfo { ProgressState = TaskbarItemProgressState.Error, ProgressValue = 1.0 };

        // pagbukas / pagsimula: ilabas at ituon sa tab na may measurement
        if (wasIdle) BringToFront();
        Navigate(PageFor(kind));
    }

    private void BringToFront() => SingleInstance.BringToFront(this);

    private async Task OnDetectedAsync(DetectorEvent ev)
    {
        if (!ev.Any) return;
        if (ev.NewMasterUnit) MasterUnit.NotifyUpdated();       // awtomatiko na ang compute; i-refresh lang ang tab
        BringToFront();         // naka-close = binuksan na ng .bat; naka-minimize / naka-hide = ilalabas dito

        // pagkatapos mag-correl, ang export ay umaabot sa saving at server (master, calibration)
        if (ev.NewMaster) { Navigate(1); await Master.AutoCorrelAsync(ev.NewMasterDate); }
        if (ev.NewCalibration) { Navigate(2); await Calibration.AutoCorrelAsync(ev.NewCalibrationDate); }

        // S4-06a: Lunes, kumpleto na ang Master at Calibration ng shift = auto Master / Calibration Repeatability
        if (ev.RepeatShiftKey != null) await RunAutoRepeatAsync(ev.RepeatShiftKey);
    }

    // ---------- S4-06a: auto Master / Calibration Repeatability ----------

    private bool _repeatSticky;            // may FAIL / error na babala: hindi kusang itinatago

    private void ShowRepeat(int pct, string text)
    {
        RepeatBar.Visibility = Visibility.Visible;
        RepeatProgress.Visibility = Visibility.Visible;
        RepeatProgress.Value = Math.Max(0, Math.Min(100, pct));
        RepeatText.Text = text;
        RepeatText.Foreground = (Brush)FindResource("InkBrush");
    }

    private void ShowRepeatWarning(string text)
    {
        _repeatSticky = true;
        RepeatBar.Visibility = Visibility.Visible;
        RepeatProgress.Visibility = Visibility.Collapsed;
        RepeatText.Text = text;
        RepeatText.Foreground = (Brush)FindResource("BadBrush");
        RepeatClose.Visibility = Visibility.Visible;
    }

    private void RepeatClose_Click(object sender, RoutedEventArgs e)
    {
        _repeatSticky = false;
        RepeatClose.Visibility = Visibility.Collapsed;
        RepeatBar.Visibility = Visibility.Collapsed;
    }

    private async Task RunAutoRepeatAsync(string key)
    {
        if (Interlocked.Exchange(ref _repeatRunning, 1) == 1) return;
        try
        {
            if (!AutoRepeatability.TryParseKey(key, out var day, out var shiftName) || AutoRepeatability.IsDone(_settings, key)) return;
            _repeatTries.TryGetValue(key, out var tries);
            if (tries >= 3) return;                     // hindi paulit-ulit kapag may problema (susubukan ulit pagbukas ng app)
            _repeatTries[key] = tries + 1;

            _repeatSticky = false;
            RepeatClose.Visibility = Visibility.Collapsed;
            ShowRepeat(0, "Master Repeatability (auto)... 0%");

            Navigate(1);
            var m = await Master.AutoRepeatAsync(day, shiftName, (p, t) => ShowRepeat(p / 2, t + " (1/2)"));
            Navigate(2);
            var c = await Calibration.AutoRepeatAsync(day, shiftName, (p, t) => ShowRepeat(50 + p / 2, t + " (2/2)"));

            var machine = SettingsRules.MachineFolderName;
            var problems = new List<string>();
            foreach (var o in new[] { m, c })
            {
                if (o.IsFail)
                    problems.Add($"{o.Kind} Repeatability FAIL - {machine}, {shiftName} {day:yyyy-MM-dd}, worst slider {(o.WorstBarcode.Length > 0 ? o.WorstBarcode : "-")} ({o.Score:0.##}%)");
                else if (!o.Done)
                    problems.Add($"{o.Kind} Repeatability (auto) did not finish - {machine}, {shiftName} {day:yyyy-MM-dd}: {o.Error}");
            }

            if (m.Done && c.Done) AutoRepeatability.MarkDone(_settings, key);       // isang beses lang kada Lunes kada shift

            if (problems.Count > 0)
            {
                foreach (var msg in problems) ErrorTrap.Log("Auto repeatability", new Exception(msg));
                ShowRepeatWarning(string.Join("\n", problems));
            }
            else
            {
                ShowRepeat(100, $"Master and Calibration Repeatability (auto): Done - {shiftName} {day:yyyy-MM-dd}");
                await Task.Delay(6000);
                if (!_repeatSticky) RepeatBar.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Auto repeatability", ex);
            ShowRepeatWarning("Auto Repeatability stopped: " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _repeatRunning, 0);
        }
    }

    // ---------- SHIFT HANDOVER ----------

    private ShiftHandoverController? _handover;

    /// <summary>
    /// May note ang nakaraang shift o may problema = full-screen dialog (UNDERSTOOD lang ang lalabasan).
    /// Kapag may ongoing na measurement sa machine, hihintayin munang matapos bago mag-lockdown (canLock).
    /// </summary>
    private void StartShiftHandover()
    {
        if (_handover != null) return;
        _handover = new ShiftHandoverController(
            "BMWW",
            () => (_settings.ServerPath ?? "").Trim(),
            () => ShiftClock.KeyNow(_settings.Shifts),
            () => !OngoingProbe.Locks(_ongoing) && _autoLotWin == null,
            () => true,
            prevKey => Endorsement.RecommendationForAsync(_settings, prevKey),
            HandoverBanner);
        _handover.Start();
    }

    // bagong shift = linisin ang result sa screen (ang mga file ay hindi binubura)
    private void CheckNewShift()
    {
        var key = ShiftClock.KeyNow(_settings.Shifts);
        if (key == _shiftKey) return;
        if (Master.IsBusy || Calibration.IsBusy || Trend.IsBusy) return;     // subukan ulit sa susunod na segundo

        var finishedShift = _shiftKey;
        _shiftKey = key;
        _ = Endorsement.SaveShiftReportAsync(_settings, finishedShift);     // Sec 11.5: PDF ng shift na katatapos (isang pahina kada machine)
        Master.ClearResults();
        Calibration.ClearResults();
        Trend.ClearResults();
        Master.FollowCurrentShift();                // bagong shift: sumunod ang shift dropdown
        Calibration.FollowCurrentShift();
    }

    // ---------- change settings (popup dialog) ----------
    // Ang Settings page ay read-only. Dito lang nag-e-edit: sa popup.
    private void OpenChangeDialog(string? highlightLabel = null)
    {
        var dlg = new SettingsDialog(_settings, highlightLabel) { Owner = this };
        if (dlg.ShowDialog() != true) return;       // Cancel / Esc: walang pagbabago

        _settings = SettingsService.Load();         // na-save na: basahin ulit
        RefreshCleanupBanner();                     // S4-10: bagong cleanup schedule
        _detector.UpdateSettings(_settings);        // bagong path / manual under-maint
        RefreshHome(0);                             // Search Files tab
        SettingsInfo.Show(_settings);               // Settings page
        Master.Refresh(_settings);                  // Master tab
        Calibration.Refresh(_settings);             // Calibration tab
        Trend.Refresh(_settings);                   // Trend tab
        Master.FollowCurrentShift();                // baka nagbago ang Shift settings
        Calibration.FollowCurrentShift();
        Lot.UpdateSettings(_settings);              // Lot Tracking tab
        Endorsement.UpdateSettings(_settings);      // Endorsement tab
        MasterUnit.UpdateSettings(_settings);       // Master Unit tab
        NotifyShortcut(afterSetup: true);           // kakatapos lang mag-setup -> gawin ang shortcut at laging may message
    }

    // BMWW shortcut sa Desktop.
    // afterSetup = true: kakatapos lang mag-setup ng paths -> laging may message (nagawa / existing na / hindi nagawa).
    // afterSetup = false: pagbukas ng app -> tahimik, mag-message lang kapag bagong nagawa.
    private void NotifyShortcut(bool afterSetup = false)
    {
        var r = DesktopShortcut.Ensure(_settings, afterSetup);
        string? text = r.State switch
        {
            ShortcutState.Created => "The BMWW shortcut (exe) was created on your Desktop.",
            ShortcutState.Updated => "The BMWW shortcut on your Desktop already existed, so it was updated to point to this app.",
            ShortcutState.AlreadyExists when afterSetup => "The BMWW shortcut (exe) already exists on your Desktop. Nothing was created.",
            ShortcutState.Failed when afterSetup => r.Message,
            _ => null,
        };
        if (text == null) return;

        MessageBox.Show(this, text, "BMWW", MessageBoxButton.OK,
            r.State == ShortcutState.Failed ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void NavHome_Click(object sender, RoutedEventArgs e) => Navigate(0);
    private void NavMaster_Click(object sender, RoutedEventArgs e) => Navigate(1);
    private void NavCalibration_Click(object sender, RoutedEventArgs e) => Navigate(2);
    private void NavTrend_Click(object sender, RoutedEventArgs e) => Navigate(3);
    private void NavLot_Click(object sender, RoutedEventArgs e) => Navigate(4);
    private void NavSettings_Click(object sender, RoutedEventArgs e) => Navigate(5);
    private void NavEndorsement_Click(object sender, RoutedEventArgs e) => Navigate(6);
    private void NavMasterUnit_Click(object sender, RoutedEventArgs e) => Navigate(7);

    // ---------- page transition ----------
    private void Navigate(int to)
    {
        if (_page == to) return;
        int from = _page;
        _page = to;

        MoveNav(to);

        int dir = NavSlot[to] > NavSlot[from] ? 1 : -1;       // ayon sa ayos ng sidebar
        FrameworkElement outView = _views[from];
        TranslateTransform outShift = _shifts[from];
        FrameworkElement inView = _views[to];
        TranslateTransform inShift = _shifts[to];

        Motion.SwapOut(outView, outShift, -dir * SlideDistance, () =>
        {
            if (_page != from)                     // hindi pa bumalik ang user sa view na ito
                outView.Visibility = Visibility.Collapsed;
        });
        Motion.SwapIn(inView, inShift, dir * SlideDistance, 140);

        if (to == 7) MasterUnit.ShowTab();
        else if (to == 6) Endorsement.ShowTab();
        else if (to == 5) SettingsInfo.Show(_settings, 220);
        else if (to == 4) Lot.ShowTab();
        else if (to == 3) Trend.Refresh(_settings);
        else if (to == 2) Calibration.Refresh(_settings);
        else if (to == 1) Master.Refresh(_settings);
        else RefreshHome(240);
    }

    // Ayos ng sidebar (taas hanggang baba): Master, Calibration, Master Unit, Lot Tracking, Trend, Search Files, Settings, Endorsement.
    // Ang page index (0..7) ay hindi nagbago; ito lang ang ayos ng button at ng sliding highlight.
    private static readonly int[] NavSlot = { 5, 0, 1, 4, 3, 6, 7, 2 };   // page index -> posisyon sa sidebar

    private void MoveNav(int index)
    {
        IndicatorShift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(NavSlot[index] * NavHeight, TimeSpan.FromMilliseconds(380)) { EasingFunction = Motion.EaseOut });

        NavHome.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 0 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavMaster.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 1 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavCalibration.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 2 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavTrend.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 3 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavLot.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 4 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavSettings.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 5 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavEndorsement.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 6 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
        NavMasterUnit.BeginAnimation(OpacityProperty,
            new DoubleAnimation(index == 7 ? 1 : 0.6, TimeSpan.FromMilliseconds(240)));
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
