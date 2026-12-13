using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Header ng CLO1A bookmark: kapareho ng header ng BMWW (HeaderBar): title, SERVER PATH, Refresh + Auto-refresh (2 s),
/// at Status card (Connection / Reader / Last refresh). Read-only: binabasa lang ang Server path at ang status ng CLO1A_server_reader.bat.
/// Gumagana lang habang bukas ang CLO1A bookmark. Hindi ginagalaw ang header ng BMWW.
/// </summary>
public partial class MainWindow
{
    private TextBlock _c1Path = null!, _c1ConnText = null!, _c1ReaderText = null!, _c1Last = null!;
    private Border _c1ConnPill = null!, _c1ReaderPill = null!;
    private RotateTransform _c1Spin = null!;
    private Button _c1RefreshBtn = null!;
    private CheckBox _c1Auto = null!;
    private Border _c1ViewerBadge = null!;       // VW-01
    private readonly DispatcherTimer _c1Timer = new() { Interval = TimeSpan.FromSeconds(2) };
    // Sheet3 #6: habang HINDI nakikita ang CLO1A (hal. nasa BMWW), binabasa pa rin ang CLO1A kada 30 segundo para ma-auto correlate ang bagong MASTER
    private readonly DispatcherTimer _c1BgTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _c1Busy;

    private static Brush C1Res(string key) => (Brush)Application.Current.FindResource(key);

    private Border C1Pill(out TextBlock text, string initial, double size)
    {
        text = new TextBlock { Text = initial, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = size };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Brushes.White, Opacity = 0.9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        row.Children.Add(text);
        return new Border { Background = C1Res("BarMutedBrush"), CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Right, Child = row };
    }

    private FrameworkElement BuildClo1aHeader(UIElement view)
    {
        var grid = new Grid { Margin = new Thickness(40, 22, 28, 0), VerticalAlignment = VerticalAlignment.Top };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // ---- kaliwa: title, SERVER PATH, Refresh + Auto-refresh ----
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = "CLO1A", FontSize = 22, FontWeight = FontWeights.Bold });
        _c1ViewerBadge = ViewerMode.CreateBadge(true);       // VW-01: VIEWER PC (read only)
        left.Children.Add(_c1ViewerBadge);

        _c1Path = new TextBlock
        {
            Foreground = C1Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas"),
            FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 620
        };
        var pathRow = new StackPanel { Orientation = Orientation.Horizontal };
        pathRow.Children.Add(new TextBlock
        {
            Text = "\uE8B7", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
            Foreground = C1Res("AccentBrush"), Margin = new Thickness(0, 0, 8, 0)
        });
        pathRow.Children.Add(new TextBlock { Text = "SERVER PATH", Style = (Style)FindResource("FieldLabel"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        pathRow.Children.Add(_c1Path);
        left.Children.Add(new Border
        {
            Background = C1Res("SubtleBrush"), BorderBrush = C1Res("CardEdgeBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Child = pathRow
        });

        _c1Spin = new RotateTransform(0);
        var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
        btnRow.Children.Add(new TextBlock
        {
            Text = "\u27F3", FontSize = 16, VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _c1Spin
        });
        btnRow.Children.Add(new TextBlock { Text = "Refresh", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        _c1RefreshBtn = new Button { Style = (Style)FindResource("RefreshButton"), Content = btnRow };
        _c1RefreshBtn.Click += async (_, _) => await RefreshClo1aAsync(true);
        _c1Auto = new CheckBox
        {
            Content = "Auto-refresh (2 s)", IsChecked = true, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0), Style = (Style)FindResource("SwitchCheck")
        };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(_c1RefreshBtn);
        actions.Children.Add(_c1Auto);
        left.Children.Add(actions);
        grid.Children.Add(left);

        // ---- kanan: Status card (Connection / Reader / Last refresh) ----
        var card = new StackPanel();
        var connRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        connRow.Children.Add(new TextBlock { Text = "Connection", Foreground = C1Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        _c1ConnPill = C1Pill(out _c1ConnText, "No server path", 12);
        connRow.Children.Add(_c1ConnPill);
        card.Children.Add(connRow);

        var readerRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        readerRow.Children.Add(new TextBlock { Text = "Reader", Foreground = C1Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        _c1ReaderPill = C1Pill(out _c1ReaderText, "Reader: checking", 12);
        _c1ReaderPill.Cursor = System.Windows.Input.Cursors.Hand;
        _c1ReaderPill.MouseLeftButtonUp += (_, _) => OpenClo1aReaderBat();
        readerRow.Children.Add(_c1ReaderPill);
        card.Children.Add(readerRow);

        _c1Last = new TextBlock { Foreground = C1Res("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Right };
        card.Children.Add(_c1Last);

        var statusCard = new Border
        {
            Background = C1Res("SubtleBrush"), BorderBrush = C1Res("CardEdgeBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 12), MinWidth = 250,
            Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Child = card
        };
        Grid.SetColumn(statusCard, 1);
        grid.Children.Add(statusCard);

        // gumagana lang habang nakikita ang CLO1A bookmark
        _c1Timer.Tick += (_, _) => { if (_c1Auto.IsChecked == true) _ = RefreshClo1aAsync(false); };
        _c1BgTimer.Tick += (_, _) => { if (!view.IsVisible) _ = Clo1aPage.UpdateAsync(); };
        _c1BgTimer.Start();
        view.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) { _c1Timer.Start(); _ = RefreshClo1aAsync(false); }
            else _c1Timer.Stop();
        };
        return grid;
    }

    private async Task RefreshClo1aAsync(bool manual)
    {
        if (_c1Busy) return;
        _c1Busy = true;
        if (manual) { _c1RefreshBtn.IsEnabled = false; SetC1Spin(true); }
        try
        {
            var server = Clo1aReader.GetServerPath(_settings.ServerPath);       // CLO1A Settings > Server path; kung blangko, ang Dashboard Settings
            _c1Path.Text = server.Length == 0 ? "No Server path set" : server;
            _c1ViewerBadge.Visibility = ViewerMode.IsClo1aViewer(server) ? Visibility.Visible : Visibility.Collapsed;       // VW-01

            var info = Clo1aReader.Check();
            var st = info.Status;
            var last = st?.LastOkAt?.ToString("hh:mm:ss tt", Inv) ?? "-";

            // Reader (CLO1A_server_reader.bat)
            string rText, rBrush, rTip;
            switch (info.State)
            {
                case Clo1aReaderState.Running when st is { Reachable: false }:
                    rText = "Reader running - server not reachable"; rBrush = "WarnBrush";
                    rTip = $"The CLO1A reader cannot reach the Server path now (last copy {last}).\nClick to open the reader BAT.";
                    break;
                case Clo1aReaderState.Running:
                    rText = "Reader running"; rBrush = "OkBrush";
                    rTip = $"CLO1A_server_reader.bat is running. The CLO1A view reads its local copy (last scan {last}).\nClick to open the reader BAT.";
                    break;
                case Clo1aReaderState.NotRunning:
                    rText = "Reader NOT running"; rBrush = "BadBrush";
                    rTip = "CLO1A_server_reader.bat is installed but not running, so the server is read directly and may lag.\nClick, then choose [3] Start in the BAT menu.";
                    break;
                default:
                    rText = "Reader not installed"; rBrush = "BadBrush";
                    rTip = "CLO1A_server_reader.bat is not installed, so the server is read directly and may lag.\nClick, then choose [1] Install in the BAT menu.";
                    break;
            }
            _c1ReaderText.Text = rText;
            _c1ReaderPill.Background = Palette.Get(rBrush);
            _c1ReaderPill.ToolTip = rTip;

            // Connection
            string cText, cBrush;
            if (server.Length == 0) { cText = "No server path"; cBrush = "BarMutedBrush"; }
            else if (info.State == Clo1aReaderState.Running && st != null)
            {
                if (!st.Reachable) { cText = "Server not reachable"; cBrush = "BadBrush"; }
                else if (!st.HasRoot) { cText = "No CLO1A folder yet"; cBrush = "WarnBrush"; }
                else { cText = "Connected"; cBrush = "OkBrush"; }
            }
            else if (await C1ExistsAsync(Path.Combine(server, "CLO1A"))) { cText = "Connected"; cBrush = "OkBrush"; }
            else if (await C1ExistsAsync(server)) { cText = "No CLO1A folder yet"; cBrush = "WarnBrush"; }
            else { cText = "Server not reachable"; cBrush = "BadBrush"; }
            _c1ConnText.Text = cText;
            _c1ConnPill.Background = Palette.Get(cBrush);

            _c1Last.Text = "Last refresh " + DateTime.Now.ToString("hh:mm:ss tt", Inv);

            RefreshClo1aSettingsStatus(info);       // Settings item ng CLO1A sidebar
            _ = Clo1aPage.UpdateAsync();            // Dashboard item: machine cards, mga naipasang file, MASTER correlation (may guard)
        }
        catch (Exception ex) { DashLog.Error("CLO1A header refresh", ex); }
        finally
        {
            if (manual) { _c1RefreshBtn.IsEnabled = true; SetC1Spin(false); }
            _c1Busy = false;
        }
    }

    /// <summary>Directory.Exists sa network path ay puwedeng matagalan: may 4 segundong limit.</summary>
    private static async Task<bool> C1ExistsAsync(string path)
    {
        var t = Task.Run(() => Directory.Exists(path));
        var done = await Task.WhenAny(t, Task.Delay(4000));
        return done == t && t.Result;
    }

    private void SetC1Spin(bool on)
    {
        try
        {
            if (on) _c1Spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
            else _c1Spin.BeginAnimation(RotateTransform.AngleProperty, null);
        }
        catch (Exception ex) { DashLog.Error("CLO1A refresh spin", ex); }
    }

    private void OpenClo1aReaderBat()
    {
        var bat = Clo1aReader.ReaderBat;
        try
        {
            if (!File.Exists(bat)) { Toast("CLO1A_server_reader.bat was not found next to the Dashboard.", ToastKind.Bad); return; }
            Process.Start(new ProcessStartInfo(bat) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(bat)! });
        }
        catch (Exception ex)
        {
            DashLog.Error("Open CLO1A reader bat (header)", ex);
            Toast("Cannot open the CLO1A reader BAT: " + ex.Message, ToastKind.Bad);
        }
    }
}
