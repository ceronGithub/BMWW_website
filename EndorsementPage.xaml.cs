using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Slider_lapping;

/// <summary>Isang pahina ng Endorsement para sa isang machine (tingnan ang EndorsementPage.xaml). DataContext = EndorsementCard.</summary>
public partial class EndorsementPage : UserControl
{
    public EndorsementPage()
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
                MessageBox.Show(Window.GetWindow(this), $"The file cannot be found:\n{path}", "TDK-TPC",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Cannot open the folder:\n{path}\n\n{ex.Message}", "TDK-TPC",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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
