using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Dashboard;

/// <summary>
/// Endorsement tab ng Dashboard (A-lite, read-only). Ang MainWindow ang tumatawag ng Update kada refresh;
/// muling iginuguhit lang kapag may nabago sa server o nagpalit ang shift (bagong shift = malinis ang pahina).
/// PRINT at EMAIL: pinakabagong PDF sa [Server path]\endorsement\, gawa ng TDK-TPC.
/// </summary>
public partial class EndorsementTab : UserControl
{
    private string _server = "";
    private string _signature = "\u0001";
    private int _count;
    private string _noteKey = "";                 // shift kung saan huling na-load ang note box
    private bool _noteDirty;                      // may tinype ang user na hindi pa na-save: huwag palitan ang laman
    private bool _noteLoading;
    private DateTime _noteReadAt = DateTime.MinValue;

    private static bool _magazine = true;         // Magazine ang default; natatandaan habang bukas ang Dashboard

    public EndorsementTab()
    {
        InitializeComponent();
        ApplyLayout();
        UpdateButtons();
    }

    private void Layout_Click(object sender, RoutedEventArgs e)
    {
        _magazine = !_magazine;
        ApplyLayout();
    }

    /// <summary>Magazine (EndorsementMagazine.xaml) o Classic (EndorsementPage, ang dati). Ang pagpapalit ng template ay gagawa ulit ng pahina ng napiling machine.</summary>
    private void ApplyLayout()
    {
        MachineTabs.ContentTemplate = (DataTemplate)Resources[_magazine ? "MagazineTpl" : "ClassicTpl"];
        LayoutButton.Content = _magazine ? "LAYOUT: MAGAZINE" : "LAYOUT: CLASSIC";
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
        RefreshNotes(key, force);
        var sig = key + "|" + shifts.DayStart + shifts.DayEnd + shifts.NightStart + shifts.NightEnd + "\n" + snap.Signature;
        var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
        InfoText.Text = $"{DashShift.Label(key)}   |   {snap.Machines.Count} machine(s)   |   checked {time}   |   refreshes by itself when the server changes." +
                        (shiftFound ? "" : "   Shift times are not in the Server path yet: using the default (open TDK-TPC once to write them).");

        if (!force && sig == _signature) return;
        _signature = sig;

        if (snap.Machines.Count == 0)
        {
            Empty("No data: no machine has sent anything to the Server path yet.");
            return;
        }

        var keep = (MachineTabs.SelectedItem as Slider_lapping.EndorsementCard)?.Key;
        var cards = snap.Machines.Select(m => DashEndorsement.Build(m, shifts, key)).ToList();
        _count = cards.Count;
        EmptyNote.Visibility = Visibility.Collapsed;
        MachineTabs.Visibility = Visibility.Visible;
        MachineTabs.ItemsSource = cards;
        var idx = keep == null ? 0 : cards.FindIndex(c => c.Key == keep);
        MachineTabs.SelectedIndex = idx < 0 ? 0 : idx;
    }

    // ---------- BH9: note para sa susunod na shift ----------

    private void RefreshNotes(string key, bool force)
    {
        // basahin ang server kada 20 segundo lang (o kapag nagpalit ng shift / force)
        if (!force && key == _noteKey && (DateTime.Now - _noteReadAt).TotalSeconds < 20) return;
        _noteReadAt = DateTime.Now;
        var all = ShiftNoteStore.Load(_server);
        var prev = ShiftNoteStore.FromPrevious(all, key);
        PrevNoteBox.Visibility = prev == null ? Visibility.Collapsed : Visibility.Visible;
        if (prev != null)
        {
            PrevNoteHead.Text = $"From {DashShift.Label(prev.Key)}  -  {prev.By}, {prev.At.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture)}";
            PrevNoteText.Text = prev.Text;
        }
        OwnNoteHead.Text = "Your note (" + DashShift.Label(key) + ") for the shift after this one:";
        if (key != _noteKey) _noteDirty = false;
        if (!_noteDirty)                           // hindi binubura ang tine-type ng user habang nag-a-auto refresh
        {
            _noteLoading = true;
            try { OwnNoteBox.Text = ShiftNoteStore.Own(all, key)?.Text ?? ""; }
            finally { _noteLoading = false; }
        }
        _noteKey = key;
        NoteSaveButton.IsEnabled = _server.Length > 0;
    }

    private void OwnNote_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_noteLoading) return;
        _noteDirty = true;
        NoteStatus.Text = "Not saved yet.";
    }

    private void NoteSave_Click(object sender, RoutedEventArgs e)
    {
        if (_noteKey.Length == 0) { NoteStatus.Text = "Wait for the shift to load."; return; }
        var error = ShiftNoteStore.Save(_server, _noteKey, OwnNoteBox.Text);
        if (error.Length > 0) { NoteStatus.Text = error; return; }
        _noteDirty = false;
        NoteStatus.Text = "Saved " + DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) + ".";
    }

    private void Empty(string text)
    {
        _signature = "\u0001";
        _count = 0;
        MachineTabs.ItemsSource = null;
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
    }

    private void ShowAction(string text, bool bad)
    {
        ActionText.Text = text;
        ActionText.Foreground = (System.Windows.Media.Brush)FindResource(bad ? "BadBrush" : "MutedBrush");
    }

    private const string NoReport = "There is no saved report yet. TDK-TPC creates it at the shift change, or with Create Report in its Endorsement tab.";

    /// <summary>Binubuksan ang pinakabagong Endorsement_*.xlsx (gawa ng TDK-TPC). Binubuksan lang; walang binabago.</summary>
    private void Excel_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var xlsx = DashReport.LatestXlsx(_server);
            if (xlsx == null) { ShowAction("There is no saved Excel report yet. TDK-TPC creates it at the shift change, together with the PDF.", true); return; }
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
