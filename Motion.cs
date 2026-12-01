using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Slider_lapping;

/// <summary>Maliliit na helper para sa smooth animations (fade, slide, stagger).</summary>
public static class Motion
{
    public static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction EaseIn  = new CubicEase { EasingMode = EasingMode.EaseIn };

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    /// <summary>Palitan ang laman ng list; pumapasok ang bawat row isa-isa (fade + slide up).</summary>
    public static void Reload(ItemsControl list, IEnumerable items, double baseDelayMs = 0, double stepMs = 55)
    {
        list.Opacity = 0;                       // iwas "flash" bago magsimula ang animation
        list.ItemsSource = items;

        list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            for (int i = 0; i < list.Items.Count; i++)
            {
                if (list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c) continue;

                var begin = Ms(baseDelayMs + i * stepMs);
                var shift = new TranslateTransform(0, 14);
                c.RenderTransform = shift;
                c.Opacity = 0;

                c.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, Ms(380)) { BeginTime = begin, EasingFunction = EaseOut });
                shift.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(14, 0, Ms(420)) { BeginTime = begin, EasingFunction = EaseOut });
            }
            list.Opacity = 1;
        }));
    }

    public static void FadeIn(UIElement e, double delayMs = 0, double durationMs = 400)
    {
        e.BeginAnimation(UIElement.OpacityProperty, null);
        e.Opacity = 0;
        e.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, Ms(durationMs)) { BeginTime = Ms(delayMs), EasingFunction = EaseOut });
    }

    /// <summary>Papasok na view: slide mula sa gilid + fade in.</summary>
    public static void SwapIn(FrameworkElement view, TranslateTransform shift, double fromX, double delayMs)
    {
        view.BeginAnimation(UIElement.OpacityProperty, null);
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        view.Opacity = 0;
        shift.X = fromX;
        view.Visibility = Visibility.Visible;

        view.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, Ms(320)) { BeginTime = Ms(delayMs), EasingFunction = EaseOut });
        shift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(fromX, 0, Ms(460)) { BeginTime = Ms(delayMs), EasingFunction = EaseOut });
    }

    /// <summary>Palabas na view: fade out + slide palayo.</summary>
    public static void SwapOut(FrameworkElement view, TranslateTransform shift, double toX, Action onDone)
    {
        var fade = new DoubleAnimation(0, Ms(170));
        fade.Completed += (_, _) => onDone();
        view.BeginAnimation(UIElement.OpacityProperty, fade);
        shift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(toX, Ms(220)) { EasingFunction = EaseIn });
    }
}
