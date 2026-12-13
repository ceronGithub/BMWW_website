// FILE    : BmwwSplash.cs
// PURPOSE : Loading screen (7 segundo) sa pagbukas ng BMWW: design #6 "Slider track" (pinili ni Ceron). Pangalan ng app, gumawa, Leaders (software developer at si Christoper) at Co-creators.
//           Habang ito ay nasa harap, nakatago (opacity 0) ang laman ng MainWindow; pagkatapos ng MinMs at kapag Loaded na ang window,
//           fade-out ang splash at fade-in ang BMWW. Hindi ginagalaw ang MainWindow (opacity lang ng laman nito).
// DEPENDS : App.xaml.cs (OnStartup), ErrorTrap
// VERSION : v1 | 2026-12-13 | bago; slider track na pumupuno sa loob ng 7 segundo, sunod-sunod na fade-in ng teksto, light sweep sa title,
//           pumupulse na handle, Loading na may gumagalaw na tuldok
//           v2 | 2026-12-13 | LEADERS (software developer, John Christoper Torcelino) at CO-CREATORS (apat na iba pa)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BMWW;

public static class BmwwSplash
{
    private const int MinMs = 7000;          // pinakamaikling pagpapakita (7 segundo)
    private const int MaxMs = 9000;          // kapag hindi pa Loaded ang MainWindow pagkalipas nito, ilalabas na rin ang BMWW
    private const int FillBeginMs = 300;     // simula ng pagpuno ng slider track
    private const int FillMs = 6500;         // tapos ang pagpuno bago mag-fade-out (300 + 6500 < 7000)
    private const double TrackWidth = 538;   // lapad ng slider track (px)

    // Mga pangalan na ipinapakita; dito lang babaguhin kung may itatama.
    private const string DeveloperName = "Calse\u00F1a, Ceron Matthew P.";
    private const string DeveloperRole = "Software developer";
    private const string LeaderName = "John Christoper Torcelino";                // nasa ilalim ng software developer sa Leaders
    private static readonly string[] CoCreatorNames = { "Angelica De Guzman", "Jeamie Gono", "Fatima Bolasoc Velasco", "Genelyn Samson" };

    /// <summary>Tawagin pagkatapos gawin ang MainWindow at bago ito i-Show. Hindi nagta-throw.</summary>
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
            ErrorTrap.Log("Splash", ex);
            if (root != null) root.Opacity = 1;       // huwag hayaang nakatago ang BMWW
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
            ErrorTrap.Log("Splash reveal", ex);
            root.Opacity = 1;
            try { splash.Close(); } catch { }
        }
    }

    private static SolidColorBrush Br(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    private static Window Build()
    {
        var seg = new FontFamily("Segoe UI");
        var animations = new List<Action>();      // sinisimulan lahat pagkatapos mag-Loaded ng splash window
        var muted = Br(143, 163, 191);
        var blue = Br(59, 130, 246);
        var canvas = new Canvas { Width = 640, Height = 400 };

        TextBlock Tb(string text, double size, FontWeight weight, Brush color) =>
            new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = color, FontFamily = seg };

        void Place(UIElement element, double left, double top)
        {
            Canvas.SetLeft(element, left);
            Canvas.SetTop(element, top);
            canvas.Children.Add(element);
        }

        // nakatago muna (Opacity 0, 10 px sa ibaba); bahagyang umaangat at lumalabas pagdating ng beginMs
        T FadeIn<T>(T element, int beginMs) where T : UIElement
        {
            var move = new TranslateTransform(0, 10);
            element.RenderTransform = move;
            element.Opacity = 0;
            animations.Add(() =>
            {
                var begin = TimeSpan.FromMilliseconds(beginMs);
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { BeginTime = begin, EasingFunction = ease });
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(600)) { BeginTime = begin, EasingFunction = ease });
            });
            return element;
        }

        // Title na may light sweep: puti ang teksto; may maputlang asul na liwanag na dumadaan mula kaliwa pakanan, isang beses lang.
        var sweepShift = new TranslateTransform(-1, 0);           // -1 = nasa labas ng kaliwa ang liwanag
        var sweepBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), RelativeTransform = sweepShift };
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.0));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.42));
        sweepBrush.GradientStops.Add(new GradientStop(Color.FromRgb(96, 165, 250), 0.5));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 0.58));
        sweepBrush.GradientStops.Add(new GradientStop(Colors.White, 1.0));
        animations.Add(() => sweepShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-1, 1, TimeSpan.FromMilliseconds(1300)) { BeginTime = TimeSpan.FromMilliseconds(1300), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut } }));

        Place(FadeIn(Tb("BMWW", 48, FontWeights.SemiBold, sweepBrush), 300), 51, 34);
        Place(FadeIn(Tb("Made by Slider Engrs.", 14, FontWeights.Normal, Br(147, 197, 253)), 800), 53, 98);

        // slider track: pumupuno mula 0 hanggang 100%; sumasabay ang handle
        var trackArea = new Canvas { Width = TrackWidth, Height = 20 };
        var trackBackground = new System.Windows.Shapes.Rectangle { Width = TrackWidth, Height = 6, RadiusX = 3, RadiusY = 3, Fill = Br(31, 43, 61) };
        var trackFill = new System.Windows.Shapes.Rectangle { Width = 0, Height = 6, RadiusX = 3, RadiusY = 3, Fill = blue };
        Canvas.SetTop(trackBackground, 7);
        Canvas.SetTop(trackFill, 7);

        var ringScale = new ScaleTransform(1, 1);
        var ring = new System.Windows.Shapes.Ellipse
        {
            Width = 20, Height = 20, Fill = blue, Opacity = 0, IsHitTestVisible = false,
            RenderTransform = ringScale, RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var knob = new System.Windows.Shapes.Ellipse { Width = 16, Height = 16, Fill = Brushes.White, Stroke = blue, StrokeThickness = 3 };
        var handle = new Grid { Width = 20, Height = 20 };
        handle.Children.Add(ring);
        handle.Children.Add(knob);
        Canvas.SetLeft(handle, -10);

        trackArea.Children.Add(trackBackground);
        trackArea.Children.Add(trackFill);
        trackArea.Children.Add(handle);
        Place(trackArea, 51, 190);

        animations.Add(() =>
        {
            var begin = TimeSpan.FromMilliseconds(FillBeginMs);
            var duration = TimeSpan.FromMilliseconds(FillMs);
            trackFill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(0, TrackWidth, duration) { BeginTime = begin });
            handle.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(-10, TrackWidth - 10, duration) { BeginTime = begin });

            // pumupulse na singsing sa handle
            var pulse = TimeSpan.FromMilliseconds(1100);
            var grow = new DoubleAnimation(1, 2.6, pulse) { BeginTime = TimeSpan.FromMilliseconds(600), RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.5, 0, pulse) { BeginTime = TimeSpan.FromMilliseconds(600), RepeatBehavior = RepeatBehavior.Forever });
            ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        });

        // marka (ticks) sa ilalim ng track, bawat 12 px
        var tickTile = new DrawingGroup();
        tickTile.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 12, 8))));
        tickTile.Children.Add(new GeometryDrawing(Br(51, 68, 95), null, new RectangleGeometry(new Rect(0, 0, 1, 8))));
        var ticks = new System.Windows.Shapes.Rectangle
        {
            Width = TrackWidth, Height = 8,
            Fill = new DrawingBrush(tickTile)
            {
                TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 12, 8), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 12, 8), ViewboxUnits = BrushMappingMode.Absolute,
            },
        };
        Place(ticks, 51, 222);

        // Dalawang hanay, sunod-sunod na fade-in: LEADERS (software developer, tapos si Christoper) at CO-CREATORS (ang iba pa)
        var accent = Br(147, 197, 253);
        var leaders = new StackPanel { Width = 240 };
        leaders.Children.Add(FadeIn(Tb("LEADERS", 11, FontWeights.SemiBold, accent), 1300));
        var developer = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        developer.Children.Add(Tb(DeveloperName, 13, FontWeights.SemiBold, Brushes.White));
        developer.Children.Add(Tb(DeveloperRole, 11, FontWeights.Normal, muted));
        leaders.Children.Add(FadeIn(developer, 1700));
        var leader = Tb(LeaderName, 13, FontWeights.SemiBold, Brushes.White);
        leader.Margin = new Thickness(0, 8, 0, 0);
        leaders.Children.Add(FadeIn(leader, 2200));
        Place(leaders, 51, 252);

        var coCreators = new StackPanel { Width = 240 };
        coCreators.Children.Add(FadeIn(Tb("CO-CREATORS", 11, FontWeights.SemiBold, accent), 2700));
        for (int i = 0; i < CoCreatorNames.Length; i++)
        {
            var name = Tb(CoCreatorNames[i], 13, FontWeights.Normal, Br(219, 234, 254));
            name.Margin = new Thickness(0, i == 0 ? 4 : 2, 0, 0);
            coCreators.Children.Add(FadeIn(name, 3000 + i * 400));
        }
        Place(coCreators, 330, 252);

        // "Loading." -> "Loading.." -> "Loading..." paulit-ulit
        var loading = Tb("Loading.", 12, FontWeights.Normal, muted);
        animations.Add(() =>
        {
            var dotsText = new StringAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(1200), RepeatBehavior = RepeatBehavior.Forever };
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading.", KeyTime.FromTimeSpan(TimeSpan.Zero)));
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading..", KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
            dotsText.KeyFrames.Add(new DiscreteStringKeyFrame("Loading...", KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(800))));
            loading.BeginAnimation(TextBlock.TextProperty, dotsText);
        });
        Place(loading, 51, 360);

        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Width = 640, Height = 400, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border { Background = Br(10, 14, 20), BorderBrush = Br(27, 38, 56), BorderThickness = new Thickness(1), Child = canvas },
            Opacity = 0,
        };
        window.Loaded += (_, _) =>
        {
            window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
            foreach (var start in animations)
            {
                try { start(); }
                catch (Exception ex) { ErrorTrap.Log("Splash animation", ex); }    // palamuti lang; huwag hayaang pumigil sa pagbukas ng BMWW
            }
        };
        return window;
    }
}
