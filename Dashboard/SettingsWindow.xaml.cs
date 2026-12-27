using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Dashboard;

/// <summary>
/// Settings ng Dashboard (Server path, Games, Server reader BAT na may status). Walang sinusulat dito: ibinabalik lang ang bagong settings (Result);
/// ang MainWindow ang nagse-save. Tinitiyak na tama ang mga path at saklaw ng mga numero bago isara.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Bagong settings kapag Save ang pinindot (kopya; hindi ginagalaw ang orihinal).</summary>
    public DashSettings Result { get; private set; }

    private readonly bool _clo1a;

    /// <param name="clo1a">true = binuksan mula sa CLO1A bookmark: parehong window, CLO1A Server path at CLO1A reader.</param>
    public SettingsWindow(DashSettings current, bool clo1a = false)
    {
        _clo1a = clo1a;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 20;     // hindi lalampas sa screen; ang laman ay nag-i-scroll
        Loaded += (_, _) => { try { BMWW.ButtonIcons.Apply(this); } catch { /* icon lang; ligtas laktawan */ } };   // S4-29

        ServerBox.Text = clo1a ? Clo1aReader.GetOwnServerPath() : current.ServerPath;
        if (clo1a)
        {
            Title = "CLO1A Settings";
            ServerReaderBox.Visibility = Visibility.Collapsed;
            Clo1aReaderBox.Visibility = Visibility.Visible;
            BmwwSavingBox.Visibility = Visibility.Collapsed;            // CM-1: may sariling Saving path ang CLO1A
            Clo1aSavingBox.Visibility = Visibility.Visible;
            Clo1aMasterStdBox.Visibility = Visibility.Visible;          // CM-2: master standard uploader
            Clo1aSavingPathBox.Text = Clo1aSaving.Load();
            Clo1aShiftBox.Visibility = Visibility.Visible;              // CM-5: Shift ng CLO1A
            FillClo1aShiftBoxes(Clo1aShift.Load());
        }
        (SavingBox.Text, ReceiverBox.Text) = DashSaving.Load();
        ShowGamesBox.IsChecked = current.ShowGames;
        FocusBox.SelectedIndex = current.Focus == "BMWW" ? 1 : current.Focus == "CLO1A" ? 2 : 0;     // FOCUS-01
        NoPopupBox.IsChecked = current.NoPopup;                                                        // NOPOPUP-01
        SoundBox.IsChecked = current.AlertSound;
        VoiceBox.IsChecked = current.AlertVoice;

        Result = new DashSettings
        {
            ServerPath = current.ServerPath,
            AutoRefresh = current.AutoRefresh,
            ShowGames = current.ShowGames,
            Focus = current.Focus,
            NoPopup = current.NoPopup,
            AlertSound = current.AlertSound,
            AlertVoice = current.AlertVoice,
            GamesPasswordSalt = current.GamesPasswordSalt,
            GamesPasswordHash = current.GamesPasswordHash,
        };
        UpdatePasswordText();
        BuildRoleCard();                                                // VW-04
        if (clo1a) _ = RefreshMasterStdAsync();

        // Status ng BMWW_server_reader.bat: lokal na file lang ang tinitingnan (magaan), kada 2 segundo habang bukas ang window
        RefreshReaderStatus();
        RefreshClo1aStatus();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => { RefreshReaderStatus(); RefreshClo1aStatus(); };
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    // ---------- VW-04: PC role (viewer o main PC) at mga hakbang ng setup ----------

    private TextBlock _roleTitle = null!, _roleText = null!;

    /// <summary>Card sa ilalim ng Server path: sinasabi kung VIEWER PC o MAIN PC ang PC na ito ayon sa mga path sa mga box (nagbabago habang nagta-type) at ang mga hakbang ng setup ng viewer.</summary>
    private void BuildRoleCard()
    {
        if (ServerBox.Parent is not Grid serverRow || serverRow.Parent is not StackPanel host) return;
        _roleTitle = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
        _roleText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Get("MutedBrush") };
        var inner = new StackPanel();
        inner.Children.Add(_roleTitle);
        inner.Children.Add(_roleText);
        var card = new Border
        {
            Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = Palette.Get("SubtleBrush"), BorderBrush = Palette.Get("CardEdgeBrush"), Child = inner,
        };
        host.Children.Insert(host.Children.IndexOf(serverRow) + 1, card);
        ServerBox.TextChanged += (_, _) => UpdateRoleCard();
        SavingBox.TextChanged += (_, _) => UpdateRoleCard();
        Clo1aSavingPathBox.TextChanged += (_, _) => UpdateRoleCard();
        UpdateRoleCard();
    }

    private void UpdateRoleCard()
    {
        if (_roleTitle == null) return;
        var server = ServerBox.Text.Trim();
        var saving = (_clo1a ? Clo1aSavingPathBox.Text : SavingBox.Text).Trim().Trim('"');
        if (server.Length == 0)
        {
            _roleTitle.Text = "PC role: not set up yet";
            _roleText.Text = "Set the Server path first. A PC with only a Server path (no Saving path) is a VIEWER PC: it only reads from the Server.";
        }
        else if (saving.Length == 0)
        {
            _roleTitle.Text = "PC role: VIEWER PC (read only)";
            _roleText.Text = _clo1a
                ? "This PC only reads from the Server: it shows the status and the correlation made by the main PC of CLO1A. It does not correlate and cannot upload a master standard.\n"
                  + "Viewer setup: 1) Server path: Browse, choose the folder that has the \"sender\" folder, then Save. 2) Leave the CLO1A Saving path blank. "
                  + "3) Do not install CLO1A.exe, clo1a_sync.bat, clo1a_status_detector.bat or CLO1A_auto_correlate.bat on this PC. "
                  + "4) Optional: CLO1A_server_reader.bat (only needed for Focus on CLO1A ongoing).\n"
                  + "The main PC of CLO1A must have the Saving path set, the master standard uploaded, and the Dashboard CLO1A or CLO1A_auto_correlate.bat running."
                : "This PC only reads from the Server. It does not write the Desktop lot Excel or the group Excel, and the edits (rename, operator, bar type, tag, notes, targeting, wafer limits) are turned off.\n"
                  + "Viewer setup: 1) Server path: Browse, choose the folder that has the \"sender\" folder, then Save. 2) Leave the Saving path and Receiver path blank. "
                  + "3) Optional: BAT files > Server reader (BAT) > Open BAT > [1] Install (a local copy so the Dashboard does not lag).";
        }
        else
        {
            _roleTitle.Text = "PC role: MAIN PC (can edit and writes to the Server)";
            _roleText.Text = "This PC has a Saving path. To make it a viewer PC (read only), leave the Saving path blank and press Save.";
        }
    }

    /// <summary>Berde = tumatakbo ang reader; amber = naghihintay / walang abot sa server; pula = hindi tumatakbo o hindi naka-install.</summary>
    private void RefreshReaderStatus()
    {
        string brush, text;
        try
        {
            var info = ServerCache.Check(ServerBox.Text.Trim());
            var last = info.Status?.LastOkAt?.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) ?? "-";
            switch (info.State)
            {
                case ServerReaderState.Running when info.UseCache && info.Status is { Reachable: false }:
                    brush = "WarnBrush"; text = $"Running, but the server cannot be reached now. The Dashboard shows the last data (copied {last}).";
                    break;
                case ServerReaderState.Running when info.UseCache:
                    brush = "OkBrush"; text = $"Running. The Dashboard reads its local copy (last full copy {last}).";
                    break;
                case ServerReaderState.Running:
                    brush = "WarnBrush"; text = "Running, waiting for the first copy (or the reader uses a different Server path than the one above).";
                    break;
                case ServerReaderState.NotRunning:
                    brush = "BadBrush"; text = "Installed but NOT running. Press Open BAT and choose [3] Start.";
                    break;
                default:
                    brush = "BadBrush"; text = "NOT installed. Press Open BAT and choose [1] Install.";
                    break;
            }
        }
        catch (Exception ex)
        {
            DashLog.Error("Settings reader status", ex);
            brush = "WarnBrush"; text = "Cannot read the reader status: " + ex.Message;
        }
        ReaderDot.Fill = Palette.Get(brush);
        ReaderStatusText.Text = text;
    }

    /// <summary>Icon rail: isang page lang ang nakikita (BAT files, About and Paths, Games).</summary>
    private void Rail_Checked(object sender, RoutedEventArgs e)
    {
        if (PageBat == null || PagePaths == null || PageGames == null) return;      // nabubuo pa ang window
        PageBat.Visibility = RailBat.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PagePaths.Visibility = RailPaths.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageGames.Visibility = RailGames.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Buksan ang menu ng BMWW_server_reader.bat (Install / Uninstall / Start / Stop / Status / Watch live).</summary>
    private void OpenReaderBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = ServerCache.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("BMWW_server_reader.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open reader bat (settings)", ex);
            ShowError("Cannot open the reader BAT: " + ex.Message);
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya sa ibang PC).</summary>
    private void OpenReaderLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = ServerCache.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("BMWW_server_reader.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open reader bat location", ex);
            ShowError("Cannot open the folder: " + ex.Message);
        }
    }

    private static string RestyleBat => Path.Combine(AppContext.BaseDirectory, "dashboard_excel_restyle.bat");

    /// <summary>Buksan ang menu ng dashboard_excel_restyle.bat (Restyle now / Install / Uninstall / Show log).</summary>
    private void OpenRestyleBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = RestyleBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_excel_restyle.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open restyle bat (settings)", ex);
            ShowError("Cannot open the restyle BAT: " + ex.Message);
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya sa ibang PC).</summary>
    private void OpenRestyleLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = RestyleBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_excel_restyle.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open restyle bat location", ex);
            ShowError("Cannot open the folder: " + ex.Message);
        }
    }

    private static string CheckAverageBat => Path.Combine(AppContext.BaseDirectory, "Check_Average.bat");

    /// <summary>Buksan ang Check_Average.bat (read-only: hinahanap kung bakit blangko ang AVERAGE).</summary>
    private void OpenCheckAverageBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = CheckAverageBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("Check_Average.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open check average bat (settings)", ex);
            ShowError("Cannot open the Check Average BAT: " + ex.Message);
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya, kasama ang Check_Average.ps1, sa machine PC).</summary>
    private void OpenCheckAverageLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = CheckAverageBat;
        try
        {
            if (!File.Exists(bat)) { ShowError("Check_Average.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open check average bat location", ex);
            ShowError("Cannot open the folder: " + ex.Message);
        }
    }


    private void UpdatePasswordText()
    {
        PasswordText.Text = "Games password: saved in the Server path (locked file)";
        PasswordBtn.Visibility = Visibility.Collapsed;      // walang palitan dito; ang BMWW Settings lang ang makakapagpalit
    }

    /// <summary>Palitan (hinihingi ang kasalukuyan) o gumawa ng password. Nasa Result lang ito; mase-save kapag pinindot ang Save.</summary>
    private void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var mode = Result.HasGamesPassword ? GamesPasswordWindow.Mode.Change : GamesPasswordWindow.Mode.Create;
        if (new GamesPasswordWindow(Result, mode) { Owner = this }.ShowDialog() == true) UpdatePasswordText();
    }

    private void BrowseServer_Click(object sender, RoutedEventArgs e) => Browse(ServerBox, "Choose the Server path");

    private void Browse(System.Windows.Controls.TextBox box, string title)
    {
        var dlg = new OpenFolderDialog { Title = title };
        if (Directory.Exists(box.Text.Trim())) dlg.InitialDirectory = box.Text.Trim();
        if (dlg.ShowDialog(this) == true) box.Text = dlg.FolderName;
    }


    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void RefreshClo1aStatus()
    {
        if (!_clo1a) return;
        try
        {
            var state = Clo1aReader.Check().State;
            var (brush, text) = state switch
            {
                Clo1aReaderState.Running => ("OkBrush", "Running."),
                Clo1aReaderState.NotRunning => ("BadBrush", "Installed but NOT running. Press Open BAT and choose [3] Start."),
                _ => ("BadBrush", "NOT installed. Press Open BAT and choose [1] Install."),
            };
            Clo1aDot.Fill = (System.Windows.Media.Brush)FindResource(brush);
            Clo1aStatusText.Text = text;

            // Sheet3 #6: background watcher ng CLO1A auto correlate
            var (aBrush, aText) = Clo1aAutoWatcher.Check() switch
            {
                Clo1aAutoState.Running => ("OkBrush", "Running. New MASTER files are correlated even when the Dashboard is closed."),
                Clo1aAutoState.NotRunning => ("BadBrush", "Installed but NOT running. Press Open BAT and choose [3] Start."),
                _ => ("WarnBrush", "NOT installed: auto correlate only runs while the Dashboard is open. Press Open BAT and choose [1] Install."),
            };
            Clo1aAutoDot.Fill = (System.Windows.Media.Brush)FindResource(aBrush);
            Clo1aAutoText.Text = aText;
        }
        catch (Exception ex) { DashLog.Error("CLO1A reader status (settings)", ex); }
    }

    private void OpenClo1aAutoBat_Click(object sender, RoutedEventArgs e) => StartClo1aAuto(new ProcessStartInfo(Clo1aAutoWatcher.Bat));

    private void OpenClo1aAutoBatLocation_Click(object sender, RoutedEventArgs e) =>
        StartClo1aAuto(new ProcessStartInfo("explorer.exe", $"/select,\"{Clo1aAutoWatcher.Bat}\""));

    private void StartClo1aAuto(ProcessStartInfo info)
    {
        try
        {
            if (!File.Exists(Clo1aAutoWatcher.Bat)) { ShowError("CLO1A_auto_correlate.bat was not found next to the Dashboard."); return; }
            info.UseShellExecute = true;
            info.WorkingDirectory = AppContext.BaseDirectory;
            Process.Start(info);
        }
        catch (Exception ex) { DashLog.Error("Open CLO1A auto correlate bat (settings)", ex); ShowError("Cannot open it: " + ex.Message); }
    }

    private void OpenClo1aBat_Click(object sender, RoutedEventArgs e) => StartClo1a(new ProcessStartInfo(Clo1aReader.ReaderBat));

    private void OpenClo1aBatLocation_Click(object sender, RoutedEventArgs e) =>
        StartClo1a(new ProcessStartInfo("explorer.exe", $"/select,\"{Clo1aReader.ReaderBat}\""));

    private void StartClo1a(ProcessStartInfo info)
    {
        try
        {
            if (!File.Exists(Clo1aReader.ReaderBat)) { ShowError("CLO1A_server_reader.bat was not found next to the Dashboard."); return; }
            info.UseShellExecute = true;
            info.WorkingDirectory = AppContext.BaseDirectory;
            Process.Start(info);
        }
        catch (Exception ex) { DashLog.Error("Open CLO1A reader bat (settings)", ex); ShowError("Cannot open it: " + ex.Message); }
    }

    private void BrowseSaving_Click(object sender, RoutedEventArgs e) => Browse(SavingBox, "Choose the Saving path");

    private void BrowseClo1aSaving_Click(object sender, RoutedEventArgs e) => Browse(Clo1aSavingPathBox, "Choose the CLO1A Saving path");

    // ---------- CM-2: CLO1A Master standard (uploader) ----------

    /// <summary>Kunin ang CLO1A Saving path sa box at i-save agad (para sumunod ang setting sa pinagsulatan ng file). Kapag blangko o hindi umiiral ang folder: may mensahe at false.</summary>
    private bool TryUseClo1aSavingPath(out string saving)
    {
        saving = Clo1aSavingPathBox.Text.Trim().Trim('"');
        if (saving.Length == 0 || !Path.IsPathRooted(saving) || !Directory.Exists(saving))
        {
            ShowError("Set the CLO1A Saving path first (a full path to an existing folder, for example D:\\CLO1A_data), then upload the master standard.");
            return false;
        }
        try { Clo1aSaving.Save(saving); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DashLog.Error("Save CLO1A saving path", ex);
            ShowError("Cannot save the CLO1A Saving path: " + ex.Message);
            return false;
        }
        return true;
    }

    /// <summary>Upload button: pumili ng .xlsx, sinusuri (background), kinokopya sa [CLO1A Saving path]\master_standard. Auto-save: hindi kailangan ang Save button.</summary>
    private async void UploadMasterStd_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        if (!TryUseClo1aSavingPath(out var saving)) return;
        var dlg = new OpenFileDialog
        {
            Title = "Choose the CLO1A master standard (Excel)",
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) != true) return;

        var file = dlg.FileName;
        UploadMasterStdBtn.IsEnabled = false;
        MasterStdStatus.Foreground = Palette.Get("MutedBrush");
        MasterStdStatus.Text = "Checking and saving...";
        try
        {
            var result = await Task.Run(() => Clo1aMasterStandard.Upload(saving, file));
            if (result.Error.Length > 0) ShowError(result.Error);
            await RefreshMasterStdAsync();
        }
        catch (Exception ex)
        {
            DashLog.Error("Upload master standard", ex);
            ShowError("Cannot upload the master standard: " + ex.Message);
        }
        finally { UploadMasterStdBtn.IsEnabled = true; }
    }

    /// <summary>Ipakita ang ACTIVE na master standard (o kung bakit wala).</summary>
    private async Task RefreshMasterStdAsync()
    {
        if (!_clo1a) return;
        var saving = Clo1aSaving.Load();
        if (saving.Length == 0 || !Directory.Exists(saving))
        {
            MasterStdStatus.Foreground = Palette.Get("WarnBrush");
            MasterStdStatus.Text = "The CLO1A Saving path is not set yet.";
            return;
        }
        var result = await Task.Run(() => Clo1aMasterStandard.LoadActive(saving));
        if (result.Info == null && result.Error.Length == 0)
        {
            MasterStdStatus.Foreground = Palette.Get("WarnBrush");
            MasterStdStatus.Text = "No master standard uploaded yet.";
        }
        else if (result.Info == null)
        {
            MasterStdStatus.Foreground = Palette.Get("BadBrush");
            MasterStdStatus.Text = "The active master standard cannot be used: " + result.Error;
        }
        else
        {
            var info = result.Info;
            MasterStdStatus.Foreground = Palette.Get("OkBrush");
            MasterStdStatus.Text = $"Active: {Path.GetFileName(info.FilePath)}\n"
                + $"Slider type {(info.SliderType.Length > 0 ? info.SliderType : "-")}  |  {info.Points.Count} points ({info.ValidCount} with a value, {info.OverRangeCount} over-range)  |  saved {info.SavedAt.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture)}";
        }
    }

    private void OpenMasterStdFolder_Click(object sender, RoutedEventArgs e)
    {
        var saving = Clo1aSaving.Load();
        var dir = Path.Combine(saving, Clo1aMasterStandard.FolderName);
        if (saving.Length == 0 || !Directory.Exists(dir)) { ShowError("The master_standard folder does not exist yet. Upload a master standard first."); return; }
        try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
        catch (Exception ex) { DashLog.Error("Open master_standard folder", ex); ShowError("Cannot open the folder: " + ex.Message); }
    }
    private void BrowseReceiver_Click(object sender, RoutedEventArgs e) => Browse(ReceiverBox, "Choose the Receiver path");

    private void OpenReceiverBat_Click(object sender, RoutedEventArgs e)
    {
        var bat = Path.Combine(AppContext.BaseDirectory, "dashboard_receiver_reader.bat");
        try
        {
            if (!File.Exists(bat)) { ShowError("dashboard_receiver_reader.bat was not found next to the Dashboard: " + bat); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex) { DashLog.Error("Open receiver reader bat", ex); ShowError("Cannot open the BAT: " + ex.Message); }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var server = ServerBox.Text.Trim();

        if (!CheckFolder(server, "Server path")) return;
        var saving = SavingBox.Text.Trim();
        var receiver = ReceiverBox.Text.Trim();
        if (!CheckFolder(saving, "Saving path") || !CheckFolder(receiver, "Receiver path")) return;
        if (_clo1a && !CheckFolder(Clo1aSavingPathBox.Text.Trim().Trim('"'), "CLO1A Saving path")) return;
        ShiftTimesJson? clo1aShifts = null;
        if (_clo1a)
        {
            // CM-5: suriin ang Shift ng CLO1A bago mag-save ng kahit ano (pulang frame sa maling box)
            ClearClo1aShiftErrors();
            var texts = Clo1aShiftBoxes().Select(b => b.Text).ToArray();
            if (!Clo1aShift.Check(texts, out var okShifts, out var bad, out var shiftError))
            {
                var frames = Clo1aShiftFrames();
                foreach (var i in bad) frames[i].BorderBrush = Palette.Get("BadBrush");
                ShowError(shiftError);
                return;
            }
            clo1aShifts = okShifts;
        }
        if (saving.Length > 0 && string.Equals(saving.TrimEnd('\\'), receiver.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        { ShowError("Saving path and Receiver path must be different folders."); return; }
        try { DashSaving.Save(saving, receiver); }
        catch (Exception ex) { ShowError("Cannot save the paths: " + ex.Message); return; }

        if (_clo1a)
        {
            try { Clo1aReader.SetServerPath(server); }
            catch (Exception ex) { ShowError("Cannot save the CLO1A Server path: " + ex.Message); return; }
            try { Clo1aSaving.Save(Clo1aSavingPathBox.Text.Trim().Trim('"')); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("Cannot save the CLO1A Saving path: " + ex.Message); return; }
            try { if (clo1aShifts != null) Clo1aShift.Save(clo1aShifts); }
            catch (Exception ex) { DashLog.Error("CLO1A settings save shift", ex); ShowError("Cannot save the CLO1A shift times: " + ex.Message); return; }
        }
        else Result.ServerPath = server;
        Result.ShowGames = ShowGamesBox.IsChecked == true;
        Result.Focus = FocusBox.SelectedIndex == 1 ? "BMWW" : FocusBox.SelectedIndex == 2 ? "CLO1A" : "Off";     // FOCUS-01
        Result.NoPopup = NoPopupBox.IsChecked == true;                                                          // NOPOPUP-01
        Result.AlertSound = SoundBox.IsChecked == true;
        Result.AlertVoice = VoiceBox.IsChecked == true;
        DialogResult = true;
    }

    // ---------- CM-5: Shift ng CLO1A (kopya ng Settings > Shift ng BMWW; Clo1aShift.cs ang imbakan at validation) ----------

    private System.Windows.Controls.TextBox[] Clo1aShiftBoxes() => new[] { Clo1aDayStartBox, Clo1aDayEndBox, Clo1aNightStartBox, Clo1aNightEndBox };
    private System.Windows.Controls.Border[] Clo1aShiftFrames() => new[] { Clo1aDayStartFrame, Clo1aDayEndFrame, Clo1aNightStartFrame, Clo1aNightEndFrame };

    private void FillClo1aShiftBoxes(ShiftTimesJson t)
    {
        string[] values = { t.DayStart, t.DayEnd, t.NightStart, t.NightEnd };
        var boxes = Clo1aShiftBoxes();
        for (int i = 0; i < 4; i++) boxes[i].Text = Clo1aShift.FormatClock12(values[i]);
    }

    private void ClearClo1aShiftErrors()
    {
        foreach (var frame in Clo1aShiftFrames()) frame.BorderBrush = System.Windows.Media.Brushes.Transparent;
    }

    private void Clo1aShiftBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!IsLoaded) return;      // habang nilalagay pa ng constructor ang mga oras
        ClearClo1aShiftErrors();    // pag tinype ulit, mawawala ang pulang frame
    }

    /// <summary>Ang default na oras lang ang inilalagay sa mga box (kapareho ng BMWW); mag-Save para magamit.</summary>
    private void Clo1aShiftReset_Click(object sender, RoutedEventArgs e)
    {
        FillClo1aShiftBoxes(new ShiftTimesJson());
        ClearClo1aShiftErrors();
    }

    /// <summary>Blangko = okay (hindi pa naka-set). Kapag may laman, dapat buong path at nahahanap na folder.</summary>
    private bool CheckFolder(string path, string label)
    {
        if (path.Length == 0) return true;
        if (!Path.IsPathRooted(path) || !Directory.Exists(path))
        {
            ShowError($"{label}: the folder was not found. Use a full path, for example D:\\Data or \\\\server\\share.");
            return false;
        }
        return true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    // S4-26: BMWW DASHBOARD UNINSTALLER
    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        new DashUninstallWindow { Owner = this }.ShowDialog();
    }
}
