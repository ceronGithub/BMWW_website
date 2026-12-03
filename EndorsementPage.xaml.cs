using System.IO;
using System.Windows;
using System.Windows.Controls;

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
}
