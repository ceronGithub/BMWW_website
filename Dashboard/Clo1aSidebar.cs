using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// CLO1A bookmark: sidebar (Dashboard, Settings) at ang laman ng CLO1A view sa ilalim ng header.
///   Dashboard = Clo1aPage (machine cards, mga naipasang file, MASTER correlation).
///   Settings  = Server path ng CLO1A, ang CLO1A_server_reader.bat (status, Open BAT, Open BAT location), at ang Shift (Clo1aShiftSettings.cs).
/// Ang Server path ng CLO1A ay nasa %APPDATA%\Dashboard\CLO1AReader\server_path.txt (parehong file ng reader BAT).
/// Kapag blangko, ang Server path ng Dashboard Settings ang ginagamit. Hindi ginagalaw ang BMWW at ang ibang bookmark.
/// </summary>
public partial class MainWindow
{
    private StackPanel _c1DashHost = null!, _c1SettingsHost = null!, _c1AboutHost = null!, _c1LotHost = null!;
    private TextBox _c1SpBox = null!;
    private TextBlock _c1SpMsg = null!, _c1BatText = null!;
    private System.Windows.Shapes.Ellipse _c1BatDot = null!;

    // ---------- sidebar ----------

    /// <summary>Dashboard at Settings sa panel ng CLO1A bookmark (kapareho ng NavItem ng BMWW sidebar).</summary>
    private void BuildClo1aNav(StackPanel body, StackPanel bottom)
    {
        RadioButton Item(string text, string tag, bool on)
        {
            var rb = new RadioButton
            {
                GroupName = "Clo1aNav", Content = text, Tag = tag,
                Style = (Style)FindResource("NavItem"),
            };
            rb.Checked += Clo1aNav_Checked;
            rb.IsChecked = on;
            return rb;
        }
        body.Children.Add(Item("Dashboard", "dash", true));
        body.Children.Add(Item("About machine/s", "about", false));          // improvement_3 #16: MASTER correlation (at iba pa kapag may data)
        body.Children.Add(Item("Lot tracking", "lot", false));
        bottom.Children.Add(Item("Settings", "settings", false));       // nasa ibaba ng sidebar, kapareho ng BMWW
    }

    private RadioButton? _c1LastNav;

    private void Clo1aNav_Checked(object sender, RoutedEventArgs e)
    {
        if (_c1DashHost == null || _c1SettingsHost == null || _c1AboutHost == null || sender is not RadioButton rb) return;     // nabubuo pa ang view
        var page = rb.Tag as string;
        if (page == "settings")
        {
            // parehong Settings window ng BMWW Dashboard; ang page sa likod (at machine card) ay hindi nagbabago
            Dispatcher.BeginInvoke(() =>
            {
                ShowSettings(clo1a: true);
                rb.IsChecked = false;
                if (_c1LastNav != null) _c1LastNav.IsChecked = true;
            });
            if (_railOpen) _ = SetRail(false);
            return;
        }
        _c1LastNav = rb;
        bool settings = false, about = page == "about";
        _c1DashHost.Visibility = settings || about || page == "lot" ? Visibility.Collapsed : Visibility.Visible;
        _c1AboutHost.Visibility = about ? Visibility.Visible : Visibility.Collapsed;
        _c1SettingsHost.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        _c1LotHost.Visibility = page == "lot" ? Visibility.Visible : Visibility.Collapsed;
        if (settings) { RefreshClo1aSettingsStatus(Clo1aReader.Check()); ShowClo1aPathMsg(); }
        else _ = Clo1aPage.UpdateAsync();
        if (_railOpen) _ = SetRail(false);          // sumasara ang sidenav pagkatapos pumili, kapareho ng BMWW
    }

    // ---------- view ----------

    /// <summary>Header (Clo1aHeader.cs) sa taas; sa ilalim, ang Dashboard at Settings (isa lang ang nakikita).</summary>
    private Grid BuildClo1aView(Grid view)
    {
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        view.Children.Add(BuildClo1aHeader(view));

        _c1DashHost = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        _c1DashHost.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
        _c1SettingsHost = new StackPanel { Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed };
        _c1SettingsHost.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
        _c1AboutHost = new StackPanel { Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed };
        _c1AboutHost.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");

        _c1LotHost = new StackPanel { Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed };
        _c1LotHost.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");

        var stack = new Grid();
        stack.Children.Add(_c1LotHost);
        stack.Children.Add(_c1DashHost);
        stack.Children.Add(_c1AboutHost);
        stack.Children.Add(_c1SettingsHost);
        var cards = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };          // machine card/s: kita sa lahat ng page
        cards.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
        var page = new StackPanel();
        page.Children.Add(cards);
        page.Children.Add(stack);
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(40, 14, 18, 24),
            Content = page,
        };
        Grid.SetRow(scroll, 1);
        view.Children.Add(scroll);

        Clo1aPage.Init(_c1DashHost, _settings, _c1AboutHost, cards);         // Dashboard item (at MASTER correlation sa About machine/s)
        Clo1aLotPage.Init(_c1LotHost, _settings);
        BuildClo1aSettings(_c1SettingsHost);            // Settings item
        return view;
    }

    // ---------- Settings ----------

    private TextBlock C1SectionTitle(string text, double top)
    {
        var t = new TextBlock { Text = text, Margin = new Thickness(0, top, 0, 8) };
        if (Application.Current.TryFindResource("SectionTitle") is Style s) t.Style = s;
        else { t.FontSize = 14; t.FontWeight = FontWeights.SemiBold; }
        return t;
    }

    private static TextBlock C1Muted(string text, Thickness margin) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Margin = margin,
        Foreground = C1Res("MutedBrush"), FontSize = 12,
    };

    private static Button C1Button(string text, RoutedEventHandler click, double left)
    {
        var b = new Button { Content = text, Margin = new Thickness(left, 0, 0, 0) };
        if (Application.Current.TryFindResource("GhostButton") is Style s) b.Style = s;
        b.Click += click;
        return b;
    }

    /// <summary>Card (kapareho ng mga card ng BMWW Settings): pamagat + laman.</summary>
    private Border C1Card(string title, StackPanel content)
    {
        var inner = new StackPanel();
        inner.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        inner.Children.Add(content);
        var card = new Border { Padding = new Thickness(18, 14, 18, 16), Margin = new Thickness(0, 16, 0, 0), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left, Child = inner };
        if (Application.Current.TryFindResource("Card") is Style st) card.Style = st;
        return card;
    }

    private void BuildClo1aSettings(Panel host)
    {
        host.Children.Clear();
        host.Children.Add(new TextBlock { Text = "Settings", FontSize = 18, FontWeight = FontWeights.Bold });
        host.Children.Add(C1Muted("Settings for the CLO1A view only. They do not change the BMWW dashboard.", new Thickness(0, 3, 0, 0)));

        // ---- Server path (card) ----
        var spCard = new StackPanel();
        spCard.Children.Add(C1Muted("The folder that contains the CLO1A folder (the same Server path that CLO1A.exe sends to). The CLO1A view and CLO1A_server_reader.bat both use it. Leave it blank to use the Server path of the Dashboard Settings.", new Thickness(0, 0, 0, 8)));

        _c1SpBox = new TextBox { Width = 460, Text = Clo1aReader.GetOwnServerPath(), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 4, 6, 4) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_c1SpBox);
        row.Children.Add(C1Button("Browse...", Clo1aBrowse_Click, 8));
        row.Children.Add(C1Button("Save", Clo1aSavePath_Click, 8));
        spCard.Children.Add(row);

        _c1SpMsg = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Margin = new Thickness(0, 8, 0, 0), FontSize = 12 };
        spCard.Children.Add(_c1SpMsg);
        ShowClo1aPathMsg();

        host.Children.Add(C1Card("Server path", spCard));

        // ---- CLO1A reader (BAT) (card) ----
        var batCard = new StackPanel();
        _c1BatDot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center, Fill = C1Res("BarMutedBrush") };
        _c1BatText = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 560, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        status.Children.Add(_c1BatDot);
        status.Children.Add(_c1BatText);
        batCard.Children.Add(status);
        batCard.Children.Add(C1Muted("CLO1A_server_reader.bat scans the CLO1A folder on the Server path every 2 seconds and keeps a local copy of the CLO1A send log and sender status, so the CLO1A view never waits for the network. Open BAT shows the menu: Install / Uninstall / Start / Stop / Status / Watch live / Change Server path.", new Thickness(0, 0, 0, 10)));

        var bat = new StackPanel { Orientation = Orientation.Horizontal };
        bat.Children.Add(C1Button("Open BAT", (_, _) => OpenClo1aReaderBat(), 0));
        bat.Children.Add(C1Button("Open BAT location", Clo1aBatLocation_Click, 8));
        batCard.Children.Add(bat);

        host.Children.Add(C1Card("CLO1A reader (BAT)", batCard));

        RefreshClo1aSettingsStatus(Clo1aReader.Check());
    }

    /// <summary>Ipakita kung aling Server path ang ginagamit ngayon ng CLO1A.</summary>
    private void ShowClo1aPathMsg()
    {
        if (_c1SpMsg == null) return;
        var own = Clo1aReader.GetOwnServerPath();
        var eff = Clo1aReader.GetServerPath(_settings.ServerPath);
        if (eff.Length == 0) { _c1SpMsg.Text = "No Server path set yet."; _c1SpMsg.Foreground = Palette.Get("WarnBrush"); return; }
        _c1SpMsg.Text = own.Length > 0 ? "In use: " + eff : "In use: " + eff + "  (from the Dashboard Settings; set one here to use a different folder for CLO1A)";
        _c1SpMsg.Foreground = C1Res("MutedBrush");
    }

    private void Clo1aBrowse_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select the Server path (the folder that contains the CLO1A folder)" };
            if (dlg.ShowDialog(this) == true) _c1SpBox.Text = dlg.FolderName;
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A settings browse", ex);
            Toast("Cannot open the folder picker: " + ex.Message, ToastKind.Bad);
        }
    }

    private async void Clo1aSavePath_Click(object sender, RoutedEventArgs e)
    {
        var path = _c1SpBox.Text.Trim().Trim('"');
        try
        {
            if (path.Length > 0 && !await C1ExistsAsync(path))
            {
                _c1SpMsg.Text = "That folder was not found or cannot be reached: " + path + "\nUse a full path, for example D:\\Data or \\\\server\\share.";
                _c1SpMsg.Foreground = Palette.Get("BadBrush");
                return;
            }
            Clo1aReader.SetServerPath(path);
            Toast(path.Length == 0 ? "CLO1A Server path cleared. Using the Dashboard Settings path." : "CLO1A Server path saved.", ToastKind.Ok);
            ShowClo1aPathMsg();
            if (path.Length > 0) NotifyShortcut(true, path);       // improvement_3 #16: kapag na-setup na ang path, kusang gumagawa ng shortcut ng app sa Desktop
            await RefreshClo1aAsync(true);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A settings save server path", ex);
            _c1SpMsg.Text = "Cannot save the Server path: " + ex.Message;
            _c1SpMsg.Foreground = Palette.Get("BadBrush");
        }
    }

    /// <summary>Ipakita ang BAT sa File Explorer (para makopya sa ibang PC).</summary>
    private void Clo1aBatLocation_Click(object sender, RoutedEventArgs e)
    {
        var bat = Clo1aReader.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { Toast("CLO1A_server_reader.bat was not found next to the Dashboard.", ToastKind.Bad); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{bat}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open CLO1A reader bat location (sidebar settings)", ex);
            Toast("Cannot open the folder: " + ex.Message, ToastKind.Bad);
        }
    }

    /// <summary>Status ng CLO1A_server_reader.bat sa Settings: berde = tumatakbo; amber = tumatakbo pero walang abot sa server / walang CLO1A folder; pula = hindi tumatakbo o hindi naka-install.</summary>
    private void RefreshClo1aSettingsStatus(Clo1aReaderInfo info)
    {
        if (_c1BatDot == null || _c1BatText == null) return;
        var st = info.Status;
        var last = st?.LastOkAt?.ToString("hh:mm:ss tt", Inv) ?? "-";
        string brush, text;
        switch (info.State)
        {
            case Clo1aReaderState.Running when st is { Reachable: false }:
                brush = "WarnBrush"; text = "Running, but the Server path cannot be reached now (" + (string.IsNullOrEmpty(st.ServerPath) ? "no Server path set" : st.ServerPath) + ").";
                break;
            case Clo1aReaderState.Running when st is { HasRoot: false }:
                brush = "WarnBrush"; text = "Running, but there is no CLO1A folder yet in " + st.ServerPath + ". Start clo1a_sync on a sender PC (CLO1A.exe > Open sync menu).";
                break;
            case Clo1aReaderState.Running:
                brush = "OkBrush"; text = $"Running. Scans every 2 seconds. The CLO1A view reads its local copy (last scan {last}).";
                break;
            case Clo1aReaderState.NotRunning:
                brush = "BadBrush"; text = "Installed but NOT running. Press Open BAT and choose [3] Start.";
                break;
            default:
                brush = "BadBrush"; text = "NOT installed. Press Open BAT and choose [1] Install.";
                break;
        }
        _c1BatDot.Fill = Palette.Get(brush);
        _c1BatText.Text = text;
    }
}
