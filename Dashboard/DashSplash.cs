// FILE    : Dashboard/DashSplash.cs
// PURPOSE : Sheet 4 #5. Loading screen (may fade-in) pagbukas ng BMWW Dashboard: pangalan ng app, gumawa, at main software developer.
//           Habang ito ay nasa harap, nakatago (opacity 0) ang laman ng MainWindow; pagkatapos ng ~2 segundo at kapag Loaded na ang window,
//           fade-out ang loading screen at fade-in ang Dashboard. Hindi ginagalaw ang MainWindow (opacity lang ng laman nito).
// DEPENDS : App.xaml.cs (OnStartup)
// VERSION : v2 | 2026-12-13 | design #17 "Data grid" (pinili ni Ceron), 5 segundo
//           v3 | 2026-12-13 | animation: gumuguhit na linya, sunod-sunod na data point, fade-in ng teksto, Loading na may gumagalaw na tuldok
//           v4 | 2026-12-13 | #6 pumupulse na glow sa huling data point, #7 light sweep sa title (isang beses)
//           v5 | 2026-12-13 | 7 segundo ang splash (MinMs 7000; dati 5000)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Dashboard;

public static class DashSplash
{
    private const int MinMs = 7000;      // pinakamaikling pagpapakita (7 segundo, 2026-12-13; dati 5)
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
        // v3: animation #1 (gumuguhit ang linya), #2 (sunod-sunod na lumalabas ang data point), #3 (sunod-sunod na fade-in ng teksto), #4 (Loading na may gumagalaw na tuldok).
        var seg = new FontFamily("Segoe UI");
        var animations = new List<Action>();   // sinisimulan lahat pagkatapos mag-Loaded ng splash window

        TextBlock Tb(string text, double size, FontWeight weight, Brush color, Thickness margin) =>
            new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = color, Margin = margin, FontFamily = seg };

        // #3: nakatago muna (Opacity 0, 10 px sa ibaba); bahagyang umaangat at lumalabas pagdating ng beginMs
        TextBlock FadeIn(TextBlock t, int beginMs)
        {
            var move = new TranslateTransform(0, 10);
            t.RenderTransform = move;
            t.Opacity = 0;
            animations.Add(() =>
            {
                var begin = TimeSpan.FromMilliseconds(beginMs);
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                t.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { BeginTime = begin, EasingFunction = ease });
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(600)) { BeginTime = begin, EasingFunction = ease });
            });
            return t;
        }

        var muted = Br(143, 163, 191);
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(48, 56, 0, 0) };
        // #7: light sweep. Puti ang teksto; may manipis na liwanag (maputlang asul) na dumadaan mula kaliwa pakanan, isang beses lang.
        var sweepShift = new TranslateTransform(-1, 0);          // -1 = nasa labas ng kaliwa ang liwanag (puti lahat ang nakikita)
        var sweepBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), RelativeTransform = sweepShift };
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.0));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.42));
        sweepBrush.GradientStops.Add(new GradientStop(Color.FromRgb(96, 165, 250), 0.5));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.58));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 1.0));
        animations.Add(() => sweepShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-1, 1, TimeSpan.FromMilliseconds(1300)) { BeginTime = TimeSpan.FromMilliseconds(1300), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } }));
        stack.Children.Add(FadeIn(Tb("TPC-TDK DASHBOARD", 32, FontWeights.Bold, sweepBrush, new Thickness(0)), 300));
        stack.Children.Add(FadeIn(Tb("MADE BY SLIDER ENGRS.", 13, FontWeights.SemiBold, muted, new Thickness(0, 6, 0, 20)), 800));
        stack.Children.Add(FadeIn(Tb("MAIN SOFTWARE DEVELOPER", 11, FontWeights.Normal, muted, new Thickness(0)), 1300));
        stack.Children.Add(FadeIn(Tb("CALSE\u00D1A, CERON MATTHEW P.", 15, FontWeights.SemiBold, Brushes.White, new Thickness(0, 4, 0, 0)), 1600));

        // #4: "Loading." -> "Loading.." -> "Loading..." paulit-ulit (patunay na hindi nag-hang ang app)
        var loading = Tb("Loading.", 12, FontWeights.Normal, muted, new Thickness(48, 200, 0, 0));
        loading.HorizontalAlignment = HorizontalAlignment.Left;
        loading.VerticalAlignment = VerticalAlignment.Top;
        animations.Add(() =>
        {
            var dotsText = new StringAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1200), RepeatBehavior = RepeatBehavior.Forever };
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading.", KeyTime.FromTimeSpan(TimeSpan.Zero)));
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading..", KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading...", KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(800))));
            loading.BeginAnimation(TextBlock.TextProperty, dotsText);
        });

        // tuldok na grid (bawat 20 px, radius 1.5)
        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 20, 20))));
        tile.Children.Add(new GeometryDrawing(Br(31, 43, 61), null, new EllipseGeometry(new Point(10, 10), 1.5, 1.5)));
        var dots = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 20, 20), ViewboxUnits = BrushMappingMode.Absolute,
        };

        // linya ng chart sa ilalim (640 x 150). Ang x ay isinukat (12..614) para hindi maputol ang huling point sa gilid ng window.
        const double chartWidth = 640, chartHeight = 150;
        const int drawMs = 3000, drawBeginMs = 300;    // #1: 3 segundo ang pagguhit ng linya, mula kaliwa pakanan
        var line = new System.Windows.Shapes.Polyline { Stroke = Br(59, 130, 246), StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round };
        var pointDots = new Canvas { Width = chartWidth, Height = chartHeight };
        foreach (var (x, y) in new[] { (0, 120), (80, 100), (160, 112), (240, 70), (320, 84), (400, 40), (480, 58), (560, 24), (640, 36) })
        {
            double px = 12 + x * 0.94;
            line.Points.Add(new Point(px, y));

            // #2: bilog sa bawat sulok; lumalabas (pop) sa sandaling dumaan ang linya
            var scale = new ScaleTransform(0.3, 0.3);
            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 9, Height = 9, Fill = Br(147, 197, 253), Stroke = Br(59, 130, 246), StrokeThickness = 2,
                RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5), Opacity = 0,
            };
            Canvas.SetLeft(dot, px - 4.5);
            Canvas.SetTop(dot, y - 4.5);
            pointDots.Children.Add(dot);
            int dotBeginMs = drawBeginMs + (int)(px / chartWidth * drawMs);
            animations.Add(() =>
            {
                var begin = TimeSpan.FromMilliseconds(dotBeginMs);
                var pop = TimeSpan.FromMilliseconds(250);
                dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, pop) { BeginTime = begin });
                var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.3, 1, pop) { BeginTime = begin, EasingFunction = ease });
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.3, 1, pop) { BeginTime = begin, EasingFunction = ease });
            });
        }

        // #6: kumikinang na (pulse) na singsing sa huling data point; nagsisimula pagkatapos mag-pop ang point at tuloy-tuloy hanggang magsara ang splash
        var lastPoint = line.Points[line.Points.Count - 1];
        var glowScale = new ScaleTransform(1, 1);
        var glow = new System.Windows.Shapes.Ellipse
        {
            Width = 9, Height = 9, Fill = Br(59, 130, 246), Opacity = 0, IsHitTestVisible = false,
            RenderTransform = glowScale, RenderTransformOrigin = new Point(0.5, 0.5),
        };
        Canvas.SetLeft(glow, lastPoint.X - 4.5);
        Canvas.SetTop(glow, lastPoint.Y - 4.5);
        pointDots.Children.Insert(0, glow);       // nasa ilalim ng bilog
        animations.Add(() =>
        {
            var begin = TimeSpan.FromMilliseconds(drawBeginMs + drawMs + 100);    // pagkatapos gumuhit ang linya
            var pulse = TimeSpan.FromMilliseconds(1100);
            var fade = new DoubleAnimation(0.55, 0, pulse) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever };
            var grow = new DoubleAnimation(1, 3.2, pulse) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            glow.BeginAnimation(UIElement.OpacityProperty, fade);
            glowScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            glowScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        });

        // #1: ang clip ang lumalapad (0 -> buong lapad), kaya "gumuguhit" ang linya. Linear para tugma ang oras ng mga point.
        var clip = new RectangleGeometry(new Rect(0, 0, 0, chartHeight));
        var lineCanvas = new Canvas { Width = chartWidth, Height = chartHeight, Clip = clip };
        lineCanvas.Children.Add(line);
        animations.Add(() => clip.BeginAnimation(RectangleGeometry.RectProperty,
            new RectAnimation(new Rect(0, 0, 0, chartHeight), new Rect(0, 0, chartWidth, chartHeight), TimeSpan.FromMilliseconds(drawMs))
            { BeginTime = TimeSpan.FromMilliseconds(drawBeginMs) }));

        var chart = new Grid { Width = chartWidth, Height = chartHeight, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        chart.Children.Add(lineCanvas);
        chart.Children.Add(pointDots);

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
        w.Loaded += (_, _) =>
        {
            w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
            foreach (var start in animations)
            {
                try { start(); }
                catch (Exception ex) { DashLog.Error("Splash animation", ex); }    // palamuti lang; huwag hayaang pumigil sa pagbukas ng Dashboard
            }
        };
        return w;
    }
}
