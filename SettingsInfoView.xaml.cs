using System.Windows;
using System.Windows.Controls;

namespace Slider_lapping;

/// <summary>
/// Ang Settings page: ipinapakita lang ang kasalukuyang settings (hindi puwedeng i-edit dito).
/// Ang "Change settings" button ay nagpapadala ng <see cref="ChangeRequested"/>; ang MainWindow ang nagbubukas ng dialog.
/// </summary>
public partial class SettingsInfoView : UserControl
{
    public event EventHandler? ChangeRequested;

    public SettingsInfoView()
    {
        InitializeComponent();
    }

    private void Change_Click(object sender, RoutedEventArgs e) => ChangeRequested?.Invoke(this, EventArgs.Empty);

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v;

    public void Show(AppSettings s, double baseDelayMs = 0)
    {
        var locations = new List<InfoRowVm>
        {
            new() { Label = "Server path",  Value = Or(s.ServerPath) },
            new() { Label = "Saving path",  Value = Or(s.SavingPath) },
            new() { Label = "Send to path", Value = Or(s.SendToPath) },
        };
        var sources = new List<InfoRowVm>
        {
            new() { Label = "Data source 1", Value = Or(s.DataSource1) },
            new() { Label = "Data source 2", Value = Or(s.DataSource2) },
            new() { Label = "Data source 3", Value = Or(s.DataSource3) },
        };

        Motion.FadeIn(HeadText, baseDelayMs);
        Motion.Reload(LocationList, locations, baseDelayMs);
        Motion.Reload(SourceList, sources, baseDelayMs + 3 * 55);
        TrendShift.Show(s, baseDelayMs + 6 * 55);
    }
}
