using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Slider_lapping;

/// <summary>Isang source row (CLO1A / CLO1A1): checkbox, path at status.</summary>
public class SourceRowVm : CheckedPathVm
{
    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set { _isChecked = value; RaiseChanged(nameof(IsChecked)); }
    }
    public bool HasPath => !string.IsNullOrWhiteSpace(Value);
    public string DisplayPath => HasPath ? Value : "Not set in Settings";

    private void RaiseChanged(string n) => OnPropertyChanged(n);
}

/// <summary>
/// Search Files tab. Port ng Search Files ng BMWW_website (developerOne):
/// hanap by name / range date / latest sa CLO1A at CLO1A1, resulta na may scroll, preview, at Send to (Server path o manual).
/// </summary>
public partial class SearchFilesView : UserControl
{
    private AppSettings _settings = new();
    private List<SourceRowVm> _sources = new();
    private readonly ObservableCollection<SearchItem> _items = new();
    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _sending;          // True lang habang may ipinapadala (para hindi mapatungan ang huling mensahe)
    private bool _suspendCount;     // habang maramihang pagbabago ng checkbox (Select all, bagong resulta)
    private System.Windows.Threading.DispatcherTimer? _autoTimer;   // S4-05: Latest ay kusang naghahanap kada 2 segundo
    private CancellationTokenSource? _autoCts;
    private bool _autoBusy;                                          // isang awtomatikong scan lang sa isang pagkakataon
    private string _autoSig = "";                                    // lagda ng huling resulta: walang pagbabago = hindi ginagalaw ang listahan
    private const int AutoSeconds = 2;

    private static readonly string AppDataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping");
    private static readonly string LastDestinationFile = Path.Combine(AppDataDir, "last_destination.txt");

    public SearchFilesView()
    {
        InitializeComponent();
        ResultGrid.ItemsSource = _items;
        CollectionViewSource.GetDefaultView(_items).GroupDescriptions.Add(new PropertyGroupDescription("SourceLabel"));   // S3: grouped by source

        var today = DateTime.Today;
        RangeStart.SelectedDate = today.AddDays(-FileSearchConfig.RangeDefaultDays);
        RangeEnd.SelectedDate = today;
        LatestNote.Text = $"Files and folders newer than today and yesterday (up to {FileSearchConfig.LatestDays} days).";

        try
        {
            if (File.Exists(LastDestinationFile)) ManualPath.Text = File.ReadAllText(LastDestinationFile).Trim();
        }
        catch { /* ok lang kung hindi mabasa */ }

        SearchMode_Changed(this, new RoutedEventArgs());
        UpdateSelectedCount();

        // S4-05: awtomatikong Latest kada 2 segundo habang bukas ang page at naka-select ang Latest
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(AutoSeconds) };
        _autoTimer = timer;
        timer.Tick += (_, _) => _ = AutoLatestAsync();
        Loaded += (_, _) => { timer.Start(); ButtonIcons.Apply(this); PageDepth.Apply(this); };   // S4-29: icon, lalim, fade-in
        Unloaded += (_, _) => { timer.Stop(); _autoCts?.Cancel(); };
    }

    /// <summary>
    /// S4-05 (AG195): kapag naka-select ang Latest, kusang naghahanap sa CLO1A at CLO1A1 kada 2 segundo (read-only, walang binabago sa folders).
    /// Isang scan lang sa isang pagkakataon (kapag mas matagal sa 2 segundo, nilalaktawan ang susunod); tumitigil kapag may manual na search o sending;
    /// hindi ginagalaw ang listahan kung walang pagbabago, at nananatili ang mga check ng user kapag may bagong file.
    /// </summary>
    private async Task AutoLatestAsync()
    {
        if (_autoBusy || _busy || _sending || ModeLatest.IsChecked != true || !IsVisible || !IsLoaded) return;
        var checkedRows = _sources.Where(r => r.IsChecked && r.HasPath).ToList();
        if (checkedRows.Count == 0) return;

        _autoBusy = true;
        _autoCts = new CancellationTokenSource();
        var token = _autoCts.Token;
        try
        {
            var ready = new List<SearchSource>();
            foreach (var r in checkedRows)
                if (await PathChecker.CheckAsync(r.Value) == PathState.Found) ready.Add(new SearchSource { Label = r.Label, Path = r.Value.Trim() });
            if (ready.Count == 0 || token.IsCancellationRequested || _busy) return;

            var options = new SearchOptions { FromTicks = FileSearchEngine.GetLatestStart(DateTime.Now).Ticks, ToTicks = long.MaxValue, IncludeFolders = true };
            var result = await Task.Run(() => FileSearchEngine.Scan(ready, options, token, null));
            if (token.IsCancellationRequested || _busy || _sending || ModeLatest.IsChecked != true) return;

            var sig = string.Join("|", result.Items.Select(i => i.FullPath + ";" + i.Modified.Ticks + ";" + i.SizeBytes));
            if (sig == _autoSig && _items.Count == result.Items.Count) return;          // walang pagbabago
            _autoSig = sig;

            var prev = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in _items) prev[it.FullPath] = it.IsChecked;

            _suspendCount = true;
            _items.Clear();
            foreach (var it in result.Items)
            {
                it.IsChecked = prev.TryGetValue(it.FullPath, out var was) ? was : it.IsFile;
                it.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SearchItem.IsChecked)) UpdateSelectedCount(); };
                _items.Add(it);
            }
            _suspendCount = false;
            FoundText.Text = "FILES FOUND : " + _items.Count;
            UpdateSelectedCount();
            Show(ResultNote, $"Latest: today and yesterday | Auto-search every {AutoSeconds} s, updated {DateTime.Now:HH:mm:ss}", null, this);
        }
        catch (Exception) { /* tahimik: susubukan ulit sa susunod na 2 segundo */ }
        finally
        {
            _suspendCount = false;
            _autoBusy = false;
            _autoCts?.Dispose();
            _autoCts = null;
        }
    }

    // ---------- settings / sources ----------

    /// <summary>Ilagay ang kasalukuyang settings (tinatawag tuwing bubuksan ang tab at pagkatapos mag-save ng settings).</summary>
    public void Refresh(AppSettings s, double baseDelayMs = 0)
    {
        _settings = s;

        _sources = new List<SourceRowVm>
        {
            new() { Label = "CLO1A",  Value = s.DataSource2 ?? "" },
            new() { Label = "CLO1A1", Value = s.DataSource3 ?? "" },
        };
        // laging naka-select ang CLO1A at CLO1A1
        foreach (var r in _sources) r.IsChecked = true;

        Motion.Reload(SourceList, _sources, baseDelayMs);
        foreach (var r in _sources) _ = r.RecheckAsync();

        // Send to: Path (Send to path sa Settings)
        var server = (s.SendToPath ?? "").Trim();
        ServerPathText.Text = server.Length > 0 ? server : "No Send to path set in Settings.";
        ServerPathText.ToolTip = server.Length > 0 ? server : null;
        _ = UpdateServerStateAsync(server);
    }

    private async Task UpdateServerStateAsync(string server)
    {
        if (server.Length == 0) { ServerDot.Fill = Brushes.Transparent; ServerStateText.Text = ""; return; }

        ServerStateText.Text = PathChecker.Text(PathState.Checking);
        ServerDot.Fill = (Brush)FindResource("MutedBrush");
        ServerStateText.Foreground = (Brush)FindResource("MutedBrush");

        var state = await PathChecker.CheckAsync(server);
        if ((_settings.SendToPath ?? "").Trim() != server) return;   // nagbago na ang settings

        var brush = (Brush)FindResource(PathChecker.BrushKey(state));
        ServerDot.Fill = brush;
        ServerStateText.Foreground = brush;
        ServerStateText.Text = PathChecker.Text(state);
    }

    // ---------- tulong sa mensahe ----------

    private static void Show(TextBlock box, string message, string? brushKey, FrameworkElement owner)
    {
        box.Text = message;
        box.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        if (brushKey != null) box.Foreground = (Brush)owner.FindResource(brushKey);
    }

    private void SetStatus(string message, string brushKey = "InkBrush") => Show(StatusText, message, brushKey, this);
    private void SetSendStatus(string message, string brushKey = "InkBrush") => Show(SendStatusText, message, brushKey, this);

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SearchButton.IsEnabled = !busy;
        ClearButton.IsEnabled = !busy;
        StopButton.IsEnabled = busy;
        ResultGrid.IsEnabled = !busy;      // walang puwedeng baguhin sa pinili habang may ginagawa
        UpdateSendEnabled();
    }

    /// <summary>Naka-disable ang SEND habang may ginagawa, at kapag wala pang napili (para walang double send).</summary>
    private void UpdateSendEnabled()
    {
        if (SendButton == null) return;
        SendButton.IsEnabled = !_busy && SelectedFiles().Count > 0;
    }

    // ---------- search ----------

    /// <summary>Palitan ang input ayon sa napiling mode: Name / Date range / Latest.</summary>
    private void SearchMode_Changed(object sender, RoutedEventArgs e)
    {
        if (ModeHint == null) return;     // tinatawag habang binubuo pa ang view
        bool name = ModeName.IsChecked == true, date = ModeDate.IsChecked == true;
        NameBox.Visibility = name ? Visibility.Visible : Visibility.Collapsed;
        DatePanel.Visibility = date ? Visibility.Visible : Visibility.Collapsed;
        LatestNote.Visibility = !name && !date ? Visibility.Visible : Visibility.Collapsed;
        ModeHint.Text = name
            ? "File name. No * or ?: finds names that contain the text. With * or ?: wildcard on the whole name. Example: 4A055 or *.csv"
            : date ? "Uses the file's Date Modified." : "";
        ModeHint.Visibility = ModeHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Search_Click(object sender, RoutedEventArgs e)
    {
        if (ModeDate.IsChecked == true) SearchDate_Click(sender, e);
        else if (ModeLatest.IsChecked == true) Latest_Click(sender, e);
        else SearchName_Click(sender, e);
    }

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SearchName_Click(sender, e);
    }

    private void SearchName_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var text = NameBox.Text.Trim();
        if (text.Length == 0) { SetStatus("Enter the file name to search.", "BadBrush"); NameBox.Focus(); return; }
        if (text.Length > FileSearchConfig.NameMax) text = text[..FileSearchConfig.NameMax];

        var matcher = FileSearchEngine.BuildNameMatcher(text);
        _ = RunSearchAsync(
            new SearchOptions { NameMatcher = matcher, FromTicks = 0, ToTicks = long.MaxValue, IncludeFolders = false, MatchFolderNames = true },
            "Search by name: " + text, SearchButton, "SEARCH");
    }

    private void SearchDate_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (RangeStart.SelectedDate is not { } start || RangeEnd.SelectedDate is not { } end)
        { SetStatus("Enter a valid Start date and End date.", "BadBrush"); return; }
        if (start > end) { SetStatus("Start date cannot be later than End date.", "BadBrush"); return; }

        var (from, to) = FileSearchEngine.GetRange(start, end);
        _ = RunSearchAsync(
            new SearchOptions { FromTicks = from, ToTicks = to, IncludeFolders = true },
            $"Search by date: {start:yyyy-MM-dd} to {end:yyyy-MM-dd}", SearchButton, "SEARCH");
    }

    private void Latest_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var from = FileSearchEngine.GetLatestStart(DateTime.Now).Ticks;
        _ = RunSearchAsync(
            new SearchOptions { FromTicks = from, ToTicks = long.MaxValue, IncludeFolders = true },
            "Latest: today and yesterday", SearchButton, "SEARCH");
    }

    private async Task RunSearchAsync(SearchOptions options, string modeText, Button used, string usedText)
    {
        if (_busy) return;
        _autoCts?.Cancel();                 // may manual na search: titigil ang awtomatikong Latest
        _autoSig = "";
        SetBusy(true);
        SearchProgress.Visibility = Visibility.Visible;      // S4-05: progress bar na "Searching..."
        used.Content = "SEARCHING...";
        SetSendStatus("");
        var started = DateTime.UtcNow;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            // 1) ihanda ang mga napiling source: dapat Found
            var checkedRows = _sources.Where(r => r.IsChecked && r.HasPath).ToList();
            if (checkedRows.Count == 0)
            { SetStatus("Select at least one folder to search (CLO1A or CLO1A1).", "BadBrush"); return; }

            var ready = new List<SearchSource>();
            var warnings = new List<string>();
            foreach (var r in checkedRows)
            {
                var state = await PathChecker.CheckAsync(r.Value);
                if (state == PathState.Found) ready.Add(new SearchSource { Label = r.Label, Path = r.Value.Trim() });
                else warnings.Add($"{r.Label}: {PathChecker.Text(state).ToLowerInvariant()}");
            }
            if (ready.Count == 0)
            { SetStatus(string.Join(" | ", warnings), "BadBrush"); return; }

            // 2) maghanap sa background; may progress
            SetStatus("Searching...", "AccentBrush");
            var progress = new Progress<int>(n => SetStatus("Searching... scanned: " + n, "AccentBrush"));
            var result = await Task.Run(() => FileSearchEngine.Scan(ready, options, token, progress));

            // para hindi biglang mawala ang "Searching..." kapag sobrang bilis
            var remaining = FileSearchConfig.MinSearchMs - (int)(DateTime.UtcNow - started).TotalMilliseconds;
            if (remaining > 0) await Task.Delay(remaining);

            ShowResult(result, modeText, warnings);
        }
        catch (Exception)
        {
            SetStatus("There was a problem searching for files. Try again.", "BadBrush");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            used.Content = usedText;
            SearchProgress.Visibility = Visibility.Collapsed;
            SetBusy(false);
        }
    }

    private void ShowResult(SearchResult result, string modeText, List<string> warnings)
    {
        _suspendCount = true;
        _items.Clear();
        foreach (var it in result.Items)
        {
            it.IsChecked = it.IsFile;
            it.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SearchItem.IsChecked)) UpdateSelectedCount(); };
            _items.Add(it);
        }
        _suspendCount = false;
        FoundText.Text = "FILES FOUND : " + _items.Count;
        UpdateSelectedCount();

        var notes = new List<string> { modeText };
        if (result.Items.Count == 0) notes.Add("No file found.");
        if (result.IsStopped) notes.Add("Search stopped. Showing what was found so far.");
        if (result.IsResultLimited) notes.Add($"Result reached the limit of {FileSearchConfig.MaxResults}. Narrow the search (name or date).");
        if (result.IsScanLimited) notes.Add($"Scan reached the limit ({FileSearchConfig.MaxScanned}). Narrow the search to be complete.");
        if (result.Skipped > 0) notes.Add(result.Skipped + " folder(s) could not be read and were skipped.");
        notes.AddRange(warnings);
        Show(ResultNote, string.Join(" | ", notes), null, this);

        if (_items.Count > 0) SetStatus($"Search done: {_items.Count} file(s) or folder(s) found.", "OkBrush");
        else SetStatus("Search done: nothing found.", "WarnBrush");

        if (_items.Count > 0) FocusResult();
    }

    /// <summary>May resulta: i-scroll ang page papunta sa Result section at ilagay ang focus sa grid.</summary>
    private void FocusResult()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            ResultHeader.BringIntoView(new Rect(0, 0, ResultHeader.ActualWidth, ResultHeader.ActualHeight + ResultGrid.ActualHeight + 40));
            ResultGrid.Focus();
        }));
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _items.Clear();
        FoundText.Text = "FILES FOUND : 0";
        Show(ResultNote, "", null, this);
        SelectAll.IsChecked = false;
        SetStatus("");
        SetSendStatus("");
        UpdateSelectedCount();
    }

    // ---------- result list ----------

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        bool on = SelectAll.IsChecked == true;
        _suspendCount = true;
        foreach (var it in _items) it.IsChecked = on;
        _suspendCount = false;
        UpdateSelectedCount();
    }

    private void RowCheck_Changed(object sender, RoutedEventArgs e) => UpdateSelectedCount();

    private List<SearchItem> SelectedFiles() => _items.Where(i => i.IsChecked).ToList();

    private void UpdateSelectedCount()
    {
        if (_suspendCount) return;
        int sendable = _items.Count;
        int selected = SelectedFiles().Count;
        SelectedText.Text = "Selected: " + selected;
        UpdateSendEnabled();
        if (sendable > 0 && SelectAll != null) SelectAll.IsChecked = selected == sendable ? true : (selected == 0 ? false : null);
    }

    // Ang DataGrid ay nasa loob ng ScrollViewer: kapag nasa dulo na ang grid, ang page ang gagalaw.
    private void ResultGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var sv = FindScrollViewer(ResultGrid);
        if (sv == null) return;
        bool atTop = sv.VerticalOffset <= 0 && e.Delta > 0;
        bool atBottom = sv.VerticalOffset >= sv.ScrollableHeight && e.Delta < 0;
        if (!atTop && !atBottom) return;

        e.Handled = true;
        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = sender };
        ((UIElement)((FrameworkElement)sender).Parent).RaiseEvent(args);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            var deeper = FindScrollViewer(child);
            if (deeper != null) return deeper;
        }
        return null;
    }

    /// <summary>Open ang mismong file ng napindot na row: sa Excel kung Excel/CSV (read-only), kung hindi ay sa default na app.</summary>
    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not SearchItem item) return;

        var path = item.FullPath;
        if (!File.Exists(path))
        {
            MessageBox.Show(Window.GetWindow(this), "The file can no longer be found:\n" + path,
                "Open file", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        bool excelType = ext is ".xls" or ".xlsx" or ".xlsm" or ".xlsb" or ".csv";

        try
        {
            Process? proc = null;
            if (excelType)
            {
                try
                {
                    // /x = hiwalay na Excel window para malaman kung kailan ito isinara; /r = read-only
                    proc = Process.Start(new ProcessStartInfo("excel.exe", $"/x /r \"{path}\"") { UseShellExecute = true });
                }
                catch (System.ComponentModel.Win32Exception) { /* walang Excel: gamitin ang default na app */ }
            }
            proc ??= Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

            item.IsOpened = true;

            // kapag naisara na ang app, ibalik sa puti ang row
            if (proc != null)
            {
                try
                {
                    proc.EnableRaisingEvents = true;
                    proc.Exited += (_, _) => Dispatcher.BeginInvoke(() => item.IsOpened = false);
                    if (proc.HasExited) item.IsOpened = false;
                }
                catch (Exception) { /* hindi ma-detect ang pagsara: mananatiling berde */ }
            }
        }
        catch (Exception)
        {
            MessageBox.Show(Window.GetWindow(this), "Could not open the file:\n" + path,
                "Open file", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------- send to ----------

    /// <summary>Hiniling ng user na buksan ang Change settings na naka-highlight ang Send to path.</summary>
    public event EventHandler? ChangeSendToPathRequested;

    private void ChangeSendToPath_Click(object sender, RoutedEventArgs e)
        => ChangeSendToPathRequested?.Invoke(this, EventArgs.Empty);

    private void SendMode_Changed(object sender, RoutedEventArgs e)
    {
        if (ManualRow == null) return;
        ManualRow.Visibility = ModeManual.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ManualPath_TextChanged(object sender, TextChangedEventArgs e)
        => ManualPath.ClearValue(Control.BorderBrushProperty);

    private void BrowseManual_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose destination folder" };
        if (Directory.Exists(ManualPath.Text.Trim())) dlg.InitialDirectory = ManualPath.Text.Trim();
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) ManualPath.Text = dlg.FolderName;
    }

    /// <summary>Hanapin ang destination folder at siguraduhing tama. Null kung may mali (naipakita na ang mensahe).</summary>
    private async Task<string?> ResolveDestinationAsync()
    {
        bool manual = ModeManual.IsChecked == true;
        string dest = manual ? ManualPath.Text.Trim() : (_settings.SendToPath ?? "").Trim();

        if (dest.Length == 0)
        {
            SetSendStatus(manual ? "Enter or choose the destination folder." : "No Send to path set in Settings.", "BadBrush");
            return null;
        }
        if (manual && !Path.IsPathFullyQualified(dest))
        {
            ManualPath.BorderBrush = (Brush)FindResource("BadBrush");
            SetSendStatus(@"The path is not valid. It must start with a drive (C:\) or a network path (\\server).", "BadBrush");
            return null;
        }

        var state = await PathChecker.CheckAsync(dest);
        if (state != PathState.Found)
        {
            if (manual) ManualPath.BorderBrush = (Brush)FindResource("BadBrush");
            SetSendStatus($"Destination: {PathChecker.Text(state).ToLowerInvariant()}. {dest}", "BadBrush");
            return null;
        }

        // hindi puwedeng ipadala sa mismong CLO1A o CLO1A1
        var sourcePaths = new[] { _settings.DataSource2, _settings.DataSource3 };
        if (FileSearchEngine.IsInsideSource(dest, sourcePaths))
        {
            SetSendStatus("Cannot send into CLO1A or CLO1A1 (the source folders).", "BadBrush");
            return null;
        }

        // may karapatan ba tayong sumulat? (maliit na pansamantalang file, binubura agad)
        var probe = Path.Combine(dest, ".write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await Task.Run(() => { File.WriteAllText(probe, ""); File.Delete(probe); });
        }
        catch (Exception)
        {
            SetSendStatus("Protected: no write access to the destination folder.", "BadBrush");
            return null;
        }
        return dest;
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var selected = SelectedFiles();
        if (selected.Count == 0) { SetSendStatus("Select the files or folders to send first.", "BadBrush"); return; }

        SetBusy(true);
        ButtonIcons.SetLabel(SendButton, "SENDING...");
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            var dest = await ResolveDestinationAsync();
            if (dest == null) return;

            // tanungin kung papalitan ang kapangalan
            int existing = FileSearchEngine.CountExisting(selected, dest);
            bool overwrite = false;
            if (existing > 0)
            {
                var r = MessageBox.Show(Window.GetWindow(this),
                    $"{existing} file(s) are already in the destination (same name).\n\n" +
                    "OK = REPLACE them.\nCancel = DO NOT replace (EXISTS); send only the others.",
                    "Send to", MessageBoxButton.OKCancel, MessageBoxImage.Question);
                overwrite = r == MessageBoxResult.OK;
            }

            foreach (var it in selected) it.Status = FileSearchConfig.Pending;
            if (ModeManual.IsChecked == true) RememberManual(dest);

            var total = selected.Count;

            // progress bar: gumagalaw habang nagpapadala (isang item lang = walang tigil na animation)
            SendProgress.Maximum = total;
            SendProgress.Value = 0;
            SendProgress.IsIndeterminate = total == 1;
            SendProgress.Visibility = Visibility.Visible;
            SetSendStatus($"Sending: 0/{total}", "AccentBrush");

            _sending = true;
            SendSummary summary;
            try
            {
                summary = await Task.Run(() => FileSearchEngine.Send(selected, dest, overwrite, token,
                    (_, done) => Dispatcher.BeginInvoke(() =>
                    {
                        if (!_sending) return;     // tapos na: huwag nang palitan ang huling mensahe
                        SendProgress.Value = done;
                        SetSendStatus($"Sending... {done}/{total}", "AccentBrush");
                    })));
            }
            finally { _sending = false; }

            var processed = selected.Where(i => i.Status != FileSearchConfig.Pending).ToList();
            var logMessage = WriteLog(processed, dest);

            var text = (summary.IsStopped ? "Sending stopped. " : "") +
                       $"Done: {summary.Sent} SENT, {summary.Replaced} REPLACED, {summary.Exists} EXISTS (not replaced), {summary.Failed} FAILED.";
            SetSendStatus(text + logMessage, summary.Failed > 0 ? "BadBrush" : "OkBrush");

            // ang mga nai-send na ay tinatanggal sa pagkakapili para hindi maipadala ulit nang hindi sinasadya
            _suspendCount = true;
            foreach (var it in processed)
                if (it.Status is FileSearchConfig.Sent or FileSearchConfig.Replaced) it.IsChecked = false;
            _suspendCount = false;
            UpdateSelectedCount();

            // tapos na: itago ang progress at magpakita ng malinaw na mensahe
            SendProgress.Visibility = Visibility.Collapsed;
            ButtonIcons.SetLabel(SendButton, "SEND");
            int ok = summary.Sent + summary.Replaced;
            var owner = Window.GetWindow(this);
            if (summary.IsStopped)
                MessageBox.Show(owner, $"Sending stopped. {ok} item(s) were sent before it stopped.",
                    "Send to", MessageBoxButton.OK, MessageBoxImage.Information);
            else if (summary.Failed > 0)
                MessageBox.Show(owner, $"{ok} item(s) sent, {summary.Failed} FAILED.\n\nSee the Status column.",
                    "Send to", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(owner,
                    (ok > 0 ? $"Sent successfully: {ok} item(s)." : "Nothing was sent.") +
                    (summary.Exists > 0 ? $"\n{summary.Exists} already in the destination (not replaced)." : "") +
                    $"\n\nTo: {dest}",
                    "Send to", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception)
        {
            SetSendStatus("There was a problem sending the files. Try again.", "BadBrush");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            ButtonIcons.SetLabel(SendButton, "SEND");
            SendProgress.Visibility = Visibility.Collapsed;
            SetBusy(false);
        }
    }

    private string WriteLog(List<SearchItem> processed, string destination)
    {
        if (processed.Count == 0) return "";
        var saving = (_settings.SavingPath ?? "").Trim();
        if (saving.Length == 0) return " Not logged: no Saving path in Settings.";
        try
        {
            var file = FileSearchEngine.AppendLog(saving, _settings.SenderName ?? "", processed, destination);
            return " Logged to " + file;
        }
        catch (UnauthorizedAccessException) { return " Not logged: no access to the Saving path."; }
        catch (Exception) { return " Not logged: there was a problem writing the log."; }
    }

    private static void RememberManual(string path)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            File.WriteAllText(LastDestinationFile, path);
        }
        catch { /* ok lang kung hindi ma-save */ }
    }
}
