using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Slider_lapping;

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
    private List<TrendPoint> _points = new();
    private List<TrendChange> _changes = new();
    private Dictionary<string, string> _overrides = TrendOverrides.Load();

    private List<TrendRecord> _dayRecords = new();
    private bool _dayInRange;
    private int _dayVersion;

    public TrendView()
    {
        InitializeComponent();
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
        _points = new();
        _changes = new();
        TrendPanel.Visibility = Visibility.Collapsed;
        DayTitle.Visibility = DayCard.Visibility = Visibility.Collapsed;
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

        try
        {
            var run = await Task.Run(() => ErrorTrap.Run("Trend", () => TrendAnalysis.ReadRecords(folder, start, end, shifts, progress)));
            if (!run.Ok)
            {
                _run = null;
                TrendPanel.Visibility = Visibility.Collapsed;
                DayTitle.Visibility = DayCard.Visibility = Visibility.Collapsed;
                ShowStatus(TrendStatus, run.Error!, Res("BadBrush"));
                return;
            }

            _run = run.Value!;
            _overrides = TrendOverrides.Load();
            ShowStatus(TrendStatus, "");
            ShowStatus(ExportStatus, "");
            Rebuild();
            TrendPanel.Visibility = Visibility.Visible;
            DayTitle.Visibility = DayCard.Visibility = Visibility.Visible;     // lalabas lang pagkatapos ng Run Trend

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
        TrendStart.SelectedDate = today.AddMonths(-1);      // 1 month + today
        await RunTrendAsync();

        if (_run != null && _points.Count > 0) await ExportAsync();
    }

    /// <summary>
    /// Sec 6.3 - pagbukas ng app: kung may umiiral nang master_trend sa saving o server, ipakita sa result.
    /// </summary>
    public async Task ShowExistingMasterAsync(AppSettings s)
    {
        _settings = s;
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
            ChartHost.Children.Add(Scrollable(TrendCharts.Build(_points, m, LimitOf(m), _changes, selected, PickDay)));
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

    // picture ng 6 chart ng master_trend: tinatawag sa background thread, kaya ang pag-render ay sa UI thread
    private byte[]? RenderMasterPicture(AppSettings settings, IList<TrendPoint> points) =>
        Dispatcher.Invoke(() =>
        {
            var changes = TrendAnalysis.FindCantileverChanges(points.ToList());
            var all = TrendCharts.BuildAll(settings, points, changes, $"{MachineName} master trend chart");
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
            var limit = settings.TrendLimits.TryGetValue(TrendMetrics.List[m].Key, out var l) ? l : new TrendLimit();
            MasterChartHost.Children.Add(Scrollable(TrendCharts.Build(points, m, limit, changes, null, null)));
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
        DayCard.BringIntoView();
    }

    private async Task LoadDayAsync()
    {
        int version = ++_dayVersion;
        DrawChartsIfReady();

        if (DayDate.SelectedDate is not DateTime date) { ClearDay(); return; }

        if (_run == null)
        {
            ClearDay();
            ShowStatus(DayStatus, "Press RUN TREND first.", Res("WarnBrush"));
            return;
        }

        // nasa saklaw ng huling Run Trend: gamitin ang nabasa na
        if (date.Date >= _run.Start && date.Date <= _run.End.AddDays(1))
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
                              (_dayInRange ? "" : " This date is outside the range of the chart, so Set is not available."));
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
            else if (!_dayInRange || point == null) row.OnChart = "Outside range";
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

    private void SetRecord_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not TrendDayRow row) return;
        _overrides[TrendAnalysis.SlotKey(row.Record)] = row.Record.Id;
        TrendOverrides.Save(_overrides);
        Rebuild();
        ShowStatus(DayStatus, "The record was set on the chart.", Res("OkBrush"));
    }

    private void ResetRecord_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not TrendDayRow row) return;
        _overrides.Remove(TrendAnalysis.SlotKey(row.Record));
        TrendOverrides.Save(_overrides);
        Rebuild();
        ShowStatus(DayStatus, "Restored to the latest record.", Res("OkBrush"));
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        if (_run == null) return;
        _overrides.Clear();
        TrendOverrides.Save(_overrides);
        Rebuild();
        ShowStatus(DayStatus, "All restored to the latest record.", Res("OkBrush"));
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
    private async void MasterTrend_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !SourceOk) return;

        SetBusy(true);
        ShowStatus(MasterStatus, "Reading Data source 1...");
        try
        {
            var settings = _settings;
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
                return TrendExport.UpdateMasterTrend(settings, TrendAnalysis.PickAllPoints(all.Value!.Records, overrides),
                    pts => RenderMasterPicture(settings, pts));
            });
            ShowExportResult(res, MasterStatus);
            ShowMasterCharts(res, settings);
        }
        catch (Exception ex)
        {
            ShowStatus(MasterStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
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

    private async Task ExportAsync()
    {
        if (_busy || _run == null || _points.Count == 0) return;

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

            var settings = _settings;
            var run = _run;
            var points = _points.ToList();
            var changes = _changes.ToList();
            var overrides = new Dictionary<string, string>(_overrides);
            var folder = SourceFolder;
            var shifts = Shifts;
            var progress = new Progress<string>(text => ShowStatus(ExportStatus, text));

            // 1) Excel ng saklaw na pinili  2) master_trend: basahin LAHAT ng Data source 1 at i-update ang umiiral na file (at png)
            MasterTrendResult? master = null;
            var res = await Task.Run(() =>
            {
                var r = TrendExport.Export(settings, run, points, changes, png);
                var all = ErrorTrap.Run("Trend", () => TrendAnalysis.ReadAll(folder, shifts, progress));
                if (!all.Ok)
                {
                    r.Errors.Add("master_trend: " + all.Error);
                    return r;
                }
                var m = TrendExport.UpdateMasterTrend(settings, TrendAnalysis.PickAllPoints(all.Value!.Records, overrides),
                    pts => RenderMasterPicture(settings, pts));
                master = m;
                r.Files.AddRange(m.Files);
                r.Errors.AddRange(m.Errors);
                return r;
            });

            ShowExportResult(res);
            if (master != null) ShowMasterCharts(master, settings);
            if (pictureError != null) ExportStatus.Text += "\nThe chart picture could not be saved: " + pictureError;
        }
        catch (Exception ex)
        {
            ShowStatus(ExportStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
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
