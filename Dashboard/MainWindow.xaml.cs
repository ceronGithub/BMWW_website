using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Dashboard;

public enum ToastKind { Info, Ok, Warn, Bad }

/// <summary>
/// Dashboard (read-only): machine status, Master / Calibration, at lot tracking ng lahat ng machine sa Server path.
/// Kusang nagre-refresh kada 2 segundo (status, ongoing at lot ng mga machine); ang Master / Calibration, trend at larawan ay sinusuri kada ilang segundo. Ang tables ay ina-update lang kapag may nabago.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly DashSettings _settings = DashSettings.Load();
    private readonly DashLoader _loader = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromSeconds(12) };     // gaano katagal makikita ang "Data updated" badge

    private readonly BMWW.CleanupBanner _cleanupBanner = new();
    private readonly BMWW.ShiftReminderBanner _handoverBanner = new();     // shift handover reminder (ShiftHandoverGuard.cs)
    private bool _ready;
    private bool _loading;
    private string _lastSignature = "";
    private string _lastSlowSignature = "";      // Master / Calibration / trend / larawan (ang mabigat na bahagi)
    private string _trendSig = "";               // S4-11: signature ng huling nabuong native trend chart
    private bool _lastReachable;
    private List<LotRowVm> _allLots = new();
    private string _tagsSig = "";
    private readonly LotOverviewView _overview = new();
    private List<LotRowVm> _shownLots = new();                     // naka-filter (para sa mga table ng group)
    private readonly LotGroupsView _groupsView = new();
    private readonly LotShiftView _shiftView = new();
    private DateTime _lastShiftInput = DateTime.MinValue;     // huling kilos ng user sa Per shift (mouse click, key, gulong): hindi muna magre-render habang nag-e-edit
    private const double ShiftIdleSeconds = 6;
    private ShiftTimesJson _shiftTimes = new();
    private string _groupsSig = "";
    private AlertWatch _alerts = null!;                            // S5: babala (out-of-limit, machine tumigil, TAG conflict)

    public MainWindow()
    {
        InitializeComponent();
        DashRecipe.Chosen = string.IsNullOrWhiteSpace(_settings.Recipe) ? DashRecipe.All : _settings.Recipe;      // binabalik ang huling piniling recipe
        TargetingPage.Init(TargetingHost, _settings);                  // S4-28: Targeting tab (records, CLO1A ELG_R, KPIV/KPOV, slides)
        _alerts = new AlertWatch(new AlertCenter(AlertsHost, this, _settings), _settings);
        // S5-03h: abiso kapag na-update (o hindi ma-update) ang group Excel
        GroupExcelPatch.Notice += (msg, level) => Dispatcher.BeginInvoke(new Action(() =>
            Toast(msg, level == "ok" ? ToastKind.Ok : level == "bad" ? ToastKind.Bad : ToastKind.Warn)));
        // CM-4: abiso kapag nagawa (CREATED) o na-update (UPDATED) ang CLO1A correlation Excel ng araw (CLO1A > About machine/s)
        Clo1aCorrelExcel.Notice += (msg, level) => Dispatcher.BeginInvoke(new Action(() =>
            Toast(msg, level == "ok" ? ToastKind.Ok : ToastKind.Warn)));
        GridWheel.Register();                       // wheel sa loob ng DataGrid: kapag dulo na ang grid, ang page ang gagalaw
        PreviewKeyDown += MainWindow_PreviewKeyDown;

        // S4-10: banner ng cleanup (marquee) sa ilalim ng header; nakatago hanggang may machine na malapit na ang cleanup
        // dalawang banner sa row 1: cleanup (itaas) at shift handover reminder (ibaba); magkasunod, hindi nag-o-overlap
        var bannerStack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(bannerStack, 1);
        _cleanupBanner.Margin = new Thickness(28, 8, 28, 0);
        _handoverBanner.Margin = new Thickness(28, 8, 28, 0);
        bannerStack.Children.Add(_cleanupBanner);
        bannerStack.Children.Add(_handoverBanner);
        ContentGrid.Children.Add(bannerStack);
        StartShiftHandover();

        AutoRefreshBox.IsChecked = _settings.AutoRefresh;
        ApplyGamesButton();
        InitLayouts();
        InitBookmarks();
        InitFocusMode();                                // FOCUS-01
        DashChartAnimator.Attach(ImagesList);          // S4-11: replay ng draw animation ng native trend chart kada 60 segundo
        DashChartAnimator.Attach(LotPageScroll);       // Lot tracking: wafer / group chart at shift lane chart, parehong animation kada 60 segundo
        LotFilter.ItemsSource = new[] { "All", "ONGOING", "DONE" };
        LotFilter.SelectedIndex = 0;

        _timer.Tick += async (_, _) => { if (_settings.AutoRefresh) await RefreshAsync(false); };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); FadeToast(0); };
        _badgeTimer.Tick += (_, _) => { _badgeTimer.Stop(); UpdatedBadge.Visibility = Visibility.Collapsed; };

        Loaded += async (_, _) =>
        {
            try { BMWW.ButtonIcons.Apply(this); BMWW.PageDepth.Apply(this); }   // S4-29: icon, lalim, fade-in
            catch (Exception ex) { DashLog.Error("Button icons", ex); }
            _ready = true;
            // Sheet 4 #3: pagbukas ng app, ang bookmark na napili sa Settings > Focus ang agad na naka-select (Off = hindi gagalawin)
            if (_settings.Focus != "Off") await ApplyFocusAsync();
            // Per shift: itala ang huling kilos ng user para hindi mabura ang ine-edit kapag nag-auto refresh
            foreach (var ev in new[] { UIElement.PreviewMouseDownEvent, UIElement.PreviewKeyDownEvent, UIElement.PreviewTextInputEvent, UIElement.PreviewMouseWheelEvent })
                LotShiftHost.AddHandler(ev, new RoutedEventHandler((_, _) => _lastShiftInput = DateTime.UtcNow), true);
            UpdatePathText();
            NotifyShortcut(afterSetup: false);        // naka-set na ang Server path: gawin ang shortcut sa Desktop (tahimik, minsan lang)
            await RefreshAsync(true);
            _timer.Start();
        };
    }

    // Dashboard shortcut sa Desktop.
    // afterSetup = true: kakasave lang ng Settings -> laging may message (nagawa / existing na / hindi nagawa).
    // afterSetup = false: pagbukas ng Dashboard -> tahimik, mag-message lang kapag bagong nagawa.
    private void NotifyShortcut(bool afterSetup, string? altServerPath = null)
    {
        var r = DashShortcut.Ensure(_settings, afterSetup, altServerPath);
        string? text = r.State switch
        {
            DashShortcutState.Created => "The TPC-TDK DASHBOARD shortcut was created on your Desktop.",
            DashShortcutState.Updated => "The Dashboard shortcut on your Desktop already existed, so it was updated to point to this app.",
            DashShortcutState.AlreadyExists when afterSetup => "The Dashboard shortcut already exists on your Desktop. Nothing was created.",
            DashShortcutState.Failed when afterSetup => r.Message,
            _ => null,
        };
        if (text == null) return;
        Toast(text, r.State == DashShortcutState.Failed ? ToastKind.Bad : r.State == DashShortcutState.AlreadyExists ? ToastKind.Info : ToastKind.Ok);
    }

    /// <summary>Ipakita o itago ang Games button ayon sa Settings.</summary>
    private void ApplyGamesButton()
    {
        GamesBtn.Visibility = _settings.ShowGames ? Visibility.Visible : Visibility.Collapsed;
    }

    private GamesWindow? _games;                         // bukas pero puwedeng nakatago (Ctrl + I)
    private DateTime _lastCtrl = DateTime.MinValue;

    /// <summary>Games: hiwalay na window (hindi tab).</summary>
    private void Games_Click(object sender, RoutedEventArgs e) => OpenGames();

    /// <summary>Buksan ang Games. Kapag nakatago lang (Ctrl + I), ibabalik nang hindi na humihingi ng password.</summary>
    private void OpenGames()
    {
        if (!_settings.ShowGames) return;
        if (_games != null)
        {
            _games.Show();
            _games.WindowState = WindowState.Maximized;
            _games.Activate();
            return;
        }
        if (!GamesPasswordWindow.Unlock(this, _settings)) return;      // may password ang Games
        _games = new GamesWindow { Owner = this };
        _games.Closed += (_, _) => _games = null;
        _games.Show();
    }

    /// <summary>Dalawang beses na Ctrl (mabilis) = buksan ulit ang nakatagong Games. Anumang ibang key sa pagitan = hindi bibilangin.</summary>
    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl)
        {
            if (e.IsRepeat) return;
            var now = DateTime.UtcNow;
            if ((now - _lastCtrl).TotalMilliseconds < 500) { _lastCtrl = DateTime.MinValue; OpenGames(); }
            else _lastCtrl = now;
        }
        else _lastCtrl = DateTime.MinValue;
    }

    // ---------- buttons ----------

    /// <summary>Sidebar: ang napiling item ang binubuksang tab ng MainTabs.</summary>
    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (MainTabs == null || sender is not RadioButton rb || !int.TryParse(rb.Tag as string, out var i)) return;
        if (i >= 0 && i < MainTabs.Items.Count) MainTabs.SelectedIndex = i;
        if (_railOpen) _ = SetRail(false);      // sumasara ang sidenav pagkatapos pumili ng page, para hindi matakpan ang kaliwang bahagi ng table
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, MainTabs)) return;      // galing sa loob (tables), hindi sa tab
        if (MainTabs.SelectedItem is TabItem t && PageTitle != null) PageTitle.Text = (t.Header as string) ?? "";
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync(true);

    // ---------- Bookmark rail (sidenav, parang sa w3schools: click para bumukas) ----------
    // Pindot sa bookmark = dumudulas palabas; pagkatapos ng slide, saka mag-re-refresh (para hindi mauntal ang animation).
    // Pindot ulit sa bookmark = sara. Transform lang ang ina-animate, kaya smooth kahit may laman ang dashboard.
    private const double RailWidth = 210;
    private bool _railOpen;

    private Task SetRail(bool open)
    {
        if (_railOpen == open) return Task.CompletedTask;
        _railOpen = open;

        var done = new TaskCompletionSource();
        var dur = TimeSpan.FromMilliseconds(420);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var panel = new DoubleAnimation(open ? 0 : -RailWidth, dur) { EasingFunction = ease };
        var tab = new DoubleAnimation(open ? RailWidth : 0, dur) { EasingFunction = ease };
        tab.Completed += (_, _) => done.TrySetResult();
        Timeline.SetDesiredFrameRate(panel, 60);
        Timeline.SetDesiredFrameRate(tab, 60);

        _activeBm.PanelHost.IsHitTestVisible = open;                   // ang panel ng aktibong bookmark
        _activeBm.PanelShift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, panel);   // mula sa kasalukuyang posisyon, kaya smooth kahit pinindot habang gumagalaw
        foreach (var b in _bms)                                        // sabay-sabay na lumalabas ang lahat ng bookmark tab
            b.TabShift.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, tab);
        return done.Task;
    }

    private async void Bookmark_Click(object sender, RoutedEventArgs e)
    {
        if (!ReferenceEquals(_activeBm, _bmBmww)) { await SwitchBookmark(_bmBmww); return; }   // galing sa ibang bookmark pabalik sa BMWW
        bool open = !_railOpen;
        var slide = SetRail(open);
        if (!open) return;

        await slide;                                                   // hintayin matapos ang slide bago ang mabigat na refresh
        if (sender is FrameworkElement fe)
            fe.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(260)) { AutoReverse = true });   // pulso habang nagre-refresh
        await RefreshAsync(true);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => ShowSettings(clo1a: false);

    /// <summary>Iisang Settings window para sa BMWW at CLO1A.</summary>
    private async void ShowSettings(bool clo1a)
    {
        var dlg = new SettingsWindow(_settings, clo1a) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var r = dlg.Result;
        _settings.ServerPath = r.ServerPath;
        _settings.ShowGames = r.ShowGames;
        _settings.GamesPasswordSalt = r.GamesPasswordSalt;
        _settings.GamesPasswordHash = r.GamesPasswordHash;
        _settings.Focus = r.Focus;
        _settings.NoPopup = r.NoPopup;                  // NOPOPUP-01
        _settings.AlertSound = r.AlertSound;
        _settings.AlertVoice = r.AlertVoice;
        ApplyGamesButton();
        OnFocusSettingChanged();                        // FOCUS-01

        if (_settings.Save()) Toast("Settings saved.", ToastKind.Ok);
        else Toast("Could not save the settings. See the log.", ToastKind.Bad);

        UpdatePathText();
        var own = clo1a ? Clo1aReader.GetOwnServerPath() : "";
        if (own.Length > 0) NotifyShortcut(true, own);
        else NotifyShortcut(afterSetup: true);     // kakatapos lang mag-setup ng Server path -> shortcut sa Desktop
        await RefreshAsync(true);
        if (clo1a) await RefreshClo1aAsync(true);
    }

    private void AutoRefresh_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoRefresh = AutoRefreshBox.IsChecked == true;
        _settings.Save();
        Toast(_settings.AutoRefresh ? "Auto-refresh on." : "Auto-refresh off.", ToastKind.Info);
    }

    private void ResultsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = ResultsGrid.SelectedItem as ResultRow;
        ReadingsGrid.ItemsSource = row?.Readings;
        ReadingsTitle.Text = row == null ? "Readings" : $"Readings - {row.Machine} ({row.Kind})";
        ChartImage.Source = row?.Chart;
        ChartImage.Tag = row == null ? "Chart" : $"{row.Machine} - {row.Kind}";
        ChartNoteText.Text = row == null ? "" : row.Chart != null ? "" : (row.ChartNote.Length > 0 ? row.ChartNote : $"No {row.Kind} image from this machine yet.");
        // BK585 / AA436: actual chart (may data points) mula sa readings; ang larawan ay fallback lang kapag kulang ang data
        FrameworkElement? correl = null;
        try
        {
            if (row != null)
                correl = BMWW.CorrelChart.Build($"{row.Machine}  -  {row.Kind} Correl", row.Readings.Select(x => (x.Barcode, x.Actual, x.Master, x.Level)), row.RSquare, row.Slope, row.Intercept);
        }
        catch (Exception ex) { DashLog.Error("Correl chart", ex); }
        CorrelHost.Content = correl;
        CorrelHost.Visibility = correl != null ? Visibility.Visible : Visibility.Collapsed;
        ChartImage.Visibility = correl != null ? Visibility.Collapsed : Visibility.Visible;
        if (correl != null) ChartNoteText.Text = "";
    }

    private void LotFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) ApplyLotFilter();
    }

    // ---------- refresh ----------

    private bool _fillingRecipe;

    /// <summary>Sheet5 #182: punuin ang Recipe dropdown ng mga recipe na nakita sa Server (lahat ng machine); nananatili ang pinili.</summary>
    private void FillRecipePick(DashSnapshot snap)
    {
        var wanted = new List<string> { DashRecipe.All };       // All recipes ang una at ang default (wala nang Latest recipe)
        var found = snap.Machines.SelectMany(m => m.Recipes).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(r => r, StringComparer.OrdinalIgnoreCase).ToList();
        wanted.AddRange(found);
        if (DashRecipe.Chosen.Length > 0 && !wanted.Contains(DashRecipe.Chosen, StringComparer.OrdinalIgnoreCase)) wanted.Add(DashRecipe.Chosen);
        if (RecipePick.ItemsSource is List<string> old && old.SequenceEqual(wanted)) return;
        _fillingRecipe = true;
        try
        {
            RecipePick.ItemsSource = wanted;
            RecipePick.SelectedItem = wanted.FirstOrDefault(r => string.Equals(r, DashRecipe.Chosen, StringComparison.OrdinalIgnoreCase)) ?? DashRecipe.All;
        }
        finally { _fillingRecipe = false; }
    }

    private async void RecipePick_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _fillingRecipe) return;
        DashRecipe.Chosen = RecipePick.SelectedItem as string ?? DashRecipe.All;
        _settings.Recipe = DashRecipe.Chosen == DashRecipe.All ? "" : DashRecipe.Chosen;       // naka-save para sa susunod na bukas
        _settings.Save();
        if (!_loading) await RefreshAsync(true);       // kung may kasalukuyang load, ang susunod na refresh ang gagamit ng bagong recipe
    }

    private async Task RefreshAsync(bool manual)
    {
        if (_loading) return;

        var server = (_settings.ServerPath ?? "").Trim();
        _ = DashSaving.SyncAsync(server);
        _loading = true;
        if (manual) { RefreshBtn.IsEnabled = false; SetRefreshSpin(true); }
        try
        {
            // background thread: ang Server path
            var work = await Task.Run(() =>
            {
                // tumatakbo ang BMWW_server_reader.bat = lokal na kopya ng server ang binabasa (walang network sa window); kung hindi, direkta sa server
                var reader = ServerCache.Check(server);
                var readFrom = reader.UseCache ? ServerCache.CacheDir : null;
                var snap = server.Length == 0 ? new DashSnapshot() : _loader.Load(server, readFrom);
                bool shiftFound = false;
                var shifts = server.Length == 0 ? new ShiftTimesJson() : DashShift.Load(readFrom ?? server, out shiftFound);   // isinulat ng BMWW
                return (Snap: snap, Shifts: shifts, ShiftFound: shiftFound, Reader: reader);
            });

            LastRefreshText.Text = "Last refresh " + DateTime.Now.ToString("hh:mm:ss tt", Inv);
            _shiftTimes = work.Shifts;
            _handoverSnap = work.Snap;                 // para sa recommendation ng shift handover
            ApplyReader(work.Reader, server);
            ApplyServer(work.Snap, server, manual, work.Reader);
            FillRecipePick(work.Snap);
            _alerts.CheckMachines(work.Snap);             // S5: nakabase sa oras, kaya kada refresh kahit walang bagong file
            EndorsementHost.Update(work.Snap, work.Shifts, work.ShiftFound, server, manual);   // muling iginuguhit lang kapag may nabago o nagpalit ang shift

            if (manual)
            {
                if (server.Length == 0) Toast("Set the Server path in Settings.", ToastKind.Warn);
                else if (work.Snap.FromCache && work.Reader.Status is { Reachable: false })
                    Toast("Server not reachable. Showing the last data from the reader.", ToastKind.Warn);
                else Toast(work.Snap.Reachable ? "Refreshed." : "Server not reachable.",
                    work.Snap.Reachable ? ToastKind.Ok : ToastKind.Bad);
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Refresh", ex);
            SetConnection("Error", "BadBrush");
            if (manual) Toast("Could not refresh: " + ex.Message + "  (log: " + DashLog.FilePath + ")", ToastKind.Bad);
        }
        finally
        {
            _loading = false;
            RefreshBtn.IsEnabled = true;
            SetRefreshSpin(false);
        }
    }

    /// <summary>Umiikot ang ⟳ habang nagre-refresh (manual lang, para hindi laging gumagalaw kapag auto-refresh).</summary>
    private void SetRefreshSpin(bool on)
    {
        try
        {
            if (on)
                RefreshSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
            else
                RefreshSpin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        }
        catch (Exception ex) { DashLog.Error("Refresh spin", ex); }
    }

    // ---------- Server path (machines, Master / Calibration, lots) ----------

    /// <summary>S4-10: babala 2 araw bago ang cleanup ng pinakamalapit na machine (galing sa cleanup_next.json ng bawat machine).</summary>
    private void UpdateCleanupBanner(DashSnapshot snap)
    {
        try
        {
            var now = DateTime.Now;
            string? text = null;
            DateTime best = DateTime.MaxValue;
            foreach (var m in snap.Machines)
            {
                var c = m.CleanupNext;
                if (c == null || !c.Enabled || c.NextRun == null || c.NextRun.Value >= best) continue;
                var t = BMWW.CleanupBanner.TextFor(c.NextRun.Value, now, c.SavingDays, c.ServerDays, c.LotDays, m.Pc + " / " + m.Sender);
                if (t == null) continue;
                best = c.NextRun.Value;
                text = t;
            }
            _cleanupBanner.Update(text);
        }
        catch (Exception ex) { DashLog.Error("Cleanup banner", ex); }
    }

    private void ApplyServer(DashSnapshot snap, string server, bool manual, ServerReaderInfo? reader = null)
    {
        UpdateCleanupBanner(snap);
        if (server.Length == 0)
        {
            SetConnection("No server path", "BarMutedBrush");
            if (manual || _lastSignature != "" || _lastReachable)
            {
                _lastSignature = "";
                _lastReachable = false;
                Render(snap, "Set the Server path in Settings to start.");
            }
            return;
        }

        if (snap.FromCache && reader?.Status is { Reachable: false } st)
            // ang reader ang hindi makarating sa server; ang huling kopya ang ipinapakita (hindi nagla-lag ang window)
            SetConnection("Server not reachable - last data " + (st.LastOkAt?.ToString("hh:mm:ss tt", Inv) ?? "-"), "BadBrush");
        else
            SetConnection(snap.Reachable ? "Server connected" : "Server not reachable", snap.Reachable ? "OkBrush" : "BadBrush");

        bool changed = manual || snap.Signature != _lastSignature || snap.Reachable != _lastReachable;
        if (!changed)
        {
            // walang bagong file: pero ang "UPDATING" ng ONGOING na lot ay mawawala kapag matagal nang walang pagbabago
            bool flipped = false;
            foreach (var l in _allLots) flipped |= l.RefreshUpdating();
            if (flipped) ApplyLotFilter();
            HandleOngoing(snap);      // S6-01 / S6-02: ang NEEDS USER INTERACTION at DONE na banner ay nawawala / nagbabago kahit walang bagong file
            return;
        }

        bool hadData = _lastSignature != "" && _lastReachable;
        var slowSig = string.Join("\n", snap.Machines.Select(m => m.SlowSignature));
        bool light = !manual && hadData && snap.Reachable && slowSig == _lastSlowSignature;      // status / ongoing / lot lang ang nagbago
        _lastSignature = snap.Signature;
        _lastSlowSignature = slowSig;
        _lastReachable = snap.Reachable;
        if (!manual && hadData && snap.Reachable)
        {
            Toast("Data updated.", ToastKind.Info);      // indication na may bagong data
            ShowUpdatedBadge();                          // nananatili ng ilang segundo sa header
        }
        try
        {
            Render(snap, snap.Reachable
                ? "No machines found in the sender folder."
                : "Cannot find the sender folder in the Server path:\n" + snap.Root, light);
        }
        finally
        {
            HandleOngoing(snap);      // kahit may error sa pag-render, naa-update pa rin ang ONGOING banner
        }
    }

    // ---------- BMWW_server_reader.bat (indication kung tumatakbo ang reader) ----------

    private string _readerSig = "";

    /// <summary>Berde = tumatakbo ang reader; pula = hindi tumatakbo / hindi naka-install (direkta sa server ang basa, puwedeng mag-lag).</summary>
    private void ApplyReader(ServerReaderInfo reader, string server)
    {
        // S4-25: sinasabi ng reader (status.json GamesLock) kung may games_password.lock sa server; wala = LOCKED ang Games
        GamesBtn.ToolTip = reader.State == ServerReaderState.Running && reader.Status?.GamesLock == "NOT_SET"
            ? "Games is LOCKED: no Games password has been set (BMWW > Settings > Dashboard Games password)."
            : null;
        if (reader.Signature == _readerSig) return;
        bool first = _readerSig == "";
        _readerSig = reader.Signature;

        string text, brush, tip;
        var last = reader.Status?.LastOkAt?.ToString("hh:mm:ss tt", Inv) ?? "-";
        switch (reader.State)
        {
            case ServerReaderState.Running when reader.UseCache && reader.Status is { Reachable: false }:
                text = "Reader running - server not reachable"; brush = "WarnBrush";
                tip = $"The reader cannot reach the Server path now. The Dashboard shows the last data (copied {last}).\n{reader.Status?.Error}\nClick to open the reader BAT.";
                break;
            case ServerReaderState.Running when reader.UseCache:
                text = "Reader running"; brush = "OkBrush";
                tip = $"BMWW_server_reader.bat is running. The Dashboard reads its local copy of the server (last full copy {last}).\nClick to open the reader BAT.";
                break;
            case ServerReaderState.Running:
                text = "Reader running - waiting for the first copy"; brush = "WarnBrush";
                tip = "The reader is running but has not copied the Server path yet (or its Server path is different). The Dashboard reads the server directly until then.\n" + reader.Status?.Error;
                break;
            case ServerReaderState.NotRunning:
                text = "Reader NOT running"; brush = "BadBrush";
                tip = "BMWW_server_reader.bat is installed but not running, so the Dashboard reads the server directly and may lag or show errors.\nClick, then choose [3] Start in the BAT menu.";
                break;
            default:
                text = "Reader not installed"; brush = "BadBrush";
                tip = "BMWW_server_reader.bat is not installed, so the Dashboard reads the server directly and may lag or show errors.\nClick, then choose [1] Install in the BAT menu.";
                break;
        }
        ReaderText.Text = text;
        ReaderPill.Background = Palette.Get(brush);
        ReaderPill.ToolTip = tip;

        if (reader.State != ServerReaderState.Running && server.Length > 0)
            Toast(first ? "The server reader is not running. The Dashboard reads the server directly and may lag. Click the red Reader button."
                        : "The server reader stopped. The Dashboard now reads the server directly and may lag.", ToastKind.Bad);
    }

    private void ReaderPill_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenReaderBat();

    /// <summary>Buksan ang menu ng BMWW_server_reader.bat (Install / Uninstall / Start / Stop / Status / Watch live).</summary>
    private void OpenReaderBat()
    {
        var bat = ServerCache.ReaderBat;
        try
        {
            if (!File.Exists(bat))
            {
                Toast("BMWW_server_reader.bat was not found next to the Dashboard: " + bat, ToastKind.Bad);
                return;
            }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open reader bat", ex);
            Toast("Cannot open the reader BAT: " + ex.Message, ToastKind.Bad);
        }
    }

    // ---------- ongoing measurement (indication lang; hindi nila nila-lock ang Dashboard dahil lahat ng machine ang mino-monitor) ----------

    private string _ongoingKey = "";
    private HashSet<string> _ongoingSet = new();

    private Dictionary<string, bool> _needsSet = new();                       // S6-01: Name:Kind -> kasalukuyang naghihintay ng user
    private readonly DispatcherTimer _doneTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _doneTimerHooked;

    private readonly RepeatSound _doneSound = new();

    // Machine na may tumatakbong measurement -> klase nito (para sa tunog + boses kapag natapos)
    private readonly Dictionary<string, string> _voiceRunning = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tapos = sariwa pa ang heartbeat ng BMWW pero wala nang ongoing. Ang stale / naputol na heartbeat ay hindi "tapos".</summary>
    private void AnnounceFinished(DashSnapshot snap)
    {
        foreach (var m in snap.Machines)
        {
            var kind = m.OngoingKind;
            if (kind.Length > 0)
            {
                if (kind != "Measurement" || !_voiceRunning.ContainsKey(m.Name)) _voiceRunning[m.Name] = kind;
            }
            else if (m.Ongoing != null && (DateTime.Now - m.Ongoing.UpdatedAt).TotalSeconds < 60 && _voiceRunning.Remove(m.Name, out var done))
            {
                BMWW.VoiceAnnouncer.SoundOn = _settings.AlertSound;
                BMWW.VoiceAnnouncer.VoiceOn = _settings.AlertVoice;
                var what = done == "Master or Calibration" || done == "Measurement" ? "Measurement" : done + " measurement";
                var text = what + " is done on " + m.Sender + ".";
                _doneSound.Start(() => BMWW.VoiceAnnouncer.Say(System.Media.SystemSounds.Asterisk, text));
            }
        }
    }

    private void HandleOngoing(DashSnapshot snap)
    {
        // S6-01: kasama ang machine na may bukas na Alarm window (kailangan ng user) kahit anong klase ng measurement
        var current = snap.Machines.Where(m => m.OngoingKind.Length > 0 || m.NeedsUser)
            .Select(m => (Name: m.Name, Kind: m.OngoingKind.Length > 0 ? m.OngoingKind : "Measurement", Needs: m.NeedsUser, Window: m.NeedsUserWindow, Detail: m.MeasuringDetail)).ToList();
        var key = string.Join("|", current.Select(c => c.Name + ":" + c.Kind + (c.Needs ? "!" + c.Window : "") + "#" + c.Detail).OrderBy(x => x));
        if (key == _ongoingKey) return;
        _ongoingKey = key;
        AnnounceFinished(snap);

        var now = current.Select(c => c.Name + ":" + c.Kind).ToHashSet();
        var started = current.Where(c => !_ongoingSet.Contains(c.Name + ":" + c.Kind)).ToList();
        // S6-02: tapos na ang Master / Calibration / Master Unit (nawala sa listahan ng ongoing)
        var finished = _ongoingSet.Where(k => !now.Contains(k) && !k.EndsWith(":Lot") && !k.EndsWith(":Measurement")).OrderBy(x => x).ToList();
        _ongoingSet = now;
        var newlyNeeding = current.Where(c => c.Needs && !(_needsSet.TryGetValue(c.Name + ":" + c.Kind, out var was) && was)).ToList();
        _needsSet = current.ToDictionary(c => c.Name + ":" + c.Kind, c => c.Needs);

        foreach (var f in finished)
        {
            var i = f.LastIndexOf(':');
            Toast($"{f.Substring(0, i)}: {f.Substring(i + 1)} measurement is DONE.", ToastKind.Ok);
        }
        foreach (var c in newlyNeeding)
            Toast($"{c.Name}: needs user interaction" + (c.Window.Length > 0 ? " - " + c.Window : "") + ".", ToastKind.Warn);

        if (current.Count == 0)
        {
            TaskbarItemInfo = null;                          // tapos na ang measurement: bumabalik sa normal ang taskbar icon
            if (finished.Count > 0)
            {
                // indication na tapos na: berdeng dialog na nawawala pagkalipas ng 30 segundo
                var done = new StackPanel();
                done.Children.Add(new TextBlock { Text = "\u2714  MEASUREMENT DONE", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
                foreach (var f in finished)
                {
                    var i = f.LastIndexOf(':');
                    done.Children.Add(new TextBlock { Text = f.Substring(0, i) + "  -  " + f.Substring(i + 1), Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) });
                }
                OngoingHost.Child = new Border
                {
                    Background = Palette.Get("OkBrush"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 10, 18, 12),
                    Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                    Child = done,
                };
                OngoingHost.Visibility = Visibility.Visible;
                if (!_doneTimerHooked)
                {
                    _doneTimerHooked = true;
                    _doneTimer.Tick += (_, _) =>
                    {
                        _doneTimer.Stop();
                        if (_ongoingKey.Length == 0) { OngoingHost.Visibility = Visibility.Collapsed; OngoingHost.Child = null; }
                    };
                }
                _doneTimer.Stop(); _doneTimer.Start();
            }
            else { OngoingHost.Visibility = Visibility.Collapsed; OngoingHost.Child = null; }
            return;
        }
        _doneTimer.Stop();

        // dialog (walang X): nananatili hangga't may ongoing; nawawala kapag tapos na
        var card = new StackPanel();
        card.Children.Add(new TextBlock { Text = "\u25CF  ONGOING MEASUREMENT", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        foreach (var c in current)
        {
            card.Children.Add(new TextBlock { Text = c.Name + "  -  " + c.Kind + (c.Detail.Length > 0 ? "  -  " + c.Detail : ""), Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) });      // S6-08
            if (c.Needs)
                card.Children.Add(new Border
                {
                    Background = Palette.Get("WarnBrush"), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 2, 0, 0),
                    Child = new TextBlock { Text = "\u26A0  NEEDS USER INTERACTION" + (c.Window.Length > 0 ? "  -  " + c.Window : ""), Foreground = Brushes.Black, FontWeight = FontWeights.SemiBold },
                });
        }
        bool anyNeeds = current.Any(c => c.Needs);
        OngoingHost.Child = new Border
        {
            Background = Palette.Get("BadBrush"), CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 10, 18, 12),
            Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Child = card,
        };
        Panel.SetZIndex(OngoingHost, 100);
        OngoingHost.Visibility = Visibility.Visible;

        // taskbar icon nagiging pula habang may ongoing; dilaw (paused) kapag kailangan ang user
        TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo
        {
            ProgressState = anyNeeds ? System.Windows.Shell.TaskbarItemProgressState.Paused : System.Windows.Shell.TaskbarItemProgressState.Error, ProgressValue = 1.0,
        };

        // ituon sa tab na may bagong ongoing / na naghihintay ng user
        // FOCUS-01: naka-focus sa CLO1A = hindi na lumilipat ng tab sa BMWW; lumilipat sa CLO1A (ApplyFocusAsync)
        if (started.Count > 0 || newlyNeeding.Count > 0)
        {
            if (_settings.Focus != "CLO1A") FocusTabFor((started.Count > 0 ? started : newlyNeeding)[0].Kind);
            _ = ApplyFocusAsync();
        }
    }

    private void FocusTabFor(string kind)
    {
        if (kind == "Lot")
        {
            // may ongoing lot measurement: Lot tracking > Rowbar (board: ang ongoing ay nasa ONGOING column)
            MainTabs.SelectedIndex = 1; SyncNav("1");
            try
            {
                LotSubTabs.SelectedIndex = 0;
                if (RowbarBoardScroll.Visibility != Visibility.Visible) RowbarViewToggle_Click(this, new RoutedEventArgs());
                if (!_settings.NoPopup)                         // NOPOPUP-01: naka-minimize = mananatiling naka-minimize, walang agaw ng focus
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                }
            }
            catch (Exception ex) { DashLog.Error("Focus Lot tracking", ex); }
            return;
        }
        // improvement_3 #14: Master / Calibration ay nasa ABOUT MACHINE/S na (Tag 5); Master Unit = Dashboard (Tag 0)
        bool about = kind == "Master" || kind == "Calibration" || kind == "Master or Calibration";
        MainTabs.SelectedIndex = about ? 4 : 0; SyncNav(about ? "4" : "0");
        if (about) AboutMachineTabs.SelectedIndex = 0;
    }

    /// <summary>I-check ang sidebar item na tugma sa tab (para sumunod ang highlight).</summary>
    private void SyncNav(string tag)
    {
        foreach (var rb in FindVisual<RadioButton>(this))
            if (rb.GroupName == "Nav" && rb.Tag as string == tag) { rb.IsChecked = true; break; }
    }

    private static IEnumerable<T> FindVisual<T>(DependencyObject root) where T : DependencyObject
    {
        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (c is T t) yield return t;
            foreach (var d in FindVisual<T>(c)) yield return d;
        }
    }

    /// <summary>light = true: ang machine cards, Machines table at lot lang ang ina-update (mabilis); hindi ginagalaw ang Master / Calibration at trend (napapanatili ang scroll at napili).</summary>
    private void Render(DashSnapshot snap, string emptyMessage, bool light = false)
    {
        var machines = new List<MachineRow>();
        var results = new List<ResultRow>();
        var lots = new List<LotRowVm>();
        int issues = 0;

        foreach (var m in snap.Machines)
        {
            machines.Add(MachineRow.From(m));

            var shown = m.AllResults.Count > 0 ? m.AllResults.ToArray() : new[] { m.Master, m.Calibration };     // All recipes = lahat ng nasukat
            var perRecipe = DashEndorsement.LatestPerRecipe(m);
            foreach (var r in light ? Array.Empty<DashResult?>() : shown)
            {
                if (r == null) continue;
                var row = ResultRow.From(m, r);
                bool newest = r.FilePath == m.Master?.FilePath || r.FilePath == m.Calibration?.FilePath;
                if (newest) AttachChart(row, m, r.Kind == "Master" ? ImgKeys.MasterChart : ImgKeys.CalibrationChart);      // ang png ay sa pinakabago lang
                else if (perRecipe.Contains(r) && (row.Chart = DashEndorsement.ChartOf(r)) != null) row.ChartNote = "";
                else row.ChartNote = "Chart is shown for the latest file of each recipe only.";
                results.Add(row);
                if ((perRecipe.Count > 0 ? perRecipe.Contains(r) : newest) && (row.Status == "FAIL" || row.Status == "WARNING")) issues++;      // KPI: pinakabago ng bawat recipe
            }

            if (m.Lots != null)
                foreach (var l in m.Lots.Rows) lots.Add(LotRowVm.From(m, l));
        }
        lots = lots.OrderByDescending(l => l.StartTime).ToList();
        LotRowVm.ApplyMeasNo(lots);
        LotTiming.Apply(lots);                                        // S5: karaniwang oras ng pagsukat; OVER TIME kapag lumampas
        _allLots = lots;
        DesktopLotCopy.Update(lots, _settings.DesktopLotCopy && !ViewerMode.BmwwViewer);        // DC-01: kopya ng lahat ng measured lot sa Desktop (kusang gawa / update, background); VW-02: patay sa viewer PC
        _alerts.CheckLots(lots, snap.Reachable);                      // S5: bagong AVERAGE labas sa UCL / LCL; TAG na pinalitan ng iba
        _tagsSig = TagsPage.Render(TagsHost, _allLots, _tagsSig);      // S4-22: Tags page (nagre-render lang kapag may nagbago)
        TargetingPage.Update(_allLots);                               // S4-28: Targeting: LOTS column / lot ng wafer (konektado sa Lot tracking)

        // Trend tab: latest trend + master trend ng bawat machine (i-decode dito sa UI thread)
        // S4-11: ang native chart ay binubuo lang kapag nagbago ang mga file ng trend (hindi nare-reset ang scroll / zoom / animation kada refresh)
        var trendSig = string.Join("|", snap.Machines.Select(x => x.Pc + "/" + x.Sender + "/" + x.SlowSignature));
        bool rebuildTrend = !light && trendSig != _trendSig;
        var imageCards = new List<MachineImagesVm>();
        foreach (var m in rebuildTrend ? snap.Machines : new List<DashMachine>())
        {
            var vm = new MachineImagesVm { Title = m.Name };
            vm.TrendFolder = TrendFolderOf(m, "trend");
            vm.MasterTrendFolder = TrendFolderOf(m, "master_trend");
            FillImage(vm.LatestTrend, m, ImgKeys.LatestTrend);
            FillImage(vm.MasterTrend, m, ImgKeys.MasterTrend);
            vm.TrendMetrics = DashEndorsement.Metrics(m, ImgKeys.TrendMetricPrefix, _ => true);
            vm.MasterTrendMetrics = DashEndorsement.Metrics(m, ImgKeys.MasterTrendMetricPrefix, _ => true);
            var tNew = m.Images.Where(i => i.Caption.StartsWith(ImgKeys.TrendMetricPrefix)).Select(i => i.Time).Max();
            var mNew = m.Images.Where(i => i.Caption.StartsWith(ImgKeys.MasterTrendMetricPrefix)).Select(i => i.Time).Max();
            if (vm.HasTrendMetrics) vm.TrendMetricsCaption = "One chart per parameter  -  latest run" + (tNew.HasValue ? ", updated " + tNew.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) : "");
            if (vm.HasMasterTrendMetrics) vm.MasterTrendMetricsCaption = "One chart per parameter  -  all Data source 1" + (mNew.HasValue ? ", updated " + mNew.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) : "");

            // S4-11: native chart (animated, zoom) kapag may xlsx na; kung wala pa, ang png ang ipinapakita gaya ng dati
            try
            {
                var senderName = string.IsNullOrWhiteSpace(m.Sender) ? "" : m.Sender.Trim() + "  -  ";
                if (m.LatestTrendSeries is { Points.Count: > 0 } latest)
                {
                    vm.TrendNative = DashTrendChart.BuildAll(latest,
                        (m.LatestTrendFromMaster ? "Real data points from master_trend.xlsx (trend_latest.xlsx is not on the Server yet), updated " : "One chart per parameter  -  latest run, updated ") + latest.Updated.ToString("yyyy-MM-dd hh:mm:ss tt", Inv), senderName);
                    vm.TrendMetrics = new();
                    vm.LatestTrend = new ImageItemVm { Caption = ImgKeys.LatestTrend };
                }
                if (m.MasterTrendSeries is { Points.Count: > 0 } master)
                {
                    var shown = master.TotalPoints > master.Points.Count ? $"latest {master.Points.Count} of {master.TotalPoints} points, " : "";
                    vm.MasterTrendNative = DashTrendChart.BuildAll(master,
                        "One chart per parameter  -  all Data source 1 (" + shown + "updated " + master.Updated.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) + ")", "Master trend  -  ");
                    vm.MasterTrendMetrics = new();
                    vm.MasterTrend = new ImageItemVm { Caption = ImgKeys.MasterTrend };
                }
                // Walang picture: kung walang data, ang dahilan lang ang ipinapakita
                if (vm.TrendNative == null)
                {
                    vm.TrendMetrics = new(); vm.TrendMetricsCaption = ""; vm.LatestTrend.Source = null; vm.LatestTrend.Note = m.LatestTrendNote;
                }
                if (vm.MasterTrendNative == null)
                {
                    vm.MasterTrendMetrics = new(); vm.MasterTrendMetricsCaption = ""; vm.MasterTrend.Source = null; vm.MasterTrend.Note = m.MasterTrendNote;
                }
            }
            catch (Exception ex) { DashLog.Error("Native trend chart " + m.Name, ex); }
            imageCards.Add(vm);
        }
        if (rebuildTrend) { ImagesList.ItemsSource = imageCards; _trendSig = trendSig; }

        // KPI
        KpiMachines.Text = machines.Count.ToString(Inv);
        KpiOperational.Text = machines.Count(x => x.State == "OPERATIONAL").ToString(Inv);
        KpiUnderMaint.Text = machines.Count(x => x.State == "UNDER-MAINT").ToString(Inv);
        if (!light) KpiIssues.Text = issues.ToString(Inv);
        KpiLots.Text = lots.Count(l => l.Status == "ONGOING").ToString(Inv);

        // Machine cards (sa taas): panatilihin ang scroll position kapag nag-refresh
        var cardOffset = MachineCardsScroll.VerticalOffset;
        MachineCards.ItemsSource = snap.Machines.Select(MachineCardVm.From).ToList();
        MachineCardsScroll.ScrollToVerticalOffset(cardOffset);

        // tables
        MachinesGrid.ItemsSource = machines;

        if (!light)
        {
            var selectedKey = (ResultsGrid.SelectedItem as ResultRow)?.Key;
            ResultsGrid.ItemsSource = results;
            ResultsGrid.SelectedItem = results.FirstOrDefault(r => r.Key == selectedKey) ?? results.FirstOrDefault();
        }

        ApplyLotFilter();
        try { _machineStrip.Render(MachineRowbarHost, _allLots, _shiftTimes, ShowRowbarDetail); }
        catch (Exception ex) { DashLog.Error("Machine rowbar strip", ex); }       // hindi dapat masira ang Machines dahil dito

        EmptyText.Text = emptyMessage;
        EmptyText.Visibility = machines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Pindot sa chart ng Trend tab: bubukas na malaki (parehong dialog ng Endorsement)
    private void Chart_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is not Image { Source: { } source } img) return;
        try { BMWW.EndorsementPage.ShowChartDialog(this, img.Tag as string ?? "Chart", source); }
        catch (Exception ex)
        {
            DashLog.Error("Trend chart enlarge", ex);
            MessageBox.Show(this, $"Cannot open the chart:\n{ex.Message}", "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    // May sariling scroll ang listahan ng chart; kapag nasa dulo na, ipasa ang gulong sa labas (kapareho ng Endorsement)
    // trend\\trend at trend\\master_trend sa server; kung wala pa ang subfolder, ang trend\\ mismo
    private static string TrendFolderOf(DashMachine m, string sub)
    {
        if (string.IsNullOrWhiteSpace(m.SenderDir)) return "";
        var dir = System.IO.Path.Combine(m.SenderDir, "trend", sub);
        return System.IO.Directory.Exists(dir) ? dir : System.IO.Path.Combine(m.SenderDir, "trend");
    }

    private void OpenTrendFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = (sender as Button)?.Tag as string ?? "";
        if (dir.Length == 0 || !System.IO.Directory.Exists(dir)) { Toast("The folder was not found on the server.", ToastKind.Warn); return; }
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true }); }
        catch (Exception ex) { DashLog.Error("Open trend folder", ex); Toast("Could not open the folder.", ToastKind.Bad); }
    }

    // master trend: ang mouse wheel ay gumagalaw pa-gilid; kapag dulo na, ang buong page ang gagalaw
    private void HScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || sv.ScrollableWidth <= 0) return;
        bool left = e.Delta > 0;
        if (left ? sv.HorizontalOffset <= 0 : sv.HorizontalOffset >= sv.ScrollableWidth) return;
        sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void Scroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || e.Handled) return;
        bool up = e.Delta > 0;
        bool canMove = up ? sv.VerticalOffset > 0 : sv.VerticalOffset < sv.ScrollableHeight;
        if (sv.ScrollableHeight > 0 && canMove) return;
        e.Handled = true;
        System.Windows.DependencyObject? parent = System.Windows.Media.VisualTreeHelper.GetParent(sv);
        while (parent != null && parent is not ScrollViewer) parent = System.Windows.Media.VisualTreeHelper.GetParent(parent);
        (parent as ScrollViewer)?.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }

    private static void FillImage(ImageItemVm item, DashMachine m, string caption)
    {
        var img = m.Images.FirstOrDefault(i => i.Caption == caption);
        if (img == null) { item.Note = "Not available yet."; return; }
        if (img.Data == null) { item.Note = $"Cannot be loaded ({img.Error}): {img.Path}"; return; }
        item.Source = DashImageLoader.Decode(img.Data, out var decodeError);
        if (item.Source == null) item.Note = $"Cannot be loaded ({decodeError}): {img.Path}";
    }

    private static void AttachChart(ResultRow row, DashMachine m, string caption)
    {
        var tmp = new ImageItemVm();
        FillImage(tmp, m, caption);
        row.Chart = tmp.Source;
        row.ChartNote = tmp.Note == "Not available yet." ? "" : tmp.Note;
    }

    /// <summary>VIEW sa Lot tracking: buksan ang larawang inattach ng user (nasa Server path). Binabasa sa background; Esc = isara.</summary>
    private async void LotImage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path } || path.Length == 0) return;

        var img = await Task.Run(() => DashImageLoader.Read("Lot image", path));
        System.Windows.Media.ImageSource? src = null;
        string error = img.Error;
        if (img.Data != null)
        {
            src = DashImageLoader.Decode(img.Data, out var decodeError);
            if (src == null) error = decodeError;
        }

        UIElement content = src != null
            ? new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Image { Source = src, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(12) },
            }
            : new TextBlock
            {
                Text = $"Cannot open the image.\n{error}\n{path}",
                Foreground = Palette.Get("BadBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20),
            };

        var win = new Window
        {
            Title = "Lot image  -  " + System.IO.Path.GetFileName(path),
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 900, Height = 650,
            Background = Palette.Get("CanvasBrush"), Foreground = Palette.Get("InkBrush"),
            Content = content,
        };
        win.KeyDown += (_, k) => { if (k.Key == System.Windows.Input.Key.Escape) win.Close(); };
        win.Show();
    }

    private void LotSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready) ApplyLotFilter();
    }

    private void ApplyLotFilter()
    {
        // Tag filter: ire-rebuild lang ang listahan kapag may bagong tag (hindi nawawala ang pinili)
        const string AllTags = "All tags";
        var tags = new List<string> { AllTags };
        tags.AddRange(_allLots.Select(l => l.Tag).Where(t => t.Length > 0).Distinct().OrderBy(t => t));
        var current = LotTagFilter.SelectedItem as string ?? AllTags;
        if (!(LotTagFilter.ItemsSource is List<string> old && old.SequenceEqual(tags)))
        {
            LotTagFilter.SelectionChanged -= LotFilter_SelectionChanged;
            LotTagFilter.ItemsSource = tags;
            LotTagFilter.SelectedItem = tags.Contains(current) ? current : AllTags;
            LotTagFilter.SelectionChanged += LotFilter_SelectionChanged;
            current = LotTagFilter.SelectedItem as string ?? AllTags;
        }

        // Machine filter: hiwalay ang lot tracking ng bawat machine (ire-rebuild lang kapag may bagong machine)
        const string AllMachines = "All machines";
        var machines = new List<string> { AllMachines };
        machines.AddRange(_allLots.Select(l => l.Machine).Where(t => t.Length > 0).Distinct().OrderBy(t => t));
        var curMachine = LotMachineFilter.SelectedItem as string ?? AllMachines;
        if (!(LotMachineFilter.ItemsSource is List<string> oldM && oldM.SequenceEqual(machines)))
        {
            LotMachineFilter.SelectionChanged -= LotFilter_SelectionChanged;
            LotMachineFilter.ItemsSource = machines;
            LotMachineFilter.SelectedItem = machines.Contains(curMachine) ? curMachine : AllMachines;
            LotMachineFilter.SelectionChanged += LotFilter_SelectionChanged;
            curMachine = LotMachineFilter.SelectedItem as string ?? AllMachines;
        }

        // Recipe filter (Sheet5 #182): PROJECT NAME ng lot; ire-rebuild lang kapag may bagong recipe
        const string AllRecipes = "All recipes";
        var recipes = new List<string> { AllRecipes };
        recipes.AddRange(_allLots.Select(l => l.ProjectName).Where(t => !string.IsNullOrEmpty(t)).Distinct().OrderBy(t => t));
        var curRecipe = LotRecipeFilter.SelectedItem as string ?? AllRecipes;
        if (!(LotRecipeFilter.ItemsSource is List<string> oldR && oldR.SequenceEqual(recipes)))
        {
            LotRecipeFilter.SelectionChanged -= LotFilter_SelectionChanged;
            LotRecipeFilter.ItemsSource = recipes;
            LotRecipeFilter.SelectedItem = recipes.Contains(curRecipe) ? curRecipe : AllRecipes;
            LotRecipeFilter.SelectionChanged += LotFilter_SelectionChanged;
            curRecipe = LotRecipeFilter.SelectedItem as string ?? AllRecipes;
        }

        var filter = LotFilter.SelectedItem as string ?? "All";
        var search = LotSearchBox.Text.Trim();
        IEnumerable<LotRowVm> q = _allLots;
        if (curMachine != AllMachines) q = q.Where(l => l.Machine == curMachine);
        if (curRecipe != AllRecipes) q = q.Where(l => l.ProjectName == curRecipe);
        if (filter != "All") q = q.Where(l => l.Status == filter);
        if (current != AllTags) q = q.Where(l => l.Tag == current);
        if (search.Length > 0)
            q = q.Where(l => l.Wafer.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || l.RawBarcode.Contains(search, StringComparison.OrdinalIgnoreCase));
        var shown = q.ToList();
        LotRowVm.ApplyMerge(shown);          // DATE / WAFER / BARCODE / OPERATOR: naka-merge sa unang row ng magkakasunod na pareho
        // napapanatili ang napiling rows habang nagre-refresh (para magamit ang Add to group / Remove)
        // Search wafer: "Can only change SelectedItems collection in multiple selection modes" ang error kapag ginalaw ang
        // SelectedItems habang nagbabago ang laman ng grid. Lahat ng galaw sa selection ay nasa try; kapag pumalpak, walang piniling row lang.
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var x in LotsGrid.SelectedItems.OfType<LotRowVm>()) selected.Add(x.Key); }
        catch (Exception ex) { DashLog.Error("Read selection", ex); }
        LotsGrid.ItemsSource = shown;
        if (selected.Count > 0)
        {
            try
            {
                if (LotsGrid.SelectionMode == DataGridSelectionMode.Extended)
                    foreach (var r in shown.Where(r => selected.Contains(r.Key))) LotsGrid.SelectedItems.Add(r);
            }
            catch (Exception ex)
            {
                DashLog.Error("Restore selection", ex);      // hindi dapat masira ang refresh dahil sa selection
                try { LotsGrid.UnselectAll(); } catch { /* wala nang magagawa */ }
            }
        }
        LotCountText.Text = $"{shown.Count} of {_allLots.Count} lots  -  updated {DateTime.Now:HH:mm:ss}";

        _shownLots = shown;
        try { _rowbarBoard.Render(RowbarBoardHost, shown, _allLots.ToList(), _shiftTimes, ShowRowbarDetail); }
        catch (Exception ex) { DashLog.Error("Rowbar board", ex); }        // hindi dapat masira ang Lot tracking dahil dito
        try { _overview.Render(LotOverviewHost, shown, PickLot); }
        catch (Exception ex) { DashLog.Error("Lot overview", ex); }       // hindi dapat masira ang Lot tracking dahil dito
        RenderGroups(false);
    }

    /// <summary>NEEDS ATTENTION: piliin ang row sa ALL MEASURE ROWBAR at i-scroll ito sa view.</summary>
    private void PickLot(LotRowVm r)
    {
        try { LotSubTabs.SelectedIndex = 0; LotsGrid.UpdateLayout(); LotsGrid.SelectedItem = r; LotsGrid.ScrollIntoView(r); LotsGrid.BringIntoView(); ShowRowbarDetail(r); }   // balik sa Rowbar sub-tab + dialog ng detalye
        catch (Exception ex) { DashLog.Error("Pick lot", ex); }
    }

    private readonly RowbarBoardView _rowbarBoard = new();
    private readonly MachineRowbarStripView _machineStrip = new();
    private RowbarDetailWindow? _rowbarDetail;

    /// <summary>Rowbar board: buksan ang dialog na may lahat ng detalye ng napiling rowbar (isang dialog lang ang bukas).</summary>
    private void ShowRowbarDetail(LotRowVm r)
    {
        try
        {
            _rowbarDetail?.Close();
            var w = new RowbarDetailWindow(r, path => LotImage_Click(new Button { Tag = path }, new RoutedEventArgs())) { Owner = this };
            w.Closed += (_, _) => { if (ReferenceEquals(_rowbarDetail, w)) _rowbarDetail = null; };
            _rowbarDetail = w;
            w.Show();
        }
        catch (Exception ex) { DashLog.Error("Rowbar detail", ex); }
    }

    private void RowbarViewToggle_Click(object sender, RoutedEventArgs e)
    {
        bool toTable = RowbarBoardScroll.Visibility == Visibility.Visible;
        RowbarBoardScroll.Visibility = toTable ? Visibility.Collapsed : Visibility.Visible;
        RowbarTableCard.Visibility = toTable ? Visibility.Visible : Visibility.Collapsed;
        RowbarViewToggle.Content = toTable ? "BOARD VIEW" : "TABLE VIEW";
    }

    // ---------- mga table ng group (Sheet 3, BA682) ----------

    private void RenderGroups(bool force)
    {
        try
        {
            // huwag muling iguhit kung walang nagbago (mabigat kapag marami ang group)
            var sig = string.Join("|", _shownLots.Select(r => r.Key + r.Status + r.StatusText + r.End + r.Tag + r.Note + r.Operator + r.RawBarcode + r.BarType + r.AlarmText))      // S6-04: kasama ang ALARM para gumalaw ang column
                    // AVERAGE: minsan nahuhuli itong isulat ng machine kaysa sa DONE; kung wala ito rito, hindi naiguguhit ulit ang average at chart.
                    // _allLots (hindi lang _shownLots) dahil ang PREVIOUS ng wafer ay puwedeng galing sa row na naka-filter.
                    + "#" + string.Join("|", _allLots.Select(r => r.Key + r.Average));
            if (!force && sig == _groupsSig) { UpdateGroupChip(); return; }
            // Hindi muna ire-render habang may ine-edit ang user sa Per shift (TextBox / dropdown na bukas / kamakailang kilos);
            // hindi inaayos ang _groupsSig kaya ire-render ito sa susunod na refresh na tapos na ang user.
            if (!force && UserBusyInShift()) return;
            _groupsSig = sig;
            // combined: ang mga group table ay nasa loob na ng bawat shift card (Per shift + Groups)
            try { _shiftView.Render(LotShiftHost, _allLots, _shownLots, _shiftTimes, _groupsView, this, () => RenderGroups(true)); }
            catch (Exception ex) { DashLog.Error("Shift and group tables", ex); }
            UpdateGroupChip();
        }
        catch (Exception ex) { DashLog.Error("Group tables", ex); }       // hindi dapat masira ang Lot tracking dahil dito
    }

    private bool UserBusyInShift()
    {
        try
        {
            if (!LotShiftHost.IsVisible) return false;
            if ((DateTime.UtcNow - _lastShiftInput).TotalSeconds < ShiftIdleSeconds) return true;
            if (Keyboard.FocusedElement is DependencyObject f && IsInside(f, LotShiftHost)
                && (f is System.Windows.Controls.Primitives.TextBoxBase || f is ComboBox || f is ComboBoxItem)) return true;
            foreach (var cb in FindVisual<ComboBox>(LotShiftHost))
                if (cb.IsDropDownOpen) return true;
        }
        catch { /* kapag nagkaproblema sa pag-check, mag-render na lang */ }
        return false;
    }

    private static bool IsInside(DependencyObject d, DependencyObject root)
    {
        for (var cur = d; cur != null; cur = (cur is Visual or System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (ReferenceEquals(cur, root)) return true;
        return false;
    }

    private void UpdateGroupChip()
    {
        int n = _groupsView.NewCount;
        NewGroupChip.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (n > 0) NewGroupChip.Content = n == 1 ? "1 new group \u2193" : n + " new groups \u2193";
    }

    private void NewGroupChip_Click(object sender, RoutedEventArgs e) => _groupsView.ScrollToNew();

    // ---------- manual na group (Create / Add / Remove) ----------

    private List<string> GroupChoices()
    {
        var list = GroupOverrideStore.ReadTitles(_settings.ServerPath);
        foreach (var g in _allLots.Where(l => l.GroupManual).Select(l => l.Group).Distinct())
            if (!list.Contains(g, StringComparer.OrdinalIgnoreCase)) list.Add(g);
        return list.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void LotGroupPick_DropDownOpened(object? sender, EventArgs e)
    {
        var current = LotGroupPick.SelectedItem as string;
        LotGroupPick.ItemsSource = GroupChoices();
        if (current != null) LotGroupPick.SelectedItem = current;
    }

    private void LotActionMessage(string text) => LotActionText.Text = text;

    private void LotCreateGroup_Click(object sender, RoutedEventArgs e)
    {
        if (ViewerMode.BmwwViewer) { LotActionMessage(ViewerMode.ReadOnlyMessage); return; }       // VW-03
        var server = (_settings.ServerPath ?? "").Trim();
        if (server.Length == 0 || !System.IO.Directory.Exists(server)) { LotActionMessage("The Server path was not found."); return; }
        var dlg = new GroupTitleWindow { Owner = this };
        if (dlg.ShowDialog() != true) return;
        try
        {
            GroupOverrideStore.AddTitle(server, dlg.Title_);
            LotGroupPick.ItemsSource = GroupChoices();
            LotGroupPick.SelectedItem = LotGroupPick.Items.OfType<string>().FirstOrDefault(t => string.Equals(t, dlg.Title_, StringComparison.OrdinalIgnoreCase));
            LotActionMessage($"Group \"{dlg.Title_}\" created. Select lots, then press ADD.");
        }
        catch (Exception ex) { DashLog.Error("Create group", ex); LotActionMessage("Cannot create the group: " + ex.Message); }
    }

    private void LotAddToGroup_Click(object sender, RoutedEventArgs e)
    {
        var group = LotGroupPick.SelectedItem as string;
        var rows = LotsGrid.SelectedItems.OfType<LotRowVm>().Where(r => r.Id.Length > 0 && r.SenderDir.Length > 0).ToList();
        if (string.IsNullOrWhiteSpace(group)) { LotActionMessage("Choose a group first (or press Create group)."); return; }
        if (rows.Count == 0) { LotActionMessage("Select one or more lots in the table first."); return; }
        ApplyGroup(rows, group);
    }

    private void LotRemoveFromGroup_Click(object sender, RoutedEventArgs e)
    {
        var rows = LotsGrid.SelectedItems.OfType<LotRowVm>().Where(r => r.GroupManual).ToList();
        if (rows.Count == 0) { LotActionMessage("Select one or more lots that are in a group you added."); return; }
        ApplyGroup(rows, null);
    }

    private void LotRowRemove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is LotRowVm row) ApplyGroup(new List<LotRowVm> { row }, null);
    }

    /// <summary>Isulat ang group (o alisin kapag group = null) sa group_overrides.json ng bawat machine ng mga napiling row. Kusang nilalapat ito ng BMWW.</summary>
    private void ApplyGroup(List<LotRowVm> rows, string? group)
    {
        if (ViewerMode.BmwwViewer) { LotActionMessage(ViewerMode.ReadOnlyMessage); return; }       // VW-03
        try
        {
            foreach (var byMachine in rows.GroupBy(r => r.SenderDir))
                GroupOverrideStore.Set(byMachine.Key, byMachine.Select(r => r.Id), group);
            foreach (var r in rows)
            {
                r.GroupManual = group != null;
                if (group != null) r.Group = group;
            }
            LotActionMessage(group == null ? $"{rows.Count} lot(s) removed from their group." : $"{rows.Count} lot(s) added to \"{group}\".");
            _ = RefreshAsync(true);          // basahin ulit mula sa server (ang Group ay mula sa group_overrides.json)
        }
        catch (Exception ex) { DashLog.Error("Lot group", ex); LotActionMessage("Cannot save the group: " + ex.Message); }
    }

    // ---------- header helpers ----------

    private Border? _viewerBadge;       // VW-01

    private void UpdatePathText()
    {
        var p = (_settings.ServerPath ?? "").Trim();
        ServerPathText.Text = p.Length == 0 ? "No Server path set" : p;
        ViewerMode.BmwwViewer = ViewerMode.IsBmwwViewer(p);                                                    // VW-02
        // VW-01: ang badge ay ginagawa sa code (sa ilalim ng PageTitle), kapareho ng sa CLO1A; walang x:Name sa XAML
        if (_viewerBadge == null && PageTitle.Parent is StackPanel titleHost)
        {
            _viewerBadge = ViewerMode.CreateBadge(false);
            titleHost.Children.Insert(titleHost.Children.IndexOf(PageTitle) + 1, _viewerBadge);
        }
        if (_viewerBadge != null) _viewerBadge.Visibility = ViewerMode.BmwwViewer ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Berdeng "Data updated hh:mm:ss" sa header; nawawala pagkalipas ng ilang segundo.</summary>
    private void ShowUpdatedBadge()
    {
        UpdatedBadge.Background = Palette.Get("OkBrush");
        UpdatedBadgeText.Text = "\u25CF  Data updated " + DateTime.Now.ToString("hh:mm:ss tt", Inv);
        UpdatedBadge.Visibility = Visibility.Visible;
        _badgeTimer.Stop();
        _badgeTimer.Start();
    }

    private void SetConnection(string text, string brushKey)
    {
        ConnText.Text = text;
        ConnPill.Background = Palette.Get(brushKey);
    }

    // ---------- toast ----------

    private void Toast(string message, ToastKind kind)
    {
        ToastText.Text = message;
        // S6-05: Info = puting box, kaya itim ang text (dati puti sa puti); ang Ok / Warn / Bad ay may kulay kaya puti ang text
        ToastText.Foreground = kind == ToastKind.Info ? Brushes.Black : Brushes.White;
        ToastHost.Background = Palette.Get(kind switch
        {
            ToastKind.Ok => "OkBrush",
            ToastKind.Warn => "WarnBrush",
            ToastKind.Bad => "BadBrush",
            _ => "InkBrush",
        });
        FadeToast(1);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void FadeToast(double to)
    {
        ToastHost.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(180)));
    }
}
