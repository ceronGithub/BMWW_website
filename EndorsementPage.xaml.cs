using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BMWW;

/// <summary>Isang pahina ng Endorsement para sa isang machine (tingnan ang EndorsementPage.xaml). DataContext = EndorsementCard.</summary>
public partial class EndorsementPage : UserControl
{
    // Napiling tab (Correl / Images / Repeatability / Trend / Lots) kada machine; nananatili kahit mag-refresh ang pahina.
    private static readonly Dictionary<string, int> TabByMachine = new();
    private bool _restoring;

    public EndorsementPage()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ApplyTab(true);
    }

    private void SectionTabs_Changed(object sender, SelectionChangedEventArgs e)
    {
        e.Handled = true;                                   // huwag nang umakyat sa tab ng machine
        if (_restoring || DataContext is not EndorsementCard { ShowActions: true } c) return;
        TabByMachine[c.Key] = SectionTabs.SelectedIndex;
        ApplyTab(false);
    }

    /// <summary>Screen: isang section lang ang nakikita ayon sa tab. Report (PDF / print): nakikita lahat, kapareho ng dati.</summary>
    private void ApplyTab(bool restore)
    {
        if (SecLots == null || SecImages == null || SectionTabs == null || DataContext is not EndorsementCard c) return;
        if (!c.ShowActions)
        {
            SecCorrel.Visibility = SecRepeat.Visibility = SecTrend.Visibility = SecLots.Visibility = Visibility.Visible;
            SecImages.Visibility = Visibility.Collapsed;        // ang Images ay sa screen lang; hindi kasama sa PDF / print
            return;
        }
        if (restore)
        {
            _restoring = true;
            SectionTabs.SelectedIndex = TabByMachine.TryGetValue(c.Key, out var saved) ? saved : 0;
            _restoring = false;
        }
        int i = SectionTabs.SelectedIndex < 0 ? 0 : SectionTabs.SelectedIndex;
        SecCorrel.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        SecImages.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
        SecRepeat.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
        SecTrend.Visibility = i == 3 ? Visibility.Visible : Visibility.Collapsed;
        SecLots.Visibility = i == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Open Path Directory: buksan sa Explorer ang folder ng file (naka-select ang file)
    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var path = (sender as FrameworkElement)?.Tag as string ?? "";
        try
        {
            if (path.Length == 0 || !File.Exists(path))
            {
                MessageBox.Show(Window.GetWindow(this), $"The file cannot be found:\n{path}", "BMWW",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{path}\n\n{ex.Message}", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Images tab: walang dropdown (nasa Settings > Auto capturing na ang pagpili ng lalagyan)
    private void AutoImage_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Image { Source: { } source } img) return;
        try { ShowChartDialog(Window.GetWindow(this), img.Tag as string ?? "Image", source, allowAdd: false); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Image dialog: " + ex.Message); }
    }

    /// <summary>
    /// Pindot sa kahit anong chart (Master chart, Trend, Master trend): bubukas sa isang dialog na malaki. Ctrl + gulong = zoom,
    /// double-click = ibalik sa fit, Esc = isara. Ginawa sa code para gumana pareho sa BMWW at Dashboard (iisang pahina).
    /// </summary>
    private void Chart_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Image { Source: { } source } img) return;
        string title = img.Tag as string ?? "Chart";
        try { ShowChartDialog(Window.GetWindow(this), title, source); }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the chart:\n{ex.Message}", "BMWW",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    /// <summary>
    /// Kapag may laman (itinatakda ng BMWW EndorsementView), may button sa dialog: "Add to Endorsement Excel > Images".
    /// Blangko sa Dashboard at sa Monitor (read-only), kaya walang button doon.
    /// </summary>
    internal static Func<string, ImageSource, string, (bool Ok, string Message)>? CaptureHandler { get; set; }

    /// <summary>Mga pagpipilian sa dropdown ng dialog (Key, Label); itinatakda kasabay ng CaptureHandler.</summary>
    internal static IReadOnlyList<(string Key, string Label)> CaptureTargets { get; set; } = Array.Empty<(string Key, string Label)>();

    internal static void ShowChartDialog(Window? owner, string title, ImageSource source, bool allowAdd = true)
    {
        double zoom = 1;                                      // 1 = fit sa window
        var image = new Image { Source = source, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var scroll = new ScrollViewer
        {
            Content = image,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.White,
        };
        var hint = new TextBlock
        {
            Text = "Ctrl + mouse wheel = zoom   |   double-click = fit   |   Esc = close",
            Margin = new Thickness(10, 4, 10, 4), Foreground = Brushes.Gray, FontSize = 11,
        };
        var root = new DockPanel();
        DockPanel.SetDock(hint, Dock.Bottom);
        root.Children.Add(hint);

        var capture = CaptureHandler;
        var targets = CaptureTargets;
        if (allowAdd && capture != null && targets.Count > 0)
        {
            var added = new HashSet<string>();
            var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0), TextWrapping = TextWrapping.Wrap };
            var place = new ComboBox { Margin = new Thickness(10, 6, 6, 6), MinWidth = 330, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Where to add this picture in the Endorsement Excel" };
            foreach (var t in targets) place.Items.Add(t.Label);
            place.SelectedIndex = 0;
            var add = new Button { Content = "Add to Endorsement Excel", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 6, 6, 6) };
            add.Click += (_, _) =>
            {
                int i = place.SelectedIndex;
                if (i < 0 || i >= targets.Count) return;
                var (key, label) = targets[i];
                if (added.Contains(key)) { status.Text = "Already added to " + label; status.Foreground = Brushes.Gray; return; }     // isang beses kada lugar
                var (ok, message) = capture(title, source, key);
                status.Text = message;
                status.Foreground = ok ? Brushes.SeaGreen : Brushes.Firebrick;
                if (ok) added.Add(key);
            };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.White };
            bar.Children.Add(place);
            bar.Children.Add(add);
            bar.Children.Add(status);
            DockPanel.SetDock(bar, Dock.Bottom);
            root.Children.Add(bar);
        }
        root.Children.Add(scroll);

        var win = new Window
        {
            Title = title, Content = root, Owner = owner, ShowInTaskbar = false,
            Width = Math.Min(1100, SystemParameters.WorkArea.Width * 0.85),
            Height = Math.Min(750, SystemParameters.WorkArea.Height * 0.85),
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };

        void Apply()
        {
            if (zoom <= 1.0001)
            {
                image.Width = double.NaN; image.Height = double.NaN; image.Stretch = Stretch.Uniform;
                image.MaxWidth = Math.Max(100, scroll.ViewportWidth); image.MaxHeight = Math.Max(100, scroll.ViewportHeight);
            }
            else
            {
                image.MaxWidth = double.PositiveInfinity; image.MaxHeight = double.PositiveInfinity;
                double w = Math.Max(100, scroll.ViewportWidth) * zoom;
                double ratio = source.Height > 0 && source.Width > 0 ? source.Height / source.Width : 0.5;
                image.Stretch = Stretch.Fill; image.Width = w; image.Height = w * ratio;
            }
        }
        scroll.SizeChanged += (_, _) => Apply();
        scroll.PreviewMouseWheel += (_, ev) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            zoom = Math.Clamp(zoom * (ev.Delta > 0 ? 1.15 : 1 / 1.15), 1, 8);
            Apply();
            ev.Handled = true;
        };
        image.MouseLeftButtonDown += (_, ev) => { if (ev.ClickCount == 2) { zoom = 1; Apply(); } };
        win.KeyDown += (_, ev) => { if (ev.Key == Key.Escape) win.Close(); };
        win.Loaded += (_, _) => Apply();
        win.Show();                                           // hindi modal: pwedeng magbukas ng marami at ihambing
    }

    /// <summary>Master trend sa screen: nakatutok sa kanan (pinakabagong data); puwedeng i-scroll pakaliwa para sa dati.</summary>
    private void MasterTrendScroll_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        void Go() => sv.ScrollToRightEnd();
        Go();
        if (sv.Content is Image img && img.Source is System.Windows.Media.Imaging.BitmapSource bs && bs.IsDownloading)
            bs.DownloadCompleted += (_, _) => Go();
        sv.Dispatcher.BeginInvoke(new Action(Go), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    /// <summary>
    /// Ang scroll bar ng Trend / Master trend ay nasa loob ng pahina na may sarili ring scroll. Habang may mapupuntahan pa sa loob,
    /// ang gulong ng mouse ay sa loob; kapag nasa dulo na, ipapasa sa labas para hindi ma-stuck ang pahina.
    /// </summary>
    private void Scroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || e.Handled) return;
        bool up = e.Delta > 0;
        bool canMove = up ? sv.VerticalOffset > 0 : sv.VerticalOffset < sv.ScrollableHeight;
        if (sv.ScrollableHeight > 0 && canMove) return;          // gagamitin ng sariling scroll

        e.Handled = true;                                        // ipasa sa labas
        DependencyObject? parent = VisualTreeHelper.GetParent(sv);
        while (parent != null && parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
        (parent as ScrollViewer)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }
}
