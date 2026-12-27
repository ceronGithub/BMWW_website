using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Endorsement tab ng Dashboard (A-lite, read-only). Ang MainWindow ang tumatawag ng Update kada refresh;
/// muling iginuguhit lang kapag may nabago sa server o nagpalit ang shift (bagong shift = malinis ang pahina).
/// PRINT at EMAIL: pinakabagong PDF sa [Server path]\endorsement\, gawa ng BMWW.
/// </summary>
public partial class EndorsementTab : UserControl
{
    private string _server = "";
    private string _signature = "\u0001";
    private int _count;

    public EndorsementTab()
    {
        InitializeComponent();
        UpdateButtons();

        // Sheet3 #8: huwag bumalik sa TOP kapag na-rebuild ang pahina (ongoing measurement = paulit-ulit na rebuild).
        PageScroll.ScrollChanged += PageScroll_ScrollChanged;
        MachineTabs.RequestBringIntoView += (_, e) => { if (Restoring) e.Handled = true; };      // ang pag-select ng tab ay hindi na mag-i-scroll sa itaas
        PageScroll.PreviewMouseWheel += (_, _) => _restoreTo = -1;                               // ang user ang nag-scroll: tigil na ang pagbabalik
        PageScroll.PreviewMouseLeftButtonDown += (_, _) => _restoreTo = -1;
        PageScroll.PreviewKeyDown += (_, _) => _restoreTo = -1;
    }

    // Sheet3 #8: scroll position na ibabalik pagkatapos ng rebuild. Hinihintay na lumaki ulit ang pahina (charts / tables)
    // bago ibalik, hanggang 3 segundo; humihinto kapag ang user mismo ang nag-scroll.
    private double _restoreTo = -1;
    private DateTime _restoreUntil;
    private bool Restoring => _restoreTo >= 0 && DateTime.UtcNow <= _restoreUntil;

    private void PageScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, PageScroll) || _restoreTo < 0) return;     // galing sa scroll sa loob ng card: hindi ito
        if (!Restoring) { _restoreTo = -1; return; }
        if (Math.Abs(PageScroll.VerticalOffset - _restoreTo) > 0.5 && PageScroll.ScrollableHeight > 0)
            PageScroll.ScrollToVerticalOffset(Math.Min(_restoreTo, PageScroll.ScrollableHeight));
    }

    /// <summary>Design 09: machine tabs, sub-tabs (Correl | Repeatability | Trend | Lots), Master reading (kaliwa) | Master chart (kanan, mas malapad).
    /// Sa screen ng Dashboard lang; hindi ginagalaw ang EndorsementPage na gamit ng BMWW at ng PDF / print.</summary>
    private void TabsPage_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not BMWW.EndorsementPage { Content: StackPanel root } page || root.Children.Count < 2) return;
        root.Children[0].Visibility = Visibility.Collapsed;          // header ng machine (nasa machine tab na ang pangalan)
        root.Children[1].Visibility = Visibility.Collapsed;          // KPI strip
        if (page.FindName("SecCorrel") is Grid { ColumnDefinitions.Count: 3 } correl)
        {
            correl.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            correl.ColumnDefinitions[2].Width = new GridLength(1.3, GridUnitType.Star);
        }
    }

    /// <summary>Tinatawag sa UI thread. snap at shifts ay nabasa na sa background.</summary>
    public void Update(DashSnapshot snap, ShiftTimesJson shifts, bool shiftFound, string server, bool force)
    {
        _server = server;
        UpdateButtons();

        if (server.Length == 0)
        {
            Empty("Set the Server path in Settings to see the endorsement.");
            return;
        }
        if (!snap.Reachable)
        {
            Empty("Cannot find the sender folder in the Server path:\n" + snap.Root);
            return;
        }

        var key = DashShift.KeyNow(shifts);
        MaybeLoadNote(server, key);
        var sig = key + "|" + shifts.DayStart + shifts.DayEnd + shifts.NightStart + shifts.NightEnd + "\n" + snap.Signature;
        var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
        InfoText.Text = $"{DashShift.Label(key)}   |   {snap.Machines.Count} machine(s)   |   checked {time}   |   refreshes by itself when the server changes." +
                        (shiftFound ? "" : "   Shift times are not in the Server path yet: using the default (open BMWW once to write them).");

        if (!force && sig == _signature) return;
        _signature = sig;

        if (snap.Machines.Count == 0)
        {
            Empty("No data: no machine has sent anything to the Server path yet.");
            return;
        }

        var keep = (MachineTabs.SelectedItem as BMWW.EndorsementCard)?.Key;
        var cards = snap.Machines.Select(m =>
        {
            var card = DashEndorsement.Build(m, shifts, key);
            card.AutoImages = BMWW.EndorsementAutoImages.Load(DashReport.Root(_server), key, m.Pc);     // Images tab
            return card;
        }).ToList();
        _count = cards.Count;
        var machineCards = cards.ToList();                  // ang Attention at rekomendasyon ay sa unang pahina lang ng machine
        for (int i = snap.Machines.Count - 1; i >= 0; i--)
        {
            try { cards.InsertRange(i + 1, DashEndorsement.RecipePages(snap.Machines[i], shifts, key)); }
            catch (Exception ex) { DashLog.Error("Recipe pages", ex); }
        }
        EmptyNote.Visibility = Visibility.Collapsed;
        MachineTabs.Visibility = Visibility.Visible;
        // Kapag may ongoing measurement, paulit-ulit na nagbabago ang server at nare-rebuild ang pahina: dati bumabalik sa TOP.
        // Tandaan ang scroll position at ibalik pagkatapos ma-layout ang bagong pahina.
        double scrollKeep = Restoring ? _restoreTo : PageScroll.VerticalOffset;      // sunod-sunod na rebuild: ang orihinal na posisyon pa rin
        var idx = keep == null ? 0 : cards.FindIndex(c => c.Key == keep);
        if (scrollKeep > 0 && idx >= 0)
        {
            _restoreTo = scrollKeep;
            _restoreUntil = DateTime.UtcNow.AddSeconds(3);
        }
        else _restoreTo = -1;
        MachineTabs.ItemsSource = cards;
        BMWW.EndorsementAttention.Apply(AttentionBox, AttentionText, machineCards);
        ShowReco(BMWW.ShiftRecommendation.From(machineCards));
        MachineTabs.SelectedIndex = idx < 0 ? 0 : idx;
        if (_restoreTo >= 0)
            Dispatcher.BeginInvoke(new Action(() => { if (Restoring) PageScroll.ScrollToVerticalOffset(Math.Min(_restoreTo, PageScroll.ScrollableHeight)); }), DispatcherPriority.Loaded);
    }

    private void Empty(string text)
    {
        _signature = "\u0001";
        _count = 0;
        MachineTabs.ItemsSource = null;
        AttentionBox.Visibility = Visibility.Collapsed;
        ShowReco(null);
        MachineTabs.Visibility = Visibility.Collapsed;
        EmptyNote.Text = text;
        EmptyNote.Visibility = Visibility.Visible;
        InfoText.Text = "";
    }

    private void UpdateButtons()
    {
        bool has = _server.Length > 0;
        PrintButton.IsEnabled = has;
        EmailButton.IsEnabled = has;
        FolderButton.IsEnabled = has;
        ExcelButton.IsEnabled = has;
        SaveNoteButton.IsEnabled = has && !ViewerMode.BmwwViewer;      // viewer PC = read only
        NoteBox.IsReadOnly = ViewerMode.BmwwViewer;
    }

    // ---------- SHIFT NOTE (para sa susunod na shift) ----------

    private string _noteKey = "";
    private string _noteServer = "";
    private DateTime _noteLoadedAt = DateTime.MinValue;
    private bool _noteDirty;            // may tinype ang user na hindi pa na-save: huwag palitan ng nabasa sa server
    private bool _noteLoading;
    private bool _noteSetting;          // ang code ang nagpapalit ng laman ng NoteBox (hindi ang user)

    private void NoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_noteSetting) return;
        _noteDirty = true;
        NoteStatus.Text = "";
        NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
    }

    private void SetNote(string text)
    {
        _noteSetting = true;
        try { NoteBox.Text = text; }
        finally { _noteSetting = false; }
    }

    /// <summary>Basahin ang note ng shift na ito at ng nakaraang shift: kapag nagbago ang shift / server, at pagkatapos ay kada 30 segundo (kung walang tinitype).</summary>
    private void MaybeLoadNote(string server, string key)
    {
        bool changed = key != _noteKey || server != _noteServer;
        if (changed)
        {
            _noteKey = key;
            _noteServer = server;
            _noteDirty = false;
            SetNote("");
            NoteStatus.Text = "";
            PrevNoteText.Visibility = Visibility.Collapsed;
        }
        if (_noteLoading) return;
        if (!changed && (DateTime.UtcNow - _noteLoadedAt).TotalSeconds < 30) return;
        _ = LoadNoteAsync(server, key);
    }

    private async Task LoadNoteAsync(string server, string key)
    {
        _noteLoading = true;
        try
        {
            var prevKey = BMWW.ShiftHandoverStore.PreviousKey(key);
            var data = await Task.Run(() =>
            {
                var all = ShiftNoteStore.Load(server);
                return (Own: ShiftNoteStore.Own(all, key), Prev: all.LastOrDefault(n => n.Key == prevKey && !string.IsNullOrWhiteSpace(n.Text)));
            });
            if (key != _noteKey || server != _noteServer) return;        // nagpalit ng shift habang nagbabasa
            _noteLoadedAt = DateTime.UtcNow;
            if (!_noteDirty)
            {
                SetNote(data.Own?.Text ?? "");
                NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
                if (data.Own != null)
                    NoteStatus.Text = $"Saved by {data.Own.By}, {data.Own.At.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture)}";
            }
            if (data.Prev != null)
            {
                PrevNoteText.Text = $"Note from the previous shift ({BMWW.ShiftHandoverStore.Label(prevKey)}, by {data.Prev.By}): {data.Prev.Text}";
                PrevNoteText.Visibility = Visibility.Visible;
            }
            else PrevNoteText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) { DashLog.Error("Shift note load", ex); }
        finally { _noteLoading = false; }
    }

    private async void SaveNote_Click(object sender, RoutedEventArgs e)
    {
        if (_noteKey.Length == 0 || _noteServer.Length == 0)
        {
            NoteStatus.Text = "Set the Server path in Settings first.";
            NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("BadBrush");
            return;
        }
        var key = _noteKey;
        var server = _noteServer;
        var text = NoteBox.Text;
        SaveNoteButton.IsEnabled = false;
        try
        {
            var err = await Task.Run(() => ShiftNoteStore.Save(server, key, text));
            if (err.Length > 0)
            {
                NoteStatus.Text = err;
                NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("BadBrush");
            }
            else
            {
                _noteDirty = false;
                _noteLoadedAt = DateTime.MinValue;       // basahin ulit sa susunod na refresh
                NoteStatus.Text = string.IsNullOrWhiteSpace(text) ? "Note removed." : "Note saved " + DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
                NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Shift note save", ex);
            NoteStatus.Text = "Cannot save the note: " + ex.Message;
            NoteStatus.Foreground = (System.Windows.Media.Brush)FindResource("BadBrush");
        }
        finally { UpdateButtons(); }
    }

    /// <summary>Auto recommendation sa ilalim ng note. null = walang ipapakita.</summary>
    private void ShowReco(List<string>? lines)
    {
        if (lines == null) { RecoText.Text = ""; return; }
        if (lines.Count == 0)
        {
            RecoText.Text = "No issue found.";
            RecoText.Foreground = (System.Windows.Media.Brush)FindResource("OkBrush");
            return;
        }
        RecoText.Text = string.Join(Environment.NewLine, lines.Select(l => "\u2022  " + l));
        RecoText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
    }

    private void ShowAction(string text, bool bad)
    {
        ActionText.Text = text;
        ActionText.Foreground = (System.Windows.Media.Brush)FindResource(bad ? "BadBrush" : "MutedBrush");
    }

    private const string NoReport = "There is no saved report yet. BMWW creates it at the shift change, or with Create Report in its Endorsement tab.";

    /// <summary>Binubuksan ang pinakabagong Endorsement_*.xlsx (gawa ng BMWW). Binubuksan lang; walang binabago.</summary>
    private void Excel_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var xlsx = DashReport.LatestXlsx(_server);
            if (xlsx == null) { ShowAction("There is no saved Excel report yet. BMWW creates it at the shift change, together with the PDF.", true); return; }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(xlsx) { UseShellExecute = true });
            ShowAction($"Opened {Path.GetFileName(xlsx)}.", false);
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement excel", ex);
            ShowAction("Cannot open the Excel report: " + ex.Message, true);
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var pdf = DashReport.LatestPdf(_server);
            if (pdf == null) { ShowAction(NoReport, true); return; }
            var r = DashReport.Print(pdf);
            ShowAction(r.Message, r.Bad);
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement print", ex);
            ShowAction("Cannot print: " + ex.Message, true);
        }
    }

    private void Email_Click(object sender, RoutedEventArgs e)
    {
        if (EmailButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = EmailButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void EmailOutlook_Click(object sender, RoutedEventArgs e) => SendEmail(true);
    private void EmailGmail_Click(object sender, RoutedEventArgs e) => SendEmail(false);

    private void SendEmail(bool outlook)
    {
        try
        {
            var pdf = DashReport.LatestPdf(_server);
            if (pdf == null) { ShowAction(NoReport, true); return; }

            var label = DashReport.LabelOf(pdf);
            var subject = "Endorsement - " + label;
            var body = "Endorsement report: " + label + Environment.NewLine +
                       "Attached: " + Path.GetFileName(pdf) + " (one page per machine)." + Environment.NewLine + Environment.NewLine +
                       "Saved at: " + pdf;

            var error = outlook ? DashReport.EmailOutlook(pdf, subject, body) : DashReport.EmailGmail(pdf, subject, body);
            if (error != null) ShowAction(error, true);
            else ShowAction(outlook ? $"Outlook message opened with {Path.GetFileName(pdf)} attached. Press Send there."
                                    : $"Gmail opened. Drag {Path.GetFileName(pdf)} from the folder that opened into the message.", false);
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement email", ex);
            ShowAction("Cannot create the email: " + ex.Message, true);
        }
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // S4-23: ang folder ng KASALUKUYANG shift ([petsa]-[Shift]) ang bubuksan, hindi ang pinakabagong PDF (Morning kapag Night na)
            var root = DashReport.Root(_server);
            if (root != null && Directory.Exists(root))
            {
                var key = DashShift.KeyNow(DashShift.Load(_server, out _));          // "2026-12-05|Night"
                var shiftDir = key.Length == 0 ? null : Path.Combine(root, key.Replace('|', '-'));
                if (shiftDir != null && Directory.Exists(shiftDir))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{shiftDir}\"") { UseShellExecute = true });
                    return;
                }
                ShowAction("No report for the current shift yet (" + DashShift.Label(key) + "). Opening the endorsement folder.", false);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{root}\"") { UseShellExecute = true });
            }
            else ShowAction(NoReport, true);
        }
        catch (Exception ex)
        {
            DashLog.Error("Endorsement folder", ex);
            ShowAction("Cannot open the reports folder: " + ex.Message, true);
        }
    }
}
