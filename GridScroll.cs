using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Slider_lapping;

/// <summary>
/// Mouse wheel sa table na may sariling Y scroll (MaxHeight): ang table muna ang gagalaw; kapag nasa taas / baba na siya,
/// ang page ang susunod (para hindi ma-stuck ang wheel). Ginagamit ng Master, Calibration at Trend tables.
/// </summary>
public static class GridScroll
{
    /// <summary>True kung ang table mismo ang gagalaw sa wheel (huwag i-handle ng page).</summary>
    public static bool GridConsumes(object sender, MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject d) return false;
        var sv = Find(d);
        if (sv == null || sv.ScrollableHeight <= 0) return false;
        bool atTop = sv.VerticalOffset <= 0 && e.Delta > 0;
        bool atBottom = sv.VerticalOffset >= sv.ScrollableHeight && e.Delta < 0;
        return !atTop && !atBottom;
    }

    private static ScrollViewer? Find(DependencyObject d)
    {
        if (d is ScrollViewer sv) return sv;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var found = Find(VisualTreeHelper.GetChild(d, i));
            if (found != null) return found;
        }
        return null;
    }
}
