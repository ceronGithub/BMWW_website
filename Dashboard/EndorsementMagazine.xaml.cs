using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Endorsement layout "Magazine" ng Dashboard (tingnan ang EndorsementMagazine.xaml). DataContext = Slider_lapping.EndorsementCard.
/// Ang mga handler ay kapareho ng sa EndorsementPage (Chart_Click, OpenFile_Click, Scroll_PreviewMouseWheel, MasterTrendScroll_Loaded); iisa ang chart dialog.
/// </summary>
public partial class EndorsementMagazine : UserControl
{
    public EndorsementMagazine()
    {
        InitializeComponent();
    }

    // Open Path Directory: buksan sa Explorer ang folder ng file (naka-select ang file)
    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var path = (sender as FrameworkElement)?.Tag as string ?? "";
        try
        {
            if (path.Length == 0 || !File.Exists(path))
            {
                MessageBox.Show(Window.GetWindow(this), $"The file cannot be found:\n{path}", "Dashboard", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{path}\n\n{ex.Message}", "Dashboard", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Pindot sa chart: malaking dialog (Ctrl + gulong = zoom, double-click = fit, Esc = isara). Iisang dialog ang gamit ng EndorsementPage.
    private void Chart_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Image { Source: { } source } img) return;
        string title = img.Tag as string ?? "Chart";
        try { Slider_lapping.EndorsementPage.ShowChartDialog(Window.GetWindow(this), title, source); }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the chart:\n{ex.Message}", "Dashboard", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    // Master trend sa screen: nakatutok sa kanan (pinakabagong data); puwedeng i-scroll pakaliwa.
    private void MasterTrendScroll_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        void Go() => sv.ScrollToRightEnd();
        Go();
        if (sv.Content is Image img && img.Source is System.Windows.Media.Imaging.BitmapSource bs && bs.IsDownloading)
            bs.DownloadCompleted += (_, _) => Go();
        sv.Dispatcher.BeginInvoke(new Action(Go), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    // Habang may mapupuntahan pa sa loob ng scroll, sa loob ang gulong; kapag dulo na, ipapasa sa labas.
    private void Scroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || e.Handled) return;
        bool up = e.Delta > 0;
        bool canMove = up ? sv.VerticalOffset > 0 : sv.VerticalOffset < sv.ScrollableHeight;
        if (sv.ScrollableHeight > 0 && canMove) return;

        e.Handled = true;
        DependencyObject? parent = VisualTreeHelper.GetParent(sv);
        while (parent != null && parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
        (parent as ScrollViewer)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        });
    }
}
