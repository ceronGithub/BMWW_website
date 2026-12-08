using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Slider_lapping;

/// <summary>
/// BK585, AA436: native na Correl chart (Master / Calibration) sa halip na larawan. X = Master, Y = Actual; may data points
/// (kulay ayon sa Level: Green / Yellow / Red, may tooltip na barcode), putol na guhit ng Actual = Master, at ang equation / R2.
/// Galing sa readings na nasa table (walang binabasang bagong file). Puti ang text (InkBrush). Walang sinusulat.
/// </summary>
public static class CorrelChart
{
    private const double W = 700, H = 480, PadL = 78, PadR = 30, PadT = 56, PadB = 74;

    private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static Brush Res(string key, string fallback) => Application.Current?.TryFindResource(key) as Brush ?? Hex(fallback);

    private static bool TryNum(string? s, out double v) =>
        double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static TextBlock Text(string t, double size, Brush fg, bool bold = false) =>
        new() { Text = t, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };

    private static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

    /// <summary>Null kung kulang ang data (wala pang 2 point); ang tumatawag ang magbabalik sa larawan.</summary>
    public static FrameworkElement? Build(string title, IEnumerable<(string Barcode, string Actual, string Master, string Level)> readings, string rSquare, string slope, string intercept)
    {
        var pts = new List<(double Actual, double Master, string Level, string Barcode)>();
        foreach (var r in readings)
            if (TryNum(r.Actual, out var a) && TryNum(r.Master, out var m)) pts.Add((a, m, r.Level ?? "", r.Barcode ?? ""));
        if (pts.Count < 2) return null;

        // kapag walang binigay na R2 / slope / intercept: kuwentahin (Actual = slope * Master + intercept)
        if (string.IsNullOrWhiteSpace(rSquare) || string.IsNullOrWhiteSpace(slope) || string.IsNullOrWhiteSpace(intercept))
        {
            int n = pts.Count;
            double sx = pts.Sum(p => p.Master), sy = pts.Sum(p => p.Actual);
            double sxx = pts.Sum(p => p.Master * p.Master), syy = pts.Sum(p => p.Actual * p.Actual), sxy = pts.Sum(p => p.Master * p.Actual);
            double dx = n * sxx - sx * sx, dy = n * syy - sy * sy;
            if (dx > 0)
            {
                double b = (n * sxy - sx * sy) / dx, a0 = (sy - b * sx) / n;
                double r2 = dy > 0 ? Math.Pow(n * sxy - sx * sy, 2) / (dx * dy) : 0;
                if (string.IsNullOrWhiteSpace(slope)) slope = b.ToString("0.####", CultureInfo.InvariantCulture);
                if (string.IsNullOrWhiteSpace(intercept)) intercept = a0.ToString("0.####", CultureInfo.InvariantCulture);
                if (string.IsNullOrWhiteSpace(rSquare)) rSquare = r2.ToString("0.####", CultureInfo.InvariantCulture);
            }
        }

        var ink = Res("InkBrush", "#E6EDF3");
        var muted = Res("MutedBrush", "#8B98A8");
        var rule = Res("RuleBrush", "#243040");
        var ok = Res("OkBrush", "#2EA043");
        var bad = Res("BadBrush", "#E5484D");
        var warn = Res("WarnBrush", "#F59E0B");
        var accent = Res("AccentBrush", "#3B82F6");

        double min = Math.Min(pts.Min(p => p.Actual), pts.Min(p => p.Master));
        double max = Math.Max(pts.Max(p => p.Actual), pts.Max(p => p.Master));
        double pad = Math.Max((max - min) * 0.06, 0.0001);
        min -= pad; max += pad;

        double pw = W - PadL - PadR, ph = H - PadT - PadB;
        double X(double v) => PadL + (v - min) / (max - min) * pw;       // X = Master
        double Y(double v) => PadT + ph - (v - min) / (max - min) * ph;  // Y = Actual

        var c = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, SnapsToDevicePixels = true };
        Put(c, Text(title, 16, ink, true), PadL, 12);
        Put(c, Text("Master", 13, muted), PadL + pw / 2 - 20, H - 26);
        var yl = Text("Actual", 13, muted);
        yl.LayoutTransform = new RotateTransform(-90);
        Put(c, yl, 12, PadT + ph / 2 - 24);

        const int ticks = 5;
        for (int i = 0; i <= ticks; i++)
        {
            double v = min + (max - min) * i / ticks;
            string s = v.ToString("0.##", CultureInfo.InvariantCulture);
            c.Children.Add(new Line { X1 = PadL, X2 = PadL + pw, Y1 = Y(v), Y2 = Y(v), Stroke = rule, StrokeThickness = 1, IsHitTestVisible = false });
            var ty = Text(s, 11, muted); Put(c, ty, PadL - 8 - s.Length * 6.5, Y(v) - 8);
            var tx = Text(s, 11, muted); Put(c, tx, X(v) - s.Length * 3, PadT + ph + 8);
        }
        c.Children.Add(new Rectangle { Width = pw, Height = ph, Stroke = rule, StrokeThickness = 1, Fill = Brushes.Transparent, IsHitTestVisible = false, Margin = new Thickness(PadL, PadT, 0, 0) });

        // Actual = Master (putol na guhit)
        c.Children.Add(new Line
        {
            X1 = X(min), Y1 = Y(min), X2 = X(max), Y2 = Y(max), Stroke = muted, StrokeThickness = 1.4,
            StrokeDashArray = new DoubleCollection { 5, 3 }, IsHitTestVisible = false,
        });

        foreach (var p in pts)
        {
            var key = p.Level.Trim().ToLowerInvariant();
            Brush fill = key.StartsWith("red") ? bad : key.StartsWith("yellow") ? warn : key.StartsWith("green") ? ok : accent;
            var dot = new Ellipse { Width = 10, Height = 10, Fill = fill, Stroke = Brushes.White, StrokeThickness = 0.8 };
            dot.ToolTip = $"{p.Barcode}\nMaster {p.Master:0.####}\nActual {p.Actual:0.####}\n{p.Level}";
            Put(c, dot, X(p.Master) - 5, Y(p.Actual) - 5);
        }

        string eq = $"R² = {(string.IsNullOrWhiteSpace(rSquare) ? "-" : rSquare)}    Slope = {(string.IsNullOrWhiteSpace(slope) ? "-" : slope)}    Intercept = {(string.IsNullOrWhiteSpace(intercept) ? "-" : intercept)}";
        Put(c, Text(eq, 12, ink), PadL, PadT - 24);

        return new Viewbox { Stretch = Stretch.Uniform, Child = c };
    }
}
