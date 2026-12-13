// FILE    : Dashboard/Clo1aLotPage.cs
// PURPOSE : CLO1A > Lot tracking. Kapareho ng layout ng BMWW > Lot tracking: filter bar, KPI cards, at sub-tabs na Rowbar (board / table) at Per shift.
// DEPENDS : Clo1aLot (Clo1aLotData.cs), Clo1aReader (lokal na kopya), Clo1aShift / DashShift, App.xaml (SideTabs), Theme.xaml (Card, ModernCombo, ModernGrid)
// VERSION : v1 | (nakaraan) | bago ang page; v2 | 2026-12-11 | layout ng BMWW Lot tracking (LOT-LAYOUT-01); hindi ginalaw ang pagbasa ng DAT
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

/// <summary>
/// CLO1A > Lot tracking: kapareho ng itsura ng BMWW > Lot tracking (Layout: filter bar sa taas, KPI cards, sub-tabs Rowbar | Per shift).
/// Rowbar: board na ONGOING | DONE | NEEDS ATTENTION (click ang card = lahat ng detalye) o TABLE VIEW (double-click ang row = detalye).
/// Read-only; binabasa ang lokal na kopya ng CLO1A_server_reader. Walang sinusulat sa server.
/// </summary>
public static class Clo1aLotPage
{
    private static readonly Dictionary<string, (string Sig, Clo1aLot? Lot)> Cache = new();
    private static readonly string[] States = { "ONGOING", "DONE", "NEEDS ATTENTION" };
    private static List<Clo1aLot> _lots = new();
    private static DashSettings _settings = null!;
    private static UniformGrid _kpis = null!;
    private static Grid _board = null!;
    private static ScrollViewer _boardScroll = null!;
    private static Border _tableCard = null!;
    private static DataGrid _table = null!;
    private static Button _viewToggle = null!;
    private static StackPanel _shiftCards = null!;
    private static TextBlock _count = null!;
    private static ComboBox _machine = null!, _status = null!, _shift = null!;
    private static DatePicker _date = null!;
    private static TextBox _wafer = null!;
    private static bool _busy;
    private static string _shown = "";

    // Isang linya ng table / shift card (record: puro string, para sa DataGrid binding)
    private sealed record Line(Clo1aLot Lot, string Date, string ShiftName, string Wafer, string Row, string Jig, string Machine,
        string Start, string End, string Mode, string Height, string Removal, string Status);

    private static readonly (string Head, string Path, double Min)[] RowbarColumns =
    {
        ("DATE", "Date", 110), ("WAFER", "Wafer", 100), ("ROW", "Row", 70), ("JIG", "Jig", 70), ("MACHINE NAME", "Machine", 130),
        ("START MEASURING TIME", "Start", 185), ("END MEASURING TIME", "End", 185), ("MODE", "Mode", 140),
        ("HEIGHT (\u00B5m)", "Height", 110), ("AVE REMOVAL (\u00B5m)", "Removal", 150), ("STATUS", "Status", 150),
    };

    private static readonly (string Head, string Path, double Min)[] ShiftColumns =
    {
        ("WAFER", "Wafer", 100), ("ROW", "Row", 70), ("MACHINE NAME", "Machine", 130), ("START", "Start", 185), ("END", "End", 185),
        ("MODE", "Mode", 140), ("HEIGHT (\u00B5m)", "Height", 110), ("AVE REMOVAL (\u00B5m)", "Removal", 150), ("STATUS", "Status", 150),
    };

    private static Brush Res(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    private static TextBlock Text(string s, double size = 12, bool bold = false, string brush = "InkBrush") =>
        new() { Text = s, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = Res(brush), TextWrapping = TextWrapping.Wrap };
    private static string Um(double? v, string format) => v == null ? "-" : v.Value.ToString(format) + " \u00B5m";
    private static string StateBrush(string s) => s == "ONGOING" ? "AccentBrush" : s == "DONE" ? "OkBrush" : "BadBrush";
    private static void UseStyle(FrameworkElement e, string key) { if (Application.Current.TryFindResource(key) is Style s) e.Style = s; }

    public static void Init(Panel host, DashSettings settings)
    {
        _settings = settings;

        // filter bar (kapareho ng BMWW: Machine, Status, ... Search wafer, bilang)
        var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        void Add(string label, Control c, double width)
        {
            var t = Text(label, 12);
            t.Margin = new Thickness(filters.Children.Count == 0 ? 0 : 14, 0, 8, 0); t.VerticalAlignment = VerticalAlignment.Center;
            c.Width = width; c.VerticalAlignment = VerticalAlignment.Center;
            filters.Children.Add(t); filters.Children.Add(c);
        }
        Add("Machine", _machine = new ComboBox(), 170);
        Add("Status", _status = new ComboBox { ItemsSource = new[] { "All", "ONGOING", "DONE", "NEEDS ATTENTION" }, SelectedIndex = 0 }, 160);
        Add("Date", _date = new DatePicker(), 140);
        Add("Shift", _shift = new ComboBox { ItemsSource = new[] { "All", "Morning", "Night" }, SelectedIndex = 0 }, 110);
        Add("Search wafer", _wafer = new TextBox { VerticalContentAlignment = VerticalAlignment.Center }, 160);
        _count = Text("", 12, false, "MutedBrush");
        _count.Margin = new Thickness(14, 0, 0, 0); _count.VerticalAlignment = VerticalAlignment.Center;
        filters.Children.Add(_count);
        foreach (var combo in new[] { _machine, _status, _shift }) UseStyle(combo, "ModernCombo");
        _machine.SelectionChanged += (_, _) => Render();
        _status.SelectionChanged += (_, _) => Render();
        _shift.SelectionChanged += (_, _) => Render();
        _date.SelectedDateChanged += (_, _) => Render();
        _wafer.TextChanged += (_, _) => Render();
        host.Children.Add(filters);

        _kpis = new UniformGrid { Rows = 1, Columns = 4, Margin = new Thickness(0, 0, -8, 10) };
        host.Children.Add(_kpis);

        var tabs = new TabControl { Margin = new Thickness(0, 4, 0, 0) };
        UseStyle(tabs, "SideTabs");
        tabs.Items.Add(new TabItem { Header = "Rowbar", Content = BuildRowbarTab() });
        tabs.Items.Add(new TabItem { Header = "Per shift", Content = BuildShiftTab() });
        host.Children.Add(tabs);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += async (_, _) => await UpdateAsync();
        host.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) { timer.Start(); _ = UpdateAsync(); }
            else timer.Stop();
        };
    }

    // ---------- Rowbar tab (ALL MEASURE ROWBAR: board o table) ----------

    private static FrameworkElement BuildRowbarTab()
    {
        var root = new Grid { Height = 440 };
        root.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new StackPanel { Margin = new Thickness(2, 0, 0, 8) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var title = new TextBlock { Text = "ALL MEASURE ROWBAR", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
        UseStyle(title, "SectionTitle");
        _viewToggle = new Button { Content = "TABLE VIEW", Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(14, 0, 0, 0), ToolTip = "Switch between the board and the table" };
        UseStyle(_viewToggle, "GhostButton");
        _viewToggle.Click += (_, _) => ToggleView();
        line.Children.Add(title); line.Children.Add(_viewToggle);
        head.Children.Add(line);
        head.Children.Add(Text("This view is read-only. Click a card (or double-click a table row) to see all the details of the lot.", 12, false, "MutedBrush"));
        root.Children.Add(head);

        _board = new Grid();
        for (int i = 0; i < States.Length; i++) _board.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _boardScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _board };
        Grid.SetRow(_boardScroll, 1);
        root.Children.Add(_boardScroll);

        _table = NewGrid(RowbarColumns);
        _tableCard = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(0, 0, 0, 6), Child = _table };
        UseStyle(_tableCard, "Card");
        Grid.SetRow(_tableCard, 1);
        root.Children.Add(_tableCard);
        return root;
    }

    private static void ToggleView()
    {
        bool toTable = _boardScroll.Visibility == Visibility.Visible;
        _boardScroll.Visibility = toTable ? Visibility.Collapsed : Visibility.Visible;
        _tableCard.Visibility = toTable ? Visibility.Visible : Visibility.Collapsed;
        _viewToggle.Content = toTable ? "BOARD VIEW" : "TABLE VIEW";
    }

    // ---------- Per shift tab ----------

    private static FrameworkElement BuildShiftTab()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        panel.SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
        var title = new TextBlock { Text = "PER SHIFT (all machines)", Margin = new Thickness(2, 10, 0, 8) };
        UseStyle(title, "SectionTitle");
        panel.Children.Add(title);
        _shiftCards = new StackPanel();
        panel.Children.Add(_shiftCards);
        return panel;
    }

    // ---------- table ----------

    private static DataGrid NewGrid((string Head, string Path, double Min)[] columns)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column,
            SelectionMode = DataGridSelectionMode.Single, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Double-click a row to see all the details of the lot",
        };
        UseStyle(grid, "ModernGrid");
        foreach (var c in columns)
            grid.Columns.Add(new DataGridTextColumn { Header = c.Head, Binding = new Binding(c.Path), Width = DataGridLength.Auto, MinWidth = c.Min, CanUserSort = false });

        // DONE = berde, ONGOING = pula (kapareho ng BMWW); NEEDS ATTENTION = matingkad na pula, puting text
        var rows = new Style(typeof(DataGridRow), Application.Current.TryFindResource("ModernRow") as Style);
        rows.Triggers.Add(StatusTrigger("DONE", "#262E7D4F", false));
        rows.Triggers.Add(StatusTrigger("ONGOING", "#33C0392B", false));
        rows.Triggers.Add(StatusTrigger("NEEDS ATTENTION", "#C0392B", true));
        if (Application.Current.TryFindResource("HoverRowBrush") is Brush hover)
        {
            var t = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            t.Setters.Add(new Setter(Control.BackgroundProperty, hover));
            rows.Triggers.Add(t);
        }
        if (Application.Current.TryFindResource("SelectRowBrush") is Brush select)
        {
            var t = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
            t.Setters.Add(new Setter(Control.BackgroundProperty, select));
            rows.Triggers.Add(t);
        }
        grid.RowStyle = rows;
        grid.MouseDoubleClick += (_, _) => { if (grid.SelectedItem is Line l) Open(l.Lot); };
        return grid;
    }

    private static DataTrigger StatusTrigger(string status, string hex, bool whiteText)
    {
        var t = new DataTrigger { Binding = new Binding("Status"), Value = status };
        t.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))));
        if (whiteText) t.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
        return t;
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

    private static Line ToLine(Clo1aLot l, ShiftTimesJson shifts)
    {
        var key = DashShift.KeyAt(l.Start, shifts).Split('|');
        return new Line(l, key[0], key[^1], l.Wafer, l.Row, l.Jig, l.Machine, l.Start.ToString("yyyy-MM-dd HH:mm:ss"), l.End.ToString("yyyy-MM-dd HH:mm:ss"),
            l.Mode + (l.Target.Length > 0 ? " / " + l.Target : ""), l.Height?.ToString("0.000") ?? "-", l.AveRemoval?.ToString("0.0000") ?? "-", l.Status);
    }

    private static void Render()
    {
        if (_board == null) return;
        var shifts = Clo1aShift.Load();
        var machine = _machine.SelectedItem as string ?? "All";
        var status = _status.SelectedItem as string ?? "All";
        var shift = _shift.SelectedItem as string ?? "All";
        var wafer = _wafer.Text.Trim();
        var shown = _lots.Select(l => ToLine(l, shifts)).Where(x =>
            (machine == "All" || x.Machine == machine)
            && (status == "All" || x.Status == status)
            && (_date.SelectedDate == null || x.Date == _date.SelectedDate.Value.ToString("yyyy-MM-dd"))
            && (shift == "All" || x.ShiftName == shift)
            && (wafer.Length == 0 || x.Wafer.Contains(wafer, StringComparison.OrdinalIgnoreCase))).ToList();

        _count.Text = $"{shown.Count} of {_lots.Count} lots  -  updated {DateTime.Now:HH:mm:ss}";

        // huwag muling buuin kapag walang nagbago (para hindi tumalon ang scroll)
        var sig = string.Join(";", shown.Select(x => $"{x.Lot.File}|{x.Lot.End.Ticks}|{x.Status}|{x.Mode}|{x.Removal}"));
        if (sig == _shown && _kpis.Children.Count > 0) return;
        _shown = sig;

        _kpis.Children.Clear();
        _kpis.Children.Add(Kpi("LOTS", shown.Count, null));
        _board.Children.Clear();
        for (int i = 0; i < States.Length; i++)
        {
            var items = shown.Where(x => x.Status == States[i]).ToList();
            bool attention = States[i] == "NEEDS ATTENTION";
            _kpis.Children.Add(Kpi(States[i], items.Count, attention ? (items.Count > 0 ? "BadBrush" : null) : StateBrush(States[i])));
            AddColumn(i, States[i], items);
        }

        _table.ItemsSource = shown;

        _shiftCards.Children.Clear();
        var groups = shown.GroupBy(x => (x.Date, x.ShiftName)).OrderByDescending(g => g.Key.Date).ThenByDescending(g => g.Key.ShiftName).Take(20).ToList();
        if (groups.Count == 0) _shiftCards.Children.Add(Text("No lot.", 12, false, "MutedBrush"));
        foreach (var g in groups) _shiftCards.Children.Add(ShiftCard(g.Key.Date, g.Key.ShiftName, g.OrderBy(x => x.Start).ToList()));
    }

    private static FrameworkElement Kpi(string label, int value, string? brushKey)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("MutedBrush") });
        var num = new TextBlock { Text = value.ToString(), FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 0), Foreground = Res("InkBrush") };
        if (brushKey != null) num.Foreground = Res(brushKey);
        sp.Children.Add(num);
        var card = new Border { Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0), Child = sp };
        UseStyle(card, "Card");
        return card;
    }

    private static Border Badge(string text, Brush bg) => new()
    {
        Background = bg, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 2),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.SemiBold },
    };

    private static void AddColumn(int col, string title, List<Line> items)
    {
        var list = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 8) };
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(Badge(items.Count.ToString(), Res(StateBrush(title))));
        list.Children.Add(head);
        if (items.Count == 0) list.Children.Add(new TextBlock { Text = "Nothing here.", Foreground = Res("MutedBrush"), Margin = new Thickness(4, 0, 0, 0) });
        foreach (var x in items.Take(100)) list.Children.Add(RowbarCard(x));

        var cell = new Border { Padding = new Thickness(10, 10, 10, 6), Margin = new Thickness(col == 0 ? 0 : 8, 0, 0, 0), Child = list };
        UseStyle(cell, "Card");
        Grid.SetColumn(cell, col);
        _board.Children.Add(cell);
    }

    // card ng rowbar: kapareho ng BMWW (may kulay na guhit sa kaliwa, hover, click = detalye)
    private static FrameworkElement RowbarCard(Line x)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"{(x.Row.Length > 0 ? "Row " + x.Row : "-")}  \u00B7  {(x.Wafer.Length > 0 ? x.Wafer : "-")}", FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = $"{x.Machine}  \u00B7  {x.Start}", Foreground = Res("MutedBrush"), FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });
        sp.Children.Add(new TextBlock { Text = $"Height {x.Height}  \u00B7  Ave removal {x.Removal}", FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        var badges = new WrapPanel();
        badges.Children.Add(Badge(x.Status, Res(StateBrush(x.Status))));
        badges.Children.Add(Badge(x.Mode, Res("BarMutedBrush")));
        sp.Children.Add(badges);

        var card = new Border
        {
            Background = Brushes.Transparent, BorderBrush = Res(StateBrush(x.Status)), BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand, Child = sp, ToolTip = "Click to see all the details of this lot",
        };
        var hover = Application.Current.TryFindResource("SubtleBrush") as Brush ?? Brushes.Transparent;
        card.MouseEnter += (_, _) => card.Background = hover;
        card.MouseLeave += (_, _) => card.Background = Brushes.Transparent;
        card.MouseLeftButtonUp += (_, _) => Open(x.Lot);
        return card;
    }

    private static FrameworkElement ShiftCard(string date, string shiftName, List<Line> items)
    {
        var body = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 8) };
        head.Children.Add(new TextBlock { Text = $"{date}  \u00B7  {shiftName}", FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(Badge(items.Count + (items.Count == 1 ? " lot" : " lots"), Res("AccentBrush")));
        head.Children[1].SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
        body.Children.Add(head);

        var grid = NewGrid(ShiftColumns);
        ScrollViewer.SetVerticalScrollBarVisibility(grid, ScrollBarVisibility.Disabled);      // ang page ang nag-i-scroll, hindi ang bawat table
        grid.ItemsSource = items;
        body.Children.Add(grid);

        var card = new Border { Padding = new Thickness(10, 10, 10, 8), Margin = new Thickness(0, 0, 0, 10), Child = body };
        UseStyle(card, "Card");
        return card;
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
