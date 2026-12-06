using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Slider_lapping;

/// <summary>
/// S4-06b / S4-07a: animation ng mga chart (Master Correl scatter, Diff vs Master, Repeatability, Trend at Master trend).
/// Replay ng draw animation: ang chart ay lumalabas mula kaliwa pakanan (kaya gumuguhit ang linya at isa-isang lumalabas ang data points)
/// kada 60 segundo habang bukas ang page. Hindi nire-recompute ang data; ang Clip lang ng canvas ang ina-animate at inaalis pagkatapos,
/// kaya hindi apektado ang PNG export (bagong chart ang binubuo doon).
/// </summary>
public static class ChartAnimator
{
    /// <summary>Tag ng Canvas ng chart (MasterCharts.NewCanvas at TrendCharts.Build).</summary>
    public const string ChartTag = "chart";
    public const int ReplaySeconds = 60;
    public const double DrawSeconds = 1.6;

    public static void Replay(DependencyObject root, double seconds = DrawSeconds)
    {
        foreach (var canvas in FindCharts(root).ToList()) Reveal(canvas, seconds);
    }

    private static IEnumerable<Canvas> FindCharts(DependencyObject o)
    {
        if (o is Canvas c && Equals(c.Tag, ChartTag)) { yield return c; yield break; }
        int n = VisualTreeHelper.GetChildrenCount(o);
        for (int i = 0; i < n; i++)
            foreach (var found in FindCharts(VisualTreeHelper.GetChild(o, i)))
                yield return found;
    }

    private static void Reveal(Canvas c, double seconds)
    {
        double w = c.Width, h = c.Height;
        if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0) return;

        var clip = new RectangleGeometry(new Rect(0, 0, 0, h));
        c.Clip = clip;
        var anim = new RectAnimation(new Rect(0, 0, 0, h), new Rect(0, 0, w, h), TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) =>
        {
            clip.BeginAnimation(RectangleGeometry.RectProperty, null);
            if (ReferenceEquals(c.Clip, clip)) c.Clip = null;
        };
        clip.BeginAnimation(RectangleGeometry.RectProperty, anim);
    }

    /// <summary>Replay kada 60 segundo habang nakikita ang page (at isang beses kapag nabuksan ang page).</summary>
    public static void Attach(FrameworkElement owner)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ReplaySeconds) };
        timer.Tick += (_, _) =>
        {
            try { if (owner.IsLoaded && owner.IsVisible) Replay(owner); }
            catch (Exception ex) { ErrorTrap.Log("Chart animation", ex); }
        };
        owner.Loaded += (_, _) => timer.Start();
        owner.Unloaded += (_, _) => timer.Stop();
        owner.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true && owner.IsLoaded)
                owner.Dispatcher.BeginInvoke(new Action(() => Replay(owner)), DispatcherPriority.Loaded);
        };
    }
}
