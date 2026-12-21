using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BMWW;

/// <summary>Isang row ng "Records of the day".</summary>
public class TrendDayRow
{
    public TrendRecord Record { get; set; } = new();
    public bool IsBold { get; set; }
    public string Time { get; set; } = "";
    public string Shift { get; set; } = "";
    public string Cantilever { get; set; } = "";
    public string File { get; set; } = "";
    public string MeanOffset { get; set; } = "";
    public string Stdev { get; set; } = "";
    public string Cv { get; set; } = "";
    public string Slope { get; set; } = "";
    public string Intercept { get; set; } = "";
    public string R2 { get; set; } = "";
    public string OnChart { get; set; } = "";
    public Visibility SetVisibility { get; set; } = Visibility.Collapsed;
    public Visibility ResetVisibility { get; set; } = Visibility.Collapsed;
}

/// <summary>
/// Trend tab. Port ng Trend page ng BMWW_website (developerOne):
/// 6 chart (Mean Offset, Stdev, CV, Slope, Intercept, R2) na may UCL / CL / LCL, Day at Night shift kada petsa,
/// Records of the day (Set / Reset) at Export to Excel. Read-only: binabasa lang ang CSV sa Data source 1.
/// </summary>
public partial class TrendView : UserControl
{
    private AppSettings _settings = new();
    private bool _busy;
    private bool _datesReady;

    private TrendRun? _run;
    private string _trendRecipe = "";      // Sheet5 #182: recipe ng Run Trend (blangko = walang Data source 5)
    private List<TrendPoint> _points = new();
    private List<TrendChange> _changes = new();
    private Dictionary<string, string> _overrides = TrendOverrides.Load();

    private List<TrendRecord> _dayRecords = new();
    private bool _dayInRange;
    private int _dayVersion;

    private Window? _dayWindow;
    private ScrollViewer? _dayScroll;
    private readonly Dictionary<string, double> _zoom = new();

    public TrendView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };   // S4-29: icon, lalim, fade-in
        ChartAnimator.Attach(this);         // S4-06b / S4-07a: replay ng draw animation ng mga chart kada 60 segundo

        // Records of the day: nasa dialog na (hindi na sa ibaba ng page). Alisin sa page ang lalagyan nito.
        (DayTitle.Parent as Panel)?.Children.Remove(DayTitle);
        (DayCard.Parent as Panel)?.Children.Remove(DayCard);
        DayCard.Visibility = Visibility.Visible;
        DayCard.Margin = new Thickness(16);

        DayDate.SelectedDateChanged += async (_, _) => await LoadDayAsync();
        DayDate.SelectedDateChanged += (_, _) => SaveDayState();
    }

    // ---------- persistence ng result (ViewState.cs) ----------

    private const string StateName = "trend";
    private TrendState _state = new();

    public bool IsBusy => _busy;

    private void SaveState() => ViewStateStore.Save(_settings, StateName, _state);

    // napiling araw ng Records of the day (isinasave lang kapag may Run Trend na)
    private void SaveDayState()
    {
        if (!_state.Active) return;
        _state.DayDate = DayDate.SelectedDate;
        SaveState();
    }

    /// <summary>
    /// Pagbukas ng app: kung may Trend na na-save sa shift na ito, patakbuhin ulit gamit ang huling Start / End date
    /// at ibalik ang napiling araw. Kung ibang shift na, walang ibabalik.
    /// </summary>
    public async Task RestoreAsync(AppSettings s)
    {
        _settings = s;
        var st = ViewStateStore.LoadCurrent<TrendState>(s, StateName);
        if (st == null || !st.Active || !SourceOk) return;
        if (st.Start is not DateTime start || st.End is not DateTime end) return;

        var day = st.DayDate;
        _state = st;
        TrendStart.SelectedDate = start;
        TrendEnd.SelectedDate = end;
        await RunTrendAsync();
        if (_run != null && day != null) DayDate.SelectedDate = day;     // magti-trigger ng LoadDayAsync
    }

    /// <summary>Bagong shift: alisin ang result sa screen at ang naka-save na state. Hindi binubura ang mga file.</summary>
    public void ClearResults()
    {
        _state = new TrendState();                       // Active = false, kaya walang isi-save habang nililinis
        ViewStateStore.Delete(_settings, StateName);

        _run = null;
        _trendRecipe = "";
        _points = new();
        _changes = new();
        TrendPanel.Visibility = Visibility.Collapsed;
        _dayWindow?.Close();
        DayDate.SelectedDate = null;
        ClearDay();
        ShowStatus(TrendStatus, "");
        ShowStatus(ExportStatus, "");

        var today = DateTime.Today;
        TrendEnd.SelectedDate = today;
        TrendStart.SelectedDate = today.AddDays(-TrendConfig.DefaultDays);
        UpdateButtons();
    }

    // ---------- settings ----------

    /// <summary>Tinatawag tuwing bubuksan ang tab at pagkatapos mag-save ng settings.</summary>
    public void Refresh(AppSettings s)
    {
        _settings = s;
        s.Normalize();

        if (!_datesReady)
        {
            var today = DateTime.Today;
            TrendEnd.SelectedDate = today;
            TrendStart.SelectedDate = today.AddDays(-TrendConfig.DefaultDays);
            _datesReady = true;
        }

        var path = (s.DataSource1 ?? "").Trim();
        SourcePath.Text = path.Length > 0 ? path : "Not set in Settings";
        SourcePath.ToolTip = path;
        if (path.Length == 0) SetSource("Not set", "BadBrush");
        else if (!Directory.Exists(path)) SetSource("Not found", "BadBrush");
        else SetSource("Found", "OkBrush");

        UpdateChartTitles();
        LimitsNote.Visibility = TrendAnalysis.HasAnyLimit(s) ? Visibility.Collapsed : Visibility.Visible;

        // nagbago ang limits o shift: iguhit ulit ang huling resulta
        if (_run != null) Rebuild();
        UpdateButtons();
    }

    // pamagat ng mga chart: [machine name] trend chart / [machine name] master trend chart
    private static string MachineName => SettingsRules.MachineFolderName;

    private void UpdateChartTitles()
    {
        TrendChartsTitle.Text = $"{MachineName} trend chart";
        MasterChartTitle.Text = $"{MachineName} master trend chart";
    }

    private void SetSource(string text, string brushKey)
    {
        var brush = Res(brushKey);
        SourceStatus.Text = text;
        SourceStatus.Foreground = brush;
        SourceDot.Fill = brush;
    }

    private string SourceFolder => (_settings.DataSource1 ?? "").Trim();
    private bool SourceOk => SourceFolder.Length > 0 && Directory.Exists(SourceFolder);
    private ShiftTimes Shifts => _settings.Shifts ?? new ShiftTimes();

    private void UpdateButtons()
    {
        RunButton.IsEnabled = !_busy && SourceOk;
        ExportButton.IsEnabled = !_busy;
        MasterButton.IsEnabled = !_busy && SourceOk;
        ResetAllButton.IsEnabled = !_busy && _run != null && _overrides.Count > 0;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateButtons();
    }

    // ---------- helpers ----------

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static void ShowStatus(TextBlock tb, string text, Brush? brush = null)
    {
        tb.Text = text;
        tb.Foreground = brush ?? Res("InkBrush");
        tb.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string ErrorText(Exception e) => ErrorTrap.Describe("Trend", e);

    private static string F(double? v, int digits) =>
        v.HasValue ? v.Value.ToString("0." + new string('#', digits), CultureInfo.InvariantCulture) : "-";

    private static void AddStat(Panel host, string label, string value, Brush? valueBrush = null)
    {
        var box = new Border
        {
            BorderBrush = Res("RuleBrush"), BorderThickness = new Thickness(1), Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 10, 10), MinWidth = 120, Background = Brushes.White
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Res("MutedBrush") });
        stack.Children.Add(new TextBlock
        {
            Text = value, FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(0, 2, 0, 0),
            Foreground = valueBrush ?? Res("InkBrush"), TextWrapping = TextWrapping.Wrap, MaxWidth = 300
        });
        box.Child = stack;
        host.Children.Add(box);
    }

    // DataGrid sa loob ng ScrollViewer: ipasa ang wheel sa page
    private void Grid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset - e.Delta);
    }

    private TrendLimit LimitOf(int metric) =>
        _settings.TrendLimits.TryGetValue(TrendMetrics.List[metric].Key, out var l) ? l : new TrendLimit();

    // =====================================================================
    //  RUN TREND
    // =====================================================================

    private async void Run_Click(object sender, RoutedEventArgs e) => await RunTrendAsync();

    private async Task RunTrendAsync()
    {
        if (_busy || !SourceOk) return;

        if (TrendStart.SelectedDate is not DateTime start || TrendEnd.SelectedDate is not DateTime end)
        {
            ShowStatus(TrendStatus, "Choose a valid Start date and End date.", Res("BadBrush"));
            return;
        }
        if (start.Date > end.Date)
        {
            ShowStatus(TrendStatus, "The Start date cannot be after the End date.", Res("BadBrush"));
            return;
        }
        if ((end.Date - start.Date).Days + 1 > TrendConfig.MaxDays)
        {
            ShowStatus(TrendStatus, $"The range is too long. Up to {TrendConfig.MaxDays} days only.", Res("BadBrush"));
            return;
        }

        SetBusy(true);
        ShowStatus(TrendStatus, "Reading the files...");
        var progress = new Progress<string>(text => ShowStatus(TrendStatus, text));
        var folder = SourceFolder;
        var shifts = Shifts;
        var recipePick = RecipeBox.Chosen(TrendRecipe);      // Sheet5 #182 (blangko = pinakabagong recipe)

        try
        {
            var run = await Task.Run(() => ErrorTrap.Run("Trend", () => TrendAnalysis.ReadRecords(folder, start, end, shifts, progress)));
            if (!run.Ok)
            {
                _run = null;
                TrendPanel.Visibility = Visibility.Collapsed;
                ShowStatus(TrendStatus, run.Error!, Res("BadBrush"));
                return;
            }

            _run = run.Value!;
            _trendRecipe = TrendAnalysis.KeepLatestRecipe(_settings, _run, out var recipeNote, recipePick);      // Sheet5 #182: iisang recipe kada Trend
            _overrides = TrendOverrides.Load();
            ShowStatus(TrendStatus, recipeNote, recipeNote.Length > 0 ? Res("MutedBrush") : null);
            ShowStatus(ExportStatus, "");
            Rebuild();
            TrendPanel.Visibility = Visibility.Visible;

            // buksan ulit ang napiling araw (kung meron) gamit ang bagong resulta
            if (DayDate.SelectedDate != null) await LoadDayAsync();

            _state.Active = true;
            _state.Start = start;
            _state.End = end;
            _state.DayDate = DayDate.SelectedDate;
            SaveState();
        }
        catch (Exception ex)
        {
            ShowStatus(TrendStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Sec 6.4 - auto: pagkatapos ng master correl export, gawin ang trend (1 month + today) at i-export ito kasama
    /// ang master_trend (xlsx + png) sa saving at server, nang walang pindot ng user.
    /// </summary>
    public async Task AutoGenerateAsync()
    {
        for (int i = 0; i < 60 && _busy; i++) await Task.Delay(500);       // hintayin ang tinatapos pa ng user
        if (_busy || !SourceOk) return;

        var today = DateTime.Today;
        TrendEnd.SelectedDate = today;
        TrendStart.SelectedDate = today.AddDays(-TrendConfig.DefaultDays);      // 2 months + today
        TrendRecipe.SelectedIndex = 0;                      // Sheet5 #182: auto = pinakabagong recipe
        await RunTrendAsync();

        if (_run != null && _points.Count > 0) await ExportAsync();
    }

    /// <summary>
    /// Sec 6.3 - pagbukas ng app: kung may umiiral nang master_trend sa saving o server, ipakita sa result.
    /// </summary>
    // Sheet5 #182: dropdown ng recipe (nauuna ang pagpuno bago bumukas ang listahan)
    private void Recipe_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => RecipeBox.Fill(TrendRecipe, _settings);

    /// <summary>Master trend ng piniling recipe (kung wala pang file ng recipe na iyon, ang ibinigay na resulta).</summary>
    private static MasterTrendResult MasterFor(AppSettings s, string recipe, MasterTrendResult fallback)
    {
        if (ExportService.RecipeKey(recipe).Length == 0) return fallback;
        var res = TrendExport.LoadMasterTrend(s, recipe);
        return res.Merged.Count > 0 ? res : fallback;
    }

    public async Task ShowExistingMasterAsync(AppSettings s)
    {
        _settings = s;
        RecipeBox.Fill(TrendRecipe, s);      // Sheet5 #182
        var res = await Task.Run(() => ErrorTrap.Run("Master trend", () => TrendExport.LoadMasterTrend(s)));
        if (res.Ok && res.Value!.Merged.Count > 0) ShowMasterCharts(res.Value, s);
    }

    // pili ng point, mga pagpalit ng cantilever, buod at 6 na chart
    private void Rebuild()
    {
        if (_run == null) return;

        _points = TrendAnalysis.PickPoints(_run.Records, _overrides, _run.Start, _run.End);
        _changes = TrendAnalysis.FindCantileverChanges(_points);

        TrendStatPanel.Children.Clear();
        int outCount = 0;
        foreach (var p in _points)
            for (int m = 0; m < TrendMetrics.List.Count; m++)
                if (TrendAnalysis.StateOf(p.Record.Values[m], LimitOf(m)) != LimitState.Ok) outCount++;

        if (_trendRecipe.Length > 0) AddStat(TrendStatPanel, "Recipe", _trendRecipe);      // Sheet5 #182
        AddStat(TrendStatPanel, "Points", _points.Count.ToString());
        AddStat(TrendStatPanel, "Records", _run.Records.Count.ToString());
        AddStat(TrendStatPanel, "Master files", _run.MasterFileCount.ToString());
        AddStat(TrendStatPanel, "Out of limit", outCount.ToString(), outCount > 0 ? Res("BadBrush") : Res("OkBrush"));
        AddStat(TrendStatPanel, "Set by user", _points.Count(p => p.IsOverride).ToString());
        if (_run.UnreadableCount > 0)
            AddStat(TrendStatPanel, "Skipped files", _run.UnreadableCount.ToString(), Res("WarnBrush"));

        if (_changes.Count == 0)
        {
            ChangesText.Text = "No cantilever change in this range" +
                               (_points.Count > 0 ? ": " + _points[0].Record.Cantilever : ".");
        }
        else
        {
            ChangesText.Text = "Cantilever changes: " +
                string.Join(";  ", _changes.Select(c => $"{c.From} → {c.To} ({c.Label})"));
        }

        DrawCharts();
        RefreshDayRows();
        UpdateButtons();
    }

    private string? SelectedDayKey => DayDate.SelectedDate?.ToString("yyyy-MM-dd");

    private void DrawCharts()
    {
        ChartHost.Children.Clear();
        var selected = SelectedDayKey;
        for (int m = 0; m < TrendMetrics.List.Count; m++)
            ChartHost.Children.Add(ZoomBox(TrendCharts.Build(_points, m, LimitOf(m), _changes, selected, PickDay), "t" + m));
    }

    // ang chart ay may sarili nitong pahalang na scroll para hindi lumampas sa lalagyan (ang gulong ng mouse ay sa page pa rin)
    private ScrollViewer Scrollable(FrameworkElement chart)
    {
        var sv = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = chart
        };
        sv.PreviewMouseWheel += Grid_PreviewMouseWheel;
        return sv;
    }

    // zoom in / out ng bawat chart (Trend at master_trend): - / + / 100%, at Ctrl + gulong ng mouse. Naaalala ang zoom kada chart.
    private const double ZoomMin = 0.4, ZoomMax = 3.0, ZoomStep = 0.2;

    private FrameworkElement ZoomBox(FrameworkElement chart, string key)
    {
        double start = _zoom.TryGetValue(key, out var saved) ? saved : 1.0;
        var scale = new ScaleTransform(start, start);
        chart.LayoutTransform = scale;

        var sv = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = chart
        };

        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 48, TextAlignment = TextAlignment.Center, Foreground = Res("MutedBrush") };
        void Apply(double z)
        {
            z = Math.Round(Math.Clamp(z, ZoomMin, ZoomMax), 2);
            _zoom[key] = z;
            scale.ScaleX = scale.ScaleY = z;
            label.Text = $"{z * 100:0}%";
        }
        Button Make(string text, double width, Action onClick)
        {
            var b = new Button { Content = text, MinWidth = width, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 4, 0), Style = (Style)Application.Current.FindResource("GhostButton") };
            b.Click += (_, _) => onClick();
            return b;
        }

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        bar.Children.Add(new TextBlock { Text = "Zoom", VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush"), Margin = new Thickness(0, 0, 8, 0) });
        bar.Children.Add(Make("−", 30, () => Apply((_zoom.TryGetValue(key, out var z) ? z : 1.0) - ZoomStep)));
        bar.Children.Add(label);
        bar.Children.Add(Make("+", 30, () => Apply((_zoom.TryGetValue(key, out var z) ? z : 1.0) + ZoomStep)));
        bar.Children.Add(Make("100%", 54, () => Apply(1.0)));
        bar.Children.Add(new TextBlock { Text = "(Ctrl + mouse wheel also zooms)", VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush"), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) });
        Apply(start);

        sv.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                Apply((_zoom.TryGetValue(key, out var z) ? z : 1.0) + (e.Delta > 0 ? ZoomStep : -ZoomStep));
            else
                PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset - e.Delta);
        };

        var host = new StackPanel();
        host.Children.Add(bar);
        host.Children.Add(sv);
        return host;
    }

    // PNG kada parameter (Mean Offset, Stdev, CV, Slope, Intercept, R2): sa UI thread nire-render
    private List<byte[]?> RenderMetricPictures(AppSettings settings, IList<TrendPoint> points, string heading, bool master = false)
    {
        var changes = TrendAnalysis.FindCantileverChanges(points.ToList());
        var list = new List<byte[]?>();
        for (int m = 0; m < TrendMetrics.List.Count; m++)
        {
            try
            {
                var one = TrendCharts.BuildOne(settings, points, changes, m, $"{heading} - {TrendMetrics.List[m].Label}", master);   // MASTER-TREND-LIMIT
                one.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double width = Math.Max(1, one.DesiredSize.Width);
                list.Add(MasterCharts.ToPng(one, Math.Min(width > 2000 ? 1 : 2, 15000 / width)));
            }
            catch { list.Add(null); }
        }
        return list;
    }

    private IList<byte[]?> RenderMasterMetricPictures(AppSettings settings, IList<TrendPoint> points) =>
        Dispatcher.Invoke(() => RenderMetricPictures(settings, points, $"{MachineName} master trend chart", true));

    // picture ng 6 chart ng master_trend: tinatawag sa background thread, kaya ang pag-render ay sa UI thread
    private byte[]? RenderMasterPicture(AppSettings settings, IList<TrendPoint> points) =>
        Dispatcher.Invoke(() =>
        {
            var changes = TrendAnalysis.FindCantileverChanges(points.ToList());
            var all = TrendCharts.BuildAll(settings, points, changes, $"{MachineName} master trend chart", true);   // MASTER-TREND-LIMIT
            all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = Math.Max(1, all.DesiredSize.Width);
            double scale = Math.Min(width > 2000 ? 1 : 2, 15000 / width);      // may limit ang laki ng picture
            return MasterCharts.ToPng(all, scale);
        });

    // ipakita ang chart ng master_trend sa loob ng master_trend na lalagyan
    private void ShowMasterCharts(MasterTrendResult res, AppSettings settings)
    {
        var points = res.Merged.Values.FirstOrDefault();
        if (points == null || points.Count == 0) return;

        var changes = TrendAnalysis.FindCantileverChanges(points.ToList());
        MasterChartHost.Children.Clear();
        for (int m = 0; m < TrendMetrics.List.Count; m++)
        {
            var limit = settings.LimitFor(TrendMetrics.List[m].Key, true);                  // MASTER-TREND-LIMIT
            MasterChartHost.Children.Add(ZoomBox(TrendCharts.Build(points, m, limit, changes, null, PickDay), "m" + m));
        }
        MasterChartNote.Text = $"{points.Count} points ({points.First().ShiftDay} to {points.Last().ShiftDay}); " +
                               (changes.Count == 0 ? "no cantilever change." : $"{changes.Count} cantilever change(s) marked.");
        UpdateChartTitles();
        MasterChartPanel.Visibility = Visibility.Visible;
    }

    // =====================================================================
    //  RECORDS OF THE DAY
    // =====================================================================

    // pinindot ang point o petsa ng chart
    private void PickDay(string dayKey)
    {
        if (!DateTime.TryParseExact(dayKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return;

        bool same = DayDate.SelectedDate?.Date == day.Date;
        DayDate.SelectedDate = day;                   // magti-trigger ng LoadDayAsync kapag iba
        if (same) _ = LoadDayAsync();
        OpenDayDialog();
    }

    // Records of the day: dialog (hindi na sa ibaba ng page). Isa lang ang bukas; nasa harap ng main window.
    private void OpenDayDialog()
    {
        if (_dayWindow == null)
        {
            _dayScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = DayCard };
            _dayWindow = new Window
            {
                Title = "Records of the day", Width = 1180, Height = 560, MinWidth = 720, MinHeight = 320,
                Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Style = (Style)Application.Current.FindResource("AppWindow"), Content = _dayScroll
            };
            _dayWindow.Closed += (_, _) =>
            {
                if (_dayScroll != null) _dayScroll.Content = null;      // para magamit ulit ang lalagyan sa susunod na bukas
                _dayScroll = null;
                _dayWindow = null;
            };
        }
        _dayWindow.Show();
        _dayWindow.Activate();
    }

    private void DayOpen_Click(object sender, RoutedEventArgs e)
    {
        if (DayDate.SelectedDate == null) DayDate.SelectedDate = DateTime.Today;      // magti-trigger ng LoadDayAsync
        OpenDayDialog();
    }

    // gulong ng mouse sa DataGrid: ipasa sa scroll ng dialog
    private void DayGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (GridScroll.GridConsumes(sender, e)) return;      // may sariling Y scroll ang table
        e.Handled = true;
        _dayScroll?.ScrollToVerticalOffset(_dayScroll.VerticalOffset - e.Delta);
    }

    private async Task LoadDayAsync()
    {
        int version = ++_dayVersion;
        DrawChartsIfReady();

        if (DayDate.SelectedDate is not DateTime date) { ClearDay(); return; }

        // nasa saklaw ng huling Run Trend: gamitin ang nabasa na
        if (_run != null && date.Date >= _run.Start && date.Date <= _run.End.AddDays(1))
        {
            _dayRecords = TrendAnalysis.RecordsOfDay(_run.Records, date);
            _dayInRange = true;
            ShowDay(date);
            return;
        }

        // labas sa saklaw: hanapin sa Data source 1
        if (!SourceOk)
        {
            ClearDay();
            ShowStatus(DayStatus, "Choose Data source 1 in Settings first.", Res("BadBrush"));
            return;
        }

        ShowStatus(DayStatus, "Searching the date in Data source 1...");
        var folder = SourceFolder;
        var shifts = Shifts;
        var run = await Task.Run(() => ErrorTrap.Run("Trend", () => TrendAnalysis.ReadRecords(folder, date, date, shifts, null)));
        if (version != _dayVersion) return;                       // nagpalit na ng petsa

        if (!run.Ok)
        {
            ClearDay();
            ShowStatus(DayStatus, run.Error!, Res("BadBrush"));
            return;
        }

        _dayRecords = TrendAnalysis.RecordsOfDay(run.Value!.Records, date);
        _dayInRange = false;
        ShowDay(date);
    }

    private void DrawChartsIfReady()
    {
        if (_run != null && _points.Count > 0) DrawCharts();      // para gumalaw ang highlight ng napiling petsa
    }

    private void ClearDay()
    {
        _dayRecords = new();
        DayGrid.ItemsSource = null;
        DayGrid.Visibility = Visibility.Collapsed;
        ShowStatus(DayStatus, "");
    }

    private void ShowDay(DateTime date)
    {
        if (_dayRecords.Count == 0)
        {
            DayGrid.ItemsSource = null;
            DayGrid.Visibility = Visibility.Collapsed;
            ShowStatus(DayStatus, "No record on this date.", Res("WarnBrush"));
            return;
        }

        ShowStatus(DayStatus, $"{_dayRecords.Count} record(s) on {date:yyyy-MM-dd}." +
                              (_dayInRange ? "" : " This date is outside the Trend range, so Set changes the master trend only."));
        RefreshDayRows();
    }

    private void RefreshDayRows()
    {
        if (_dayRecords.Count == 0) return;

        var rows = new List<TrendDayRow>();
        foreach (var r in _dayRecords)
        {
            var row = new TrendDayRow
            {
                Record = r,
                Time = r.Time.ToString("HH:mm", CultureInfo.InvariantCulture),
                Shift = r.Shift == "" ? "-" : TrendConfig.ShiftDisplay(r.Shift),
                Cantilever = r.Cantilever,
                File = r.FileName,
                MeanOffset = F(r.Values[0], TrendConfig.Digits[0]),
                Stdev = F(r.Values[1], TrendConfig.Digits[1]),
                Cv = F(r.Values[2], TrendConfig.Digits[2]),
                Slope = F(r.Values[3], TrendConfig.Digits[3]),
                Intercept = F(r.Values[4], TrendConfig.Digits[4]),
                R2 = F(r.Values[5], TrendConfig.Digits[5]),
            };

            var point = r.Shift == "" || !_dayInRange ? null : _points.FirstOrDefault(p => p.SlotKey == TrendAnalysis.SlotKey(r));
            if (r.Shift == "") row.OnChart = "Outside shift";
            else if (!_dayInRange || point == null)
            {
                // labas sa Trend range: ang master trend lang ang apektado (ang Set ay pareho pa rin ang gamit)
                bool isSet = _overrides.TryGetValue(TrendAnalysis.SlotKey(r), out var setId) && setId == r.Id;
                row.OnChart = isSet ? "Yes (Set, master trend)" : "Master trend only";
                row.IsBold = isSet;
                if (isSet) row.ResetVisibility = Visibility.Visible; else row.SetVisibility = Visibility.Visible;
            }
            else if (point.Record.Id == r.Id)
            {
                row.OnChart = point.IsOverride ? "Yes (Set)" : "Yes (latest)";
                row.IsBold = true;
                if (point.IsOverride) row.ResetVisibility = Visibility.Visible;
            }
            else
            {
                row.OnChart = "-";
                row.SetVisibility = Visibility.Visible;
            }
            rows.Add(row);
        }

        DayGrid.ItemsSource = rows;
        DayGrid.Visibility = Visibility.Visible;
    }

    private async void SetRecord_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not TrendDayRow row) return;
        _overrides[TrendAnalysis.SlotKey(row.Record)] = row.Record.Id;
        TrendOverrides.Save(_overrides);
        await ApplyChangeAsync("The record was set on the chart.");
    }

    // pagkatapos ng Set / Reset: iguhit ulit ang Trend, at kusang i-update ang Trend files at master_trend (xlsx, png)
    private async Task ApplyChangeAsync(string message)
    {
        Rebuild();
        RefreshDayRows();
        ShowStatus(DayStatus, message + " Updating the trend and master_trend...", Res("MutedBrush"));

        for (int i = 0; i < 60 && _busy; i++) await Task.Delay(500);          // hintayin ang tinatapos pa
        if (_busy)
        {
            ShowStatus(DayStatus, message + " The files were not updated because the app is busy. Press UPDATE MASTER_TREND.", Res("WarnBrush"));
            return;
        }

        bool ok;
        try { ok = _run != null && _points.Count > 0 ? await ExportAsync() : await UpdateMasterTrendAsync(); }
        catch (Exception ex) { ErrorTrap.Log("Trend Set", ex); ok = false; }

        ShowStatus(DayStatus, ok ? message + " The trend and master_trend were updated."
                                 : message + " The trend or master_trend could not be fully updated. See the status on the Trend page.",
                   ok ? Res("OkBrush") : Res("WarnBrush"));
    }

    private async void ResetRecord_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not TrendDayRow row) return;
        _overrides.Remove(TrendAnalysis.SlotKey(row.Record));
        TrendOverrides.Save(_overrides);
        await ApplyChangeAsync("Restored to the latest record.");
    }

    private async void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        if (_run == null) return;
        _overrides.Clear();
        TrendOverrides.Save(_overrides);
        await ApplyChangeAsync("All restored to the latest record.");
    }

    // =====================================================================
    //  EXPORT TO EXCEL
    // =====================================================================

    private void ShowExportResult(ExportResult res, TextBlock? target = null)
    {
        target ??= ExportStatus;
        if (res.Errors.Count == 0)
        {
            ShowStatus(target, "Saved:\n" + string.Join("\n", res.Files), Res("OkBrush"));
            return;
        }
        var text = (res.Files.Count > 0 ? "Saved:\n" + string.Join("\n", res.Files) + "\n" : "") +
                   "Not saved:\n" + string.Join("\n", res.Errors);
        ShowStatus(target, text, res.Files.Count > 0 ? Res("WarnBrush") : Res("BadBrush"));
    }

    // UPDATE MASTER_TREND: basahin lahat ng Data source 1 at i-update ang master_trend.xlsx (hindi kailangan ng Run Trend)
    private async void MasterTrend_Click(object sender, RoutedEventArgs e) => await UpdateMasterTrendAsync();

    private async Task<bool> UpdateMasterTrendAsync()
    {
        if (_busy || !SourceOk) return false;

        bool ok = false;
        SetBusy(true);
        ShowStatus(MasterStatus, "Reading Data source 1...");
        try
        {
            var settings = _settings;
            var pickedRecipe = RecipeBox.Chosen(TrendRecipe);      // Sheet5 #182
            var overrides = TrendOverrides.Load();
            var folder = SourceFolder;
            var shifts = Shifts;
            var progress = new Progress<string>(text => ShowStatus(MasterStatus, text));

            var res = await Task.Run(() =>
            {
                var all = ErrorTrap.Run("Trend", () => TrendAnalysis.ReadAll(folder, shifts, progress));
                if (!all.Ok)
                {
                    var r = new MasterTrendResult();
                    r.Errors.Add("master_trend: " + all.Error);
                    return r;
                }
                return TrendExport.UpdateMasterTrend(settings, TrendAnalysis.PickAllPointsByRecipe(settings, all.Value!.Records, overrides),
                    pts => RenderMasterPicture(settings, pts), pts => RenderMasterMetricPictures(settings, pts));
            });
            ShowExportResult(res, MasterStatus);
            ShowMasterCharts(MasterFor(settings, pickedRecipe, res), settings);
            ok = res.Errors.Count == 0;
        }
        catch (Exception ex)
        {
            ShowStatus(MasterStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
        return ok;
    }

    private void MasterOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var res = TrendExport.OpenLocations(_settings);
            if (res.Errors.Count == 0) ShowStatus(MasterStatus, "Opened:\n" + string.Join("\n", res.Files), Res("OkBrush"));
            else ShowStatus(MasterStatus, string.Join("\n", res.Errors), res.Files.Count > 0 ? Res("WarnBrush") : Res("BadBrush"));
        }
        catch (Exception ex)
        {
            ShowStatus(MasterStatus, ErrorText(ex), Res("BadBrush"));
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e) => await ExportAsync();

    private async Task<bool> ExportAsync()
    {
        if (_busy || _run == null || _points.Count == 0) return false;

        bool ok = false;
        SetBusy(true);
        ShowStatus(ExportStatus, "Exporting...");
        try
        {
            byte[]? png = null;
            string? pictureError = null;
            try
            {
                var all = TrendCharts.BuildAll(_settings, _points, _changes, $"{MachineName} trend chart");
                all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                png = MasterCharts.ToPng(all, all.DesiredSize.Width > 2000 ? 1 : 2);
            }
            catch (Exception ex) { pictureError = ex.Message; }

            // isang PNG kada parameter (trend_MeanOffset.png, ...)
            List<byte[]?>? metricPngs = null;
            try { metricPngs = RenderMetricPictures(_settings, _points, $"{MachineName} trend chart"); }
            catch (Exception ex) { pictureError ??= ex.Message; }

            var settings = _settings;
            var run = _run;
            var points = _points.ToList();
            var changes = _changes.ToList();
            var overrides = new Dictionary<string, string>(_overrides);
            var recipe = _trendRecipe;
            var folder = SourceFolder;
            var shifts = Shifts;
            var progress = new Progress<string>(text => ShowStatus(ExportStatus, text));

            // 1) Excel ng saklaw na pinili  2) master_trend: basahin LAHAT ng Data source 1 at i-update ang umiiral na file (at png)
            MasterTrendResult? master = null;
            var res = await Task.Run(() =>
            {
                var r = TrendExport.Export(settings, run, points, changes, png, metricPngs, recipe);
                var all = ErrorTrap.Run("Trend", () => TrendAnalysis.ReadAll(folder, shifts, progress));
                if (!all.Ok)
                {
                    r.Errors.Add("master_trend: " + all.Error);
                    return r;
                }
                var m = TrendExport.UpdateMasterTrend(settings, TrendAnalysis.PickAllPointsByRecipe(settings, all.Value!.Records, overrides),
                    pts => RenderMasterPicture(settings, pts), pts => RenderMasterMetricPictures(settings, pts));
                master = m;
                r.Files.AddRange(m.Files);
                r.Errors.AddRange(m.Errors);
                return r;
            });

            ShowExportResult(res);
            if (master != null) ShowMasterCharts(MasterFor(settings, recipe, master), settings);
            if (pictureError != null) ExportStatus.Text += "\nThe chart picture could not be saved: " + pictureError;
            ok = res.Errors.Count == 0 && pictureError == null;
        }
        catch (Exception ex)
        {
            ShowStatus(ExportStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
        return ok;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var res = TrendExport.OpenLocations(_settings);
            if (res.Errors.Count == 0) ShowStatus(ExportStatus, "Opened:\n" + string.Join("\n", res.Files), Res("OkBrush"));
            else ShowStatus(ExportStatus, string.Join("\n", res.Errors), res.Files.Count > 0 ? Res("WarnBrush") : Res("BadBrush"));
        }
        catch (Exception ex)
        {
            ShowStatus(ExportStatus, ErrorText(ex), Res("BadBrush"));
        }
    }
}
