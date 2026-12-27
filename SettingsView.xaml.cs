using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace BMWW;

public class PathItem : CheckedPathVm
{
    /// <summary>True lang sa "Saving path" row - ito ang chine-check para sa existing settings file.</summary>
    public bool IsSavingPath { get; set; }

    /// <summary>True kung ito ang row na itinuro (hal. galing sa link sa Search Files).</summary>
    public bool IsHighlighted { get; set; }

    /// <summary>True kung puwedeng blangko (Data source 4: master unit).</summary>
    public bool IsOptional { get; set; }
}

/// <summary>Isang row ng Trend limits sa form: UCL, CL, LCL bilang text, at flag kung mali ang cell.</summary>
public class TrendRowVm : INotifyPropertyChanged
{
    private string _ucl = "", _cl = "", _lcl = "";
    private bool _uclBad, _clBad, _lclBad;

    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>Placeholder (sample lang, hindi laman) ng path box ayon sa Label.</summary>
    public string Hint => Label switch
    {
        "Server path" => @"e.g. \\SERVER01\BMWW",
        "Saving path" => @"e.g. D:\BMWW\Saving",
        "Send to path" => @"e.g. \\SERVER01\BMWW\SendTo",
        "Data source 1" => @"e.g. D:\Machine\Data\Master",
        "Data source 2" => @"e.g. D:\Machine\Data\Lot_DS2",
        "Data source 3" => @"e.g. D:\Machine\Data\Lot_DS3",
        "Data source 4" => @"e.g. D:\Machine\Data\MasterUnit (optional)",
        "Data source 5" => @"e.g. D:\Machine\Recipe  (folder of Current.ini)",
        _ => "",
    };

    // pag may tinype ulit ang user, mawawala ang pulang frame ng cell na iyon
    public string Ucl { get => _ucl; set { _ucl = value; UclBad = false; Raise(nameof(Ucl)); } }
    public string Cl  { get => _cl;  set { _cl = value;  ClBad = false;  Raise(nameof(Cl)); } }
    public string Lcl { get => _lcl; set { _lcl = value; LclBad = false; Raise(nameof(Lcl)); } }

    public bool UclBad { get => _uclBad; set { _uclBad = value; Raise(nameof(UclBad)); } }
    public bool ClBad  { get => _clBad;  set { _clBad = value;  Raise(nameof(ClBad)); } }
    public bool LclBad { get => _lclBad; set { _lclBad = value; Raise(nameof(LclBad)); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class SettingsView : UserControl
{
    /// <summary>Icon rail (layout 6): isang page lang ang nakikita.</summary>
    private void Rail_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.RadioButton { Parent: System.Windows.Controls.Panel rail }) return;
        foreach (var b in rail.Children.OfType<System.Windows.Controls.RadioButton>())
            if (b.Tag is UIElement page) page.Visibility = b.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Lumipat muna sa page ng field bago mag-scroll (para kita ang may mali).</summary>
    private void Reveal(FrameworkElement el)
    {
        (PageOthers.IsAncestorOf(el) ? RailOthers : RailPaths).IsChecked = true;
        UpdateLayout();
        el.BringIntoView();
    }

    private List<PathItem> _items = new();
    private List<TrendRowVm> _trendRows = new();
    private readonly TrendRowVm _masterRow = new() { Key = "masterUnit", Label = "Master unit" };       // MU-LIMIT
    private string _lastChecked = "";     // huling Saving path na na-check (para hindi paulit-ulit)

    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };       // S4-09 / S4-29: icon, smooth hover, lalim, fade-in
    }

    private string _tagsToClear = "";       // T15: nakabinbin pa mula sa dating Save

    /// <summary>Ilagay ang kasalukuyang settings sa form (tinatawag tuwing bubuksan ang Settings page).</summary>
    public void Load(AppSettings s, double baseDelayMs = 0, string? highlightLabel = null)
    {
        _items = new List<PathItem>
        {
            new() { Label = "Server path",   Value = s.ServerPath },
            new() { Label = "Saving path",   Value = s.SavingPath, IsSavingPath = true },
            new() { Label = "Send to path",  Value = s.SendToPath },
            new() { Label = "Data source 1", Value = s.DataSource1 },
            new() { Label = "Data source 2", Value = s.DataSource2 },
            new() { Label = "Data source 3", Value = s.DataSource3 },
            new() { Label = "Data source 4", Value = s.DataSource4, IsOptional = true },
            new() { Label = "Data source 5", Value = s.DataSource5 },     // Sheet5: folder ng Current.ini (recipe); required tulad ng Data source 1-3
        };

        if (highlightLabel != null)
            foreach (var it in _items) it.IsHighlighted = it.Label == highlightLabel;

        // ang laman ng form ay galing na sa settings, hindi na kailangang i-check ulit
        _lastChecked = (s.SavingPath ?? "").Trim();
        CheckText.Visibility = Visibility.Collapsed;

        SenderNameBox.Text = s.SenderName ?? "";
        UpdateSenderFolderText();
        RecheckAll();

        // Trend limits: isang row kada value; ang laman ay galing sa settings
        _trendRows = TrendMetrics.List
            .Select(m => new TrendRowVm { Key = m.Key, Label = m.Label })
            .ToList();
        ApplyTrendAndShift(s);

        Motion.FadeIn(IntroText, baseDelayMs);
        Motion.Reload(LocationList, _items.Take(3).ToList(), baseDelayMs);        // server, saving, send to
        Motion.Reload(SourceList, _items.Skip(3).ToList(), baseDelayMs + 3 * 55); // data source 1-3
        Motion.Reload(TrendList, _trendRows, baseDelayMs + 6 * 55);               // trend limits
        Motion.Reload(MasterUnitList, new List<TrendRowVm> { _masterRow }, baseDelayMs + 12 * 55);   // master unit limits
        Motion.FadeIn(ShiftSheet, baseDelayMs + 12 * 55);                         // shift

        if (highlightLabel != null) ScrollToHighlight();
        RefreshGamesLockState();
    }

    /// <summary>Ipakita sa screen ang naka-highlight na row (pagkatapos mabuo ang list).</summary>
    private void ScrollToHighlight()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            int i = _items.FindIndex(x => x.IsHighlighted);
            if (i is >= 0 and < 3 && LocationList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement row)
                Reveal(row);
        }));
    }

    // ---------- trend limits at shift ----------

    private static string Fmt(double? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>Ilagay ang trend limits at shift ng <paramref name="s"/> sa form (sa mga row at box na bukas na).</summary>
    private void ApplyTrendAndShift(AppSettings s)
    {
        s.Normalize();

        foreach (var row in _trendRows)
        {
            var limit = s.TrendLimits[row.Key];
            row.Ucl = Fmt(limit.Ucl);
            row.Cl  = Fmt(limit.Cl);
            row.Lcl = Fmt(limit.Lcl);
        }

        var mu = s.MasterUnitLimits ?? new TrendLimit();                       // MU-LIMIT
        _masterRow.Ucl = Fmt(mu.Ucl);
        _masterRow.Cl  = Fmt(mu.Cl);
        _masterRow.Lcl = Fmt(mu.Lcl);

        DayStartBox.Text   = SettingsRules.FormatClock12(s.Shifts.DayStart);
        DayEndBox.Text     = SettingsRules.FormatClock12(s.Shifts.DayEnd);
        NightStartBox.Text = SettingsRules.FormatClock12(s.Shifts.NightStart);
        NightEndBox.Text   = SettingsRules.FormatClock12(s.Shifts.NightEnd);
        ClearShiftErrors();

        ManualMaintBox.IsChecked = s.ManualUnderMaint;
        ManualMaintReasonBox.Text = s.ManualMaintReason ?? "";                 // Sheet4 #10
        _loadedManual = s.ManualUnderMaint;
        _loadedMaintSince = s.ManualMaintSince;
        _loadedSettings = s;
        ManualMaintSinceText.Text = s.ManualUnderMaint && s.ManualMaintSince.HasValue
            ? "Under-maint since " + s.ManualMaintSince.Value.ToString("yyyy-MM-dd hh:mm tt", System.Globalization.CultureInfo.InvariantCulture) : "";
        RefreshClearAutoMaint(s);
        AlarmWindowsBox.Text = s.AlarmWindows ?? "";
        AutoContinueWindowsBox.Text = s.AutoContinueWindows ?? "";
        AutoContinueButtonsBox.Text = s.AutoContinueButtons ?? "";
        AutoLotWindowsBox.Text = s.AutoLotWindows ?? "";
        AutoLotButtonsBox.Text = s.AutoLotButtons ?? "";
        SoundOnBox.IsChecked = s.SoundOn;
        VoiceOnBox.IsChecked = s.VoiceOn;
        LoadAutoCaptureRules(s.AutoCaptureWindows);
        AutoMaintWindowsBox.Text = s.AutoMaintWindows ?? "";
        RecipeKeyBox.Text = string.IsNullOrWhiteSpace(s.RecipeKey) ? "HostRecipe" : s.RecipeKey;
        RecipeSeparatorBox.Text = string.IsNullOrEmpty(s.RecipeSeparator) ? "_" : s.RecipeSeparator;
        RecipeBarTypesBox.Text = s.RecipeBarTypes ?? "";
        RecipeTestText.Text = "";
        TagListBox.Text = s.TagListApplied ? (s.TagList ?? "") : string.Join("\n", LotConfig.DefaultExtraTags);       // T15
        TagModeAllBox.IsChecked = string.Equals(s.TagMode, "ALL", StringComparison.OrdinalIgnoreCase);
        TagModeNewBox.IsChecked = TagModeAllBox.IsChecked != true;
        _tagsToClear = s.TagsToClear ?? "";

        var cl = s.Cleanup ?? new CleanupSettings();
        CleanupOnBox.IsChecked = cl.Enabled;
        CleanupSavingBox.Text = cl.SavingDays.ToString(CultureInfo.InvariantCulture);
        CleanupServerBox.Text = cl.ServerDays.ToString(CultureInfo.InvariantCulture);
        CleanupHoursBox.Text = cl.EveryHours.ToString(CultureInfo.InvariantCulture);
        CleanupUnitBox.SelectedIndex = Math.Max(0, Array.IndexOf(CleanupSettings.Units, cl.EveryUnit));
        CleanupLotBox.Text = cl.LotDays.ToString(CultureInfo.InvariantCulture);
    }

    private void ClearShiftErrors()
    {
        foreach (var frame in new[] { DayStartFrame, DayEndFrame, NightStartFrame, NightEndFrame })
            frame.BorderBrush = Brushes.Transparent;
    }

    // ---------- path checker (Found / Not found / Cannot connect / Protected) ----------

    private void RecheckAll()
    {
        foreach (var it in _items) _ = it.RecheckAsync();
    }

    // ---------- sender name ----------

    private void UpdateSenderFolderText()
    {
        var server = _items.Count > 0 ? _items[0].Value : "";
        var folder = SettingsRules.BuildSenderFolder(server, SenderNameBox.Text);
        SenderFolderText.Text = folder ?? "—";
        SenderFolderText.ToolTip = folder;
    }

    private void SenderName_TextChanged(object sender, TextChangedEventArgs e)
    {
        // pag may tinype ulit ang user, mawawala ang pulang frame
        SenderNameFrame.BorderBrush = Brushes.Transparent;
        UpdateSenderFolderText();
    }

    private void Shift_TextChanged(object sender, TextChangedEventArgs e)
    {
        // pag may tinype ulit ang user, mawawala ang pulang frame ng box na iyon
        if (((FrameworkElement)sender).Parent is Border frame)
            frame.BorderBrush = Brushes.Transparent;
    }

    // ---------- Sheet4 #10: manual under-maint (reason + oras) at CLEAR UNDER-MAINT (2 FAIL) ----------
    private bool _loadedManual;
    private DateTime? _loadedMaintSince;
    private AppSettings? _loadedSettings;

    private void RefreshClearAutoMaint(AppSettings s)
    {
        var d = MachineStatusStore.Load(s);
        bool auto = d.State == MachineStatusRules.UnderMaint && !d.Manual && d.FailCount >= MachineStatusRules.FailsForUnderMaint;
        ClearAutoMaintBtn.IsEnabled = auto;
        ClearAutoMaintText.Text = auto ? "Now under-maint: " + d.Reason
            : d.State == MachineStatusRules.UnderMaint && !d.Manual ? "Now under-maint: " + d.Reason
            : d.State == MachineStatusRules.UnderMaint ? "Under-maint is manual: turn off the checkbox above and Save." : "This machine is not under-maint because of failed Masters.";
    }

    // ---- Sheet 5: Auto capture rules (Window title + "Ilalagay sa") ----

    private void LoadAutoCaptureRules(string? raw)
    {
        AutoCaptureRulesPanel.Children.Clear();
        foreach (var r in AutoCaptureRule.Parse(raw)) AddAutoCaptureRow(r.Title, r.Target, r.When);
    }

    private string SaveAutoCaptureRules()
    {
        var rules = new List<AutoCaptureRule>();
        foreach (Grid row in AutoCaptureRulesPanel.Children.OfType<Grid>())
        {
            var title = row.Children.OfType<TextBox>().FirstOrDefault()?.Text.Trim() ?? "";
            var target = (row.Children.OfType<ComboBox>().FirstOrDefault()?.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            var when = (row.Children.OfType<ComboBox>().LastOrDefault()?.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            if (title.Length > 0) rules.Add(new AutoCaptureRule { Title = title, Target = target, When = when });
        }
        return AutoCaptureRule.Serialize(rules);
    }

    private void AddAutoCaptureRule_Click(object sender, RoutedEventArgs e) => AddAutoCaptureRow("", "");

    private void AddAutoCaptureRow(string title, string target, string when = "")
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

        var titleBox = new TextBox { Text = title, MaxLength = 200, ToolTip = "Window title (or part of it)", Margin = new Thickness(0, 0, 8, 0) };
        Hint.SetText(titleBox, "e.g. Measurement Result");
        var combo = new ComboBox { Margin = new Thickness(0, 0, 8, 0), ToolTip = "Where the picture goes" };
        foreach (var (key, label) in EndorsementCapture.Targets)
        {
            var item = new ComboBoxItem { Content = key.Length == 0 ? label : label, Tag = key };
            combo.Items.Add(item);
            if (key == AutoCaptureRule.NormalizeTarget(target)) combo.SelectedItem = item;
        }
        if (combo.SelectedItem == null) combo.SelectedIndex = 0;

        var whenBox = new ComboBox { Margin = new Thickness(0, 0, 8, 0), ToolTip = "Capture only when this was measured" };
        foreach (var (key, label) in new[] { ("", "Any measurement"), ("master", "Master"), ("calibration", "Calibration"), ("lot", "Lot tracking") })
            whenBox.Items.Add(new ComboBoxItem { Content = label, Tag = key });
        whenBox.SelectedItem = whenBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == AutoCaptureRule.NormalizeWhen(when)) ?? whenBox.Items[0];

        var test = new Button { Content = "Test rule", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        var remove = new Button { Content = "Remove", Style = (Style)FindResource("GhostButton"), Padding = new Thickness(12, 4, 12, 4) };
        test.Click += (_, _) =>
        {
            var key = (combo.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            var message = AutoCapture.Test(titleBox.Text, key, out var preview);
            ShowAutoCaptureTest(message, preview);
        };
        remove.Click += (_, _) => AutoCaptureRulesPanel.Children.Remove(row);

        Grid.SetColumn(titleBox, 0); Grid.SetColumn(combo, 1); Grid.SetColumn(whenBox, 2); Grid.SetColumn(test, 3); Grid.SetColumn(remove, 4);
        row.Children.Add(titleBox); row.Children.Add(combo); row.Children.Add(whenBox); row.Children.Add(test); row.Children.Add(remove);
        AutoCaptureRulesPanel.Children.Add(row);
    }


    private void ShowAutoCaptureTest(string message, System.Windows.Media.Imaging.BitmapSource? preview)
    {
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        if (preview != null)
            panel.Children.Add(new Image { Source = preview, Stretch = Stretch.Uniform, MaxHeight = 420, HorizontalAlignment = HorizontalAlignment.Left });
        var ok = new Button { Content = "OK", IsDefault = true, IsCancel = true, Padding = new Thickness(24, 4, 24, 4), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(ok);
        var dialog = new Window
        {
            Title = "Auto capture - Test rule",
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            SizeToContent = SizeToContent.WidthAndHeight,
            MaxWidth = 760,
            MaxHeight = 640,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Window.GetWindow(this),
            ShowInTaskbar = false
        };
        ok.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
    }

    private void ClearAutoMaint_Click(object sender, RoutedEventArgs e)
    {
        var s = _loadedSettings;
        if (s == null) return;
        var owner = Window.GetWindow(this);
        var ask = MessageBox.Show(owner,
            "Clear the under-maint of this machine?\n\nThe machine goes back to OPERATIONAL even if no Master has passed yet. Do this only after the repair is done.",
            "CLEAR UNDER-MAINT", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;
        try
        {
            MachineStatusStore.ClearAuto(s);
            RefreshClearAutoMaint(s);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Clear under-maint", ex);
            MessageBox.Show(owner, "Cannot clear the under-maint:\n" + ex.Message, "CLEAR UNDER-MAINT", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ResetShift_Click(object sender, RoutedEventArgs e)
    {
        var d = new ShiftTimes();    // ang default na oras
        DayStartBox.Text   = SettingsRules.FormatClock12(d.DayStart);
        DayEndBox.Text     = SettingsRules.FormatClock12(d.DayEnd);
        NightStartBox.Text = SettingsRules.FormatClock12(d.NightStart);
        NightEndBox.Text   = SettingsRules.FormatClock12(d.NightEnd);
        ClearShiftErrors();
    }

    private static bool Fail(Window? owner, string message)
    {
        MessageBox.Show(owner, message, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    /// <summary>MU-LIMIT: sinusuri ang Master unit limits (numero lang, UCL >= CL >= LCL; puwedeng blangko).</summary>
    private bool TryReadMasterUnit(Window? owner, out TrendLimit limit)
    {
        limit = new TrendLimit();
        var r = _masterRow;
        r.UclBad = r.ClBad = r.LclBad = false;
        const string notNumber = ": numero lang ang puwede (hal. 62.5).";
        if (!SettingsRules.TryParseLimit(r.Ucl, out var ucl))
        { r.UclBad = true; Reveal(MasterUnitList); return Fail(owner, "Master unit UCL" + notNumber); }
        if (!SettingsRules.TryParseLimit(r.Cl, out var cl))
        { r.ClBad = true; Reveal(MasterUnitList); return Fail(owner, "Master unit CL" + notNumber); }
        if (!SettingsRules.TryParseLimit(r.Lcl, out var lcl))
        { r.LclBad = true; Reveal(MasterUnitList); return Fail(owner, "Master unit LCL" + notNumber); }
        var parsed = new TrendLimit { Ucl = ucl, Cl = cl, Lcl = lcl };
        if (!SettingsRules.IsOrdered(parsed))
        {
            r.UclBad = r.ClBad = r.LclBad = true;
            Reveal(MasterUnitList);
            return Fail(owner, "Master unit: dapat UCL ay hindi bababa sa CL, at ang CL ay hindi bababa sa LCL.");
        }
        limit = parsed;
        return true;
    }

    /// <summary>Sinusuri ang Trend limits: numero lang, at UCL >= CL >= LCL. Pinupulahan ang cell na mali.</summary>
    private bool TryReadTrend(Window? owner, out Dictionary<string, TrendLimit> limits)
    {
        limits = new Dictionary<string, TrendLimit>();
        foreach (var row in _trendRows) row.UclBad = row.ClBad = row.LclBad = false;

        var parsed = new Dictionary<string, TrendLimit>();
        foreach (var row in _trendRows)
        {
            const string notNumber = ": numero lang ang puwede (hal. 0.5 o -2).";

            if (!SettingsRules.TryParseLimit(row.Ucl, out var ucl))
            { row.UclBad = true; Reveal(TrendList); return Fail(owner, row.Label + " UCL" + notNumber); }
            if (!SettingsRules.TryParseLimit(row.Cl, out var cl))
            { row.ClBad = true; Reveal(TrendList); return Fail(owner, row.Label + " CL" + notNumber); }
            if (!SettingsRules.TryParseLimit(row.Lcl, out var lcl))
            { row.LclBad = true; Reveal(TrendList); return Fail(owner, row.Label + " LCL" + notNumber); }

            parsed[row.Key] = new TrendLimit { Ucl = ucl, Cl = cl, Lcl = lcl };
        }

        string? firstOrderError = null;
        foreach (var row in _trendRows)
        {
            if (SettingsRules.IsOrdered(parsed[row.Key])) continue;
            row.UclBad = row.ClBad = row.LclBad = true;
            firstOrderError ??= row.Label + ": dapat UCL ay hindi bababa sa CL, at ang CL ay hindi bababa sa LCL.";
        }
        if (firstOrderError != null)
        {
            Reveal(TrendList);
            return Fail(owner, firstOrderError);
        }

        limits = parsed;
        return true;
    }

    /// <summary>Sinusuri ang apat na oras ng shift (hh:mm:ss AM/PM at ang tamang ayos). Pinupulahan ang box na mali.</summary>
    private bool TryReadShift(Window? owner, out ShiftTimes shifts)
    {
        shifts = new ShiftTimes
        {
            DayStart   = SettingsRules.ToStored24(DayStartBox.Text),
            DayEnd     = SettingsRules.ToStored24(DayEndBox.Text),
            NightStart = SettingsRules.ToStored24(NightStartBox.Text),
            NightEnd   = SettingsRules.ToStored24(NightEndBox.Text),
        };
        ClearShiftErrors();

        if (SettingsRules.ValidateShift(shifts, out var error)) return true;

        TextBox[] boxes = { DayStartBox, DayEndBox, NightStartBox, NightEndBox };
        Border[] frames = { DayStartFrame, DayEndFrame, NightStartFrame, NightEndFrame };

        // mali ang anyo -> ang mga box na iyon lang; tama ang anyo pero mali ang ayos -> lahat
        var bad = Enumerable.Range(0, 4)
            .Where(i => SettingsRules.ParseTime(boxes[i].Text.Trim()) is null)
            .ToList();
        if (bad.Count == 0) bad = new List<int> { 0, 1, 2, 3 };

        var badBrush = (Brush)FindResource("BadBrush");
        foreach (var i in bad) frames[i].BorderBrush = badBrush;

        Reveal(boxes[bad[0]]);
        boxes[bad[0]].Focus();
        return Fail(owner, error);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is not PathItem item) return;

        var dlg = new OpenFolderDialog { Title = $"Choose folder: {item.Label}" };
        if (Directory.Exists(item.Value)) dlg.InitialDirectory = item.Value;

        if (dlg.ShowDialog(Window.GetWindow(this)) == true)
        {
            item.Value = dlg.FolderName;
            _ = item.RecheckAsync();
            UpdateSenderFolderText();
            if (item.IsSavingPath) CheckSavingPath();
            if (ReferenceEquals(item, _items[0])) RefreshGamesLockState();      // ibang Server path = ibang lock file
        }
    }

    // ---------- settings checker ----------

    /// <summary>Pag na-type na ang Saving path at umalis na ang cursor: i-check kung may settings file doon.</summary>
    private void Path_LostFocus(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not PathItem item) return;

        _ = item.RecheckAsync();       // checker ng bawat path
        UpdateSenderFolderText();      // nagbago ang Server path -> nagbago ang Sender folder

        if (item.IsSavingPath) CheckSavingPath();
    }

    /// <summary>
    /// Kung may naka-save nang settings sa Saving path -> i-load sa form.
    /// Kung wala pa -> sabihin sa user na mag-setup at mag-Save para magawa ang settings json.
    /// </summary>
    private void CheckSavingPath()
    {
        var item = _items.FirstOrDefault(i => i.IsSavingPath);
        if (item == null) return;

        var dir = (item.Value ?? "").Trim();
        if (dir.Length == 0)
        {
            _lastChecked = "";
            CheckText.Visibility = Visibility.Collapsed;
            return;
        }
        if (string.Equals(dir, _lastChecked, StringComparison.OrdinalIgnoreCase)) return;
        _lastChecked = dir;

        switch (SettingsService.CheckAt(dir, out var found, out var error))
        {
            case SettingsCheck.Found:
                ApplyFound(found!);
                break;

            case SettingsCheck.NotFound:
                ShowCheck("No settings file in this Saving path yet. Fill in the other folders, " +
                          "then Save to create BMWW_settings.json.", "WarnBrush");
                break;

            case SettingsCheck.Unreadable:
                ShowCheck($"A settings file exists here but could not be read ({error}). " +
                          "Saving will replace it.", "BadBrush");
                break;
        }
    }

    private void ApplyFound(AppSettings found)
    {
        // kung may tinype na ang user sa ibang fields, tanungin muna bago palitan
        bool hasTyped = _items.Any(i => !i.IsSavingPath && !string.IsNullOrWhiteSpace(i.Value));
        if (hasTyped)
        {
            var r = MessageBox.Show(Window.GetWindow(this),
                "May naka-save nang settings sa Saving path na ito.\n\n" +
                "Gamitin ba ito? (Papalitan nito ang mga nasa form ngayon.)",
                "Settings", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes)
            {
                ShowCheck("Existing settings ignored. Saving will overwrite them.", "WarnBrush");
                return;
            }
        }

        // ang Saving path mismo ay hindi ginagalaw (iyon ang pinili ng user)
        _items[0].Value = found.ServerPath ?? "";
        _items[2].Value = found.SendToPath ?? "";
        _items[3].Value = found.DataSource1 ?? "";
        _items[4].Value = found.DataSource2 ?? "";
        _items[5].Value = found.DataSource3 ?? "";
        _items[6].Value = found.DataSource4 ?? "";
        _items[7].Value = found.DataSource5 ?? "";
        RecipeKeyBox.Text = string.IsNullOrWhiteSpace(found.RecipeKey) ? "HostRecipe" : found.RecipeKey;
        RecipeSeparatorBox.Text = string.IsNullOrEmpty(found.RecipeSeparator) ? "_" : found.RecipeSeparator;
        RecipeBarTypesBox.Text = found.RecipeBarTypes ?? "";
        SenderNameBox.Text = found.SenderName ?? "";
        ApplyTrendAndShift(found);
        RecheckAll();

        ShowCheck("Existing settings found in this Saving path and loaded. Press Save changes to use them on this PC.", "OkBrush");
    }

    private void ShowCheck(string text, string brushKey)
    {
        CheckText.Text = text;
        CheckText.Foreground = (Brush)FindResource(brushKey);
        CheckText.Visibility = Visibility.Visible;
        Motion.FadeIn(CheckText);
    }

    // ---------- Dashboard Games password at lock password (settings\games_password.lock sa Server path) ----------

    private void GamesResult(string text, string brushKey)
    {
        GamesResultText.Text = text;
        GamesResultText.Foreground = (Brush)FindResource(brushKey);
        GamesResultText.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Ipinapakita kung DEFAULT pa o CUSTOM na ang lock password (galing sa games_password.lock sa Server path), para hindi mag-type
    /// ng default na hindi na tama. Kapag custom, itinatago ang default na lock password at sinasabi kung paano bumalik sa default.
    /// </summary>
    private void RefreshGamesLockState()
    {
        var server = (_items.Count > 0 ? _items[0].Value : "")?.Trim() ?? "";
        DefaultLockRow.Visibility = Visibility.Collapsed;      // S4-25: hindi na ipinapakita ang lock password
        string brush = "MutedBrush", text;
        string shownPassword = GamesLockFile.DefaultGamesPassword, passwordLabel = "Default Games password";     // ipinapakita ang aktwal na Games password ng lock file (read-only)
        try
        {
            if (server.Length == 0 || !Directory.Exists(server))
            {
                text = "Set the Server path first. The lock password is saved in the Server path.";
            }
            else
            {
                var state = GamesLockFile.Read(server);
                var path = GamesLockFile.FilePath(server);
                if (state.Exists && state.Valid)
                {
                    shownPassword = state.Password;
                    passwordLabel = state.Password == GamesLockFile.DefaultGamesPassword ? "Default Games password" : "Current Games password";
                }
                else if (state.Exists) { shownPassword = ""; passwordLabel = "Current Games password"; }
                if (!state.Exists)
                    text = "No lock file yet: Games is LOCKED in the Dashboard. Type the lock password (set by the software developer), then click \"Reset Games password to default\" (or set a new Games password) to create the lock file.";
                else if (!state.Valid)
                {
                    brush = "BadBrush";
                    text = $"The lock file is not valid (it was not made by this page, or it was changed). Delete it to start again with the defaults:\n{path}";
                }
                else if (state.LockHash.Length == 0)
                    text = "Lock file found. Type the lock password (set by the software developer) to change the Games password.";
                else
                {
                    brush = "WarnBrush";
                    DefaultLockRow.Visibility = Visibility.Collapsed;
                    text = $"Lock password: CUSTOM (a new lock password was set before). The default lock password does not work anymore. If the lock password is forgotten, delete this file to go back to the defaults:\n{path}";
                }
            }
        }
        catch (Exception ex)
        {
            text = "Cannot read the lock file now: " + ex.Message;
            brush = "WarnBrush";
        }
        GamesPasswordBox.Text = shownPassword;
        GamesPasswordLabel.Text = passwordLabel;
        GamesLockStateText.Text = text;
        GamesLockStateText.Foreground = (Brush)FindResource(brush);
    }

    private void GamesApply_Click(object sender, RoutedEventArgs e)
    {
        var newGames = GamesNewBox.Password;
        var newLock = GamesNewLockBox.Password;
        if (newGames.Length == 0 && newLock.Length == 0) { GamesResult("Type a new Games password.", "BadBrush"); return; }
        if (newGames.Length > 0)
        {
            if (newGames.Length < GamesLockFile.MinLength) { GamesResult($"The new Games password needs at least {GamesLockFile.MinLength} characters.", "BadBrush"); return; }
            if (newGames != GamesConfirmBox.Password) { GamesResult("The two Games passwords do not match.", "BadBrush"); return; }
        }
        if (newLock.Length > 0)
        {
            if (newLock.Length < GamesLockFile.MinLength) { GamesResult($"The new lock password needs at least {GamesLockFile.MinLength} characters.", "BadBrush"); return; }
            if (newLock != GamesConfirmLockBox.Password) { GamesResult("The two lock passwords do not match.", "BadBrush"); return; }
        }
        ApplyGamesLock(newGames.Length > 0 ? newGames : null, newLock.Length > 0 ? newLock : null);
    }

    private void GamesReset_Click(object sender, RoutedEventArgs e) => ApplyGamesLock(GamesLockFile.DefaultGamesPassword, null);

    /// <summary>games = bagong Games password (null = huwag palitan), newLock = bagong lock password (null = huwag palitan). Kailangan ang kasalukuyang lock password.</summary>
    private void ApplyGamesLock(string? games, string? newLock)
    {
        var server = (_items.Count > 0 ? _items[0].Value : "")?.Trim() ?? "";
        if (server.Length == 0 || !Directory.Exists(server)) { GamesResult("The Server path was not found. Set the Server path above first.", "BadBrush"); return; }
        try
        {
            var current = GamesLockFile.Read(server);
            if (current.Exists && !current.Valid)
            {
                GamesResult("The existing lock file is not valid (it was not made by this page). Nothing was changed.", "BadBrush");
                return;
            }
            if (!GamesLockFile.CheckLock(current, GamesLockBox.Password))
            {
                GamesResult(current.LockHash.Length > 0
                    ? "Wrong lock password. A custom lock password was set before, so the default one does not work anymore. Nothing was changed."
                    : "Wrong lock password. Nothing was changed.", "BadBrush");
                return;
            }
            GamesLockFile.Write(server, games ?? current.Password, newLock ?? GamesLockBox.Password);
            GamesNewBox.Clear(); GamesConfirmBox.Clear(); GamesNewLockBox.Clear(); GamesConfirmLockBox.Clear();
            if (newLock != null) GamesLockBox.Clear();           // bagong lock password na ang gagamitin sa susunod
            var what = games != null && newLock != null ? "The Games password and the lock password were changed."
                     : newLock != null ? "The lock password was changed. Use the new lock password next time."
                     : games == GamesLockFile.DefaultGamesPassword ? "The Games password is the default password again."
                     : "The Games password was changed. The Dashboard uses it the next time Games is opened.";
            GamesResult("Done. " + what, "OkBrush");
            RefreshGamesLockState();
        }
        catch (Exception ex)
        {
            GamesResult("Cannot save: " + ex.Message, "BadBrush");
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke(this, EventArgs.Empty);

    /// <summary>Sec 10: retention at frequency ng cleanup. Mali = mensahe at hindi ise-save.</summary>
    private bool TryReadCleanup(Window? owner, out CleanupSettings cleanup)
    {
        cleanup = new CleanupSettings { Enabled = CleanupOnBox.IsChecked == true };
        string? error = null;
        TextBox? bad = null;
        int sd = 0, vd = 0, hr = 0, ld = 0;
        var unit = CleanupSettings.Units[Math.Clamp(CleanupUnitBox.SelectedIndex, 0, CleanupSettings.Units.Length - 1)];

        if (!int.TryParse(CleanupSavingBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out sd) || sd < CleanupSettings.MinDays)
        { error = $"Keep in Saving path: enter a whole number of days, at least {CleanupSettings.MinDays}."; bad = CleanupSavingBox; }
        else if (!int.TryParse(CleanupServerBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out vd) || vd < CleanupSettings.MinDays)
        { error = $"Keep in Server path: enter a whole number of days, at least {CleanupSettings.MinDays}."; bad = CleanupServerBox; }
        else if (!int.TryParse(CleanupHoursBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out hr) || hr < 1 || hr > CleanupSettings.MaxEvery(unit))
        { error = $"Run every: enter a whole number of {unit.ToLowerInvariant()} from 1 to {CleanupSettings.MaxEvery(unit)}."; bad = CleanupHoursBox; }
        else if (!int.TryParse(CleanupLotBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ld) || ld < CleanupSettings.MinDays)
        { error = $"Keep lot tracking rows: enter a whole number of days, at least {CleanupSettings.MinDays}."; bad = CleanupLotBox; }

        if (error != null)
        {
            Reveal(bad!);
            bad!.Focus();
            MessageBox.Show(owner, error, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        cleanup.SavingDays = sd;
        cleanup.ServerDays = vd;
        cleanup.EveryHours = hr;
        cleanup.EveryUnit = unit;
        cleanup.LotDays = ld;
        return true;
    }

    /// <summary>Test button ng Recipe: basahin ang Current.ini sa Data source 5 at ipakita kung paano hahatiin ng patakarang nakasulat ngayon (hindi pa kailangang i-Save).</summary>
    private async void RecipeTest_Click(object sender, RoutedEventArgs e)
    {
        var rules = RecipeRules.From(RecipeKeyBox.Text, RecipeSeparatorBox.Text, RecipeBarTypesBox.Text);
        var ds5 = _items.Count > 7 ? _items[7].Value : "";
        RecipeTestText.Text = "Reading...";
        RecipeTestText.Text = await Task.Run(() => RecipeReader.Test(ds5, rules));
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);

        // 1) lahat dapat may laman
        foreach (var it in _items)
        {
            if (it.IsOptional && string.IsNullOrWhiteSpace(it.Value)) { it.Value = ""; continue; }
            if (string.IsNullOrWhiteSpace(it.Value))
            {
                MessageBox.Show(owner, $"Kulang: {it.Label}", "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            it.Value = it.Value.Trim();
        }

        // 1a) sender name: dapat valid na pangalan ng folder
        var senderName = SenderNameBox.Text.Trim();
        if (!SettingsRules.ValidateSenderName(senderName, out var senderError))
        {
            SenderNameFrame.BorderBrush = (Brush)FindResource("BadBrush");
            Reveal(SenderNameBox);
            SenderNameBox.Focus();
            MessageBox.Show(owner, senderError, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 1b) trend limits at shift: dapat tama bago mag-save
        if (!TryReadTrend(owner, out var trendLimits)) return;
        if (!TryReadMasterUnit(owner, out var masterLimits)) return;                  // MU-LIMIT
        if (!TryReadShift(owner, out var shiftTimes)) return;
        if (!TryReadCleanup(owner, out var cleanup)) return;

        // 2) kung wala pang folder, tanungin kung gagawin
        foreach (var it in _items)
        {
            if (string.IsNullOrWhiteSpace(it.Value) || Directory.Exists(it.Value)) continue;

            var r = MessageBox.Show(owner,
                $"Hindi existing ang folder ng {it.Label}:\n{it.Value}\n\nGawin ba?",
                "Settings", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;

            try { Directory.CreateDirectory(it.Value); }
            catch (Exception ex)
            {
                MessageBox.Show(owner, $"Hindi magawa ang folder:\n{ex.Message}", "Settings",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        // 3) gawin ang subfolder ng sender sa Server path: sender\machine\[Sender name]
        var senderFolder = SettingsRules.BuildSenderFolder(_items[0].Value, senderName)!;
        try { Directory.CreateDirectory(senderFolder); }
        catch (Exception ex)
        {
            var reason = ex is UnauthorizedAccessException
                ? "Protected: walang pahintulot na gumawa ng folder sa Server path."
                : ex.Message;
            MessageBox.Show(owner, $"Hindi magawa ang folder ng sender:\n{senderFolder}\n\n{reason}", "Settings",
                MessageBoxButton.OK, MessageBoxImage.Error);
            _ = _items[0].RecheckAsync();
            return;
        }

        // T15: ang mga tag na tinanggal ng user; sa mode ALL, aalisin din ang mga ito sa mga lot (LotView.ApplyTagClear)
        // Recipe: bawat Bar types ay dapat [salita]=[bar type] (hal. Long=LB)
        RecipeRules.ParseBarTypes(RecipeBarTypesBox.Text, out var barTypeError);
        if (barTypeError.Length > 0)
        {
            RecipeBarTypesBox.Focus();
            MessageBox.Show(owner, $"Recipe > Bar types: \"{barTypeError}\" must be written as word=bar type (for example Long=LB).", "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var newTags = LotConfig.ParseTags(TagListBox.Text);
        var removedTags = LotConfig.Tags.Where(t => t.Length > 0 && !t.Equals(LotConfig.Incomplete, StringComparison.OrdinalIgnoreCase)
                                                    && !newTags.Contains(t, StringComparer.OrdinalIgnoreCase)).ToList();
        bool tagAll = TagModeAllBox.IsChecked == true;
        var toClear = _tagsToClear.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).ToList();     // hindi pa nailalapat mula sa dating Save
        if (tagAll) toClear.AddRange(removedTags);
        toClear = toClear.Where(t => !newTags.Contains(t, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var s = new AppSettings
        {
            ServerPath  = _items[0].Value,
            SavingPath  = _items[1].Value,
            SendToPath  = _items[2].Value,
            DataSource1 = _items[3].Value,
            DataSource2 = _items[4].Value,
            DataSource3 = _items[5].Value,
            DataSource4 = _items[6].Value,
            DataSource5 = _items[7].Value,
            RecipeKey = string.IsNullOrWhiteSpace(RecipeKeyBox.Text) ? "HostRecipe" : RecipeKeyBox.Text.Trim(),
            RecipeSeparator = string.IsNullOrEmpty(RecipeSeparatorBox.Text) ? "_" : RecipeSeparatorBox.Text,
            RecipeBarTypes = RecipeBarTypesBox.Text.Trim(),
            SenderName  = senderName,
            TrendLimits = trendLimits,
            MasterUnitLimits = masterLimits,
            Shifts      = shiftTimes,
            ManualUnderMaint = ManualMaintBox.IsChecked == true,
            ManualMaintReason = ManualMaintBox.IsChecked == true ? ManualMaintReasonBox.Text.Trim() : "",
            ManualMaintSince = ManualMaintBox.IsChecked == true ? (_loadedManual && _loadedMaintSince.HasValue ? _loadedMaintSince : DateTime.Now) : null,
            AlarmWindows = AlarmWindowsBox.Text.Trim(),
            AlarmDefaultsApplied = true,                    // blangko pagkatapos ng Save = sinadyang walang bantay
            AutoContinueWindows = AutoContinueWindowsBox.Text.Trim(),
            AutoContinueButtons = AutoContinueButtonsBox.Text.Trim(),
            AutoLotWindows = AutoLotWindowsBox.Text.Trim(),
            AutoLotButtons = AutoLotButtonsBox.Text.Trim(),
            SoundOn = SoundOnBox.IsChecked == true,
            VoiceOn = VoiceOnBox.IsChecked == true,
            AutoCaptureWindows = SaveAutoCaptureRules(),
            AutoMaintWindows = AutoMaintWindowsBox.Text.Trim(),
            TagList = string.Join("\n", newTags),            // T15
            TagListApplied = true,
            TagMode = tagAll ? "ALL" : "NEW",
            TagsToClear = string.Join("\n", toClear),
            Cleanup     = cleanup,
        };
        SettingsService.Save(s);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    // S4-26: BMWW UNINSTALLER. Gumagamit ng NAKA-SAVE na settings (hindi ang hindi pa nase-save sa form).
    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        var main = Window.GetWindow(this) as MainWindow;
        if (main != null && main.IsMeasuring)
        {
            MessageBox.Show(main, "A measurement is still ongoing. Wait until it is done, then run the uninstaller again.",
                "BMWW UNINSTALLER", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var saved = SettingsService.Load();
        var dlg = new UninstallWindow(saved, () => main != null && main.IsMeasuring) { Owner = main };
        dlg.ShowDialog();
    }
}
