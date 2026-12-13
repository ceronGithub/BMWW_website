// FILE    : Dashboard/DashSplash.cs
// PURPOSE : Sheet 4 #5. Loading screen (may fade-in) pagbukas ng BMWW Dashboard: pangalan ng app, gumawa, at main software developer.
//           Habang ito ay nasa harap, nakatago (opacity 0) ang laman ng MainWindow; pagkatapos ng ~2 segundo at kapag Loaded na ang window,
//           fade-out ang loading screen at fade-in ang Dashboard. Hindi ginagalaw ang MainWindow (opacity lang ng laman nito).
// DEPENDS : App.xaml.cs (OnStartup)
// VERSION : v2 | 2026-12-13 | design #17 "Data grid" (pinili ni Ceron), 5 segundo
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Dashboard;

public static class DashSplash
{
    private const int MinMs = 5000;      // pinakamaikling pagpapakita (5 segundo, 2026-12-13)
    private const int MaxMs = 9000;      // kapag hindi pa Loaded ang MainWindow pagkalipas nito, ilalabas na rin ang Dashboard

    /// <summary>Tawagin pagkatapos ng base.OnStartup (nandiyan na ang MainWindow). Hindi nagta-throw.</summary>
    public static void Begin(Application app)
    {
        UIElement? root = null;
        try
        {
            var main = app.MainWindow;
            root = main?.Content as UIElement;
            if (main == null || root == null) return;

            root.Opacity = 0;
            var splash = Build();
            splash.Show();

            var started = DateTime.UtcNow;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_, _) =>
            {
                var ms = (DateTime.UtcNow - started).TotalMilliseconds;
                if (ms < MinMs) return;
                if (!main.IsLoaded && ms < MaxMs) return;
                timer.Stop();
                Reveal(main, root, splash);
            };
            timer.Start();
        }
        catch (Exception ex)
        {
            DashLog.Error("Splash", ex);
            if (root != null) root.Opacity = 1;       // huwag hayaang nakatago ang Dashboard
        }
    }

    private static void Reveal(Window main, UIElement root, Window splash)
    {
        try
        {
            root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700))
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
            root.Opacity = 1;

            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500));
            fade.Completed += (_, _) => { try { splash.Close(); } catch { } try { main.Activate(); } catch { } };
            splash.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        catch (Exception ex)
        {
            DashLog.Error("Splash reveal", ex);
            root.Opacity = 1;
            try { splash.Close(); } catch { }
        }
    }

    private static SolidColorBrush Br(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    private static Window Build()
    {
        // Design #17 "Data grid" (pinili ni Ceron, 2026-12-13): tuldok na grid sa background, linya ng chart sa ilalim, teksto sa kaliwa-itaas.
        var seg = new FontFamily("Segoe UI");
        TextBlock Tb(string text, double size, FontWeight weight, Brush color, Thickness margin) =>
            new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = color, Margin = margin, FontFamily = seg };

        var muted = Br(143, 163, 191);
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(48, 56, 0, 0) };
        stack.Children.Add(Tb("TPC-TDK DASHBOARD", 32, FontWeights.Bold, Brushes.White, new Thickness(0)));
        stack.Children.Add(Tb("MADE BY SLIDER ENGRS.", 13, FontWeights.SemiBold, muted, new Thickness(0, 6, 0, 20)));
        stack.Children.Add(Tb("MAIN SOFTWARE DEVELOPER", 11, FontWeights.Normal, muted, new Thickness(0)));
        stack.Children.Add(Tb("CALSE\u00D1A, CERON MATTHEW P.", 15, FontWeights.SemiBold, Brushes.White, new Thickness(0, 4, 0, 0)));

        var loading = Tb("Loading...", 12, FontWeights.Normal, muted, new Thickness(48, 200, 0, 0));
        loading.HorizontalAlignment = HorizontalAlignment.Left;
        loading.VerticalAlignment = VerticalAlignment.Top;

        // tuldok na grid (bawat 20 px, radius 1.5)
        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 20, 20))));
        tile.Children.Add(new GeometryDrawing(Br(31, 43, 61), null, new EllipseGeometry(new Point(10, 10), 1.5, 1.5)));
        var dots = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 20, 20), ViewboxUnits = BrushMappingMode.Absolute,
        };

        // linya ng chart sa ilalim (640 x 150)
        var line = new System.Windows.Shapes.Polyline { Stroke = Br(59, 130, 246), StrokeThickness = 3 };
        foreach (var (x, y) in new[] { (0, 120), (80, 100), (160, 112), (240, 70), (320, 84), (400, 40), (480, 58), (560, 24), (640, 36) })
            line.Points.Add(new Point(x, y));
        var chart = new Canvas { Width = 640, Height = 150, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        chart.Children.Add(line);

        var grid = new Grid();
        grid.Children.Add(new Border { Background = dots });
        grid.Children.Add(chart);
        grid.Children.Add(stack);
        grid.Children.Add(loading);

        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Width = 640, Height = 380, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border { Background = Br(10, 14, 20), BorderBrush = Br(27, 38, 56), BorderThickness = new Thickness(1), Child = grid },
            Opacity = 0,
        };
        w.Loaded += (_, _) => w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        return w;
    }
}
