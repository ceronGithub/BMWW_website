// FILE: Dashboard/WaferLimits.cs
// PURPOSE: S4-15 - UCL / CL / LCL kada WAFER (itinatakda sa Dashboard) at chart ng AVERAGE ng bawat rowbar sa group table.
// DEPENDS: LotGroups.cs (Folder), DashModels.cs (LotRowVm), DashLog.cs, Theme.xaml
// VERSION: v1 | 2026-12-06 | bago
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;

namespace Dashboard;

/// <summary>UCL / CL / LCL ng isang wafer. Null = walang limit.</summary>
public sealed class WaferLimit
{
    public double? Ucl { get; set; }
    public double? Cl { get; set; }
    public double? Lcl { get; set; }

    public bool IsEmpty => !Ucl.HasValue && !Cl.HasValue && !Lcl.HasValue;
    public bool IsOut(double v) => (Ucl.HasValue && v > Ucl.Value) || (Lcl.HasValue && v < Lcl.Value);
}

/// <summary>
/// Binabasa at isinusulat ang [Sender folder]\group_lot_monitoring\wafer_limits.json ({ "[wafer]": { ucl, cl, lcl } }).
/// Kapareho ng names.json: temp muna saka palitan. Ang key ay ang WAFER (hindi ang buong group), kaya iisa ang limit ng wafer sa lahat ng shift ng machine na iyon.
/// </summary>
public static class WaferLimitStore
{
    public const string FileName = "wafer_limits.json";
    private static readonly Dictionary<string, (DateTime Stamp, Dictionary<string, WaferLimit> Map)> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static string PathOf(string senderDir) => Path.Combine(senderDir, LotGroupsView.Folder, FileName);

    private static Dictionary<string, WaferLimit> ReadAll(string senderDir)
    {
        var empty = new Dictionary<string, WaferLimit>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (string.IsNullOrWhiteSpace(senderDir)) return empty;
            var path = PathOf(senderDir);
            if (!File.Exists(path)) return empty;
            var stamp = File.GetLastWriteTimeUtc(path);
            if (Cache.TryGetValue(path, out var c) && c.Stamp == stamp) return c.Map;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var opt = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var raw = JsonSerializer.Deserialize<Dictionary<string, WaferLimit>>(fs, opt) ?? new();
            var map = new Dictionary<string, WaferLimit>(raw, StringComparer.OrdinalIgnoreCase);
            Cache[path] = (stamp, map);
            return map;
        }
        catch (Exception ex) { DashLog.Error("Wafer limits read", ex); return empty; }
    }

    /// <summary>Limit ng wafer; walang naka-set = blangkong limit.</summary>
    public static WaferLimit Read(string senderDir, string wafer) =>
        ReadAll(senderDir).TryGetValue(wafer, out var l) ? l : new WaferLimit();

    /// <summary>Isulat ang limit (blangko lahat = alisin). Ibabalik ang null kung ok, o ang mensahe ng error.</summary>
    public static string? Write(string senderDir, string wafer, WaferLimit limit)
    {
        if (ViewerMode.BmwwViewer) return ViewerMode.ReadOnlyMessage;       // VW-03
        try
        {
            if (string.IsNullOrWhiteSpace(senderDir)) return "No server folder for this machine.";
            var path = PathOf(senderDir);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var map = new Dictionary<string, WaferLimit>(ReadAll(senderDir), StringComparer.OrdinalIgnoreCase);
            if (limit.IsEmpty) map.Remove(wafer); else map[wafer] = limit;
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
            File.Move(tmp, path, true);
            DashSaving.Copy(path);
            Cache.Remove(path);
            return null;
        }
        catch (Exception ex) { DashLog.Error("Wafer limits write", ex); return ex.Message; }
    }
}

/// <summary>UCL / CL / LCL na input at chart ng average kada rowbar ng isang wafer group (code lang, walang XAML).</summary>
public static class WaferLimitUi
{
    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>Lagyan ng AverageOut ang bawat row (pula ang average na labas sa UCL / LCL).</summary>
    public static void Mark(IEnumerable<LotRowVm> rows, WaferLimit limit)
    {
        foreach (var r in rows) { r.AverageOut = r.AverageValue.HasValue && limit.IsOut(r.AverageValue.Value); r.Limit = limit; }
    }

    /// <summary>
    /// S4-15 (PER SHIFT): ang shift ay may iba't ibang wafer at machine, kaya ang bawat row ay sinusukat sa limit ng sarili nitong wafer (sa sender folder ng machine).
    /// Walang limit ang wafer = hindi pula.
    /// </summary>
    public static void MarkPerWafer(IEnumerable<LotRowVm> rows)
    {
        foreach (var g in rows.GroupBy(r => (Dir: r.SenderDir, Wafer: r.Wafer)))
            Mark(g, g.Key.Wafer.Length == 0 ? new WaferLimit() : WaferLimitStore.Read(g.Key.Dir, g.Key.Wafer));
    }

    private static string NumText(double? v) => v.HasValue ? v.Value.ToString("0.####", CultureInfo.InvariantCulture) : "";

    private static bool TryParse(string text, out double? value)
    {
        value = null;
        var t = text.Trim().Replace(',', '.');
        if (t.Length == 0) return true;
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return false;
        value = d;
        return true;
    }

    /// <summary>Hanay ng UCL / CL / LCL na input + SAVE. onSaved = iguhit ulit ang groups pagkatapos ma-save.</summary>
    public static FrameworkElement BuildBar(string senderDir, string wafer, WaferLimit limit, Window owner, Action onSaved)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 8) };
        panel.Children.Add(new TextBlock { Text = "AVERAGE limits (wafer " + wafer + ")", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });

        TextBox Box(string label, double? value)
        {
            panel.Children.Add(new TextBlock { Text = label, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
            var tb = new TextBox { Text = NumText(value), Width = 96, Height = 32, Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), ToolTip = "Blank = no limit" };
            panel.Children.Add(tb);
            return tb;
        }
        var ucl = Box("UCL", limit.Ucl);
        var cl = Box("CL", limit.Cl);
        var lcl = Box("LCL", limit.Lcl);

        var save = new Button { Content = "SAVE LIMITS", Style = (Style)Application.Current.FindResource("GhostButton"), Height = 28, Padding = new Thickness(12, 0, 12, 0) };
        save.Click += (_, _) =>
        {
            if (!TryParse(ucl.Text, out var u) || !TryParse(cl.Text, out var c) || !TryParse(lcl.Text, out var l))
            {
                MessageBox.Show(owner, "Please type numbers only (for example 9.6).", "Limits", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if ((u.HasValue && l.HasValue && l.Value >= u.Value) || (c.HasValue && u.HasValue && c.Value > u.Value) || (c.HasValue && l.HasValue && c.Value < l.Value))
            {
                MessageBox.Show(owner, "The values must be in this order: LCL, then CL, then UCL.", "Limits", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var err = WaferLimitStore.Write(senderDir, wafer, new WaferLimit { Ucl = u, Cl = c, Lcl = l });
            if (err != null) { MessageBox.Show(owner, "Could not save the limits to the server:\n" + err, "Limits", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            onSaved();
        };
        panel.Children.Add(save);
        try { BMWW.ButtonIcons.Apply(panel); } catch { /* icon lang; ligtas laktawan */ }     // S4-29
        if (ViewerMode.BmwwViewer) { panel.IsEnabled = false; panel.ToolTip = ViewerMode.ReadOnlyMessage; }      // VW-03: viewer PC = basa lang
        return panel;
    }

    /// <summary>Chart ng AVERAGE ng bawat rowbar (ayon sa oras ng START) na may UCL / CL / LCL. Pula ang point na labas sa limit. Walang average = walang chart.</summary>
    public static FrameworkElement? BuildChart(IEnumerable<LotRowVm> rows, WaferLimit limit)
    {
        var pts = rows.Where(r => r.AverageValue.HasValue).OrderBy(r => r.StartTime).ToList();
        if (pts.Count == 0) return null;

        // sumusunod ang lapad ng chart sa lapad ng lalagyan (hindi na napuputol sa makitid na panel); iginuguhit ulit kapag nagbago ang lapad
        double lastWidth = 640;
        var host = new Border { Margin = new Thickness(2, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch, Child = DrawChart(pts, limit, lastWidth) };
        host.Loaded += (_, _) => DashChartAnimator.Replay(host);        // draw animation sa unang labas ng chart (kapareho ng Trend)
        host.SizeChanged += (_, e) =>
        {
            double w = Math.Max(360, Math.Min(1100, e.NewSize.Width));
            if (Math.Abs(w - lastWidth) < 8) return;
            lastWidth = w;
            host.Child = DrawChart(pts, limit, w);
        };
        return host;
    }

    private static FrameworkElement DrawChart(List<LotRowVm> pts, WaferLimit limit, double W)
    {
        const double H = 190, L = 62, T = 14, B = 30;
        // R = lapad ng kanang margin: sumusunod sa pinakamahabang "UCL 9.6123" na label para hindi na putol ang UCL / CL / LCL
        int longest = new[] { limit.Ucl, limit.Cl, limit.Lcl }.Where(v => v.HasValue).Select(v => ("UCL " + NumText(v)).Length).DefaultIfEmpty(0).Max();
        double R = Math.Max(62, longest * 7.0 + 14);
        var values = pts.Select(p => p.AverageValue!.Value).ToList();
        var all = new List<double>(values);
        if (limit.Ucl.HasValue) all.Add(limit.Ucl.Value);
        if (limit.Cl.HasValue) all.Add(limit.Cl.Value);
        if (limit.Lcl.HasValue) all.Add(limit.Lcl.Value);
        double min = all.Min(), max = all.Max();
        if (max - min < 1e-9) { min -= 0.5; max += 0.5; }
        double pad = (max - min) * 0.1;
        min -= pad; max += pad;

        double X(int i) => pts.Count == 1 ? L + (W - L - R) / 2 : L + (W - L - R) * i / (pts.Count - 1);
        double Y(double v) => T + (H - T - B) * (max - v) / (max - min);

        var canvas = new Canvas { Width = W, Height = H, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = false, Tag = DashChartAnimator.ChartTag };
        canvas.Children.Add(new Shapes.Rectangle { Width = W, Height = H, Fill = Res("PlateBrush"), RadiusX = 6, RadiusY = 6 });

        void Draw(string text, double x, double y, Brush brush)
        {
            var tb = new TextBlock { Text = text, FontSize = 11, Foreground = brush };
            Canvas.SetLeft(tb, x); Canvas.SetTop(tb, y - 8);
            canvas.Children.Add(tb);
        }

        void LimitLine(double? v, string name, Brush brush)
        {
            if (!v.HasValue) return;
            double y = Y(v.Value);
            canvas.Children.Add(new Shapes.Line { X1 = L, X2 = W - R, Y1 = y, Y2 = y, Stroke = brush, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 5, 3 } });
            Draw(name + " " + NumText(v), W - R + 4, y, brush);
        }
        LimitLine(limit.Ucl, "UCL", Res("BadBrush"));
        LimitLine(limit.Cl, "CL", Res("OkBrush"));
        LimitLine(limit.Lcl, "LCL", Res("BadBrush"));

        // Y axis: min at max
        Draw(max.ToString("0.####", CultureInfo.InvariantCulture), 6, Y(max), Res("MutedBrush"));
        Draw(min.ToString("0.####", CultureInfo.InvariantCulture), 6, Y(min), Res("MutedBrush"));

        var line = new Shapes.Polyline { Stroke = Res("AccentBrush"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i < pts.Count; i++) line.Points.Add(new Point(X(i), Y(values[i])));
        canvas.Children.Add(line);

        // S5-03: ang previous (mas naunang shift o ibang machine ng wafer) ay nasa kaliwa ng putol-putol na guhit; ang latest ay nasa kanan
        int previousCount = pts.TakeWhile(p => p.IsPrevious).Count();
        if (previousCount > 0 && previousCount < pts.Count)
        {
            double sx = (X(previousCount - 1) + X(previousCount)) / 2;
            canvas.Children.Add(new Shapes.Line { X1 = sx, X2 = sx, Y1 = T, Y2 = H - B, Stroke = Res("MutedBrush"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 } });
            Draw("previous", sx - 56, T + 4, Res("AccentBrush"));
            Draw("latest", sx + 6, T + 4, Res("MutedBrush"));
        }

        for (int i = 0; i < pts.Count; i++)
        {
            bool outside = limit.IsOut(values[i]) || pts[i].AverageOut;      // AverageOut: limit ng sariling wafer ng row (PER SHIFT)
            var dot = new Shapes.Ellipse
            {
                Width = outside ? 10 : 7, Height = outside ? 10 : 7, Opacity = pts[i].IsPrevious ? 0.6 : 1,
                Fill = outside ? Res("BadBrush") : Res("AccentBrush"), Stroke = Res("PlateBrush"), StrokeThickness = 1,
                ToolTip = $"{pts[i].RowbarNo}{pts[i].Block}  |  {pts[i].Start}" + (pts[i].IsPrevious ? "\nPREVIOUS: " + pts[i].PrevFrom : "") + $"\nAverage {values[i].ToString("0.0000", CultureInfo.InvariantCulture)}" + (outside ? "\nOUT OF LIMIT" : ""),
            };
            Canvas.SetLeft(dot, X(i) - dot.Width / 2); Canvas.SetTop(dot, Y(values[i]) - dot.Height / 2);
            canvas.Children.Add(dot);

            // label ng rowbar sa ilalim (hindi sabay-sabay kapag marami)
            int step = Math.Max(1, pts.Count / 12);
            if (i % step == 0 || i == pts.Count - 1)
                Draw(pts[i].RowbarNo, X(i) - 14, H - B + 14, Res("MutedBrush"));
        }

        return canvas;
    }
}

/// <summary>VS LIMITS: maliit na gauge ng AVERAGE ng row laban sa LCL - UCL ng sariling wafer nito (berdeng banda = loob ng limit, guhit = CL, pula = labas).</summary>
public sealed class LimitGauge : FrameworkElement
{
    public LimitGauge()
    {
        Width = 150; Height = 18;
        DataContextChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (DataContext is not LotRowVm r || r.Limit == null || !r.AverageValue.HasValue) return;
        var lim = r.Limit;
        if (!lim.Ucl.HasValue || !lim.Lcl.HasValue || lim.Ucl.Value <= lim.Lcl.Value) return;
        double u = lim.Ucl.Value, l = lim.Lcl.Value, W = ActualWidth, H = ActualHeight;
        double span = (u - l) * 1.6, lo = (u + l) / 2 - span / 2;
        double X(double v) => Math.Max(3, Math.Min(W - 3, (v - lo) / span * W));
        var okSoft = (Brush)Application.Current.FindResource("OkSoftBrush");
        var ok = (Brush)Application.Current.FindResource("OkBrush");
        var bad = (Brush)Application.Current.FindResource("BadBrush");
        var acc = (Brush)Application.Current.FindResource("AccentBrush");
        dc.DrawRoundedRectangle(okSoft, null, new Rect(X(l), H / 2 - 3, Math.Max(1, X(u) - X(l)), 6), 3, 3);
        var badPen = new Pen(bad, 1.2);
        dc.DrawLine(badPen, new Point(X(l), 3), new Point(X(l), H - 3));
        dc.DrawLine(badPen, new Point(X(u), 3), new Point(X(u), H - 3));
        if (lim.Cl.HasValue) dc.DrawLine(new Pen(ok, 1.5), new Point(X(lim.Cl.Value), 2), new Point(X(lim.Cl.Value), H - 2));
        dc.DrawEllipse(r.AverageOut ? bad : acc, null, new Point(X(r.AverageValue.Value), H / 2), 4.5, 4.5);
    }
}
