// FILE    : Dashboard/DashSplash.cs
// PURPOSE : Sheet 4 #5. Loading screen (may fade-in) pagbukas ng BMWW Dashboard: pangalan ng app, gumawa, at main software developer.
//           Habang ito ay nasa harap, nakatago (opacity 0) ang laman ng MainWindow; pagkatapos ng ~2 segundo at kapag Loaded na ang window,
//           fade-out ang loading screen at fade-in ang Dashboard. Hindi ginagalaw ang MainWindow (opacity lang ng laman nito).
// DEPENDS : App.xaml.cs (OnStartup)
// VERSION : v1 | 2026-12-13 | bago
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
        var title = new TextBlock
        {
            Text = "TPC-TDK DASHBOARD", FontSize = 30, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, FontFamily = new FontFamily("Segoe UI"),
        };
        var made = new TextBlock
        {
            Text = "MADE BY SLIDER ENGRS.", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Br(143, 163, 191),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), FontFamily = new FontFamily("Segoe UI"),
        };
        var line = new Border { Height = 1, Width = 360, Background = Br(42, 58, 85), Margin = new Thickness(0, 22, 0, 18) };
        var devLabel = new TextBlock
        {
            Text = "MAIN SOFTWARE DEVELOPER", FontSize = 11, Foreground = Br(143, 163, 191),
            HorizontalAlignment = HorizontalAlignment.Center, FontFamily = new FontFamily("Segoe UI"),
        };
        var dev = new TextBlock
        {
            Text = "CALSE\u00D1A, CERON MATTHEW P.", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0), FontFamily = new FontFamily("Segoe UI"),
        };
        var bar = new ProgressBar
        {
            IsIndeterminate = true, Height = 4, Width = 360, Margin = new Thickness(0, 28, 0, 0),
            Foreground = Br(59, 130, 246), Background = Br(27, 38, 56), BorderThickness = new Thickness(0),
        };
        var loading = new TextBlock
        {
            Text = "Loading...", FontSize = 12, Foreground = Br(143, 163, 191),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), FontFamily = new FontFamily("Segoe UI"),
        };

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (UIElement el in new UIElement[] { title, made, line, devLabel, dev, bar, loading }) stack.Children.Add(el);

        var card = new Border
        {
            Background = Br(15, 22, 35), BorderBrush = Br(42, 58, 85), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Margin = new Thickness(24), Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black },
        };

        var w = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Width = 640, Height = 380, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = card, Opacity = 0,
        };
        w.Loaded += (_, _) => w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        return w;
    }
}
