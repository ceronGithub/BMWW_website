using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BMWW;

/// <summary>
/// Calibration tab. Port ng Calibration page ng BMWW_website (developerOne):
/// Calibration Correl (R Square, table, scatter), Compare sliders (vs previous record) at Calibration Repeatability (range, All / Latest per shift).
/// Read-only: binabasa lang ang CSV sa Data source 1. Ang row classes (CorrelRow, CompareRow, RangeRow) ay galing sa MasterView.xaml.cs.
/// </summary>
public partial class CalibrationView : UserControl
{
    private AppSettings _settings = new();
    private LatestResult? _latest;
    private DateTime _latestDate;
    private CompareResult? _compare;
    private bool _busy;
    private string _latestShift = MasterAnalysis.ShiftAll;

    // napiling barcode sa ilalim ng Compare at Repeatability chart (-1 = wala) at huling Repeatability para sa export
    private int _compareHi = -1;
    private int _rangeHi = -1;
    private RangeResult? _range;
    private string _rangeShift = MasterAnalysis.ShiftAll;
    private DateTime _rangeEnd = DateTime.Today;

    // mga record na nakita sa napiling petsa, naghihintay mapili (kapag higit sa isa)
    private RecordListResult? _pending;
    private DateTime _pendingDate;
    private string _pendingShift = MasterAnalysis.ShiftAll;

    // kulay ng cell ayon sa level (green / yellow / red)
    private static readonly Brush CellGreen = MasterCharts.Hex("#CDEBD6");
    private static readonly Brush CellYellow = MasterCharts.Hex("#FBE9B7");
    private static readonly Brush CellRed = MasterCharts.Hex("#F5C6C0");

    public CalibrationView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };   // S4-29: icon, lalim, fade-in
        ChartAnimator.Attach(this);         // S4-06b / S4-07a: replay ng draw animation ng mga chart kada 60 segundo

        var today = DateTime.Today;
        RangeStart.SelectedDate = today.AddDays(-MasterConfig.RangeDefaultDays);
        RangeEnd.SelectedDate = today;
        CorrelDatePicker.SelectedDate = today;
        CorrelDatePicker.DisplayDateEnd = today;

        // kapag nagpalit ng petsa o shift, wala na ang lumang listahan ng mapipili
        CorrelDatePicker.SelectedDateChanged += (_, _) => HidePicker();
        CorrelShift.SelectionChanged += (_, _) => HidePicker();
        CorrelRecipe.SelectionChanged += (_, _) => HidePicker();      // Sheet5 #179
    }

    // ---------- persistence ng result (ViewState.cs) ----------

    private const string StateName = "calibration";
    private CorrelRangeState _state = new();
    private string? _restoreFile;       // record na ibabalik pagbukas ng app (sa napiling petsa)

    public bool IsBusy => _busy;

    private void SaveState() => ViewStateStore.Save(_settings, StateName, _state);

    private void MarkCompare()
    {
        _state.CompareActive = true;
        SaveState();
    }

    /// <summary>
    /// Pagbukas ng app: kung may result na na-save sa shift na ito, basahin ulit mula sa Data source 1
    /// gamit ang huling pinili (petsa, shift, record) at ipakita. Kung ibang shift na, walang ibabalik.
    /// </summary>
    // COLLAPSE-RUN: ang mga section ay naka-closed hanggang may nag-run; ang pagbabalik ng dating result sa pagbukas ng app ay hindi run
    private bool _restoring;

    private void OpenSection(Expander section) { if (!_restoring) section.IsExpanded = true; }

    public async Task RestoreAsync(AppSettings s)
    {
        _restoring = true;
        try { await RestoreCoreAsync(s); }
        finally { _restoring = false; }
    }

    private async Task RestoreCoreAsync(AppSettings s)
    {
        _settings = s;
        var st = ViewStateStore.LoadCurrent<CorrelRangeState>(s, StateName);
        if (st == null || !SourceOk) return;

        // kunin muna ang laman: ang pagpapakita ng result ay nag-uupdate ng _state
        bool correl = st.CorrelActive && st.CorrelDate != null;
        var correlDate = st.CorrelDate ?? DateTime.Today;
        int correlShift = Math.Max(0, st.CorrelShiftIndex);
        var correlFile = st.CorrelFile;
        bool compare = st.CompareActive;
        bool range = st.RangeActive && st.RangeStart != null && st.RangeEnd != null;
        var rangeStart = st.RangeStart ?? DateTime.Today;
        var rangeEnd = st.RangeEnd ?? DateTime.Today;
        bool byShift = st.RangeByShift;
        int rangeShift = Math.Max(0, st.RangeShiftIndex);
        _state = st;

        if (correl)
        {
            CorrelDatePicker.SelectedDate = correlDate;
            CorrelShift.SelectedIndex = correlShift;
            _restoreFile = correlFile;
            await RunCorrelAsync();
            _restoreFile = null;
            if (compare && _latest != null) await RunCompareAsync();
        }

        if (range)
        {
            RangeStart.SelectedDate = rangeStart;
            RangeEnd.SelectedDate = rangeEnd;
            (byShift ? ModeShift : ModeAll).IsChecked = true;
            RangeShift.SelectedIndex = rangeShift;
            await RunRangeAsync();
        }
    }

    /// <summary>Bagong shift: alisin ang result sa screen at ang naka-save na state. Hindi binubura ang mga file.</summary>
    public void ClearResults()
    {
        _latest = null;
        _range = null;
        _rangeHi = -1;
        _restoreFile = null;
        HidePicker();
        ResetCompare();
        CorrelPanel.Visibility = Visibility.Collapsed;
        RangePanel.Visibility = Visibility.Collapsed;
        ShowStatus(CorrelStatus, "", null);
        ShowStatus(RangeStatus, "", null);

        var today = DateTime.Today;
        CorrelDatePicker.SelectedDate = today;
        RangeStart.SelectedDate = today.AddDays(-MasterConfig.RangeDefaultDays);
        RangeEnd.SelectedDate = today;

        _state = new CorrelRangeState();
        ViewStateStore.Delete(_settings, StateName);
        UpdateButtons();
    }

    // ---------- settings ----------

    /// <summary>Tinatawag tuwing bubuksan ang tab at pagkatapos mag-save ng settings.</summary>
    public void Refresh(AppSettings s)
    {
        _settings = s;
        RecipeBox.Fill(RangeRecipe, s);      // Sheet5 #182
        RecipeBox.Fill(CorrelRecipe, s, "All recipes");      // Sheet5 #179
        var path = (s.DataSource1 ?? "").Trim();
        CorrelDatePicker.DisplayDateEnd = DateTime.Today;
        if (CorrelDatePicker.SelectedDate == null) CorrelDatePicker.SelectedDate = DateTime.Today;

        SourcePath.Text = path.Length > 0 ? path : "Not set in Settings";
        SourcePath.ToolTip = path;

        if (path.Length == 0) SetSource("Not set", "BadBrush");
        else if (!Directory.Exists(path)) SetSource("Not found", "BadBrush");
        else SetSource("Found", "OkBrush");

        UpdateButtons();
    }

    private void SetSource(string text, string brushKey)
    {
        var brush = (Brush)Application.Current.FindResource(brushKey);
        SourceStatus.Text = text;
        SourceStatus.Foreground = brush;
        SourceDot.Fill = brush;
    }

    private string SourceFolder => (_settings.DataSource1 ?? "").Trim();

    private bool SourceOk => SourceFolder.Length > 0 && Directory.Exists(SourceFolder);

    private void UpdateButtons()
    {
        CorrelButton.IsEnabled = !_busy && SourceOk;
        RangeButton.IsEnabled = !_busy && SourceOk;
        CompareButton.IsEnabled = !_busy && SourceOk && _latest != null;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateButtons();
    }

    // ---------- helpers ----------

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private ShiftTimes Shifts => _settings.Shifts ?? new ShiftTimes();

    // napiling shift sa ComboBox: All / Morning / Night
    private static string ShiftOf(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? MasterAnalysis.ShiftAll;

    private static string ShiftLabel(string shift) => shift == MasterAnalysis.ShiftAll ? "All shifts" : shift;

    private static Brush StatusBrush(string status) =>
        status == "PASS" ? Res("OkBrush") : status == "FAIL" ? Res("BadBrush") : Res("WarnBrush");

    private static Brush CellBrush(DeviationLevel level) => level switch
    {
        DeviationLevel.Green => CellGreen,
        DeviationLevel.Yellow => CellYellow,
        DeviationLevel.Red => CellRed,
        _ => Brushes.Transparent,
    };

    private static string N(double? v, int digits = 3) =>
        v.HasValue ? v.Value.ToString("F" + digits, CultureInfo.InvariantCulture) : "-";

    private static string Signed(double? v, int digits = 3) =>
        !v.HasValue ? "-" : (v.Value > 0 ? "+" : "") + v.Value.ToString("F" + digits, CultureInfo.InvariantCulture);

    private static void ShowStatus(TextBlock tb, string text, Brush? brush = null)
    {
        tb.Text = text;
        tb.Foreground = brush ?? Res("InkBrush");
        tb.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // mensahe ng error na nangyari sa UI mismo (ang error sa pagbasa ay tinatrap na ng ErrorTrap)
    private static string ErrorText(Exception e) => ErrorTrap.Describe("Calibration", e);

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
        if (GridScroll.GridConsumes(sender, e)) return;      // may sariling Y scroll ang table
        e.Handled = true;
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset - e.Delta);
    }

    // =====================================================================
    //  MASTER CORREL
    // =====================================================================

    /// <summary>
    /// Sec 4.2 - auto correl: bagong measurement ang nadetect. Ginagamit ang petsa ngayon at lahat ng shift,
    /// pinipili ang pinakabagong record, at ina-update ang Export (saving at server) nang walang pindot ng user.
    /// </summary>
    public async Task AutoCorrelAsync(DateTime? recordDate = null)
    {
        // hintayin ang tinatapos pa (user, o ang pagbalik ng result pagbukas ng app); hanggang 60 segundo
        for (int i = 0; i < 120 && _busy; i++) await Task.Delay(500);
        if (_busy || !SourceOk)
        {
            // dati ay tahimik na lumalabas dito kaya "walang result": ngayon may mensahe at log
            var why = _busy ? "the Calibration tab was still busy" : "Data source 1 is not set or cannot be found";
            ErrorTrap.Log("Auto calibration correl", new Exception("Skipped: " + why));
            ShowStatus(CorrelStatus, $"Auto Calibration Correl was skipped ({why}). Press CALIBRATION CORREL.", Res("WarnBrush"));
            return;
        }

        // petsa ng nadetect na record (kung wala, ngayon); hindi puwedeng lampas ngayon
        var day = (recordDate ?? DateTime.Today).Date;
        if (day > DateTime.Today) day = DateTime.Today;
        // ang Calibration file ay maaaring sinusulat o naka-lock pa ng machine pagkadetect: hanggang 3 subok (3 segundo ang pagitan)
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(3000);
                if (_busy)                                          // may pinindot na ang user
                {
                    ErrorTrap.Log("Auto calibration correl", new Exception("Stopped: the user started another action"));
                    break;
                }
            }

            CorrelDatePicker.SelectedDate = day;
            CorrelShift.SelectedIndex = 0;
            await RunCorrelAsync();

            // higit sa isang record: pinakabago ang piliin (nasa unahan ng listahan)
            if (_pending != null && !_busy)
            {
                SetBusy(true);
                try { await BuildAndShow(_pending.Options[0], _pending, _pendingDate, _pendingShift); }
                catch (Exception ex) { _latest = null; ResetCompare(); ShowStatus(CorrelStatus, ErrorText(ex), Res("BadBrush")); }
                finally { SetBusy(false); }
            }

            if (_latest != null) break;
        }

        // Correl = auto na rin ang compare vs previous (kasama na sa export)
        if (_latest != null && _compare == null) await RunCompareAsync();

        if (_latest != null) { CorrelExport_Click(this, new RoutedEventArgs()); VoiceAnnouncer.Result("Calibration", _latest.Status); }
        else ErrorTrap.Log("Auto calibration correl", new Exception("No result: " + CorrelStatus.Text));
    }

    private async void Correl_Click(object sender, RoutedEventArgs e)
    {
        await RunCorrelAsync();
        if (_latest != null) await RunCompareAsync();       // auto compare vs previous
    }

    private async Task RunCorrelAsync()
    {
        if (_busy || !SourceOk) return;
        OpenSection(CorrelExpander);                         // COLLAPSE-RUN

        if (CorrelDatePicker.SelectedDate is not DateTime date)
        {
            ShowStatus(CorrelStatus, "Choose a valid date.", Res("BadBrush"));
            return;
        }

        SetBusy(true);

        var folder = SourceFolder;
        var shift = ShiftOf(CorrelShift);
        var shifts = Shifts;
        HidePicker();
        _latest = null;
        ResetCompare();
        ShowStatus(CorrelStatus, "Reading Calibration files...", Res("MutedBrush"));
        CorrelPanel.Visibility = Visibility.Collapsed;

        try
        {
            var progress = new Progress<string>(m => ShowStatus(CorrelStatus, m, Res("MutedBrush")));

            // ang error ay tinatrap sa loob ng worker thread (hindi hihinto ang Visual Studio) at ibinabalik bilang mensahe
            var run = await Task.Run(() => ErrorTrap.Run("Calibration Correl", () => CalibrationAnalysis.ListRecords(folder, date, date, shift, shifts, progress)));
            if (!run.Ok)
            {
                ShowStatus(CorrelStatus, run.Error!, Res("BadBrush"));
                return;
            }
            var list = run.Value!;

            // Sheet5 #179: filter ayon sa recipe ng record (RecipeHistory.At sa oras ng record); blangko = lahat
            var recipePickCorrel = RecipeBox.Chosen(CorrelRecipe);
            if (recipePickCorrel.Length > 0)
            {
                list.Options = list.Options.Where(o => string.Equals(RecipeHistory.At(_settings, o.Date), recipePickCorrel, StringComparison.Ordinal)).ToList();
                if (list.Options.Count == 0)
                {
                    ShowStatus(CorrelStatus, $"No Calibration record with recipe {recipePickCorrel} on {date:yyyy-MM-dd}. Choose All recipes to see every record of the day.", Res("BadBrush"));
                    return;
                }
            }

            // pagbukas ng app: ibalik ang record na huling napili (hindi na magtatanong ng picker)
            var wanted = _restoreFile;
            _restoreFile = null;
            var restored = wanted == null ? null
                : list.Options.FirstOrDefault(o => string.Equals(o.FileName, wanted, StringComparison.OrdinalIgnoreCase));
            if (restored != null)
            {
                await BuildAndShow(restored, list, date, shift);
                return;
            }

            // higit sa isang record sa araw na ito = pipili ang user (nakapili na ang pinakabago)
            if (list.Options.Count > 1)
            {
                ShowPicker(list, date, shift);
                ShowStatus(CorrelStatus, "", null);
                return;
            }

            await BuildAndShow(list.Options[0], list, date, shift);
        }
        catch (Exception ex)
        {
            _latest = null;
            ResetCompare();
            ShowStatus(CorrelStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
    }

    // binabasa ang napiling record at ipinapakita ang Calibration Correl
    private async Task BuildAndShow(RecordOption option, RecordListResult list, DateTime date, string shift)
    {
        ShowStatus(CorrelStatus, "Reading the selected record...", Res("MutedBrush"));
        var run = await Task.Run(() => ErrorTrap.Run("Calibration Correl", () => CalibrationAnalysis.BuildLatest(option, list.CheckedFiles, list.UnreadableCount)));
        if (!run.Ok)
        {
            _latest = null;
            ResetCompare();
            CorrelPanel.Visibility = Visibility.Collapsed;
            ShowStatus(CorrelStatus, run.Error!, Res("BadBrush"));
            return;
        }

        _latest = run.Value!;
        _latestDate = date;
        _latestShift = shift;
        ResetCompare();
        ShowCorrel(_latest);
        ShowStatus(CorrelStatus, "", null);

        _state.CorrelActive = true;
        _state.CorrelDate = date;
        _state.CorrelShiftIndex = Math.Max(0, CorrelShift.SelectedIndex);
        _state.CorrelFile = _latest.FileName;
        _state.CompareActive = false;
        SaveState();
    }

    // ---------- pagpili ng record (kapag higit sa isa sa napiling petsa) ----------

    private void ShowPicker(RecordListResult list, DateTime date, string shift)
    {
        _pending = list;
        _pendingDate = date;
        _pendingShift = shift;

        RecordPick.ItemsSource = list.Options.Select(o => new RecordChoice(o,
            MasterAnalysis.DescribeOption(o, o.FileName + CalibrationAnalysis.TypeSuffix(o.Source), RecipeHistory.At(_settings, o.Date)))).ToList();
        RecordPick.SelectedIndex = 0;
        RecordPickNote.Text = $"{list.Options.Count} Calibration records found on {date:yyyy-MM-dd} ({ShiftLabel(shift)}): {MasterAnalysis.CountByShift(list.Options)}. " +
                              (shift == MasterAnalysis.ShiftAll ? "Includes the Night shift records after midnight. " : "") +
                              "Choose one; the latest is selected.";
        RecordPickPanel.Visibility = Visibility.Visible;
    }

    private void HidePicker()
    {
        _pending = null;
        RecordPickPanel.Visibility = Visibility.Collapsed;
        RecordPick.ItemsSource = null;
    }

    private async void UseRecord_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !SourceOk || _pending == null) return;
        if (RecordPick.SelectedItem is not RecordChoice choice) return;

        SetBusy(true);
        try
        {
            await BuildAndShow(choice.Option, _pending, _pendingDate, _pendingShift);
        }
        catch (Exception ex)
        {
            _latest = null;
            ResetCompare();
            ShowStatus(CorrelStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
        if (_latest != null) await RunCompareAsync();       // auto compare vs previous
    }

    /// <summary>Shift dropdown: kusang sumusunod sa kasalukuyang shift ayon sa shift settings (Morning / Night).</summary>
    public void FollowCurrentShift()
    {
        var key = ShiftClock.KeyNow(_settings.Shifts);
        int bar = key.IndexOf('|');
        if (bar < 0) return;
        var name = key[(bar + 1)..];
        foreach (var box in new[] { CorrelShift, RangeShift })
            for (int i = 0; i < box.Items.Count; i++)
                if (box.Items[i] is ComboBoxItem it && string.Equals(it.Tag as string, name, StringComparison.OrdinalIgnoreCase))
                { box.SelectedIndex = i; break; }
    }

    private void ShowCorrel(LatestResult r)
    {
        ShowStatus(CorrelExportStatus, "", null);
        CorrelStatPanel.Children.Clear();
        AddStat(CorrelStatPanel, "Status", r.Status, StatusBrush(r.Status));
        var recipeNow = RecipeHistory.At(_settings, r.RecordDate);
        if (recipeNow.Length > 0) AddStat(CorrelStatPanel, "Recipe", recipeNow + (RecipeHistory.IsInferredAt(_settings, r.RecordDate) ? " (inferred from lots)" : ""));      // Sheet5 #182
        AddStat(CorrelStatPanel, "R Square", r.Regression.RSquared.ToString("F4", CultureInfo.InvariantCulture));
        AddStat(CorrelStatPanel, "Slope", r.Regression.Slope.ToString("F4", CultureInfo.InvariantCulture));
        AddStat(CorrelStatPanel, "Intercept", r.Regression.Intercept.ToString("F4", CultureInfo.InvariantCulture));
        AddStat(CorrelStatPanel, "Mean Offset", r.ActualAverage.HasValue && r.MasterAverage.HasValue ? N(r.ActualAverage.Value - r.MasterAverage.Value, 4) : "-");
        AddStat(CorrelStatPanel, "Record", MasterCsv.FormatDateTime(r.RecordDate, true));
        AddStat(CorrelStatPanel, "Shift", MasterAnalysis.GetShiftOf(r.RecordDate, Shifts)?.Name ?? "Outside shift");
        AddStat(CorrelStatPanel, "File", r.FileName);
        AddStat(CorrelStatPanel, "Actual AVG", N(r.ActualAverage, 6));
        AddStat(CorrelStatPanel, "Master AVG", N(r.MasterAverage, 6));
        var worst = MasterAnalysis.FindWorstSlider(r.Barcodes, r.Actual, r.Master);
        AddStat(CorrelStatPanel, "Worst slider", worst == null ? "-" : $"{worst.Value.Barcode} ({N(worst.Value.Difference)})");
        if (r.UnreadableCount > 0) AddStat(CorrelStatPanel, "Unreadable files", r.UnreadableCount.ToString(), Res("WarnBrush"));

        var rows = new List<CorrelRow>();
        for (int i = 0; i < r.Barcodes.Count; i++)
        {
            var diff = r.Actual[i].HasValue && r.Master[i].HasValue ? Math.Abs(r.Actual[i]!.Value - r.Master[i]!.Value) : (double?)null;
            rows.Add(new CorrelRow
            {
                Barcode = r.Barcodes[i], Actual = N(r.Actual[i]), Master = N(r.Master[i]), Diff = N(diff),
                DiffBrush = CellBrush(MasterAnalysis.ClassifyDeviation(r.Actual[i], r.Master[i]))
            });
        }
        CorrelGrid.ItemsSource = rows;
        DrawCorrelChart(-1);
        CorrelPanel.Visibility = Visibility.Visible;
    }

    private void DrawCorrelChart(int highlight)
    {
        if (_latest == null) return;
        var r = _latest;
        var chart = BuildCorrelChart(r, highlight);

        // barcodes sa ilalim ng chart: pindutin = lalaki ang point nito (sabay sa table sa itaas); pindutin ulit = alisin
        var tints = r.Barcodes.Select((_, i) => TintOf(MasterAnalysis.ClassifyDeviation(r.Actual[i], r.Master[i]))).ToList();
        CorrelChart.Content = MasterCharts.WithBarcodes(chart, r.Barcodes, tints, highlight,
            i => CorrelGrid.SelectedIndex = CorrelGrid.SelectedIndex == i ? -1 : i);
    }

    private FrameworkElement BuildCorrelChart(LatestResult r, int highlight) =>
        MasterCharts.Scatter(
            (string.IsNullOrWhiteSpace(_settings.SenderName) ? "" : _settings.SenderName + " ") + "Calibration Correl",
            r.Barcodes, r.Master, r.Actual, r.Regression, highlight);

    // kulay ng chip ng barcode (walang kulay kung walang pares na Actual / Master)
    private static Brush? TintOf(DeviationLevel level) => level == DeviationLevel.None ? null : CellBrush(level);

    // pindutin ang barcode sa table = lalaki ang point nito sa chart
    private void CorrelGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        DrawCorrelChart(CorrelGrid.SelectedIndex);

    // =====================================================================
    //  COMPARE SLIDERS
    // =====================================================================

    private void ResetCompare()
    {
        _compare = null;
        _compareHi = -1;
        ComparePanel.Visibility = Visibility.Collapsed;
        ShowStatus(CompareStatus, "", null);
        UpdateButtons();
    }

    private async void Compare_Click(object sender, RoutedEventArgs e) => await RunCompareAsync();

    // Sheet5 #182: dropdown ng recipe ng Repeatability (nauuna ang pagpuno bago bumukas ang listahan)
    private void Recipe_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => RecipeBox.Fill(RangeRecipe, _settings);

    // Sheet5 #179: recipe ng Correl (All recipes = lahat ng record ng araw; pumili ng recipe = ang record na iyon lang ang lalabas)
    private void CorrelRecipe_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => RecipeBox.Fill(CorrelRecipe, _settings, "All recipes");


    private async Task RunCompareAsync()
    {
        if (_busy || !SourceOk) return;
        OpenSection(CompareExpander);                        // COLLAPSE-RUN
        if (_latest == null) { ShowStatus(CompareStatus, new CalibrationError("noCurrent").Message, Res("BadBrush")); return; }

        SetBusy(true);
        var current = _latest;
        var date = _latestDate;
        var shift = _latestShift;
        var shifts = Shifts;
        var folder = SourceFolder;
        ComparePanel.Visibility = Visibility.Collapsed;

        try
        {
            // walang worst slider (green lahat) = walang compare
            var worst = MasterAnalysis.DetectWorst(current);
            if (worst == null)
            {
                ShowStatus(CompareStatus,
                    $"No worst slider detected. All sliders are green (diff {MasterConfig.GreenMax.ToString("0.##", CultureInfo.InvariantCulture)} or lower), so there is no Compare vs previous.",
                    Res("OkBrush"));
                MarkCompare();
                return;
            }

            ShowStatus(CompareStatus, "Looking for the previous record...", Res("MutedBrush"));
            var progress = new Progress<string>(m => ShowStatus(CompareStatus, m, Res("MutedBrush")));

            // walang naunang record = hindi error: worst slider lang ang ipapakita. Ang ibang error = mensahe.
            var prev = await Task.Run(() => ErrorTrap.Run("Calibration Compare", () => CalibrationAnalysis.FindPrevious(folder, date, shift, shifts, progress,
                d => RecipeHistory.At(_settings, d), RecipeHistory.At(_settings, current.RecordDate))));
            if (!prev.Ok && prev.Code != "noPreviousRecord")
            {
                ShowStatus(CompareStatus, prev.Error!, Res("BadBrush"));
                return;
            }
            LatestResult? previous = prev.Ok ? prev.Value : null;

            if (previous == null)
            {
                ShowBanner(worst, null);
                CompareStatPanel.Children.Clear();
                CompareGrid.ItemsSource = null;
                CompareChart.Content = null;
                CompareNote.Text = "There is no earlier record to compare with, so only today's worst slider is shown.";
                CompareMasterNote.Text = "";
                ShowAll.Visibility = Visibility.Collapsed;
                ComparePanel.Visibility = Visibility.Visible;
                ShowStatus(CompareStatus, "", null);
                MarkCompare();
                return;
            }

            _compare = MasterAnalysis.CompareRecords(current, previous);
            ShowAll.Visibility = Visibility.Visible;
            ShowAll.IsChecked = false;
            ShowCompare(worst);
            ShowStatus(CompareStatus, "", null);
            MarkCompare();
        }
        catch (Exception ex)
        {
            ShowStatus(CompareStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static string TrendText(SliderTrend t) => t switch
    {
        SliderTrend.Worse => "\u25B2 Getting worse",
        SliderTrend.Better => "\u25BC Getting better",
        SliderTrend.Same => "= Same",
        _ => "- No previous",
    };

    private static Brush TrendBrush(SliderTrend t) => t switch
    {
        SliderTrend.Worse => Res("BadBrush"),
        SliderTrend.Better => Res("OkBrush"),
        _ => Res("MutedBrush"),
    };

    private void ShowBanner(WorstSlider worst, SliderCompare? slider)
    {
        var level = worst.Level == DeviationLevel.Red ? "RED" : "YELLOW";
        CompareBanner.Background = CellBrush(worst.Level);
        CompareBanner.BorderBrush = worst.Level == DeviationLevel.Red ? Res("BadBrush") : Res("WarnBrush");
        BannerTitle.Text = $"WORST SLIDER: {worst.Barcode}";

        if (slider == null || !slider.PreviousDifference.HasValue)
        {
            BannerLine.Text = $"Diff today {N(worst.Difference)} ({level}). No previous record to compare with.";
        }
        else
        {
            var change = slider.Change.HasValue ? $" ({Signed(slider.Change)})" : "";
            BannerLine.Text = $"Diff today {N(worst.Difference)} ({level}). Previous: {N(slider.PreviousDifference)}{change}. {TrendText(slider.Trend)}";
        }
    }

    private void ShowCompare(WorstSlider worst)
    {
        if (_compare == null) return;
        _compareHi = -1;
        var c = _compare;
        var worstSlider = c.Sliders.FirstOrDefault(s => s.Barcode == worst.Barcode);
        ShowBanner(worst, worstSlider);

        CompareStatPanel.Children.Clear();
        AddStat(CompareStatPanel, "R Square", $"{c.Previous.Regression.RSquared.ToString("F4", CultureInfo.InvariantCulture)} \u2192 {c.Current.Regression.RSquared.ToString("F4", CultureInfo.InvariantCulture)} ({Signed(c.Summary.RSquaredChange, 4)})");
        AddStat(CompareStatPanel, "Status", $"{c.Previous.Status} \u2192 {c.Current.Status}", StatusBrush(c.Current.Status));
        AddStat(CompareStatPanel, "Worse / Better / Same", $"{c.Summary.WorseCount} / {c.Summary.BetterCount} / {c.Summary.SameCount}");
        AddStat(CompareStatPanel, "Previous record", $"{MasterCsv.FormatDateTime(c.Previous.RecordDate, true)}  ({c.Previous.FileName})");
        var recipeCmp = RecipeHistory.At(_settings, c.Current.RecordDate);
        if (recipeCmp.Length > 0) AddStat(CompareStatPanel, "Recipe", recipeCmp + (RecipeHistory.At(_settings, c.Previous.RecordDate) == recipeCmp ? " (same as previous)" : ""));      // Sheet5 #182
        AddStat(CompareStatPanel, "Biggest increase",
            c.Summary.BiggestIncrease == null ? "-" : $"{c.Summary.BiggestIncrease.Barcode} ({Signed(c.Summary.BiggestIncrease.Change)})");
        AddStat(CompareStatPanel, "Verdict",
            c.Summary.WorseCount > 0 ? $"{c.Summary.WorseCount} slider(s) getting worse" : "No slider getting worse",
            c.Summary.WorseCount > 0 ? Res("BadBrush") : Res("OkBrush"));

        BindCompareGrid();
        DrawCompareChart();
        ComparePanel.Visibility = Visibility.Visible;
    }

    private void BindCompareGrid()
    {
        if (_compare == null) return;
        bool all = ShowAll.IsChecked == true;
        var list = _compare.Sliders.Where(s => all || s.IsAttention).ToList();
        var worstBarcode = MasterAnalysis.DetectWorst(_compare.Current)?.Barcode;

        CompareGrid.ItemsSource = list.Select(s => new CompareRow
        {
            Barcode = s.MasterChanged ? s.Barcode + " *" : s.Barcode,
            PrevActual = N(s.PreviousActual), PrevMaster = N(s.PreviousMaster),
            PrevDiff = N(s.PreviousDifference), PrevBrush = CellBrush(s.PreviousLevel),
            TodayActual = N(s.CurrentActual), TodayMaster = N(s.CurrentMaster),
            TodayDiff = N(s.CurrentDifference), TodayBrush = CellBrush(s.CurrentLevel),
            Change = Signed(s.Change), Trend = TrendText(s.Trend), TrendBrush = TrendBrush(s.Trend),
            IsBold = s.Barcode == worstBarcode
        }).ToList();

        CompareNote.Text = all
            ? $"Showing all {_compare.Sliders.Count} sliders."
            : $"Showing {list.Count} of {_compare.Sliders.Count} sliders: not green or getting worse.";
        CompareMasterNote.Text = _compare.Sliders.Any(s => s.MasterChanged)
            ? "* The Master changed from the previous record, so the Diff is against its own Master."
            : "";
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e) => BindCompareGrid();

    private FrameworkElement? BuildCompareChart(int hi, Action<int>? pick)
    {
        if (_compare == null) return null;
        var sliders = _compare.Sliders;
        return MasterCharts.Lines(
            "Diff vs Master: Previous and Today",
            sliders.Select(s => s.Barcode).ToList(),
            new List<ChartSeries>
            {
                new() { Name = "Previous", Color = MasterCharts.Hex("#D97706"), Values = sliders.Select(s => s.PreviousDifference).ToList() },
                new() { Name = "Today", Color = MasterCharts.Hex("#2563EB"), Values = sliders.Select(s => s.CurrentDifference).ToList() },
            },
            "|Actual - Master|", hi, pick);
    }

    private void DrawCompareChart()
    {
        if (_compare == null) return;
        var sliders = _compare.Sliders;
        var barcodes = sliders.Select(s => s.Barcode).ToList();
        Action<int> pick = i => { _compareHi = _compareHi == i ? -1 : i; DrawCompareChart(); };

        var chart = BuildCompareChart(_compareHi, pick)!;
        CompareChart.Content = MasterCharts.WithBarcodes(chart, barcodes, sliders.Select(s => TintOf(s.CurrentLevel)).ToList(), _compareHi, pick);
    }

    // =====================================================================
    //  MASTER REPEATABILITY
    // =====================================================================

    private async void Range_Click(object sender, RoutedEventArgs e) => await RunRangeAsync();

    private async Task RunRangeAsync()
    {
        if (_busy || !SourceOk) return;
        OpenSection(RangeExpander);                          // COLLAPSE-RUN

        if (RangeStart.SelectedDate is not DateTime start || RangeEnd.SelectedDate is not DateTime end)
        {
            ShowStatus(RangeStatus, "Choose a valid Start date and End date.", Res("BadBrush"));
            return;
        }
        if (start > end)
        {
            ShowStatus(RangeStatus, "The Start date must not be later than the End date.", Res("BadBrush"));
            return;
        }

        SetBusy(true);
        var folder = SourceFolder;
        bool byShift = ModeShift.IsChecked == true;
        var shiftFilter = ShiftOf(RangeShift);
        var recipePick = RecipeBox.Chosen(RangeRecipe);      // Sheet5 #182 (blangko = pinakabagong recipe)
        var shifts = _settings.Shifts ?? new ShiftTimes();
        RangePanel.Visibility = Visibility.Collapsed;
        ShowStatus(RangeStatus, "Reading Calibration files...", Res("MutedBrush"));

        try
        {
            var progress = new Progress<string>(m => ShowStatus(RangeStatus, m, Res("MutedBrush")));
            var run = await Task.Run(() => ErrorTrap.Run("Calibration Repeatability", () =>
            {
                var r = CalibrationAnalysis.AnalyzeRange(folder, start, end, progress);
                CalibrationAnalysis.ApplyShiftFilter(r, shiftFilter, shifts);
                CalibrationAnalysis.ApplyRecipeFilter(r, d => RecipeHistory.At(_settings, d), recipePick);      // Sheet5 #182
                return byShift ? CalibrationAnalysis.ApplyShiftMode(r, shifts) : r;
            }));
            if (!run.Ok)
            {
                ShowStatus(RangeStatus, run.Error!, Res("BadBrush"));
                return;
            }

            _rangeShift = shiftFilter;
            _rangeEnd = end;
            ShowRange(run.Value!);
            AddStat(RangeStatPanel, "Shift", ShiftLabel(shiftFilter));
            if (run.Value!.Recipe.Length > 0) AddStat(RangeStatPanel, "Recipe", run.Value.Recipe);      // Sheet5 #182
            ShowStatus(RangeStatus, run.Value.RecipeNote, run.Value.RecipeNote.Length > 0 ? Res("MutedBrush") : null);

            _state.RangeActive = true;
            _state.RangeStart = start;
            _state.RangeEnd = end;
            _state.RangeByShift = byShift;
            _state.RangeShiftIndex = Math.Max(0, RangeShift.SelectedIndex);
            SaveState();
        }
        catch (Exception ex)
        {
            ShowStatus(RangeStatus, ErrorText(ex), Res("BadBrush"));
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ShowRange(RangeResult r)
    {
        _range = r;
        _rangeHi = -1;
        ShowStatus(RangeExportStatus, "", null);
        var st = r.Stats;
        RangeStatPanel.Children.Clear();
        AddStat(RangeStatPanel, "Status", st.Status, StatusBrush(st.Status));
        AddStat(RangeStatPanel, "Repeatability", st.Score.ToString("F2", CultureInfo.InvariantCulture) + "%");
        AddStat(RangeStatPanel, "Avg diff", N(st.AverageDifference));
        AddStat(RangeStatPanel, "Worst slider", string.IsNullOrEmpty(st.WorstBarcode) ? "-" : st.WorstBarcode);
        AddStat(RangeStatPanel, "Max diff", N(st.MaxDifference));
        AddStat(RangeStatPanel, "Actual AVG", N(st.ActualAverage));
        AddStat(RangeStatPanel, "Master AVG", N(st.MasterAverage));
        AddStat(RangeStatPanel, "Difference", N(st.Difference));
        AddStat(RangeStatPanel, "Records", r.RecordCount.ToString());
        AddStat(RangeStatPanel, "Range", $"{r.StartDate:yyyy-MM-dd} to {r.EndDate:yyyy-MM-dd}");
        AddStat(RangeStatPanel, "Mode", r.ByShift ? "Latest per shift" : "All data points");

        var note = $"{r.MasterFileCount} Calibration file(s) of {r.FileCount} CSV file(s) in the range" +
                   (r.UnreadableCount > 0 ? $"; {r.UnreadableCount} unreadable." : ".") +
                   (r.MasterDate.HasValue ? $" Master shown: latest record ({MasterCsv.FormatDateTime(r.MasterDate.Value, true)}); each record is compared with its own Master." : "");

        // mga file na nilaktawan (hindi tugma ang barcode, o mali ang barcode)
        if (r is CalibrationRangeResult cr)
        {
            if (cr.SkippedFiles.Count > 0)
                note += $"\n{cr.SkippedFiles.Count} file(s) skipped because the barcodes do not match the others: " +
                        string.Join(" | ", cr.SkippedFiles.Select(f => $"{f.Name} ({f.BarcodeCount} barcodes, {f.Overlap:P0} match)"));
            if (cr.BarcodeRejected.Count > 0)
                note += $"\n{cr.BarcodeRejected.Count} file(s) skipped because of a wrong barcode: " +
                        string.Join(" | ", cr.BarcodeRejected.Select(f => $"{f.Name} ({f.Reason})"));
        }
        RangeNote.Text = note;

        RangeGrid.ItemsSource = st.PerBarcode.Select(b => new RangeRow
        {
            Barcode = b.Barcode, Master = N(b.Master),
            ActualAvg = N(b.ActualAverage), ActualBrush = CellBrush(MasterAnalysis.ClassifyDeviation(b.ActualAverage, b.Master)),
            AvgDiff = N(b.AverageDifference),
            MaxDiff = N(b.MaxDifference),
            MaxBrush = CellBrush(b.MaxDifference.HasValue ? MasterAnalysis.ClassifyDeviation(b.MaxDifference, 0) : DeviationLevel.None)
        }).ToList();

        DrawRangeChart();
        RangePanel.Visibility = Visibility.Visible;
    }

    private FrameworkElement BuildRangeChart(RangeResult r, int hi, Action<int>? pick)
    {
        // line chart: isang linya kada record + MASTER (pinakahuling MAX_LINES lang)
        var shown = r.Columns.Skip(Math.Max(0, r.Columns.Count - MasterConfig.RangeMaxLines)).ToList();
        var series = shown.Select((col, i) => new ChartSeries
        {
            Name = col.Shift != null ? $"{col.ShiftDay} {col.Shift}" : col.Key,
            Color = MasterCharts.Palette[i % MasterCharts.Palette.Length],
            Values = col.Values, Thickness = 1.6
        }).ToList();
        series.Add(new ChartSeries { Name = "MASTER", Color = MasterCharts.Hex("#1B2229"), Values = r.Master, Dashed = true, Thickness = 2.4 });

        return MasterCharts.Lines(
            (string.IsNullOrWhiteSpace(_settings.SenderName) ? "" : _settings.SenderName + " ") + "Calibration Repeatability",
            r.Barcodes, series, "Reading", hi, pick);
    }

    private void DrawRangeChart()
    {
        if (_range == null) return;
        var r = _range;
        Action<int> pick = i => { _rangeHi = _rangeHi == i ? -1 : i; DrawRangeChart(); };
        var chart = BuildRangeChart(r, _rangeHi, pick);

        // barcodes sa ilalim ng chart (kulay ayon sa Actual Avg vs Master)
        var tints = r.Barcodes.Select(b =>
        {
            var s = r.Stats.PerBarcode.FirstOrDefault(x => x.Barcode == b);
            return s == null ? null : TintOf(MasterAnalysis.ClassifyDeviation(s.ActualAverage, s.Master));
        }).ToList();
        RangeChart.Content = MasterCharts.WithBarcodes(chart, r.Barcodes, tints, _rangeHi, pick);
    }

    // =====================================================================
    //  EXPORT TO EXCEL (XLSX sa Saving path at Server path)
    // =====================================================================

    private void ShowExportResult(TextBlock target, ExportResult res)
    {
        if (res.Errors.Count == 0)
        {
            ShowStatus(target, "Saved:\n" + string.Join("\n", res.Files), Res("OkBrush"));
            return;
        }
        var text = (res.Files.Count > 0 ? "Saved:\n" + string.Join("\n", res.Files) + "\n" : "") +
                   "Not saved:\n" + string.Join("\n", res.Errors);
        ShowStatus(target, text, res.Files.Count > 0 ? Res("WarnBrush") : Res("BadBrush"));
    }

    // Master Correl na nasa screen (kasama ang Compare sliders kung napindot na) -> XLSX
    private void CorrelExport_Click(object sender, RoutedEventArgs e)
    {
        if (_latest == null) return;
        try
        {
            var shiftName = ShiftAssigner.NameFor(_latest.RecordDate, Shifts);
            byte[]? png = null, comparePng = null;
            string? pictureError = null;
            try
            {
                png = MasterCharts.ToPng(BuildCorrelChart(_latest, -1));
                if (_compare != null) comparePng = MasterCharts.ToPng(BuildCompareChart(-1, null)!);
            }
            catch (Exception ex) { pictureError = ex.Message; }

            ShowExportResult(CorrelExportStatus, ExportService.ExportCorrel(_settings, "Calibration", _latestDate, shiftName, _latest, _compare, png, comparePng));
            if (pictureError != null) CorrelExportStatus.Text += "\nThe chart picture could not be saved: " + pictureError;
        }
        catch (Exception ex)
        {
            ShowStatus(CorrelExportStatus, ErrorText(ex), Res("BadBrush"));
        }
    }

    // buksan sa Explorer ang Saving path at Server path (naka-select ang file kung nandoon na)
    private void CorrelOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_latest == null) return;
        try
        {
            var shiftName = ShiftAssigner.NameFor(_latest.RecordDate, Shifts);
            ShowOpenResult(CorrelExportStatus, ExportService.OpenLocations(_settings, false, "Calibration", _latestDate, shiftName));
        }
        catch (Exception ex)
        {
            ShowStatus(CorrelExportStatus, ErrorText(ex), Res("BadBrush"));
        }
    }

    private void RangeOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_range == null) return;
        try
        {
            ShowOpenResult(RangeExportStatus, ExportService.OpenLocations(_settings, true, "Calibration", _rangeEnd, ShiftLabel(_rangeShift)));
        }
        catch (Exception ex)
        {
            ShowStatus(RangeExportStatus, ErrorText(ex), Res("BadBrush"));
        }
    }

    private void ShowOpenResult(TextBlock target, ExportResult res)
    {
        if (res.Errors.Count == 0) { ShowStatus(target, "Opened:\n" + string.Join("\n", res.Files), Res("OkBrush")); return; }
        ShowStatus(target, string.Join("\n", res.Errors), res.Files.Count > 0 ? Res("WarnBrush") : Res("BadBrush"));
    }

    private void RangeExport_Click(object sender, RoutedEventArgs e)
    {
        if (_range == null) return;
        try
        {
            byte[]? png = null;
            string? pictureError = null;
            try { png = MasterCharts.ToPng(BuildRangeChart(_range, -1, null)); }
            catch (Exception ex) { pictureError = ex.Message; }

            ShowExportResult(RangeExportStatus, ExportService.ExportRepeat(_settings, "Calibration", _rangeEnd, ShiftLabel(_rangeShift), _range, png));
            if (pictureError != null) RangeExportStatus.Text += "\nThe chart picture could not be saved: " + pictureError;
        }
        catch (Exception ex)
        {
            ShowStatus(RangeExportStatus, ErrorText(ex), Res("BadBrush"));
        }
    }

    // =====================================================================
    //  S4-06a: AUTO CALIBRATION REPEATABILITY (Lunes, Morning / Night; kumpleto na ang Master at Calibration ng shift)
    //  Ang compute at export ay ang dati (RunRangeAsync, ExportService.ExportRepeat); Latest per shift ang Data points.
    // =====================================================================

    private void ShowAutoRepeat(int pct, string text, Action<int, string> report)
    {
        AutoRepeatPanel.Visibility = Visibility.Visible;
        AutoRepeatText.Text = text;
        AutoRepeatBar.Value = pct;
        report(pct, text);
    }

    public async Task<AutoRepeatOutcome> AutoRepeatAsync(DateTime shiftDay, string shiftName, Action<int, string> report)
    {
        var o = new AutoRepeatOutcome { Kind = "Calibration" };
        string label = "Calibration Repeatability (auto)";
        try
        {
            for (int i = 0; i < 60 && _busy; i++) await Task.Delay(500);      // hintayin ang tinatapos pa ng user
            if (_busy) { o.Error = "The Calibration page is busy."; return o; }
            if (!SourceOk) { o.Error = "Data source 1 is not available."; return o; }
            OpenSection(RangeExpander);                      // COLLAPSE-RUN: auto repeatability (progress bar)

            // Range: hanggang ngayon (ang Night na lampas hatinggabi ay may file sa susunod na araw); Latest per shift, iisang shift
            var end = DateTime.Today;
            RangeEnd.SelectedDate = end;
            RangeStart.SelectedDate = end.AddDays(-MasterConfig.RangeDefaultDays);
            ModeShift.IsChecked = true;
            RangeRecipe.SelectedIndex = 0;      // Sheet5 #182: auto = pinakabagong recipe
            foreach (var item in RangeShift.Items.OfType<ComboBoxItem>())
                if ((item.Tag as string) == shiftName) RangeShift.SelectedItem = item;

            _range = null;
            ShowAutoRepeat(10, label + "... reading files 10%", report);
            await RunRangeAsync();
            var r = _range;
            if (r == null)
            {
                o.Error = string.IsNullOrWhiteSpace(RangeStatus.Text) ? "No Calibration Repeatability result." : RangeStatus.Text;
                ShowAutoRepeat(100, label + ": failed", report);
                return o;
            }

            ShowAutoRepeat(70, label + "... saving 70%", report);
            byte[]? png = null;
            string? pictureError = null;
            try { png = MasterCharts.ToPng(BuildRangeChart(r, -1, null)); }
            catch (Exception ex) { pictureError = ex.Message; }

            // pangalan ng file = araw at pangalan ng shift (hindi ang petsa ng ngayon)
            var exported = ExportService.ExportRepeat(_settings, "Calibration", shiftDay.Date, shiftName, r, png);
            ShowExportResult(RangeExportStatus, exported);
            if (pictureError != null) RangeExportStatus.Text += "\nThe chart picture could not be saved: " + pictureError;

            o.Status = r.Stats.Status;
            o.Score = r.Stats.Score;
            o.WorstBarcode = r.Stats.WorstBarcode ?? "";
            if (exported.Files.Count == 0)
            {
                o.Error = string.Join("; ", exported.Errors);
                ShowAutoRepeat(100, label + ": not saved", report);
                return o;
            }

            o.Done = true;
            ShowAutoRepeat(100, label + ": Done 100% (" + o.Status + ")", report);
            return o;
        }
        catch (Exception ex)
        {
            o.Error = ex.Message;
            ErrorTrap.Log("Auto Calibration Repeatability", ex);
            return o;
        }
        finally
        {
            _ = HideAutoRepeatLater();
        }
    }

    private async Task HideAutoRepeatLater()
    {
        await Task.Delay(6000);
        AutoRepeatPanel.Visibility = Visibility.Collapsed;
    }
}
