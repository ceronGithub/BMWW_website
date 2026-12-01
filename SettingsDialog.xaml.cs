using System.Windows;
using System.Windows.Input;

namespace Slider_lapping;

/// <summary>
/// Ang popup para mag-change ng settings. Dito lang puwedeng mag-edit; ang Settings page ay read-only.
/// DialogResult = true kapag na-save (basahin ulit ng MainWindow ang settings), false kapag Cancel.
/// </summary>
public partial class SettingsDialog : Window
{
    private readonly AppSettings _current;

    public SettingsDialog(AppSettings current)
    {
        InitializeComponent();
        _current = current;

        Editor.Saved += (_, _) => DialogResult = true;
        Editor.Cancelled += (_, _) => DialogResult = false;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                DialogResult = false;
            }
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) => Editor.Load(_current, 60);
}
