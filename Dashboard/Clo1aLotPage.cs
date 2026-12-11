using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>CLO1A > Lot tracking: bilang, filter, at Rowbar board (ONGOING / DONE / NEEDS ATTENTION). Binabasa ang lokal na kopya ng CLO1A_server_reader.</summary>
public static class Clo1aLotPage
{
    private static readonly Dictionary<string, (string Sig, Clo1aLot? Lot)> Cache = new();
    private static readonly string[] States = { "ONGOING", "DONE", "NEEDS ATTENTION" };
    private static List<Clo1aLot> _lots = new();
    private static DashSettings _settings = null!;
    private static WrapPanel _kpis = null!;
    private static UniformGrid _board = null!;
    private static ComboBox _machine = null!, _shift = null!;
    private static DatePicker _date = null!;
    private static TextBox _wafer = null!;
    private static bool _busy;
    private static string _shown = "";

    private static Brush Res(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    private static TextBlock Text(string s, double size = 12, bool bold = false, string brush = "InkBrush") =>
        new() { Text = s, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(brush), TextWrapping = TextWrapping.Wrap };
    private static string Um(double? v, string format) => v == null ? "-" : v.Value.ToString(format) + " \u00B5m";
    private static string StateBrush(string s) => s == "ONGOING" ? "AccentBrush" : s == "DONE" ? "OkBrush" : "BadBrush";

    public static void Init(Panel host, DashSettings settings)
    {
        _settings = settings;
        host.Children.Add(Text("Lot tracking", 18, true));
        _kpis = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        host.Children.Add(_kpis);

        var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        void Add(string label, Control c, double width)
        {
            var t = Text(label, 12, false, "MutedBrush");
            t.Margin = new Thickness(0, 0, 6, 0); t.VerticalAlignment = VerticalAlignment.Center;
            c.Width = width; c.Margin = new Thickness(0, 0, 14, 4);
            filters.Children.Add(t); filters.Children.Add(c);
        }
        Add("Machine", _machine = new ComboBox(), 140);
        Add("Date", _date = new DatePicker(), 140);
        Add("Shift", _shift = new ComboBox { ItemsSource = new[] { "All", "Morning", "Night" }, SelectedIndex = 0 }, 100);
        Add("Wafer", _wafer = new TextBox(), 140);
        _machine.SelectionChanged += (_, _) => Render();
        _shift.SelectionChanged += (_, _) => Render();
        _date.SelectedDateChanged += (_, _) => Render();
        _wafer.TextChanged += (_, _) => Render();
        host.Children.Add(filters);

        _board = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Top };
        host.Children.Add(_board);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += async (_, _) => await UpdateAsync();
        host.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) { timer.Start(); _ = UpdateAsync(); }
            else timer.Stop();
        };
    }

    private static List<Clo1aLot> Load()
    {
        var found = new List<Clo1aLot>();
        if (!Directory.Exists(Clo1aReader.CacheDir)) return found;
        foreach (var machineDir in Directory.GetDirectories(Clo1aReader.CacheDir))
        {
            var lotDir = Path.Combine(machineDir, "LOT");
            if (!Directory.Exists(lotDir)) continue;
            foreach (var file in Directory.GetFiles(lotDir, "*.DAT", SearchOption.AllDirectories))
            {
                if (file.EndsWith("_RV.DAT", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var a = new FileInfo(file);
                    var b = new FileInfo(file[..^4] + "_RV.DAT");
                    var sig = $"{a.Length}|{a.LastWriteTimeUtc.Ticks}|{(b.Exists ? b.Length : 0)}";
                    if (!Cache.TryGetValue(file, out var c) || c.Sig != sig)
                    {
                        var lot = Clo1aLot.Read(file);
                        if (lot != null)
                        {
                            // folder ng machine at server path na pinanggalingan
                            lot.Machine = Path.GetFileName(machineDir);
                            lot.Folder = Path.Combine(Path.GetFileName(machineDir), Path.GetDirectoryName(Path.GetRelativePath(lotDir, file)) ?? "");
                        }
                        Cache[file] = c = (sig, lot);
                    }
                    if (c.Lot != null) found.Add(c.Lot);
                }
                catch (Exception ex) { DashLog.Error("CLO1A lot read " + Path.GetFileName(file), ex); }
            }
        }
        // iisang run na nakopya sa dalawang date folder (lampas hatinggabi): ang pinakabago lang
        var lots = found.GroupBy(l => (l.Machine, l.Wafer, l.Row, l.Start)).Select(g => g.OrderByDescending(l => l.LastWrite).First()).ToList();
        Clo1aLot.SetStatus(lots, DateTime.Now);
        return lots.OrderByDescending(l => l.Start).ToList();
    }

    /// <summary>FOCUS-01: mga key (machine|wafer|row|start) ng lot na ONGOING ngayon, mula sa lokal na kopya ng CLO1A reader. Para sa background na pagtingin; hindi ginagalaw ang screen.</summary>
    public static HashSet<string> OngoingKeys()
    {
        lock (Cache)
            return Load().Where(l => l.Status == "ONGOING").Select(l => l.Machine + "|" + l.Wafer + "|" + l.Row + "|" + l.Start.Ticks).ToHashSet();
    }

    private static async Task UpdateAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _lots = await Task.Run(() => { lock (Cache) return Load(); });      // FOCUS-01: iisang basa lang sa Cache (may background na tumitingin ng ongoing)
            var machines = new[] { "All" }.Concat(_lots.Select(l => l.Machine).Distinct().OrderBy(m => m)).ToList();
            if (_machine.ItemsSource is not List<string> old || !old.SequenceEqual(machines))
            {
                var pick = _machine.SelectedItem as string;
                _machine.ItemsSource = machines;
                _machine.SelectedItem = pick != null && machines.Contains(pick) ? pick : "All";
            }
            Render();
        }
        catch (Exception ex) { DashLog.Error("CLO1A lot tracking", ex); }
        finally { _busy = false; }
    }

    private static void Render()
    {
        if (_board == null) return;
        var shifts = Clo1aShift.Load();
        var machine = _machine.SelectedItem as string ?? "All";
        var shift = _shift.SelectedItem as string ?? "All";
        var wafer = _wafer.Text.Trim();
        var shown = _lots.Where(l =>
        {
            var key = DashShift.KeyAt(l.Start, shifts).Split('|');
            return (machine == "All" || l.Machine == machine)
                && (_date.SelectedDate == null || key[0] == _date.SelectedDate.Value.ToString("yyyy-MM-dd"))
                && (shift == "All" || key[^1] == shift)
                && (wafer.Length == 0 || l.Wafer.Contains(wafer, StringComparison.OrdinalIgnoreCase));
        }).ToList();

        // huwag muling buuin kapag walang nagbago (para hindi tumalon ang scroll)
        var sig = string.Join(";", shown.Select(l => $"{l.File}|{l.End.Ticks}|{l.Status}|{l.Mode}|{l.AveRemoval}"));
        if (sig == _shown && _kpis.Children.Count > 0) return;
        _shown = sig;

        _kpis.Children.Clear();
        _kpis.Children.Add(Kpi("LOTS", shown.Count, "InkBrush"));
        _board.Children.Clear();
        foreach (var state in States)
        {
            var items = shown.Where(l => l.Status == state).ToList();
            _kpis.Children.Add(Kpi(state, items.Count, StateBrush(state)));
            var column = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            column.Children.Add(Text($"{state} ({items.Count})", 13, true, StateBrush(state)));
            foreach (var lot in items.Take(100)) column.Children.Add(CardOf(lot));
            if (items.Count == 0) column.Children.Add(Text("No lot", 12, false, "MutedBrush"));
            _board.Children.Add(column);
        }
    }

    private static Border Box(UIElement child)
    {
        var b = new Border { Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 8, 8, 0), Child = child };
        if (Application.Current.TryFindResource("Card") is Style s) b.Style = s;
        return b;
    }

    private static Border Kpi(string label, int value, string brush)
    {
        var p = new StackPanel { MinWidth = 110 };
        p.Children.Add(Text(label, 11, false, "MutedBrush"));
        p.Children.Add(Text(value.ToString(), 22, true, brush));
        return Box(p);
    }

    private static StackPanel Details(Clo1aLot l)
    {
        var p = new StackPanel();
        p.Children.Add(Text($"{l.Wafer}, Row {l.Row} ({l.Status})", 14, true, StateBrush(l.Status)));
        p.Children.Add(Text($"{l.Machine}, Jig {l.Jig}"));
        p.Children.Add(Text($"{l.Start:MM/dd HH:mm:ss} to {l.End:HH:mm:ss}", 12, false, "MutedBrush"));
        p.Children.Add(Text($"Mode: {l.Mode} / {l.Target}"));
        p.Children.Add(Text("Height: " + Um(l.Height, "0.000")));
        p.Children.Add(Text("Ave removal: " + Um(l.AveRemoval, "0.0000")));
        return p;
    }

    private static Border CardOf(Clo1aLot lot)
    {
        var card = Box(Details(lot));
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => Open(lot);
        return card;
    }

    private static void Open(Clo1aLot lot)
    {
        try
        {
            var top = Details(lot);
            top.Children.Add(Text(string.Join("\n", lot.Steps.Select(s => $"{s.At?.ToString("HH:mm:ss") ?? "-"}   {s.Mode} / {s.Target}")), 12, false, "MutedBrush"));

            var folder = new Button { Content = "Open DAT folder", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) };
            if (Application.Current.TryFindResource("GhostButton") is Style gs) folder.Style = gs;
            var error = Text("", 12, false, "BadBrush");
            folder.Click += (_, _) =>
            {
                var path = Path.Combine(Clo1aReader.GetServerPath(_settings.ServerPath), "CLO1A", lot.Folder);
                try
                {
                    if (!Directory.Exists(path)) { error.Text = "Folder cannot be reached: " + path; return; }
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                }
                catch (Exception ex) { DashLog.Error("CLO1A lot open folder", ex); error.Text = ex.Message; }
            };
            top.Children.Add(folder);
            top.Children.Add(error);

            var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column };
            foreach (var (head, path) in new[] { ("SENSOR", "No"), ("RESISTANCE (ohm)", "Res"), ("HEIGHT (\u00B5m)", "Hgt"), ("REMOVAL (\u00B5m)", "Rem") })
                grid.Columns.Add(new DataGridTextColumn { Header = head, Binding = new Binding(path), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            grid.ItemsSource = lot.Res.Select((r, i) => new
            {
                No = i + 1,
                Res = r.ToString("0.00"),
                Hgt = lot.Hgt[i].ToString("0.0000"),
                Rem = i < lot.Rem.Length ? lot.Rem[i].ToString("0.0000") : "-",
                Bad = Clo1aLot.IsBadSensor(r),
            }).ToList();
            grid.LoadingRow += (_, e) =>
            {
                dynamic row = e.Row.Item;
                if (row.Bad) e.Row.Background = Res("WarnSoftBrush");
                else e.Row.ClearValue(Control.BackgroundProperty);
            };

            var root = new DockPanel { Margin = new Thickness(16) };
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            root.Children.Add(grid);
            var window = new Window
            {
                Title = $"{lot.Wafer} Row {lot.Row}", Width = 640, Height = 720, Content = root,
                Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            };
            window.SetResourceReference(Control.BackgroundProperty, "PanelBrush");
            window.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
            window.ShowDialog();
        }
        catch (Exception ex) { DashLog.Error("CLO1A lot details", ex); }
    }
}
