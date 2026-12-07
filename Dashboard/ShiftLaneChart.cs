using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;

namespace Dashboard;

/// <summary>
/// Per shift &amp; groups: chart ng buong shift kapag marami nang wafer at machine (layout 7).
/// Taas: OVERVIEW na normalized (0 = CL, +1 = UCL, -1 = LCL ng SARILING wafer), kulay kada machine; pula = labas sa limit.
/// Ilalim: isang LANE kada group (wafer + machine) na may sariling UCL / CL / LCL. Iisa ang pagkakasunod ng oras ng overview at lanes.
/// Previous (mas naunang row ng wafer, galing sa ibang shift / machine) = guwang na bilog; latest = buo. Code lang, view lang; walang sinusulat sa server.
/// Ang dating iisang chart ng shift ay nasa LotShiftView.BuildBody pa rin (const LaneChart = false para ibalik).
/// </summary>
public static class ShiftLaneChart
{
    /// <summary>Isang group ng shift: wafer, machine, limit ng wafer, at ang mga row (latest + previous).</summary>
    public sealed record Lane(string Wafer, string Machine, WaferLimit Limit, List<LotRowVm> Rows);

    private static readonly string[] Palette = { "#3B82F6", "#2EA043", "#D29922", "#A78BFA", "#22D3EE", "#F472B6" };
    private const double LeftW = 96, LaneH = 52, OverviewH = 130;

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Brush Hex(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.####", CultureInfo.InvariantCulture) : "-";

    public static FrameworkElement? Build(IEnumerable<Lane> lanes)
    {
        var list = lanes
            .Select(l => l with { Rows = l.Rows.Where(r => r.AverageValue.HasValue).OrderBy(r => r.StartTime).ToList() })
            .Where(l => l.Rows.Count > 0)
            .ToList();
        if (list.Count == 0) return null;

        // sumusunod ang lapad sa lalagyan, kapareho ng dating chart; iginuguhit ulit kapag nagbago ang lapad
        double lastWidth = 640;
        var host = new Border { Margin = new Thickness(2, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch, Child = Draw(list, lastWidth) };
        host.Loaded += (_, _) => DashChartAnimator.Replay(host);        // draw animation sa unang labas ng chart (kapareho ng Trend)
        host.SizeChanged += (_, e) =>
        {
            double w = Math.Max(420, Math.Min(1400, e.NewSize.Width));
            if (Math.Abs(w - lastWidth) < 8) return;
            lastWidth = w;
            host.Child = Draw(list, w);
        };
        return host;
    }

    /// <summary>z = 0 sa CL, +1 sa UCL, -1 sa LCL ng sariling wafer. False kung kulang ang limit (hindi maisasama sa overview).</summary>
    private static bool Normalize(WaferLimit lim, double v, out double z)
    {
        z = 0;
        double center, up, down;
        if (lim.Ucl.HasValue && lim.Lcl.HasValue)
        {
            center = lim.Cl ?? (lim.Ucl.Value + lim.Lcl.Value) / 2;
            up = lim.Ucl.Value - center;
            down = center - lim.Lcl.Value;
        }
        else if (lim.Cl.HasValue && lim.Ucl.HasValue) { center = lim.Cl.Value; up = down = lim.Ucl.Value - center; }
        else if (lim.Cl.HasValue && lim.Lcl.HasValue) { center = lim.Cl.Value; up = down = center - lim.Lcl.Value; }
        else return false;
        if (up <= 0 || down <= 0) return false;
        z = v >= center ? (v - center) / up : (v - center) / down;
        return true;
    }

    private static void Text(Canvas c, string t, double x, double y, Brush brush, double size = 11, FontWeight? weight = null)
    {
        var tb = new TextBlock { Text = t, FontSize = size, Foreground = brush, FontWeight = weight ?? FontWeights.Normal };
        Canvas.SetLeft(tb, x); Canvas.SetTop(tb, y);
        c.Children.Add(tb);
    }

    private static void Line(Canvas c, double x1, double y1, double x2, double y2, Brush brush, double thickness = 1, bool dashed = false)
    {
        var l = new Shapes.Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = thickness };
        if (dashed) l.StrokeDashArray = new DoubleCollection { 5, 3 };
        c.Children.Add(l);
    }

    private static void Dot(Canvas c, LotRowVm r, double x, double y, Brush color, bool outside)
    {
        double d = outside ? 10 : 7;
        var e = new Shapes.Ellipse
        {
            Width = d, Height = d, StrokeThickness = r.IsPrevious ? 1.5 : 1,
            ToolTip = $"{r.Wafer}  |  {r.Machine}  |  {r.RowbarNo}{r.Block}  |  {r.Start}"
                      + (r.IsPrevious ? "\nPREVIOUS: " + r.PrevFrom : "")
                      + $"\nAverage {r.AverageValue!.Value.ToString("0.0000", CultureInfo.InvariantCulture)}"
                      + (outside ? "\nOUT OF LIMIT" : ""),
        };
        if (r.IsPrevious) { e.Fill = Res("PlateBrush"); e.Stroke = outside ? Res("BadBrush") : color; e.Opacity = 0.85; }
        else { e.Fill = outside ? Res("BadBrush") : color; e.Stroke = Res("PlateBrush"); }
        Canvas.SetLeft(e, x - d / 2); Canvas.SetTop(e, y - d / 2);
        c.Children.Add(e);
    }

    private static FrameworkElement Draw(List<Lane> lanes, double W)
    {
        // R = lapad ng kanang margin: sumusunod sa pinakamahabang "UCL 9.6123" na label
        int longest = lanes.SelectMany(l => new[] { l.Limit.Ucl, l.Limit.Cl, l.Limit.Lcl })
            .Where(v => v.HasValue).Select(v => ("UCL " + Num(v)).Length).DefaultIfEmpty(0).Max();
        double R = Math.Max(62, longest * 7.0 + 14);
        double plotL = LeftW, plotR = W - R;

        var times = lanes.SelectMany(l => l.Rows).Select(r => r.StartTime).Distinct().OrderBy(t => t).ToList();
        var slot = new Dictionary<DateTime, int>();
        for (int i = 0; i < times.Count; i++) slot[times[i]] = i;
        // isang pagkakasunod ng oras para sa lahat ng group (hindi pantay sa totoong oras, para hindi madikit ang latest kapag napakaluma ng previous)
        double X(DateTime t) => times.Count == 1 ? (plotL + plotR) / 2 : plotL + (plotR - plotL) * slot[t] / (times.Count - 1);

        var machines = lanes.Select(l => l.Machine).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Brush MachineBrush(string m) => Hex(Palette[Math.Max(0, machines.FindIndex(x => x.Equals(m, StringComparison.OrdinalIgnoreCase))) % Palette.Length]);

        var root = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };

        // ---------- OVERVIEW (normalized) ----------
        var ov = new Canvas { Width = W, Height = OverviewH, Tag = DashChartAnimator.ChartTag };
        ov.Children.Add(new Shapes.Rectangle { Width = W, Height = OverviewH, Fill = Res("PlateBrush"), RadiusX = 6, RadiusY = 6 });
        double OY(double z) => 16 + (OverviewH - 26) * (2 - Math.Max(-1.95, Math.Min(1.95, z))) / 4;
        var band = new Shapes.Rectangle { Width = plotR - plotL, Height = OY(-1) - OY(1), Fill = Res("OkSoftBrush") };
        Canvas.SetLeft(band, plotL); Canvas.SetTop(band, OY(1));
        ov.Children.Add(band);
        Text(ov, "OVERVIEW  (0 = CL, +1 = UCL, -1 = LCL of its own wafer)", 8, 0, Res("MutedBrush"), 10);
        foreach (var (z, name, key) in new[] { (1.0, "UCL", "BadBrush"), (0.0, "CL", "OkBrush"), (-1.0, "LCL", "BadBrush") })
        {
            Line(ov, plotL, OY(z), plotR, OY(z), Res(key), 1.2, true);
            Text(ov, name, plotR + 4, OY(z) - 8, Res(key), 10);
        }
        int plotted = 0;
        foreach (var lane in lanes)
        {
            var brush = MachineBrush(lane.Machine);
            foreach (var r in lane.Rows)
                if (Normalize(lane.Limit, r.AverageValue!.Value, out var z))
                {
                    Dot(ov, r, X(r.StartTime), OY(z), brush, lane.Limit.IsOut(r.AverageValue!.Value));
                    plotted++;
                }
        }
        if (plotted == 0) Text(ov, "Set the limits (UCL / CL / LCL) of the wafers below to see the overview.", plotL + 10, OverviewH / 2 - 8, Res("MutedBrush"));
        root.Children.Add(ov);

        // ---------- legend ----------
        var legend = new WrapPanel { Margin = new Thickness(6, 4, 0, 6) };
        foreach (var m in machines)
        {
            legend.Children.Add(new Shapes.Ellipse { Width = 8, Height = 8, Fill = MachineBrush(m), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(new TextBlock { Text = m, Foreground = Res("MutedBrush"), FontSize = 11, Margin = new Thickness(0, 0, 14, 0) });
        }
        legend.Children.Add(new TextBlock { Text = "\u25CB previous   \u25CF latest   ", Foreground = Res("MutedBrush"), FontSize = 11 });
        legend.Children.Add(new TextBlock { Text = "\u25CF out of limit", Foreground = Res("BadBrush"), FontSize = 11 });
        root.Children.Add(legend);

        // ---------- LANES (isa kada wafer + machine, sariling limits) ----------
        var lc = new Canvas { Width = W, Height = lanes.Count * LaneH + 18, Tag = DashChartAnimator.ChartTag };
        lc.Children.Add(new Shapes.Rectangle { Width = W, Height = lc.Height, Fill = Res("PlateBrush"), RadiusX = 6, RadiusY = 6 });
        bool dividerLabelled = false;
        for (int i = 0; i < lanes.Count; i++)
        {
            var lane = lanes[i];
            double top = i * LaneH;
            var vals = lane.Rows.Select(r => r.AverageValue!.Value).ToList();
            var all = new List<double>(vals);
            foreach (var v in new[] { lane.Limit.Ucl, lane.Limit.Cl, lane.Limit.Lcl }) if (v.HasValue) all.Add(v.Value);
            double min = all.Min(), max = all.Max();
            if (max - min < 1e-9) { min -= 0.5; max += 0.5; }
            double pad = (max - min) * 0.1;
            min -= pad; max += pad;
            double Y(double v) => top + 5 + (LaneH - 10) * (max - v) / (max - min);

            if (i > 0) Line(lc, 0, top, W, top, Res("CardEdgeBrush"));
            int outN = lane.Rows.Count(r => lane.Limit.IsOut(r.AverageValue!.Value));
            Text(lc, lane.Wafer, 8, top + 4, Res("InkBrush"), 12, FontWeights.SemiBold);
            Text(lc, lane.Machine, 8, top + 20, Res("MutedBrush"), 11);
            if (outN > 0) Text(lc, outN + " OUT", 8, top + 35, Res("BadBrush"), 11, FontWeights.SemiBold);

            void Limit(double? v, string name, string key)
            {
                if (!v.HasValue) return;
                Line(lc, plotL, Y(v.Value), plotR, Y(v.Value), Res(key), 1.2, true);
                Text(lc, name + " " + Num(v), plotR + 4, Y(v.Value) - 8, Res(key), 10);
            }
            Limit(lane.Limit.Ucl, "UCL", "BadBrush");
            Limit(lane.Limit.Cl, "CL", "OkBrush");
            Limit(lane.Limit.Lcl, "LCL", "BadBrush");

            // hati ng previous at latest ng group na ito
            int prevCount = lane.Rows.TakeWhile(r => r.IsPrevious).Count();
            if (prevCount > 0 && prevCount < lane.Rows.Count)
            {
                double sx = (X(lane.Rows[prevCount - 1].StartTime) + X(lane.Rows[prevCount].StartTime)) / 2;
                Line(lc, sx, top + 2, sx, top + LaneH - 2, Res("MutedBrush"), 1, true);
                if (!dividerLabelled)
                {
                    dividerLabelled = true;
                    Text(lc, "previous", sx - 52, top + 2, Res("AccentBrush"), 10);
                    Text(lc, "latest", sx + 4, top + 2, Res("MutedBrush"), 10);
                }
            }

            var line = new Shapes.Polyline { Stroke = Res("BarMutedBrush"), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
            foreach (var r in lane.Rows) line.Points.Add(new Point(X(r.StartTime), Y(r.AverageValue!.Value)));
            lc.Children.Add(line);

            var brush = MachineBrush(lane.Machine);
            foreach (var r in lane.Rows)
                Dot(lc, r, X(r.StartTime), Y(r.AverageValue!.Value), brush, lane.Limit.IsOut(r.AverageValue!.Value));
        }
        double axisY = lanes.Count * LaneH + 2;
        Text(lc, times[0].ToString("MM-dd HH:mm", CultureInfo.InvariantCulture), plotL, axisY, Res("MutedBrush"), 10);
        Text(lc, times[^1].ToString("MM-dd HH:mm", CultureInfo.InvariantCulture), Math.Max(plotL, plotR - 78), axisY, Res("MutedBrush"), 10);
        root.Children.Add(lc);
        return root;
    }
}
