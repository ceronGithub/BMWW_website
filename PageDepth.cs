using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Slider_lapping;

/// <summary>
/// S4-29 (GOLDEN RULE: modern, 3D / may lalim, buhay) para sa Search Files at Master Unit.
/// Code lang; walang binago sa Theme o sa layout ng page. Tinatawag pagkatapos mag-Loaded (ligtas ulitin).
/// (1) Mahinang anino (lalim) sa mga button na may kulay (Primary) na lumalalim nang smooth kapag hinover;
///     ang Ghost (transparent) ay hindi nilalagyan dahil ang anino ay susunod sa balangkas lang.
/// (2) Mahinang anino sa mga Card na WALANG DataGrid / ScrollViewer sa loob (ang effect ay nire-render ang buong laman,
///     kaya ang may table ay nilalaktawan para hindi bumagal at hindi lumabo ang text).
/// (3) Fade-in at pag-angat (12 px) ng mga Card, isa-isa (stagger 70 ms), sa bawat pagbukas ng page.
/// </summary>
public static class PageDepth
{
    public static void Apply(FrameworkElement root)
    {
        var card = Application.Current?.TryFindResource("Card") as Style;
        int order = 0;
        Walk(root, card, ref order);
    }

    private static void Walk(DependencyObject parent, Style? card, ref int order)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is not DependencyObject d) continue;

            if (d is Button b) Lift(b);
            else if (d is Border br && card != null && ReferenceEquals(br.Style, card)) Rise(br, ref order);

            Walk(d, card, ref order);
        }
    }

    private static void Lift(Button b)
    {
        if (b.Effect != null) return;
        if (b.Background is not SolidColorBrush bg || bg.Color.A == 0) return;   // Ghost / transparent = walang anino
        var fx = new DropShadowEffect
        {
            Color = Colors.Black, Opacity = 0.28, BlurRadius = 8, ShadowDepth = 2, Direction = 270,
        };
        b.Effect = fx;
        b.MouseEnter += (_, _) => Tween(fx, 14, 4, 0.34, 160);
        b.MouseLeave += (_, _) => Tween(fx, 8, 2, 0.28, 220);
    }

    private static void Tween(DropShadowEffect fx, double blur, double depth, double opacity, int ms)
    {
        var d = TimeSpan.FromMilliseconds(ms);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        fx.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(blur, d) { EasingFunction = ease });
        fx.BeginAnimation(DropShadowEffect.ShadowDepthProperty, new DoubleAnimation(depth, d) { EasingFunction = ease });
        fx.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(opacity, d) { EasingFunction = ease });
    }

    private static void Rise(Border card, ref int order)
    {
        // Anino lang kung walang table / scroll sa loob (tingnan ang paliwanag sa itaas).
        if (card.Effect == null && !HasHeavyContent(card))
            card.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.12, BlurRadius = 14, ShadowDepth = 3, Direction = 270 };

        // Fade-in + pag-angat. Hindi ginagalaw kung may sarili nang RenderTransform ang card.
        if (card.RenderTransform is MatrixTransform mt && !mt.Matrix.IsIdentity) return;
        if (card.RenderTransform is not (MatrixTransform or null)) return;
        var move = new TranslateTransform(0, 12);
        card.RenderTransform = move;
        card.Opacity = 0;
        var delay = TimeSpan.FromMilliseconds(Math.Min(order, 8) * 70);
        order++;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(380);
        var fade = new DoubleAnimation(0, 1, dur) { BeginTime = delay, EasingFunction = ease };
        var rise = new DoubleAnimation(12, 0, dur) { BeginTime = delay, EasingFunction = ease };
        // Pagkatapos ng animation, tanggalin ang animation lock para hindi maipit ang Opacity / Y.
        fade.Completed += (_, _) => { card.BeginAnimation(UIElement.OpacityProperty, null); card.Opacity = 1; };
        rise.Completed += (_, _) => { move.BeginAnimation(TranslateTransform.YProperty, null); move.Y = 0; };
        card.BeginAnimation(UIElement.OpacityProperty, fade);
        move.BeginAnimation(TranslateTransform.YProperty, rise);
    }

    private static bool HasHeavyContent(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject d) continue;
            if (d is DataGrid or ScrollViewer or ListBox or ListView or TextBox or ComboBox) return true;
            if (HasHeavyContent(d)) return true;
        }
        return false;
    }
}
