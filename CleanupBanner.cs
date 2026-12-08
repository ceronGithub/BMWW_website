using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Slider_lapping;

/// <summary>
/// S4-10 (d)(e): manipis na amber na banner na may gumagalaw na text (marquee) at X na pansamantalang nagtatago (babalik kinabukasan
/// o sa susunod na pagbukas ng app). Code lang (walang XAML) para magamit ng TDK-TPC at ng Dashboard (naka-link ang file).
/// Update(text): walang text = nakatago.
/// </summary>
public sealed class CleanupBanner : Border
{
    /// <summary>Ilang araw bago ang takdang cleanup lalabas ang babala.</summary>
    public const int WarnDays = 2;

    private readonly Canvas _canvas = new() { ClipToBounds = true, Height = 22 };
    private readonly TextBlock _text = new() { FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private string _current = "";
    private DateTime _dismissedDay = DateTime.MinValue;

    public CleanupBanner()
    {
        Visibility = Visibility.Collapsed;
        Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF4, 0xD6));
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xA8, 0x00));
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(28, 4, 10, 4);
        _text.Foreground = new SolidColorBrush(Color.FromRgb(0x7A, 0x4B, 0x00));

        var close = new Button
        {
            Content = "\u2715", Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(10, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _text.Foreground, ToolTip = "Hide for today",
        };
        close.Click += (_, _) => { _dismissedDay = DateTime.Today; Visibility = Visibility.Collapsed; };

        var icon = new TextBlock { Text = "\u26A0", FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 14, Foreground = _text.Foreground, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };

        _canvas.Children.Add(_text);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_canvas, 1);
        Grid.SetColumn(close, 2);
        grid.Children.Add(icon);
        grid.Children.Add(_canvas);
        grid.Children.Add(close);
        Child = grid;

        _canvas.SizeChanged += (_, _) => StartMarquee();
    }

    /// <summary>Ipakita ang text (o itago kapag blangko o kapag itinago na ng user ngayong araw).</summary>
    public void Update(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || _dismissedDay == DateTime.Today)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Visibility = Visibility.Visible;
        if (text == _current) return;
        _current = text;
        _text.Text = text;
        StartMarquee();
    }

    private void StartMarquee()
    {
        _text.BeginAnimation(Canvas.LeftProperty, null);
        if (_current.Length == 0 || _canvas.ActualWidth <= 0) return;
        _text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _text.DesiredSize.Width;
        Canvas.SetTop(_text, Math.Max(0, (_canvas.Height - _text.DesiredSize.Height) / 2));
        double from = _canvas.ActualWidth, to = -w;
        var anim = new DoubleAnimation(from, to, TimeSpan.FromSeconds(Math.Max(8, (from - to) / 70.0))) { RepeatBehavior = RepeatBehavior.Forever };
        _text.BeginAnimation(Canvas.LeftProperty, anim);
    }

    /// <summary>
    /// Text ng babala kapag 0 hanggang 2 araw na lang bago ang next. Null kung malayo pa o lampas na.
    /// machine = pangalan ng machine (Dashboard); blangko sa TDK-TPC.
    /// </summary>
    public static string? TextFor(DateTime next, DateTime now, int savingDays, int serverDays, int lotDays, string? machine)
    {
        int left = (next.Date - now.Date).Days;
        if (left < 0 || left > WarnDays) return null;
        var when = left == 0 ? "today" : left == 1 ? "tomorrow" : "in " + left + " days";
        var who = string.IsNullOrWhiteSpace(machine) ? "" : machine + ": ";
        var lot = lotDays > 0 ? $"DONE lot rows older than {lotDays} days" : "old DONE lot rows";      // 0 = lumang TDK-TPC na walang LotDays
        return $"{who}Cleanup {when} ({next:yyyy-MM-dd}): export files older than {savingDays} days (Saving path) / {serverDays} days (Server path), and {lot}, will be deleted.";
    }
}
