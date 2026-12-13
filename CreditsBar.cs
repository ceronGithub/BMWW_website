using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BMWW;

/// <summary>
/// S4-24 (A749): credits sa ilalim ng bawat page ng BMWW at ng Dashboard. Manipis na strip (hindi nakakaharang), may icon ng
/// SOFTWARE DEV at ng CO-CREATOR, fade-in kapag bumukas, at mahinang shimmer na dumadaan paminsan-minsan. Code lang (walang XAML),
/// kaya naka-link ang file sa Dashboard (Dashboard.csproj). Ang buong pangalan ay nasa About ng Settings.
/// </summary>
public sealed class CreditsBar : Border
{
    // Kapareho ng mga pangalan sa splash ng BMWW (BmwwSplash.cs)
    public const string Developer = "SOFTWARE DEV. CALSE\u00D1A, CERON MATTHEW P.  \u00B7  LEADER : JOHN CHRISTOPER TORCELINO";
    public const string CoCreator = "CO-CREATORS : ANGELICA DE GUZMAN, JEAMIE GONO, FATIMA BOLASOC VELASCO, GENELYN SAMSON";

    public CreditsBar()
    {
        IsHitTestVisible = false;                 // hindi humaharang sa click
        Height = 24;
        ClipToBounds = true;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Opacity = 0;

        Loaded += (_, _) =>
        {
            Background = Res("SubtleBrush", Brushes.Transparent);
            BorderBrush = Res("CardEdgeBrush", Brushes.LightGray);
            Build();
        };
    }

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    private void Build()
    {
        if (Child != null) return;
        var muted = Res("MutedBrush", Brushes.Gray);
        var accent = Res("AccentBrush", Brushes.SteelBlue);

        TextBlock Glyph(string g) => new()
        {
            Text = g, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = accent,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        };
        TextBlock Label(string t) => new() { Text = t, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = muted, VerticalAlignment = VerticalAlignment.Center };

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Glyph("\uE943"));                                   // code </>
        row.Children.Add(Label(Developer));
        row.Children.Add(new Border { Width = 1, Height = 12, Background = Res("RuleBrush", Brushes.LightGray), Margin = new Thickness(14, 0, 14, 0) });
        row.Children.Add(Glyph("\uE716"));                                   // grupo
        row.Children.Add(Label(CoCreator));

        // shimmer: manipis na liwanag na dumadaan mula kaliwa pakanan (2 segundo, tapos pahinga)
        var sweep = new TranslateTransform(-120, 0);
        var shine = new System.Windows.Shapes.Rectangle
        {
            Width = 120, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, RenderTransform = sweep,
            Fill = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0),
                new GradientStop(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), 0.5),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1)
            }, new Point(0, 0), new Point(1, 0))
        };

        var grid = new Grid();
        grid.Children.Add(row);
        grid.Children.Add(shine);
        Child = grid;

        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        SizeChanged += (_, e) =>
        {
            var w = Math.Max(300, e.NewSize.Width);
            var kf = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(-120, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(w, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(w, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(10))));
            sweep.BeginAnimation(TranslateTransform.XProperty, kf);
        };
    }
}
