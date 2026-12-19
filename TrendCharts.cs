using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BMWW;

/// <summary>
/// Line chart ng isang value ng Trend (native WPF): UCL / CL / LCL, pulang point kapag labas sa limit,
/// singsing sa Set ng user, at marker (patayong linya) kapag nagpalit ng cantilever.
/// Pindutin ang point o ang petsa sa ilalim = bubuksan ang mga record ng araw na iyon.
/// </summary>
public static class TrendCharts
{
    private const double Height = 320, MinWidth = 700, PointGap = 38;
    private const double PadTop = 52, PadRight = 70, PadBottom = 78, PadLeft = 76;
    private const int TickCount = 5;
    private const double PadRatio = 0.12;
    private const double PointSize = 9, OverrideSize = 17, HitSize = 24;
    private const int MaxLabelChars = 18;

    private static readonly Brush Blue = MasterCharts.Hex("#2563EB");
    private static readonly Brush Red = MasterCharts.Hex("#DC2626");
    private static readonly Brush Green = MasterCharts.Hex("#16A34A");
    private static readonly Brush Orange = MasterCharts.Hex("#EA580C");
    private static readonly Brush GridBrush = MasterCharts.Hex("#D5DBE0");
    private static readonly Brush AxisBrush = MasterCharts.Hex("#5E6A75");
    private static readonly Brush InkBrush = MasterCharts.Hex("#1B2229");
    private static readonly Brush MarkBrush = MasterCharts.Hex("#7C3AED");
    private static readonly Brush SelectBrush = MasterCharts.Hex("#CFE3F8");

    private static TextBlock Label(string text, double size, Brush fg, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return t;
    }

    private static void Put(Canvas c, UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        c.Children.Add(e);
    }

    private static void AddLine(Canvas c, double x1, double y1, double x2, double y2, Brush stroke, double thickness = 1, bool dashed = false)
    {
        var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness, IsHitTestVisible = false };
        if (dashed) l.StrokeDashArray = new DoubleCollection { 5, 3 };
        c.Children.Add(l);
    }

    private static string Fmt(double v, int digits) => v.ToString("0." + new string('#', digits), CultureInfo.InvariantCulture);

    private static string Short(string text) => text.Length <= MaxLabelChars ? text : text.Substring(0, MaxLabelChars - 1) + "…";

    /// <param name="metric">index sa TrendMetrics.List</param>
    /// <param name="selectedDay">yyyy-MM-dd ng napiling petsa (null = wala)</param>
    /// <param name="onPickDay">tinatawag kapag pinindot ang point o petsa (yyyy-MM-dd ng shift); null = hindi clickable</param>
    public static FrameworkElement Build(IList<TrendPoint> points, int metric, TrendLimit limit, IList<TrendChange> changes,
        string? selectedDay, Action<string>? onPickDay)
    {
        var (_, metricLabel) = TrendMetrics.List[metric];
        int digits = TrendConfig.Digits[metric];

        double width = Math.Max(MinWidth, PadLeft + PadRight + points.Count * PointGap);
        var c = new Canvas { Width = width, Height = Height, Background = Brushes.White, ClipToBounds = true, Tag = ChartAnimator.ChartTag };

        int outCount = points.Count(p => TrendAnalysis.StateOf(p.Record.Values[metric], limit) != LimitState.Ok);
        var title = Label(metricLabel + (outCount > 0 ? $"   (out of limit: {outCount})" : ""), 15, outCount > 0 ? Red : InkBrush, true);
        Put(c, title, PadLeft, 10);

        double plotLeft = PadLeft, plotRight = width - PadRight, plotTop = PadTop, plotBottom = Height - PadBottom;

        // saklaw ng Y: mga value at mga limit
        var all = points.Where(p => p.Record.Values[metric].HasValue).Select(p => p.Record.Values[metric]!.Value).ToList();
        // S4-08: kapag may UCL at LCL, ang isang outlier (hal. R2 = 0.547 samantalang ang limit ay 0.97 - 1.01) ay hindi dapat humila sa axis.
        // Ang saklaw ng axis = limits + 1 band (UCL - LCL) sa itaas at ibaba; ang value sa labas nito ay iguguhit sa gilid (tooltip ang tunay na value).
        int clipped = 0;
        if (limit.Ucl.HasValue && limit.Lcl.HasValue && limit.Ucl.Value > limit.Lcl.Value)
        {
            double band = limit.Ucl.Value - limit.Lcl.Value, lo = limit.Lcl.Value - band, hi = limit.Ucl.Value + band;
            clipped = all.Count(v => v < lo || v > hi);
            all = all.Where(v => v >= lo && v <= hi).ToList();
        }
        foreach (var l in new[] { limit.Ucl, limit.Cl, limit.Lcl }) if (l.HasValue) all.Add(l.Value);
        double yMin = 0, yMax = 1;
        if (all.Count > 0)
        {
            yMin = all.Min(); yMax = all.Max();
            if (yMin == yMax) { yMin -= 1; yMax += 1; }
            else { double pad = (yMax - yMin) * PadRatio; yMin -= pad; yMax += pad; }
        }
        if (clipped > 0)
            Put(c, Label($"{clipped} point(s) beyond the axis (drawn at the edge; hover for the real value)", 11, AxisBrush), PadLeft, 32);

        double SY(double v) => plotBottom - (Math.Clamp(v, yMin, yMax) - yMin) / (yMax - yMin) * (plotBottom - plotTop);
        double SX(int i) => points.Count <= 1 ? (plotLeft + plotRight) / 2 : plotLeft + PointGap / 2 + i * PointGap;

        // grid at Y axis
        for (int i = 0; i <= TickCount; i++)
        {
            double v = yMin + (yMax - yMin) * i / TickCount;
            double y = plotBottom - (plotBottom - plotTop) * i / TickCount;
            AddLine(c, plotLeft, y, plotRight, y, GridBrush);
            var t = Label(Fmt(v, digits), 11, AxisBrush);
            Put(c, t, plotLeft - 8 - t.DesiredSize.Width, y - t.DesiredSize.Height / 2);
        }
        AddLine(c, plotLeft, plotTop, plotLeft, plotBottom, AxisBrush);
        AddLine(c, plotLeft, plotBottom, plotRight, plotBottom, AxisBrush);

        // napiling petsa: kulay na guhit sa likod
        if (selectedDay != null)
        {
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].ShiftDay != selectedDay) continue;
                var band = new Rectangle { Width = PointGap - 4, Height = plotBottom - plotTop, Fill = SelectBrush, Opacity = 0.7, IsHitTestVisible = false };
                Put(c, band, SX(i) - (PointGap - 4) / 2, plotTop);
            }
        }

        // UCL / CL / LCL
        void LimitLine(double? value, string name, Brush brush)
        {
            if (!value.HasValue) return;
            double y = SY(value.Value);
            AddLine(c, plotLeft, y, plotRight, y, brush, 1.6, true);
            var t = Label($"{name} {Fmt(value.Value, digits)}", 11, brush, true);
            Put(c, t, plotRight + 6, y - t.DesiredSize.Height / 2);
        }
        LimitLine(limit.Ucl, "UCL", Red);
        LimitLine(limit.Cl, "CL", Green);
        LimitLine(limit.Lcl, "LCL", Red);

        // marker ng pagpalit ng cantilever
        foreach (var ch in changes)
        {
            double x = (SX(ch.Index - 1) + SX(ch.Index)) / 2;
            AddLine(c, x, plotTop, x, plotBottom, MarkBrush, 1.4, true);
            var t = Label(Short(ch.To), 10, MarkBrush, true);
            t.ToolTip = $"Cantilever changed: {ch.From} → {ch.To} ({ch.Label})";
            Put(c, t, x + 3, plotTop - 14);
        }

        // label ng petsa (nakahilig, clickable)
        for (int i = 0; i < points.Count; i++)
        {
            bool isSel = points[i].ShiftDay == selectedDay;
            var t = Label(points[i].Label, 11, isSel ? InkBrush : AxisBrush, isSel);
            t.RenderTransformOrigin = new Point(1, 0);
            t.RenderTransform = new RotateTransform(-40);
            if (onPickDay != null)
            {
                var day = points[i].ShiftDay;
                t.Cursor = Cursors.Hand;
                t.ToolTip = "Click to open the records of " + day;
                t.MouseLeftButtonUp += (_, _) => onPickDay(day);
            }
            Put(c, t, SX(i) - t.DesiredSize.Width + 4, plotBottom + 8);
            AddLine(c, SX(i), plotBottom, SX(i), plotBottom + 4, AxisBrush);
        }

        // linya na nag-uugnay sa mga point
        var seg = new PointCollection();
        void Flush()
        {
            if (seg.Count > 1)
                c.Children.Add(new Polyline { Points = seg, Stroke = Blue, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            seg = new PointCollection();
        }
        for (int i = 0; i < points.Count; i++)
        {
            var v = points[i].Record.Values[metric];
            if (!v.HasValue) { Flush(); continue; }
            seg.Add(new Point(SX(i), SY(v.Value)));
        }
        Flush();

        // mga point
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var v = p.Record.Values[metric];
            if (!v.HasValue) continue;

            var state = TrendAnalysis.StateOf(v, limit);
            double x = SX(i), y = SY(v.Value);

            if (p.IsOverride)
            {
                var ring = new Ellipse { Width = OverrideSize, Height = OverrideSize, Stroke = Orange, StrokeThickness = 2, IsHitTestVisible = false };
                Put(c, ring, x - OverrideSize / 2, y - OverrideSize / 2);
            }

            var dot = new Ellipse
            {
                Width = PointSize, Height = PointSize, Fill = state == LimitState.Ok ? Blue : Red,
                Stroke = Brushes.White, StrokeThickness = 1, IsHitTestVisible = false
            };
            Put(c, dot, x - PointSize / 2, y - PointSize / 2);

            // mas malaking hindi nakikitang bilog para madaling pindutin, may tooltip
            var hit = new Ellipse
            {
                Width = HitSize, Height = HitSize, Fill = Brushes.Transparent,
                ToolTip = $"{p.Label}  {metricLabel}: {Fmt(v.Value, digits)}   Cantilever: {p.Record.Cantilever}" +
                          (state == LimitState.Above ? "   (above UCL)" : state == LimitState.Below ? "   (below LCL)" : "") +
                          (p.IsOverride ? "   (Set by user)" : "")
            };
            if (onPickDay != null)
            {
                var day = p.ShiftDay;
                hit.Cursor = Cursors.Hand;
                hit.MouseLeftButtonUp += (_, _) => onPickDay(day);
            }
            Put(c, hit, x - HitSize / 2, y - HitSize / 2);
        }

        if (points.Count == 0)
            Put(c, Label("No data", 13, AxisBrush), plotLeft + 20, (plotTop + plotBottom) / 2);

        // legend sa ilalim
        var legend = new WrapPanel { Margin = new Thickness(8, 4, 8, 6) };
        void LegendItem(Brush brush, string text, bool ring = false)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0) };
            item.Children.Add(new Ellipse
            {
                Width = 10, Height = 10, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Fill = ring ? Brushes.Transparent : brush, Stroke = ring ? brush : null, StrokeThickness = ring ? 2 : 0
            });
            item.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = AxisBrush });
            legend.Children.Add(item);
        }
        LegendItem(Blue, "Point");
        LegendItem(Red, "Out of limit");
        LegendItem(Orange, "Set by user", true);
        LegendItem(MarkBrush, "Cantilever change");

        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(c);
        panel.Children.Add(legend);
        return new Border
        {
            Child = panel, Background = Brushes.White, BorderBrush = MasterCharts.Hex("#CBD2D8"), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0)
        };
    }

    /// <summary>Isang parameter lang (hal. Mean Offset) na may heading, para sa sarili nitong PNG. Hindi clickable.</summary>
    public static FrameworkElement BuildOne(AppSettings s, IList<TrendPoint> points, IList<TrendChange> changes, int metric, string? heading = null, bool master = false)
    {
        var stack = new StackPanel { Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        if (heading != null)
            stack.Children.Add(new TextBlock { Text = heading, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = InkBrush, Margin = new Thickness(12, 10, 12, 2) });
        var limit = s.LimitFor(TrendMetrics.List[metric].Key, master);                    // MASTER-TREND-LIMIT
        stack.Children.Add(Build(points, metric, limit, changes, null, null));
        return stack;
    }

    /// <summary>Lahat ng 6 chart, isang column (para sa picture / Excel). Hindi clickable.</summary>
    public static FrameworkElement BuildAll(AppSettings s, IList<TrendPoint> points, IList<TrendChange> changes, string? heading = null, bool master = false)
    {
        var stack = new StackPanel { Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        if (heading != null)
            stack.Children.Add(new TextBlock { Text = heading, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = InkBrush, Margin = new Thickness(12, 10, 12, 2) });
        for (int m = 0; m < TrendMetrics.List.Count; m++)
        {
            var limit = s.LimitFor(TrendMetrics.List[m].Key, master);                     // MASTER-TREND-LIMIT
            stack.Children.Add(Build(points, m, limit, changes, null, null));
        }
        return stack;
    }
}
