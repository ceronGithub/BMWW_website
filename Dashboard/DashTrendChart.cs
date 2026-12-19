using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// S4-11: native chart ng Dashboard > Trend at Master trend (kapareho ng BMWW > Trend).
/// Bawat parameter = isang card (rounded 12) na buong lapad, nakasalansan pababa: header (icon + pamagat, pula kapag may out of limit),
/// Zoom [-] 100% [+] [100%] na pill buttons, chart (asul na linya, pulang UCL / LCL, berdeng CL, lilang Cantilever change, pulang point kapag labas),
/// at legend sa ibaba. Gumuguhit ang linya mula kaliwa pakanan (replay kada 60 segundo habang bukas ang page). Ctrl + gulong = zoom.
/// Binabasa ang DashTrendSeries (xlsx sa Server path); walang sinusulat.
/// </summary>
public static class DashTrendChart
{
    private const double ChartHeight = 320, MinWidth = 700, PointGap = 38;
    private const double PadTop = 44, PadRight = 78, PadBottom = 76, PadLeft = 74;
    private const int TickCount = 5;
    private const double PadRatio = 0.12;
    private const double PointSize = 9, OutSize = 12, OverrideSize = 18, HitSize = 24;
    private const int MaxLabelChars = 18;
    private const double ZoomMin = 0.5, ZoomMax = 3, ZoomStep = 0.25;

    private static readonly string[] MetricLabels = { "Mean Offset", "Stdev", "CV", "Slope", "Intercept", "R2" };
    private static readonly int[] Digits = { 4, 4, 4, 4, 4, 5 };

    private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    // mga brush ng theme (dark console); may fallback kung wala
    private static Brush Res(string key, string fallback) => Application.Current?.TryFindResource(key) as Brush ?? Hex(fallback);

    private static Brush Ink => Res("InkBrush", "#E6EDF3");
    private static Brush Muted => Res("MutedBrush", "#8B98A8");
    private static Brush Rule => Res("RuleBrush", "#243040");
    private static Brush CardBg => Res("SubtleBrush", "#101720");
    private static Brush CardEdge => Res("CardEdgeBrush", "#1F2A37");
    private static Brush Bad => Res("BadBrush", "#E5484D");
    private static Brush Ok => Res("OkBrush", "#2EA043");
    private static Brush Accent => Res("AccentBrush", "#3B82F6");
    private static readonly Brush Purple = Hex("#A78BFA");
    private static readonly Brush Orange = Hex("#F59E0B");
    private static readonly Brush Cyan = Hex("#22D3EE");

    private static string Fmt(double v, int digits) => v.ToString("0." + new string('#', digits), CultureInfo.InvariantCulture);
    private static string Short(string text) => text.Length <= MaxLabelChars ? text : text.Substring(0, MaxLabelChars - 1) + "…";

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

    private static bool IsOut(double? v, DashTrendLimit limit) =>
        v.HasValue && ((limit.Ucl.HasValue && v.Value > limit.Ucl.Value) || (limit.Lcl.HasValue && v.Value < limit.Lcl.Value));

    /// <summary>Isang column ng 6 na card (isang parameter bawat isa), may caption sa itaas.</summary>
    /// <param name="titlePrefix">hal. "SENDER1  -  " (blangko = pangalan lang ng parameter)</param>
    public static FrameworkElement BuildAll(DashTrendSeries series, string caption, string titlePrefix)
    {
        var stack = new StackPanel();
        if (caption.Length > 0)
            stack.Children.Add(new TextBlock { Text = caption, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        for (int m = 0; m < MetricLabels.Length; m++)
            stack.Children.Add(BuildCard(series, m, titlePrefix + MetricLabels[m]));
        return stack;
    }

    public static FrameworkElement BuildCard(DashTrendSeries series, int metric, string titleText)
    {
        var points = series.Points;
        var limit = series.Limits[metric];
        int outCount = points.Count(p => IsOut(p.Values[metric], limit));

        // ---- header: icon + pamagat ----
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M2,15 L7,9 L11,12 L18,3"), Stroke = Accent, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 20, Height = 18, Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var title = new TextBlock
        {
            Text = titleText + (outCount > 0 ? $"  (out of limit: {outCount})" : ""), FontSize = 16, FontWeight = FontWeights.SemiBold,
            Foreground = outCount > 0 ? Bad : Ink, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(icon);
        header.Children.Add(title);

        // ---- chart ----
        var canvas = BuildCanvas(points, metric, limit, titleText);
        var sv = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = canvas,
            Margin = new Thickness(0, 4, 0, 0)
        };

        // ---- zoom: [-] 100% [+] [100%] ----
        double zoom = 1;
        double fitMin = MinWidth;                       // ang chart ay umaabot sa buong lapad ng card; kapag mas marami ang point, scroll gaya ng dati
        DateTime shownAt = DateTime.MinValue;
        void Hook(Canvas c) => c.Loaded += (_, _) => c.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (shownAt != DateTime.MinValue && (DateTime.UtcNow - shownAt).TotalSeconds > 3) return;      // resize ng window: walang replay
            if (shownAt == DateTime.MinValue) shownAt = DateTime.UtcNow;
            sv.ScrollToRightEnd();
            sv.UpdateLayout();
            DashChartAnimator.Reveal(c);
        }), DispatcherPriority.Loaded);
        void Fit()
        {
            double view = sv.ViewportWidth;
            if (double.IsNaN(view) || view <= 0) return;
            double target = Math.Max(MinWidth, Math.Floor(view / zoom) - 2);
            if (Math.Abs(WidthFor(points.Count, target) - WidthFor(points.Count, fitMin)) < 1) { fitMin = target; return; }
            fitMin = target;
            var old = canvas;
            canvas = BuildCanvas(points, metric, limit, titleText, target);
            canvas.LayoutTransform = old.LayoutTransform;
            Hook(canvas);
            sv.Content = canvas;
        }
        var zoomText = new TextBlock { Text = "100%", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink, MinWidth = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        void SetZoom(double z)
        {
            zoom = Math.Clamp(Math.Round(z / ZoomStep) * ZoomStep, ZoomMin, ZoomMax);
            canvas.LayoutTransform = new ScaleTransform(zoom, zoom);
            zoomText.Text = Math.Round(zoom * 100).ToString(CultureInfo.InvariantCulture) + "%";
            Fit();
        }
        var zoomBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(29, 8, 0, 0) };
        zoomBar.Children.Add(Pill("−", () => SetZoom(zoom - ZoomStep), "Zoom out"));
        zoomBar.Children.Add(zoomText);
        zoomBar.Children.Add(Pill("+", () => SetZoom(zoom + ZoomStep), "Zoom in"));
        zoomBar.Children.Add(Pill("100%", () => SetZoom(1), "Back to 100%"));

        sv.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                SetZoom(zoom + (e.Delta > 0 ? ZoomStep : -ZoomStep));
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Shift)
            {
                sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
            else if (!e.Handled && sv.Parent is UIElement parent)
            {
                // ang gulong ay para sa buong page (hindi kinakain ng chart na pahalang lang ang scroll)
                e.Handled = true;
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = sv });
            }
        };

        // pagbukas: nakatutok sa pinakabagong data, tapos gumuguhit ang chart
        Hook(canvas);
        sv.SizeChanged += (_, _) => Fit();

        // ---- legend ----
        var legend = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void LegendItem(Brush brush, string text, bool ring = false, bool dash = false)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0) };
            if (dash)
                item.Children.Add(new Line { X1 = 0, Y1 = 5, X2 = 14, Y2 = 5, Stroke = brush, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 2 }, Width = 14, Height = 10, Margin = new Thickness(0, 0, 6, 0) });
            else
                item.Children.Add(new Ellipse
                {
                    Width = 10, Height = 10, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                    Fill = ring ? Brushes.Transparent : brush, Stroke = ring ? brush : null, StrokeThickness = ring ? 2 : 0
                });
            item.Children.Add(new TextBlock { Text = text, FontSize = 11, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(item);
        }
        LegendItem(Accent, "Point");
        LegendItem(Bad, "Out of limit");
        LegendItem(Orange, "Set by user", ring: true);
        LegendItem(Purple, "Cantilever change", dash: true);

        var body = new StackPanel();
        body.Children.Add(header);
        body.Children.Add(zoomBar);
        body.Children.Add(sv);
        body.Children.Add(legend);

        return new Border
        {
            Child = body, Background = CardBg, BorderBrush = CardEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 14, 16, 12), Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private static Border Pill(string text, Action onClick, string tip)
    {
        var accentSoft = Res("AccentSoftBrush", "#14284A");
        var hover = Res("HoverRowBrush", "#182230");
        var b = new Border
        {
            Child = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(0, 0, 4, 0), MinWidth = 34,
            Background = accentSoft, BorderBrush = CardEdge, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, ToolTip = tip
        };
        b.MouseEnter += (_, _) => b.Background = hover;
        b.MouseLeave += (_, _) => b.Background = accentSoft;
        b.MouseLeftButtonUp += (_, e) => { onClick(); e.Handled = true; };
        return b;
    }

    private static double WidthFor(int pointCount, double minWidth) => Math.Max(minWidth, PadLeft + PadRight + pointCount * PointGap);

    private static Canvas BuildCanvas(IList<DashTrendPoint> points, int metric, DashTrendLimit limit, string titleText, double minWidth = MinWidth)
    {
        int digits = Digits[metric];
        double width = WidthFor(points.Count, minWidth);
        var c = new Canvas { Width = width, Height = ChartHeight, Background = Brushes.Transparent, Tag = DashChartAnimator.ChartTag };

        double plotLeft = PadLeft, plotRight = width - PadRight, plotTop = PadTop, plotBottom = ChartHeight - PadBottom;
        var ink = Ink; var muted = Muted; var rule = Rule; var bad = Bad; var ok = Ok; var accent = Accent;

        // saklaw ng Y: mga value at mga limit (S4-08: ang outlier ay hindi humihila sa axis kapag may UCL at LCL)
        var all = points.Where(p => p.Values[metric].HasValue).Select(p => p.Values[metric]!.Value).ToList();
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
            Put(c, Label($"{clipped} point(s) beyond the axis (drawn at the edge; hover for the real value)", 11, muted), plotLeft, 10);

        double SY(double v) => plotBottom - (Math.Clamp(v, yMin, yMax) - yMin) / (yMax - yMin) * (plotBottom - plotTop);
        double SX(int i) => points.Count <= 1 ? (plotLeft + plotRight) / 2 : plotLeft + PointGap / 2 + i * PointGap;

        // grid at Y axis: kapag may UCL / CL / LCL ang mga iyon ang tick; kung wala, 5 na regular
        var ticks = new List<(double V, Brush Brush)>();
        if (limit.Ucl.HasValue || limit.Cl.HasValue || limit.Lcl.HasValue)
        {
            if (limit.Ucl.HasValue) ticks.Add((limit.Ucl.Value, bad));
            if (limit.Cl.HasValue) ticks.Add((limit.Cl.Value, ok));
            if (limit.Lcl.HasValue) ticks.Add((limit.Lcl.Value, bad));
        }
        else
            for (int i = 0; i <= TickCount; i++) ticks.Add((yMin + (yMax - yMin) * i / TickCount, muted));
        foreach (var (v, brush) in ticks)
        {
            double y = SY(v);
            AddLine(c, plotLeft, y, plotRight, y, rule);
            var t = Label(Fmt(v, digits), 11, brush, !ReferenceEquals(brush, muted));
            Put(c, t, plotLeft - 8 - t.DesiredSize.Width, y - t.DesiredSize.Height / 2);
        }
        AddLine(c, plotLeft, plotTop, plotLeft, plotBottom, muted);
        AddLine(c, plotLeft, plotBottom, plotRight, plotBottom, muted);

        // UCL / CL / LCL (putol-putol) + label sa kanan
        void LimitLine(double? value, string name, Brush brush)
        {
            if (!value.HasValue) return;
            double y = SY(value.Value);
            AddLine(c, plotLeft, y, plotRight, y, brush, 1.6, true);
            var t = Label($"{name} {Fmt(value.Value, digits)}", 11, brush, true);
            Put(c, t, plotRight + 6, y - t.DesiredSize.Height / 2);
        }
        LimitLine(limit.Ucl, "UCL", bad);
        LimitLine(limit.Cl, "CL", ok);
        LimitLine(limit.Lcl, "LCL", bad);

        // marker ng pagpalit ng cantilever (lilang putol-putol na patayong linya na may label)
        for (int i = 1; i < points.Count; i++)
        {
            string from = points[i - 1].Cantilever, to = points[i].Cantilever;
            if (from == to) continue;
            double x = (SX(i - 1) + SX(i)) / 2;
            AddLine(c, x, plotTop, x, plotBottom, Purple, 1.4, true);
            var t = Label(Short(to), 10, Purple, true);
            t.ToolTip = $"Cantilever changed: {from} → {to} ({points[i].Label})";
            Put(c, t, x + 3, plotTop - 14);
        }

        // All recipes (combined): patayong linya (cyan) sa bawat pagpalit ng recipe, may pangalan ng bagong recipe; hindi lumalabas kung isang recipe lang ang chart
        for (int i = 1; i < points.Count; i++)
        {
            string fromRecipe = points[i - 1].Recipe, toRecipe = points[i].Recipe;
            if (fromRecipe == toRecipe) continue;
            double rx = (SX(i - 1) + SX(i)) / 2;
            AddLine(c, rx, plotTop - 18, rx, plotBottom, Cyan, 1.8, true);
            var rt = Label(Short(toRecipe), 10, Cyan, true);
            rt.ToolTip = $"Recipe changed: {fromRecipe} → {toRecipe} ({points[i].Label})";
            Put(c, rt, rx + 3, plotTop - 30);
        }

        // label ng petsa (nakatagilid): petsa + Day / Night
        for (int i = 0; i < points.Count; i++)
        {
            var t = Label(points[i].Label, 11, muted);
            t.RenderTransformOrigin = new Point(1, 0);
            t.RenderTransform = new RotateTransform(-40);
            Put(c, t, SX(i) - t.DesiredSize.Width + 4, plotBottom + 8);
            AddLine(c, SX(i), plotBottom, SX(i), plotBottom + 4, muted);
        }

        // linya na nag-uugnay sa mga point (2 px, round join)
        var seg = new PointCollection();
        void Flush()
        {
            if (seg.Count > 1)
                c.Children.Add(new Polyline { Points = seg, Stroke = accent, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            seg = new PointCollection();
        }
        for (int i = 0; i < points.Count; i++)
        {
            var v = points[i].Values[metric];
            if (!v.HasValue) { Flush(); continue; }
            seg.Add(new Point(SX(i), SY(v.Value)));
        }
        Flush();

        // mga point (asul na may ring na kulay ng card; pula at mas malaki kapag labas sa limit)
        var cardBg = CardBg;
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var v = p.Values[metric];
            if (!v.HasValue) continue;

            bool out_ = IsOut(v, limit);
            double x = SX(i), y = SY(v.Value);

            if (p.IsSet)
                Put(c, new Ellipse { Width = OverrideSize, Height = OverrideSize, Stroke = Orange, StrokeThickness = 2, IsHitTestVisible = false }, x - OverrideSize / 2, y - OverrideSize / 2);

            double size = out_ ? OutSize : PointSize;
            Put(c, new Ellipse { Width = size, Height = size, Fill = out_ ? bad : accent, Stroke = cardBg, StrokeThickness = 1.5, IsHitTestVisible = false }, x - size / 2, y - size / 2);

            // mas malaking hindi nakikitang bilog para sa tooltip
            Put(c, new Ellipse
            {
                Width = HitSize, Height = HitSize, Fill = Brushes.Transparent,
                ToolTip = $"{p.Label}  {titleText}: {Fmt(v.Value, digits)}   Cantilever: {p.Cantilever}" +
                          (limit.Ucl.HasValue && v.Value > limit.Ucl.Value ? "   (above UCL)" : limit.Lcl.HasValue && v.Value < limit.Lcl.Value ? "   (below LCL)" : "") +
                          (p.IsSet ? "   (Set by user)" : "")
            }, x - HitSize / 2, y - HitSize / 2);
        }

        if (points.Count == 0)
            Put(c, Label("No data", 13, muted), plotLeft + 20, (plotTop + plotBottom) / 2);

        return c;
    }
}

/// <summary>
/// Animation ng native chart ng Dashboard (kapareho ng ChartAnimator ng BMWW): ang Clip ng canvas ay lumalaki mula kaliwa pakanan,
/// kaya gumuguhit ang linya at isa-isang lumalabas ang points. Replay kada 60 segundo habang nakikita ang page. Hindi nire-recompute ang data.
/// Kapag naka-scroll ang chart (Master trend), ang nakikitang bahagi ang iginuguhit.
/// </summary>
public static class DashChartAnimator
{
    public const string ChartTag = "dashchart";
    public const int ReplaySeconds = 60;
    public const double DrawSeconds = 1.6;

    public static void Replay(DependencyObject root)
    {
        foreach (var canvas in FindCharts(root).ToList()) Reveal(canvas);
    }

    private static IEnumerable<Canvas> FindCharts(DependencyObject o)
    {
        if (o is Canvas c && Equals(c.Tag, ChartTag)) { yield return c; yield break; }
        int n = VisualTreeHelper.GetChildrenCount(o);
        for (int i = 0; i < n; i++)
            foreach (var found in FindCharts(VisualTreeHelper.GetChild(o, i)))
                yield return found;
    }

    private static T? FindAncestor<T>(DependencyObject o) where T : DependencyObject
    {
        for (var p = VisualTreeHelper.GetParent(o); p != null; p = VisualTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }

    public static void Reveal(Canvas c, double seconds = DrawSeconds)
    {
        double w = c.Width, h = c.Height;
        if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0) return;

        // nakikitang bahagi: mula sa kaliwang gilid ng viewport (ang nasa kaliwa nito ay nakikita na agad)
        double scale = (c.LayoutTransform as ScaleTransform)?.ScaleX ?? 1;
        if (scale <= 0) scale = 1;
        double startX = 0;
        var sv = FindAncestor<ScrollViewer>(c);
        if (sv != null) startX = Math.Clamp(sv.HorizontalOffset / scale, 0, w);

        var clip = new RectangleGeometry(new Rect(0, 0, startX, h));
        c.Clip = clip;
        var anim = new RectAnimation(new Rect(0, 0, startX, h), new Rect(0, 0, w, h), TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        anim.Completed += (_, _) =>
        {
            clip.BeginAnimation(RectangleGeometry.RectProperty, null);
            if (ReferenceEquals(c.Clip, clip)) c.Clip = null;
        };
        clip.BeginAnimation(RectangleGeometry.RectProperty, anim);

        // pananggalang: kung hindi natapos ang animation (hal. na-rebuild ang page), huwag iwang naka-clip ang chart (blangko)
        var safety = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds + 2) };
        safety.Tick += (_, _) =>
        {
            safety.Stop();
            if (ReferenceEquals(c.Clip, clip)) { clip.BeginAnimation(RectangleGeometry.RectProperty, null); c.Clip = null; }
        };
        safety.Start();
    }

    /// <summary>Replay kada 60 segundo habang nakikita ang page.</summary>
    public static void Attach(FrameworkElement owner)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ReplaySeconds) };
        timer.Tick += (_, _) =>
        {
            try { if (owner.IsLoaded && owner.IsVisible) Replay(owner); }
            catch (Exception ex) { DashLog.Error("Chart animation", ex); }
        };
        owner.Loaded += (_, _) => timer.Start();
        owner.Unloaded += (_, _) => timer.Stop();
    }
}
