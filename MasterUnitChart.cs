using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BMWW;

/// <summary>
/// S4-10b: line chart ng Master Unit. Isang master slider (barcode) kada chart: X = bawat compute (petsa at oras),
/// Y = average reading, may putol-putol na berdeng linya ng STANDARD READING. Asul na linya na may asul na point (ring na puti);
/// ang Canvas ay may Tag ng ChartAnimator kaya gumuguhit ang linya mula kaliwa pakanan at inuulit kada 60 segundo.
/// Ang tooltip ng point = petsa at tunay na value.
/// May band ng UCL / LCL (CL = standard reading, +- MasterUnitMark.Tolerance) at PASS / FAIL kada point (pula = FAIL, nasa labas ng band).
/// </summary>
public static class MasterUnitChart
{
    public const double W = 1000, H = 320;
    private const double PadL = 70, PadR = 30, PadT = 40, PadB = 66;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    public static Canvas Build(string barcode, IList<(DateTime At, double Value)> pts, double? standard, TrendLimit? limit = null)
    {
        var c = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, ClipToBounds = true, Tag = ChartAnimator.ChartTag };
        var ink = B("#1B2229"); var muted = B("#5E6A75"); var grid = B("#E5E9ED");
        var blue = B("#1E6FD9"); var green = B("#2E7D4F"); var red = B("#C0392B");
        double tol = MasterUnitMark.Tolerance;

        Text(c, "Master unit  -  " + barcode, 15, ink, PadL, 8, true);
        if (pts.Count == 0) { Text(c, "No data yet.", 13, muted, PadL, 60, false); return c; }

        // MU-LIMIT: ang UCL / CL / LCL sa Settings ang gamit; ang blangko ay ang dati (CL = standard reading, UCL / LCL = CL +- Tolerance)
        double? cl  = limit?.Cl  ?? standard;
        double? ucl = limit?.Ucl ?? (standard.HasValue ? standard.Value + tol : (double?)null);
        double? lcl = limit?.Lcl ?? (standard.HasValue ? standard.Value - tol : (double?)null);

        var vals = pts.Select(p => p.Value).ToList();
        foreach (var v in new[] { cl, ucl, lcl }) if (v.HasValue) vals.Add(v.Value);
        double lo = vals.Min(), hi = vals.Max();
        double span = hi - lo;
        if (span < 1e-9) { span = Math.Max(Math.Abs(hi) * 0.02, 0.01); lo -= span / 2; hi += span / 2; }
        lo -= span * 0.12; hi += span * 0.12;

        double plotL = PadL, plotR = W - PadR, plotT = PadT, plotB = H - PadB;
        double SY(double v) => plotB - (v - lo) / (hi - lo) * (plotB - plotT);
        double SX(int i) => pts.Count == 1 ? (plotL + plotR) / 2 : plotL + 20 + i * (plotR - plotL - 40) / (pts.Count - 1);

        for (int i = 0; i <= 5; i++)                                   // Y axis: tick at gridline
        {
            double v = lo + (hi - lo) * i / 5, y = SY(v);
            DrawLine(c, plotL, y, plotR, y, grid, 1, null);
            Text(c, v.ToString("0.####", Inv), 11, muted, 6, y - 8, false);
        }
        DrawLine(c, plotL, plotB, plotR, plotB, B("#9AA5AF"), 1, null);

        if (ucl.HasValue && lcl.HasValue)                              // UCL / LCL band (mahinang pula) sa paligid ng CL
        {
            double yu = SY(ucl.Value), yl = SY(lcl.Value);
            var band = new Rectangle { Width = plotR - plotL, Height = Math.Max(1, yl - yu), Fill = B("#14C0392B") };
            Canvas.SetLeft(band, plotL); Canvas.SetTop(band, yu);
            c.Children.Add(band);
        }
        if (ucl.HasValue)
        {
            double yu = SY(ucl.Value);
            DrawLine(c, plotL, yu, plotR, yu, red, 1.2, new DoubleCollection { 2, 3 });
            Text(c, "UCL " + ucl.Value.ToString("0.####", Inv), 11, red, plotR - 150, yu - 18, true);
        }
        if (lcl.HasValue)
        {
            double yl = SY(lcl.Value);
            DrawLine(c, plotL, yl, plotR, yl, red, 1.2, new DoubleCollection { 2, 3 });
            Text(c, "LCL " + lcl.Value.ToString("0.####", Inv), 11, red, plotR - 150, yl + 2, true);
        }

        if (cl.HasValue)                                               // CL (STANDARD READING kapag walang CL sa Settings)
        {
            double y = SY(cl.Value);
            DrawLine(c, plotL, y, plotR, y, green, 1.6, new DoubleCollection { 5, 4 });
            Text(c, (limit?.Cl.HasValue == true ? "CL " : "CL / STANDARD ") + cl.Value.ToString("0.####", Inv), 11, green, plotR - 190, y - 18, true);
        }

        int step = Math.Max(1, (int)Math.Ceiling(pts.Count / 12.0));   // X axis: petsa, nakatagilid
        for (int i = 0; i < pts.Count; i += step)
        {
            var t = Text(c, pts[i].At.ToString("MM-dd HH:mm", Inv), 10.5, muted, SX(i) - 6, plotB + 8, false);
            t.RenderTransformOrigin = new Point(0, 0);
            t.RenderTransform = new RotateTransform(35);
        }

        var line = new Polyline { Stroke = blue, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < pts.Count; i++) line.Points.Add(new Point(SX(i), SY(pts[i].Value)));
        if (pts.Count > 1) c.Children.Add(line);

        for (int i = 0; i < pts.Count; i++)                            // data points
        {
            double r = i == pts.Count - 1 ? 6 : 4.5;
            bool? pass = (ucl.HasValue || lcl.HasValue)
                ? (!ucl.HasValue || pts[i].Value <= ucl.Value + 1e-9) && (!lcl.HasValue || pts[i].Value >= lcl.Value - 1e-9)
                : null;
            var dot = new Ellipse
            {
                Width = r * 2, Height = r * 2, Fill = pass == false ? red : blue, Stroke = Brushes.White, StrokeThickness = 2,
                ToolTip = pts[i].At.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) + "\nAverage: " + pts[i].Value.ToString("0.######", Inv)
                    + (pass.HasValue ? "\n" + (pass.Value ? "PASS" : "FAIL") : ""),
            };
            Canvas.SetLeft(dot, SX(i) - r); Canvas.SetTop(dot, SY(pts[i].Value) - r);
            c.Children.Add(dot);
        }
        return c;
    }

    private static TextBlock Text(Canvas c, string s, double size, Brush fg, double x, double y, bool bold)
    {
        var t = new TextBlock { Text = s, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
        c.Children.Add(t);
        return t;
    }

    private static void DrawLine(Canvas c, double x1, double y1, double x2, double y2, Brush stroke, double th, DoubleCollection? dash)
    {
        var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = th };
        if (dash != null) l.StrokeDashArray = dash;
        c.Children.Add(l);
    }
}
