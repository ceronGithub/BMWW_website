using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Dashboard;

/// <summary>
/// CLO1A tab > MASTER correlation (read-only). Ang MASTER na file na ipinasa ng clo1a_sync (hal. 12061AP07M1: header + "RES:" na linya, 150 values)
/// ay iniuugnay sa reference ng CLO1A Master preparation (Targeting\reference.json > Clo1aDeltaH, isang value kada position).
/// Kapareho ng Master correl ng slider lapping: X = Master (reference), Y = Actual (RES), regression (R2, Slope, Intercept), kulay Green / Yellow / Red kada point,
/// at status PASS / WARNING / FAIL ayon sa R2 (kaparehong limit ng MasterConfig: PASS &gt;= 0.99, FAIL &lt; 0.97).
/// Mga value na 0.00 = walang reading (hindi binibilang). Mga value na Max / Min ng header (saturated) at mga spike = Red, hindi kasama sa regression.
/// Walang sinusulat sa server o sa source; binabasa lang ang file (galing sa lokal na kopya ng clo1a_reader.bat, o direkta sa server kung wala pa roon).
/// </summary>
public static class Clo1aMaster
{
    // kapareho ng MasterConfig ng slider lapping (PassMin / FailBelow)
    private const double PassMin = 0.99;
    private const double FailBelow = 0.97;
    // Green: hanggang 2 sigma ng residual; Yellow: hanggang 3 sigma; lampas diyan = spike (Red, hindi kasama sa regression)
    private const double GreenSigma = 2;
    private const double SpikeSigma = 3;
    private const int MaxChoices = 60;

    public sealed class Pt
    {
        public int Pos { get; set; }
        public double Master { get; set; }
        public double Actual { get; set; }
        public double Fit { get; set; }
        public double Resid { get; set; }
        public string Level { get; set; } = "";
        public string Note { get; set; } = "";
    }

    private sealed class Result
    {
        public string Machine = "", FileName = "", Path = "", RefLabel = "", Date = "", Error = "";
        public double Max = 2400, Min = 650;
        public int Count, Used, Saturated, Spikes, Missing;
        public double Slope, Intercept, R2, Sigma;
        public bool HasFit;
        public string Status = "";
        public List<Pt> Points = new();
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static Panel? _host;
    private static ComboBox _combo = null!;
    private static TextBlock _info = null!;
    private static WrapPanel _chips = null!;
    private static Border _chartHost = null!;
    private static DataGrid _grid = null!;
    private static bool _filling;
    private static int _seq;
    private static string _root = "", _server = "", _lastSig = "", _currentPath = "";
    private static bool _lastOk;
    private static (List<double> Values, string Label)? _ref;

    private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static Brush Res(string key, string fallback) => Application.Current?.TryFindResource(key) as Brush ?? Hex(fallback);

    // ---------- UI ----------

    /// <summary>Idagdag ang MASTER correlation section sa dulo ng CLO1A tab (isang beses).</summary>
    public static void Init(Panel host)
    {
        _host = host;
        var muted = Res("MutedBrush", "#8B98A8");

        host.Children.Add(new TextBlock
        {
            Text = "MASTER correlation",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(2, 22, 0, 4)
        });
        host.Children.Add(new TextBlock
        {
            Text = "MASTER file sent by clo1a_sync (RES values) correlated with the CLO1A Master preparation (DELTA_H, one value per position).  X = Master (DELTA_H),  Y = Actual (RES).  "
                   + "0.00 = no reading (not counted).  Readings at the file's Max / Min (saturated) and spikes are Red and are left out of the regression.",
            Foreground = muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 0, 10)
        });

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        _combo = new ComboBox { MinWidth = 440, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
        _combo.SelectionChanged += (_, _) =>
        {
            if (_filling) return;
            if (_combo.SelectedItem is ComboBoxItem { Tag: Clo1aPage.Row row }) _ = ShowAsync(row);
        };
        bar.Children.Add(_combo);
        bar.Children.Add(Btn("OPEN FILE", (_, _) => OpenPath(false)));
        bar.Children.Add(Btn("OPEN FOLDER", (_, _) => OpenPath(true)));
        host.Children.Add(bar);

        _info = new TextBlock { Margin = new Thickness(2, 0, 0, 8), TextWrapping = TextWrapping.Wrap, Text = "No MASTER file has been sent yet." };
        host.Children.Add(_info);

        _chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        host.Children.Add(_chips);

        _chartHost = new Border { HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 760, Margin = new Thickness(0, 0, 0, 10) };
        host.Children.Add(_chartHost);

        _grid = BuildGrid();
        host.Children.Add(_grid);
    }

    private static Button Btn(string text, RoutedEventHandler click)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 5, 14, 5) };
        if (Application.Current?.TryFindResource("GhostButton") is Style st) b.Style = st;
        b.Click += click;
        return b;
    }

    private static DataGrid BuildGrid()
    {
        var g = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        void Col(string header, string path, double minWidth, string? fmt = null)
        {
            var b = new System.Windows.Data.Binding(path);
            if (fmt != null) b.StringFormat = fmt;
            g.Columns.Add(new DataGridTextColumn { Header = header, Binding = b, MinWidth = minWidth, Width = DataGridLength.Auto });
        }
        Col("POS", nameof(Pt.Pos), 60);
        Col("MASTER (DELTA_H)", nameof(Pt.Master), 140, "0.###");
        Col("ACTUAL (RES)", nameof(Pt.Actual), 110, "0.##");
        Col("FIT", nameof(Pt.Fit), 90, "0.##");
        Col("RESIDUAL", nameof(Pt.Resid), 100, "0.##");
        Col("LEVEL", nameof(Pt.Level), 80);
        Col("NOTE", nameof(Pt.Note), 140);
        return g;
    }

    // ---------- tawag mula sa Clo1aPage (UI thread, kada refresh) ----------

    /// <summary>Ilista ang mga MASTER file ng log (pinakabago muna). Hindi binabasa ulit kapag walang bago.</summary>
    public static void Update(string root, string server, IEnumerable<Clo1aPage.Row> rows)
    {
        if (_host == null) return;
        _root = root ?? "";
        _server = server ?? "";

        var masters = rows.Where(r => string.Equals(r.Kind, "MASTER", StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(r => r.Time, StringComparer.Ordinal)
                          .Take(MaxChoices).ToList();
        var sig = string.Join("|", masters.Select(m => m.Machine + "/" + m.RelPath + "/" + m.Time));
        if (sig == _lastSig && _lastOk) return;
        _lastSig = sig;

        // kung nasa pinakabago ang pili (o wala pang pili), sumunod sa pinakabago; kung iba ang pinili ng user, doon pa rin
        bool follow = _combo.SelectedIndex <= 0;
        string? keep = (_combo.SelectedItem as ComboBoxItem)?.Tag is Clo1aPage.Row cur ? Key(cur) : null;
        _filling = true;
        try
        {
            _combo.Items.Clear();
            foreach (var m in masters)
                _combo.Items.Add(new ComboBoxItem { Content = Label(m), Tag = m });
            int idx = follow || keep == null ? 0 : masters.FindIndex(m => Key(m) == keep);
            _combo.SelectedIndex = masters.Count == 0 ? -1 : Math.Max(idx, 0);
        }
        finally { _filling = false; }

        if (masters.Count == 0)
        {
            _lastOk = false;
            _currentPath = "";
            _chips.Children.Clear();
            _chartHost.Child = null;
            _grid.ItemsSource = null;
            _info.Foreground = Res("MutedBrush", "#8B98A8");
            _info.Text = "No MASTER file has been sent yet. Set the MASTER path in CLO1A.exe and start clo1a_sync.";
            return;
        }
        if (_combo.SelectedItem is ComboBoxItem { Tag: Clo1aPage.Row row }) _ = ShowAsync(row);
    }

    private static string Key(Clo1aPage.Row r) => r.Machine + "/" + r.RelPath;

    private static string Label(Clo1aPage.Row r)
    {
        var when = r.Time.Length >= 16 ? r.Time.Substring(5, 11) : r.Time;     // MM-dd HH:mm
        return r.MachineShow + "   " + r.FileName + "   " + when;
    }

    // ---------- basahin at i-correlate (background) ----------

    private static (List<double> Values, string Label) Reference()
    {
        if (_ref != null) return _ref.Value;
        var list = new List<double>();
        var label = "";
        try
        {
            foreach (var row in TargetingStore.LoadReference().Clo1aDeltaH)
            {
                var vals = new List<double>();
                foreach (var t in (row.Values ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!double.TryParse(t, NumberStyles.Float, Inv, out var v)) break;     // pagkatapos ng mga number: TASK / petsa / oras
                    vals.Add(v);
                }
                if (vals.Count >= 10)
                {
                    list = vals;
                    label = (row.Wafer + " " + row.Param + " " + row.Control).Trim();
                    break;
                }
            }
        }
        catch (Exception ex) { DashLog.Error("CLO1A master reference", ex); }
        _ref = (list, label);
        return _ref.Value;
    }

    private static async Task ShowAsync(Clo1aPage.Row row)
    {
        int token = ++_seq;
        _info.Foreground = Res("MutedBrush", "#8B98A8");
        _info.Text = "Reading " + row.FileName + " ...";
        var reference = Reference();                         // sa UI thread (embedded resource)
        string root = _root, server = _server;
        try
        {
            var result = await Task.Run(() => Analyze(row, root, server, reference.Values, reference.Label));
            if (token != _seq) return;                       // may mas bago nang pinili
            Render(result);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master show", ex);
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = "Cannot show the MASTER correlation: " + ex.Message;
        }
    }

    private static string? Resolve(Clo1aPage.Row row, string root, string server)
    {
        var rel = row.RelPath.Replace('/', Path.DirectorySeparatorChar);
        var machine = row.Machine ?? "";
        var candidates = new List<string>();
        if (root.Length > 0) candidates.Add(Path.Combine(root, machine, "MASTER", rel));
        if (server.Length > 0) candidates.Add(Path.Combine(server, "CLO1A", machine, "MASTER", rel));
        foreach (var c in candidates)
        {
            try { if (File.Exists(c)) return c; } catch { /* hindi maabot */ }
        }
        return null;
    }

    private static Result Analyze(Clo1aPage.Row row, string root, string server, List<double> reference, string refLabel)
    {
        var r = new Result { Machine = row.MachineShow, FileName = row.FileName, RefLabel = refLabel };
        try
        {
            if (reference.Count < 2) { r.Error = "The CLO1A Master preparation reference (DELTA_H) was not found in this Dashboard."; return r; }
            var path = Resolve(row, root, server);
            if (path == null) { r.Error = "The file is not available yet (not copied by the reader / not reachable): " + row.RelPath; return r; }
            r.Path = path;

            var lines = new List<string>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
            {
                string? l;
                while ((l = sr.ReadLine()) != null) lines.Add(l);
            }

            double[]? res = null;
            foreach (var line in lines)
            {
                var t = line.Trim();
                if (t.StartsWith("RES:", StringComparison.OrdinalIgnoreCase))
                {
                    var vals = new List<double>();
                    foreach (var p in t.Substring(4).Split(',', StringSplitOptions.RemoveEmptyEntries))
                        if (double.TryParse(p.Trim(), NumberStyles.Float, Inv, out var v)) vals.Add(v);
                    res = vals.ToArray();
                }
                else if (t.Contains(',') && t.Contains(':'))
                {
                    // header: File:...,Date:...,Count:...,Max:...,Min:...
                    foreach (var seg in t.Split(','))
                    {
                        int c = seg.IndexOf(':');
                        if (c <= 0) continue;
                        var k = seg.Substring(0, c).Trim();
                        var v = seg.Substring(c + 1).Trim();
                        if (k.Equals("Date", StringComparison.OrdinalIgnoreCase)) r.Date = v;
                        else if (k.Equals("Count", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out var n)) r.Count = n;
                        else if (k.Equals("Max", StringComparison.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, Inv, out var mx)) r.Max = mx;
                        else if (k.Equals("Min", StringComparison.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, Inv, out var mn)) r.Min = mn;
                    }
                }
            }
            if (res == null || res.Length == 0) { r.Error = "No RES line was found in " + row.FileName + "."; return r; }

            // position i ng RES = position i ng reference
            int n2 = Math.Min(res.Length, reference.Count);
            for (int i = 0; i < n2; i++)
            {
                double a = res[i];
                if (a == 0) { r.Missing++; continue; }
                bool sat = a >= r.Max - 1e-6 || a <= r.Min + 1e-6;
                r.Points.Add(new Pt { Pos = i, Master = reference[i], Actual = a, Level = sat ? "Red" : "", Note = sat ? (a >= r.Max - 1e-6 ? "saturated (Max)" : "saturated (Min)") : "" });
            }
            r.Saturated = r.Points.Count(p => p.Note.StartsWith("saturated", StringComparison.Ordinal));

            // regression: unang ikot sa lahat ng hindi saturated, tanggalin ang spike, ikalawang ikot
            var use = r.Points.Where(p => p.Note.Length == 0).ToList();
            var fit = Fit(use);
            if (fit != null)
            {
                foreach (var p in use)
                    if (Math.Abs(p.Actual - (fit.Value.Slope * p.Master + fit.Value.Intercept)) > SpikeSigma * fit.Value.Sigma) { p.Note = "spike"; p.Level = "Red"; }
                r.Spikes = use.Count(p => p.Note == "spike");
                use = use.Where(p => p.Note.Length == 0).ToList();
                fit = Fit(use) ?? fit;
            }
            if (fit == null) { r.Error = "Not enough readings to correlate (need at least 3)."; return r; }

            r.HasFit = true;
            r.Slope = fit.Value.Slope; r.Intercept = fit.Value.Intercept; r.R2 = fit.Value.R2; r.Sigma = fit.Value.Sigma;
            r.Used = use.Count;
            foreach (var p in r.Points)
            {
                p.Fit = r.Slope * p.Master + r.Intercept;
                p.Resid = p.Actual - p.Fit;
                if (p.Level.Length == 0) p.Level = Math.Abs(p.Resid) <= GreenSigma * r.Sigma ? "Green" : "Yellow";
            }
            r.Status = r.R2 >= PassMin ? "PASS" : r.R2 < FailBelow ? "FAIL" : "WARNING";
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master correlation", ex);
            r.Error = ex.Message;
        }
        return r;
    }

    private static (double Slope, double Intercept, double R2, double Sigma)? Fit(List<Pt> pts)
    {
        int n = pts.Count;
        if (n < 3) return null;
        double mx = pts.Average(p => p.Master), my = pts.Average(p => p.Actual);
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var p in pts)
        {
            sxx += (p.Master - mx) * (p.Master - mx);
            syy += (p.Actual - my) * (p.Actual - my);
            sxy += (p.Master - mx) * (p.Actual - my);
        }
        if (sxx == 0 || syy == 0) return null;
        double slope = sxy / sxx, icpt = my - slope * mx;
        double sse = pts.Sum(p => Math.Pow(p.Actual - (slope * p.Master + icpt), 2));
        return (slope, icpt, sxy * sxy / (sxx * syy), Math.Sqrt(sse / (n - 2)));
    }

    // ---------- ipakita (UI thread) ----------

    private static void Render(Result r)
    {
        var ink = Res("InkBrush", "#E6EDF3");
        _chips.Children.Clear();
        _chartHost.Child = null;
        _grid.ItemsSource = null;
        _currentPath = r.Path;
        _lastOk = r.Error.Length == 0;

        if (r.Error.Length > 0)
        {
            _info.Foreground = Res("WarnBrush", "#F59E0B");
            _info.Text = r.Machine + "  -  " + r.FileName + ":  " + r.Error;
            return;
        }

        _info.Foreground = ink;
        _info.Text = r.Machine + "  -  " + r.FileName + (r.Date.Length > 0 ? "  -  " + r.Date : "") + "     Master reference: " + r.RefLabel;

        Brush statusBrush = r.Status == "PASS" ? Res("OkBrush", "#2EA043") : r.Status == "FAIL" ? Res("BadBrush", "#E5484D") : Res("WarnBrush", "#F59E0B");
        AddChip(r.Status, "R\u00B2 " + r.R2.ToString("0.####", Inv), statusBrush);
        AddChip("Slope", r.Slope.ToString("0.##", Inv), null);
        AddChip("Intercept", r.Intercept.ToString("0.##", Inv), null);
        AddChip("Points used", r.Used.ToString(Inv) + " / " + r.Points.Count.ToString(Inv), null);
        AddChip("Saturated", r.Saturated.ToString(Inv), r.Saturated > 0 ? Res("BadBrush", "#E5484D") : null);
        AddChip("Spikes", r.Spikes.ToString(Inv), r.Spikes > 0 ? Res("BadBrush", "#E5484D") : null);
        AddChip("No reading", r.Missing.ToString(Inv), null);

        _chartHost.Child = BuildChart(r.Machine + "  -  " + r.FileName + "  Correl", r);
        _grid.ItemsSource = r.Points;
    }

    private static void AddChip(string label, string value, Brush? color)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold, Foreground = color ?? Res("InkBrush", "#E6EDF3"), VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "   " + value, Foreground = Res("MutedBrush", "#8B98A8"), VerticalAlignment = VerticalAlignment.Center });
        _chips.Children.Add(new Border
        {
            Child = panel,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 5, 12, 5),
            Margin = new Thickness(0, 0, 8, 8),
            Background = Res("AccentSoftBrush", "#1B2A3D")
        });
    }

    // ---------- chart (kapareho ng itsura ng CorrelChart; magkahiwalay ang scale ng X at Y dahil magkaiba ang unit) ----------

    private const double W = 700, H = 460, PadL = 78, PadR = 30, PadT = 56, PadB = 74;

    private static TextBlock Text(string t, double size, Brush fg, bool bold = false) =>
        new() { Text = t, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };

    private static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

    private static FrameworkElement? BuildChart(string title, Result r)
    {
        var pts = r.Points;
        if (pts.Count < 2) return null;

        var ink = Res("InkBrush", "#E6EDF3");
        var muted = Res("MutedBrush", "#8B98A8");
        var rule = Res("RuleBrush", "#243040");
        var ok = Res("OkBrush", "#2EA043");
        var bad = Res("BadBrush", "#E5484D");
        var warn = Res("WarnBrush", "#F59E0B");

        double xmin = pts.Min(p => p.Master), xmax = pts.Max(p => p.Master);
        double ymin = pts.Min(p => p.Actual), ymax = pts.Max(p => p.Actual);
        double px = Math.Max((xmax - xmin) * 0.06, 0.0001), py = Math.Max((ymax - ymin) * 0.06, 0.0001);
        xmin -= px; xmax += px; ymin -= py; ymax += py;

        double pw = W - PadL - PadR, ph = H - PadT - PadB;
        double X(double v) => PadL + (v - xmin) / (xmax - xmin) * pw;
        double Y(double v) => PadT + ph - (v - ymin) / (ymax - ymin) * ph;

        var c = new Canvas { Width = W, Height = H, Background = Brushes.Transparent, SnapsToDevicePixels = true };
        Put(c, Text(title, 16, ink, true), PadL, 12);
        Put(c, Text("Master (DELTA_H)", 13, muted), PadL + pw / 2 - 52, H - 26);
        var yl = Text("Actual (RES)", 13, muted);
        yl.LayoutTransform = new RotateTransform(-90);
        Put(c, yl, 12, PadT + ph / 2 - 36);

        const int ticks = 5;
        for (int i = 0; i <= ticks; i++)
        {
            double vy = ymin + (ymax - ymin) * i / ticks, vx = xmin + (xmax - xmin) * i / ticks;
            string sy = vy.ToString("0", Inv), sx = vx.ToString("0.###", Inv);
            c.Children.Add(new Line { X1 = PadL, X2 = PadL + pw, Y1 = Y(vy), Y2 = Y(vy), Stroke = rule, StrokeThickness = 1, IsHitTestVisible = false });
            Put(c, Text(sy, 11, muted), PadL - 8 - sy.Length * 6.5, Y(vy) - 8);
            Put(c, Text(sx, 11, muted), X(vx) - sx.Length * 3, PadT + ph + 8);
        }
        c.Children.Add(new Rectangle { Width = pw, Height = ph, Stroke = rule, StrokeThickness = 1, Fill = Brushes.Transparent, IsHitTestVisible = false, Margin = new Thickness(PadL, PadT, 0, 0) });

        // guhit ng regression (putol), hanggang sa loob lang ng plot
        if (r.HasFit)
        {
            double x1 = xmin, x2 = xmax;
            if (Math.Abs(r.Slope) > 1e-12)
            {
                double xa = (ymin - r.Intercept) / r.Slope, xb = (ymax - r.Intercept) / r.Slope;
                x1 = Math.Max(x1, Math.Min(xa, xb));
                x2 = Math.Min(x2, Math.Max(xa, xb));
            }
            if (x1 < x2)
                c.Children.Add(new Line
                {
                    X1 = X(x1), Y1 = Y(r.Slope * x1 + r.Intercept), X2 = X(x2), Y2 = Y(r.Slope * x2 + r.Intercept),
                    Stroke = muted, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 5, 3 }, IsHitTestVisible = false
                });
        }

        foreach (var p in pts)
        {
            Brush fill = p.Level == "Red" ? bad : p.Level == "Yellow" ? warn : ok;
            var dot = new Ellipse { Width = 10, Height = 10, Fill = fill, Stroke = Brushes.White, StrokeThickness = 0.8 };
            dot.ToolTip = $"Position {p.Pos}\nMaster {p.Master:0.###}\nActual {p.Actual:0.##}\n{p.Level}{(p.Note.Length > 0 ? " - " + p.Note : "")}";
            Put(c, dot, X(p.Master) - 5, Y(p.Actual) - 5);
        }

        string eq = $"R\u00B2 = {r.R2.ToString("0.####", Inv)}    Slope = {r.Slope.ToString("0.##", Inv)}    Intercept = {r.Intercept.ToString("0.##", Inv)}";
        Put(c, Text(eq, 12, ink), PadL, PadT - 24);

        return new Viewbox { Stretch = Stretch.Uniform, Child = c };
    }

    // ---------- link: buksan ang file / folder ----------

    private static void OpenPath(bool folder)
    {
        try
        {
            if (_currentPath.Length == 0 || !File.Exists(_currentPath))
            {
                MessageBox.Show("The file is not available yet.", "CLO1A", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (folder) Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _currentPath + "\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(_currentPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A master open", ex);
            MessageBox.Show("Cannot open: " + ex.Message, "CLO1A", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
