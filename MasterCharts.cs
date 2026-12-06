using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Slider_lapping;

public class ChartSeries
{
    public string Name { get; set; } = "";
    public Brush Color { get; set; } = Brushes.SteelBlue;
    public List<double?> Values { get; set; } = new();
    public bool Dashed { get; set; }
    public double Thickness { get; set; } = 2;
}

/// <summary>
/// Mga chart ng Master (native WPF, walang library): scatter (Master Correl) at line chart (Repeatability, Compare).
/// Kapareho ng chart-draw.js: pamagat, 5 tick, 15% padding, kulay ayon sa green / yellow / red.
/// </summary>
public static class MasterCharts
{
    public const double Width = 700;
    public const double Height = 380;
    private const double PadTop = 44, PadRight = 24, PadBottom = 78, PadLeft = 70;
    private const int TickCount = 5;
    private const double PadRatio = 0.15;
    private const double HighlightScale = 2.4;
    private const int LegendMax = 12;

    public static readonly Brush Green = Hex("#16A34A");
    public static readonly Brush Yellow = Hex("#EAB308");
    public static readonly Brush Red = Hex("#DC2626");
    public static readonly Brush Blue = Hex("#2563EB");
    private static readonly Brush GridBrush = Hex("#D5DBE0");
    private static readonly Brush AxisBrush = Hex("#5E6A75");
    private static readonly Brush InkBrush = Hex("#1B2229");

    public static readonly Brush[] Palette =
    {
        Hex("#2563EB"), Hex("#16A34A"), Hex("#D97706"), Hex("#9333EA"),
        Hex("#0891B2"), Hex("#DB2777"), Hex("#65A30D"), Hex("#EA580C"),
    };

    public static Brush Hex(string hex)
    {
        var b = (Brush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    public static Brush LevelBrush(DeviationLevel level) => level switch
    {
        DeviationLevel.Green => Green,
        DeviationLevel.Yellow => Yellow,
        DeviationLevel.Red => Red,
        _ => Blue,
    };

    // ---------- helpers ----------

    private static TextBlock Label(string text, double size, Brush fg, bool bold = false)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = fg,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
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
        var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness };
        if (dashed) l.StrokeDashArray = new DoubleCollection { 4, 3 };
        c.Children.Add(l);
    }

    private static (double Min, double Max) PaddedRange(IEnumerable<double> values)
    {
        var list = values.ToList();
        if (list.Count == 0) return (0, 1);
        double min = list.Min(), max = list.Max();
        if (min == max) return (min - 1, max + 1);
        double pad = (max - min) * PadRatio;
        return (min - pad, max + pad);
    }

    private static string Fmt(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static Canvas NewCanvas() => new() { Width = Width, Height = Height, Background = Brushes.White, ClipToBounds = true, Tag = ChartAnimator.ChartTag };

    private static void Title(Canvas c, string title)
    {
        var t = Label(title, 15, InkBrush, true);
        Put(c, t, (Width - t.DesiredSize.Width) / 2, 10);
    }

    private static void YAxis(Canvas c, double min, double max, double plotLeft, double plotRight, double plotTop, double plotBottom)
    {
        for (int i = 0; i <= TickCount; i++)
        {
            double v = min + (max - min) * i / TickCount;
            double y = plotBottom - (plotBottom - plotTop) * i / TickCount;
            AddLine(c, plotLeft, y, plotRight, y, GridBrush);
            var t = Label(Fmt(v), 11, AxisBrush);
            Put(c, t, plotLeft - 8 - t.DesiredSize.Width, y - t.DesiredSize.Height / 2);
        }
        AddLine(c, plotLeft, plotTop, plotLeft, plotBottom, AxisBrush);
        AddLine(c, plotLeft, plotBottom, plotRight, plotBottom, AxisBrush);
    }

    // ---------- scatter: Master (x) vs Actual (y) ----------

    /// <param name="highlight">index ng barcode na pinindot sa table (-1 = wala)</param>
    public static FrameworkElement Scatter(string title, IList<string> barcodes, IList<double?> master, IList<double?> actual,
        Regression? reg, int highlight)
    {
        var c = NewCanvas();
        Title(c, title);

        var points = new List<(int Index, double X, double Y)>();
        for (int i = 0; i < barcodes.Count; i++)
            if (master[i].HasValue && actual[i].HasValue) points.Add((i, master[i]!.Value, actual[i]!.Value));

        double plotLeft = PadLeft, plotRight = Width - PadRight, plotTop = PadTop, plotBottom = Height - 60;
        var (xMin, xMax) = PaddedRange(points.Select(p => p.X));
        var (yMin, yMax) = PaddedRange(points.Select(p => p.Y));

        double SX(double x) => plotLeft + (x - xMin) / (xMax - xMin) * (plotRight - plotLeft);
        double SY(double y) => plotBottom - (y - yMin) / (yMax - yMin) * (plotBottom - plotTop);

        YAxis(c, yMin, yMax, plotLeft, plotRight, plotTop, plotBottom);
        for (int i = 0; i <= TickCount; i++)
        {
            double v = xMin + (xMax - xMin) * i / TickCount;
            double x = SX(v);
            var t = Label(Fmt(v), 11, AxisBrush);
            Put(c, t, x - t.DesiredSize.Width / 2, plotBottom + 6);
        }
        var xTitle = Label("Master", 12, AxisBrush, true);
        Put(c, xTitle, (plotLeft + plotRight) / 2 - xTitle.DesiredSize.Width / 2, plotBottom + 28);
        Put(c, Label("Actual", 12, AxisBrush, true), 8, 10);

        if (reg != null)
        {
            AddLine(c, SX(xMin), SY(reg.Slope * xMin + reg.Intercept), SX(xMax), SY(reg.Slope * xMax + reg.Intercept), Hex("#5E6A75"), 1.5, true);
            string sign = reg.Intercept < 0 ? "-" : "+";
            var eq = Label($"y = {reg.Slope.ToString("0.0000", CultureInfo.InvariantCulture)}x {sign} {Math.Abs(reg.Intercept).ToString("0.0000", CultureInfo.InvariantCulture)}    R\u00B2 = {reg.RSquared.ToString("0.0000", CultureInfo.InvariantCulture)}", 12, InkBrush, true);
            Put(c, eq, (plotLeft + plotRight) / 2 - eq.DesiredSize.Width / 2, plotBottom + 46);
        }

        foreach (var p in points)
        {
            bool isHi = p.Index == highlight;
            double r = isHi ? 5 * HighlightScale : 5;
            var dot = new Ellipse
            {
                Width = r * 2, Height = r * 2,
                Fill = LevelBrush(MasterAnalysis.ClassifyDeviation(actual[p.Index], master[p.Index])),
                Stroke = isHi ? InkBrush : Brushes.White, StrokeThickness = isHi ? 2 : 1.5,
                ToolTip = $"{barcodes[p.Index]}  Actual {Fmt(p.Y)} / Master {Fmt(p.X)}"
            };
            Put(c, dot, SX(p.X) - r, SY(p.Y) - r);
            if (isHi)
            {
                var name = Label(barcodes[p.Index], 12, InkBrush, true);
                Put(c, name, SX(p.X) + r + 4, SY(p.Y) - name.DesiredSize.Height / 2);
            }
        }
        return Wrap(c, null);
    }

    // ---------- line chart: kategorya (barcode) sa x ----------

    /// <param name="highlight">index ng barcode na pinili (-1 = wala)</param>
    /// <param name="onPick">tinatawag kapag pinindot ang barcode sa ilalim ng chart (index ng barcode)</param>
    public static FrameworkElement Lines(string title, IList<string> categories, IList<ChartSeries> series, string? yTitle = null,
        int highlight = -1, Action<int>? onPick = null)
    {
        var c = NewCanvas();
        Title(c, title);

        double plotLeft = PadLeft, plotRight = Width - PadRight, plotTop = PadTop, plotBottom = Height - PadBottom;
        var all = series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value);
        var (yMin, yMax) = PaddedRange(all);

        double SY(double y) => plotBottom - (y - yMin) / (yMax - yMin) * (plotBottom - plotTop);
        double SX(int i) => categories.Count <= 1
            ? (plotLeft + plotRight) / 2
            : plotLeft + 14 + (plotRight - plotLeft - 28) * i / (categories.Count - 1);

        YAxis(c, yMin, yMax, plotLeft, plotRight, plotTop, plotBottom);
        if (!string.IsNullOrEmpty(yTitle)) Put(c, Label(yTitle, 12, AxisBrush, true), 8, 10);

        // napiling barcode: may kulay na guhit sa likod ng mga linya
        if (highlight >= 0 && highlight < categories.Count)
        {
            var band = new Rectangle { Width = 26, Height = plotBottom - plotTop, Fill = Hex("#CFE3F8"), Opacity = 0.7, IsHitTestVisible = false };
            Put(c, band, SX(highlight) - 13, plotTop);
        }

        // label ng barcode: nakahilig para hindi magkapatong
        for (int i = 0; i < categories.Count; i++)
        {
            bool isPicked = i == highlight;
            var t = Label(categories[i], 11, isPicked ? InkBrush : AxisBrush, isPicked);
            t.RenderTransformOrigin = new Point(1, 0);
            t.RenderTransform = new RotateTransform(-40);
            if (onPick != null)
            {
                int idx = i;
                t.Cursor = Cursors.Hand;
                t.ToolTip = "Click to highlight " + categories[i];
                t.MouseLeftButtonUp += (_, _) => onPick(idx);
            }
            Put(c, t, SX(i) - t.DesiredSize.Width + 4, plotBottom + 8);
            AddLine(c, SX(i), plotBottom, SX(i), plotBottom + 4, AxisBrush);
        }

        foreach (var s in series)
        {
            var segment = new PointCollection();
            void Flush()
            {
                if (segment.Count > 1)
                {
                    var pl = new Polyline { Points = segment, Stroke = s.Color, StrokeThickness = s.Thickness, StrokeLineJoin = PenLineJoin.Round };
                    if (s.Dashed) pl.StrokeDashArray = new DoubleCollection { 5, 3 };
                    c.Children.Add(pl);
                }
                segment = new PointCollection();
            }

            for (int i = 0; i < s.Values.Count && i < categories.Count; i++)
            {
                if (!s.Values[i].HasValue) { Flush(); continue; }
                segment.Add(new Point(SX(i), SY(s.Values[i]!.Value)));
            }
            Flush();

            for (int i = 0; i < s.Values.Count && i < categories.Count; i++)
            {
                if (!s.Values[i].HasValue) continue;
                double dotSize = i == highlight ? 10 : 6;
                var dot = new Ellipse
                {
                    Width = dotSize, Height = dotSize, Fill = s.Color, Stroke = Brushes.White, StrokeThickness = 1,
                    ToolTip = $"{s.Name}  {categories[i]}: {Fmt(s.Values[i]!.Value)}"
                };
                Put(c, dot, SX(i) - dotSize / 2, SY(s.Values[i]!.Value) - dotSize / 2);
            }
        }

        // legend sa ilalim ng chart
        var legend = new WrapPanel { Margin = new Thickness(8, 6, 8, 0) };
        foreach (var s in series.Take(LegendMax))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4) };
            item.Children.Add(new Rectangle { Width = 16, Height = 3, Fill = s.Color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            item.Children.Add(new TextBlock { Text = s.Name, FontSize = 11, Foreground = AxisBrush });
            legend.Children.Add(item);
        }
        if (series.Count > LegendMax)
            legend.Children.Add(new TextBlock { Text = $"+{series.Count - LegendMax} more", FontSize = 11, Foreground = AxisBrush });

        return Wrap(c, legend);
    }

    // ---------- larawan (PNG) ng chart para sa export ----------

    /// <summary>Gawing PNG ang chart (kahit wala sa screen). scale 2 = mas malinaw.</summary>
    public static byte[] ToPng(FrameworkElement chart, double scale = 2)
    {
        var margin = chart.Margin;
        chart.Margin = new Thickness(0);
        try
        {
            chart.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            chart.Arrange(new Rect(chart.DesiredSize));
            chart.UpdateLayout();

            int w = Math.Max(1, (int)Math.Ceiling(chart.DesiredSize.Width * scale));
            int h = Math.Max(1, (int)Math.Ceiling(chart.DesiredSize.Height * scale));
            var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(chart);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }
        finally
        {
            chart.Margin = margin;
        }
    }

    // ---------- barcodes sa ilalim ng chart (clickable) ----------

    private static readonly Brush ChipDefault = Hex("#EEF2F5");

    /// <summary>
    /// Chart + hanay ng barcode sa ilalim nito. Pindutin ang barcode = napipili / nahi-highlight sa chart (pindutin ulit = alisin).
    /// </summary>
    /// <param name="tints">kulay ng bawat chip (ayon sa green / yellow / red); null o kulang = neutral</param>
    public static FrameworkElement WithBarcodes(FrameworkElement chart, IList<string> barcodes, IList<Brush?>? tints, int highlight, Action<int> onPick)
    {
        var strip = new WrapPanel { Margin = new Thickness(0, 8, 0, 0), MaxWidth = Width };
        for (int i = 0; i < barcodes.Count; i++)
        {
            int idx = i;
            bool picked = i == highlight;
            var chip = new Border
            {
                Background = (tints != null && i < tints.Count ? tints[i] : null) ?? ChipDefault,
                BorderBrush = picked ? InkBrush : Hex("#CBD2D8"),
                BorderThickness = new Thickness(picked ? 2 : 1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = "Click to highlight " + barcodes[i],
                Child = new TextBlock
                {
                    Text = barcodes[i], FontSize = 12, Foreground = InkBrush,
                    FontWeight = picked ? FontWeights.Bold : FontWeights.Normal
                }
            };
            chip.MouseLeftButtonUp += (_, _) => onPick(idx);
            strip.Children.Add(chip);
        }

        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(chart);
        panel.Children.Add(strip);
        return panel;
    }

    private static FrameworkElement Wrap(Canvas c, FrameworkElement? below)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(c);
        if (below != null) panel.Children.Add(below);
        return new Border
        {
            Child = panel, Background = Brushes.White, BorderBrush = Hex("#CBD2D8"), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0)
        };
    }
}
