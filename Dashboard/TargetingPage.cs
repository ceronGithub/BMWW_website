using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dashboard;

/// <summary>
/// Targeting page ng Dashboard (galing sa Excel / PPT ng dHDC targeting). Sub-tabs: Parameter record | Abnormal handle | CLO1A ELG_R | KPIV / KPOV | bMWW &amp; HW intro.
/// Konektado sa Lot tracking: ang Wafer No (unang 5 character) ay itinutugma sa Group / Barcode ng mga lot, kaya may LOTS column at listahan ng lot ng wafer.
/// Ang Parameter record at Abnormal handle ay editable (SAVE = [Server]\targeting\targeting.json); ang iba ay reference lang.
/// </summary>
public static class TargetingPage
{
    private static DashSettings _settings = null!;
    private static TargetingData _data = new();
    private static TargetingReference _ref = new();
    private static IReadOnlyCollection<LotRowVm> _lots = Array.Empty<LotRowVm>();
    private static bool _built;
    private static DataGrid _recGrid = null!, _abGrid = null!, _ppcsGrid = null!, _cloGrid = null!;
    private static StackPanel _recDetail = null!, _abDetail = null!;
    private static TextBlock _recStatus = null!, _abStatus = null!;
    private static string _recFilter = "", _abFilter = "";

    // mga metric na lumalabas sa detail ng piniling record (galing sa Excel)
    private static readonly string[] RecMetrics =
    {
        "blk counts", "ABS angle target", "ABS Angle Target top 2 layer offset", "Hr mean offset", "Hr sigma", "HW Target", "Hw mean offset", "Hw sigma",
        "Hw top two layer target offset(+/-0.005)", "QST yield", "WP EWAC mean offset(nm)", "WP EWAC sigma normal?", "2PTL EWAC mean offset(nm)",
        "2PTL EWAC sigma normal?", "2PML EWAC mean offset(nm)", "2PML EWAC sigma normal?", "Final 结果 sign by Sr. Eng'r", "Approve by"
    };
    private static readonly string[] AbMetrics =
    {
        "ABS angle target", "ABS Angle Target top 2 layer offset", "Hr mean offset", "Hr sigma", "HW Target", "Hw mean offset", "Hw sigma",
        "Hw top two layer target offset(+/-0.005)", "QST yield", "WP EWAC mean offset(nm)", "2PTL EWAC mean offset(nm)", "2PML EWAC mean offset(nm)",
        "WP EWAC sigma normal?", "2PTL EWAC sigma normal?", "2PML EWAC sigma normal?", "Final 结果 sign by Sr. Eng'r", "Approve by"
    };

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;
    private static Style? St(string key) => Application.Current.TryFindResource(key) as Style;

    /// <summary>Unang 5 character ng Wafer No (H5A324 / H3A522A -> H5A32); ito ang Group ng lot sa Lot tracking.</summary>
    private static string Wafer5(string w)
    {
        w = (w ?? "").Trim().ToUpperInvariant();
        return w.Length >= 5 ? w[..5] : w;
    }

    private static List<LotRowVm> LotsOf(string wafer)
    {
        var k = Wafer5(wafer);
        if (k.Length < 5) return new();
        return _lots.Where(l => !l.IsPrevious && ((l.Group ?? "").Trim().Equals(k, StringComparison.OrdinalIgnoreCase)
                                                   || (l.Barcode ?? "").StartsWith(k, StringComparison.OrdinalIgnoreCase)
                                                   || (l.Wafer ?? "").Equals(k, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    private static string LotsLabel(string wafer)
    {
        var ls = LotsOf(wafer);
        if (ls.Count == 0) return Wafer5(wafer).Length < 5 ? "" : "none";
        int ong = ls.Count(l => l.Status == "ONGOING");
        return ls.Count + " lot" + (ls.Count > 1 ? "s" : "") + (ong > 0 ? " (" + ong + " ongoing)" : "");
    }

    // ================= public =================

    public static void Init(Panel host, DashSettings settings)
    {
        _settings = settings;
        _data = TargetingStore.Load(settings);
        _ref = TargetingStore.LoadReference();
        host.Children.Clear();
        var tabs = new TabControl { Style = St("PillTabs"), Margin = new Thickness(0, 8, 0, 0) };
        tabs.Items.Add(new TabItem { Header = "Parameter record", Content = BuildRecords() });
        tabs.Items.Add(new TabItem { Header = "Abnormal handle", Content = BuildAbnormal() });
        tabs.Items.Add(new TabItem { Header = "CLO1A ELG_R", Content = BuildClo1a() });
        tabs.Items.Add(new TabItem { Header = "KPIV / KPOV", Content = BuildKp() });
        tabs.Items.Add(new TabItem { Header = "bMWW & HW intro", Content = BuildSlides() });
        host.Children.Add(tabs);
        _built = true;
        Update(_lots);
    }

    /// <summary>Tinatawag kada refresh ng Dashboard: ina-update ang LOTS column ayon sa Lot tracking.</summary>
    public static void Update(IReadOnlyCollection<LotRowVm> lots)
    {
        _lots = lots;
        if (!_built) return;
        _recGrid.IsReadOnly = _abGrid.IsReadOnly = ViewerMode.BmwwViewer;       // VW-03: viewer PC = basa lang
        foreach (var r in _data.Records) r.LotsText = LotsLabel(r.WaferNo);
        foreach (var a in _data.Abnormal) a.LotsText = LotsLabel(a.WaferNo);
        foreach (var d in _ref.PpcsDeltaH) d.LotsText = LotsLabel(d.Wafer);
        foreach (var d in _ref.Clo1aDeltaH) d.LotsText = LotsLabel(d.Wafer);
        if (_recGrid.SelectedItem is TargetRecord tr) RefreshLots(_recDetail, tr.WaferNo);
        if (_abGrid.SelectedItem is AbnormalRecord ar) RefreshLots(_abDetail, ar.WaferNo);
    }

    // ================= building blocks =================

    private static DataGridTextColumn Col(string header, string path, double width = 0, bool ro = false, bool wrap = false)
    {
        var c = new DataGridTextColumn { Header = header, Binding = new Binding(path) { Mode = ro ? BindingMode.OneWay : BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus }, IsReadOnly = ro };
        c.Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Auto);
        if (wrap)
        {
            var ts = new Style(typeof(TextBlock));
            ts.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            ts.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            c.ElementStyle = ts;
            var es = new Style(typeof(TextBox));
            es.Setters.Add(new Setter(TextBox.TextWrappingProperty, TextWrapping.Wrap));
            es.Setters.Add(new Setter(TextBox.AcceptsReturnProperty, true));
            c.EditingElementStyle = es;
        }
        return c;
    }

    /// <summary>VW-03: sa viewer PC, ipinapakita ang mensahe sa status at hindi ginagawa ang edit.</summary>
    private static bool ViewerBlocked(TextBlock status)
    {
        if (!ViewerMode.BmwwViewer) return false;
        status.Text = ViewerMode.ReadOnlyMessage;
        return true;
    }

    private static DataGrid DGrid(bool readOnly)
    {
        var g = new DataGrid { AutoGenerateColumns = false, IsReadOnly = readOnly, SelectionMode = DataGridSelectionMode.Extended, CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column, MaxHeight = 420 };
        var rs = St("ModernRow");
        if (rs != null) g.RowStyle = rs;
        return g;
    }

    private static Border CardOf(UIElement child, double pad = 0)
    {
        var b = new Border { Child = child, Padding = new Thickness(pad), Margin = new Thickness(0, 0, 0, 10) };
        var st = St("Card");
        if (st != null) b.Style = st;
        return b;
    }

    private static TextBlock Muted(string text, double top = 0) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(2, top, 0, 6) };
    private static TextBlock Title(string text) => new() { Text = text, Style = St("SectionTitle"), Margin = new Thickness(2, 6, 0, 4) };

    private static Button Btn(string text, string style, RoutedEventHandler click)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 5, 14, 5) };
        var st = St(style);
        if (st != null) b.Style = st;
        b.Click += click;
        return b;
    }

    private static void ShowDetail(StackPanel host, string wafer, Dictionary<string, string> extra, string[] keys)
    {
        host.Children.Clear();
        host.Children.Add(Title("DETAIL  \u00B7  wafer " + (string.IsNullOrWhiteSpace(wafer) ? "-" : wafer)));
        var wrap = new WrapPanel();
        foreach (var k in keys.Concat(extra.Keys.Where(x => !keys.Contains(x))))
        {
            var tb = new TextBox { Width = 150, Text = extra.TryGetValue(k, out var v) ? v : "", Margin = new Thickness(0, 2, 10, 8), ToolTip = k };
            var key = k;
            tb.TextChanged += (_, _) => { if (string.IsNullOrEmpty(tb.Text)) extra.Remove(key); else extra[key] = tb.Text; };
            var sp = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
            sp.Children.Add(new TextBlock { Text = k, FontSize = 11, Foreground = Res("MutedBrush", Brushes.Gray), MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = k });
            sp.Children.Add(tb);
            wrap.Children.Add(sp);
        }
        host.Children.Add(wrap);

        var lotsHost = new StackPanel();
        host.Children.Add(lotsHost);
        RefreshLots(host, wafer, true);
    }

    /// <summary>Lot tracking link: mga lot ng wafer. Nire-render lang kapag may nagbago (hindi nagagambala ang pag-type sa detail).</summary>
    private static void RefreshLots(StackPanel host, string wafer, bool force = false)
    {
        if (host.Children.Count == 0 || host.Children[^1] is not StackPanel lotsHost) return;
        var ls = LotsOf(wafer).OrderByDescending(l => l.StartTime).ToList();
        var sig = wafer + "|" + string.Join(";", ls.Select(l => l.Key + "=" + l.StatusText + "=" + l.Average + "=" + l.Tag));
        if (!force && (lotsHost.Tag as string) == sig) return;
        lotsHost.Tag = sig;
        lotsHost.Children.Clear();
        lotsHost.Children.Add(Title("LOT TRACKING  \u00B7  " + (ls.Count == 0 ? "walang lot na tugma sa wafer na ito" : ls.Count + " lot(s)")));
        if (ls.Count == 0) return;
        var g = DGrid(true); g.MaxHeight = 200;
        g.Columns.Add(Col("Machine", nameof(LotRowVm.Machine), 120, true));
        g.Columns.Add(Col("Barcode", nameof(LotRowVm.Barcode), 150, true));
        g.Columns.Add(Col("Status", nameof(LotRowVm.StatusText), 150, true));
        g.Columns.Add(Col("Tag", nameof(LotRowVm.Tag), 130, true));
        g.Columns.Add(Col("Start", nameof(LotRowVm.Start), 150, true));
        g.Columns.Add(Col("Average", nameof(LotRowVm.Average), 90, true));
        g.ItemsSource = ls;
        lotsHost.Children.Add(g);
    }

    private static ICollectionView Filtered<T>(DataGrid g, IEnumerable<T> src, Func<T, string> hay, Func<string> filter)
    {
        var v = CollectionViewSource.GetDefaultView(src);
        v.Filter = o => { var f = filter(); return f.Length == 0 || (o is T t && hay(t).Contains(f, StringComparison.OrdinalIgnoreCase)); };
        g.ItemsSource = v;
        return v;
    }

    private static TextBox SearchBox(Action<string> onChange)
    {
        var tb = new TextBox { Width = 220, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0), ToolTip = "Search" };
        tb.TextChanged += (_, _) => onChange(tb.Text.Trim());
        return tb;
    }

    private static string IsoWeek() => "WK" + ISOWeek.GetWeekOfYear(DateTime.Today).ToString("00");

    // ================= Parameter record =================

    private static UIElement BuildRecords()
    {
        var root = new StackPanel { Margin = new Thickness(0, 6, 10, 0) };
        root.Children.Add(Muted("Targeting parameter record (DHDC key parameter update). Ang Wafer No ay konektado sa Lot tracking (LOTS column at listahan sa DETAIL). Edit sa table, tapos SAVE."));
        _recGrid = DGrid(false);
        _recGrid.Columns.Add(Col("WK", nameof(TargetRecord.Wk), 70));
        _recGrid.Columns.Add(Col("Date", nameof(TargetRecord.Date), 100));
        _recGrid.Columns.Add(Col("Document", nameof(TargetRecord.Document), 90));
        _recGrid.Columns.Add(Col("ENW/Flow No", nameof(TargetRecord.FlowNo), 100));
        _recGrid.Columns.Add(Col("Request by", nameof(TargetRecord.RequestBy), 90));
        _recGrid.Columns.Add(Col("Parameter type", nameof(TargetRecord.ParamType), 110));
        _recGrid.Columns.Add(Col("Project", nameof(TargetRecord.Project), 90));
        _recGrid.Columns.Add(Col("Wafer No", nameof(TargetRecord.WaferNo), 100));
        _recGrid.Columns.Add(Col("LOTS", nameof(TargetRecord.LotsText), 120, true));
        _recGrid.Columns.Add(Col("Layer", nameof(TargetRecord.LayerNo), 60));
        _recGrid.Columns.Add(Col("Change description", nameof(TargetRecord.Description), 220, false, true));
        _recGrid.Columns.Add(Col("Was", nameof(TargetRecord.Was), 70));
        _recGrid.Columns.Add(Col("Is", nameof(TargetRecord.Is), 70));
        _recGrid.Columns.Add(Col("Operator", nameof(TargetRecord.Operator), 90));
        _recGrid.Columns.Add(Col("Checker", nameof(TargetRecord.Checker), 90));
        _recGrid.Columns.Add(Col("Remark", nameof(TargetRecord.Remark), 160, false, true));
        var view = Filtered(_recGrid, _data.Records, r => string.Join(" ", r.Wk, r.Date, r.Document, r.FlowNo, r.RequestBy, r.ParamType, r.Project, r.WaferNo, r.Description, r.Remark), () => _recFilter);
        _recDetail = new StackPanel();
        _recGrid.SelectionChanged += (_, _) => { if (_recGrid.SelectedItem is TargetRecord t) ShowDetail(_recDetail, t.WaferNo, t.Extra, RecMetrics); };

        _recStatus = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush", Brushes.Gray) };
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = Res("InkBrush", Brushes.Black) });
        bar.Children.Add(SearchBox(s => { _recFilter = s; view.Refresh(); }));
        bar.Children.Add(Btn("ADD", "GreenButton", (_, _) =>
        {
            if (ViewerBlocked(_recStatus)) return;
            var r = new TargetRecord { Wk = IsoWeek(), Date = DateTime.Today.ToString("yyyy-MM-dd") };
            _data.Records.Add(r); view.Refresh(); _recGrid.SelectedItem = r; _recGrid.ScrollIntoView(r);
        }));
        bar.Children.Add(Btn("DELETE SELECTED", "GhostButton", (_, _) =>
        {
            if (ViewerBlocked(_recStatus)) return;
            var sel = _recGrid.SelectedItems.OfType<TargetRecord>().ToList();
            if (sel.Count == 0) return;
            if (MessageBox.Show("Delete " + sel.Count + " record(s)?", "Targeting", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (var r in sel) _data.Records.Remove(r);
            view.Refresh();
        }));
        bar.Children.Add(Btn("SAVE", "GreenButton", (_, _) => SaveAll(_recStatus)));
        bar.Children.Add(_recStatus);
        root.Children.Add(bar);
        root.Children.Add(CardOf(_recGrid, 0));
        root.Children.Add(CardOf(_recDetail, 12));
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }

    private static void SaveAll(TextBlock status)
    {
        if (ViewerBlocked(status)) return;
        _recGrid.CommitEdit(DataGridEditingUnit.Row, true);
        _abGrid.CommitEdit(DataGridEditingUnit.Row, true);
        status.Text = TargetingStore.Save(_settings, _data) ? "Saved  \u00B7  " + TargetingStore.PathOf(_settings) : "Save failed (see dashboard.log)";
    }

    // ================= Abnormal handle =================

    private static UIElement BuildAbnormal()
    {
        var root = new StackPanel { Margin = new Thickness(0, 6, 10, 0) };
        root.Children.Add(Muted("Abnormal handle record (hal. angle lock ratio out of spec, relax spec). Konektado rin sa Lot tracking sa pamamagitan ng Wafer No."));
        _abGrid = DGrid(false);
        _abGrid.Columns.Add(Col("WK", nameof(AbnormalRecord.Wk), 70));
        _abGrid.Columns.Add(Col("Date", nameof(AbnormalRecord.Date), 90));
        _abGrid.Columns.Add(Col("Abnormal description", nameof(AbnormalRecord.Description), 240, false, true));
        _abGrid.Columns.Add(Col("Type", nameof(AbnormalRecord.AbnormalType), 100));
        _abGrid.Columns.Add(Col("Project", nameof(AbnormalRecord.Project), 90));
        _abGrid.Columns.Add(Col("Wafer No", nameof(AbnormalRecord.WaferNo), 100));
        _abGrid.Columns.Add(Col("LOTS", nameof(AbnormalRecord.LotsText), 120, true));
        _abGrid.Columns.Add(Col("Block", nameof(AbnormalRecord.BlockNo), 60));
        _abGrid.Columns.Add(Col("SPME countermeasure", nameof(AbnormalRecord.Countermeasure), 160, false, true));
        _abGrid.Columns.Add(Col("Layer", nameof(AbnormalRecord.LayerNo), 60));
        _abGrid.Columns.Add(Col("Operator", nameof(AbnormalRecord.Operator), 90));
        _abGrid.Columns.Add(Col("Restored to normal?", nameof(AbnormalRecord.Restored), 120));
        _abGrid.Columns.Add(Col("Checker", nameof(AbnormalRecord.Checker), 90));
        _abGrid.Columns.Add(Col("Remark", nameof(AbnormalRecord.Remark), 160, false, true));
        var view = Filtered(_abGrid, _data.Abnormal, a => string.Join(" ", a.Wk, a.Date, a.Description, a.AbnormalType, a.Project, a.WaferNo, a.Countermeasure, a.Remark), () => _abFilter);
        _abDetail = new StackPanel();
        _abGrid.SelectionChanged += (_, _) => { if (_abGrid.SelectedItem is AbnormalRecord a) ShowDetail(_abDetail, a.WaferNo, a.Extra, AbMetrics); };

        _abStatus = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush", Brushes.Gray) };
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = Res("InkBrush", Brushes.Black) });
        bar.Children.Add(SearchBox(s => { _abFilter = s; view.Refresh(); }));
        bar.Children.Add(Btn("ADD", "GreenButton", (_, _) =>
        {
            if (ViewerBlocked(_abStatus)) return;
            var r = new AbnormalRecord { Wk = IsoWeek(), Date = DateTime.Today.ToString("yyyy-MM-dd") };
            _data.Abnormal.Add(r); view.Refresh(); _abGrid.SelectedItem = r; _abGrid.ScrollIntoView(r);
        }));
        bar.Children.Add(Btn("DELETE SELECTED", "GhostButton", (_, _) =>
        {
            if (ViewerBlocked(_abStatus)) return;
            var sel = _abGrid.SelectedItems.OfType<AbnormalRecord>().ToList();
            if (sel.Count == 0) return;
            if (MessageBox.Show("Delete " + sel.Count + " record(s)?", "Targeting", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (var r in sel) _data.Abnormal.Remove(r);
            view.Refresh();
        }));
        bar.Children.Add(Btn("SAVE", "GreenButton", (_, _) => SaveAll(_abStatus)));
        bar.Children.Add(_abStatus);
        root.Children.Add(bar);
        root.Children.Add(CardOf(_abGrid, 0));
        root.Children.Add(CardOf(_abDetail, 12));
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }

    // ================= CLO1A ELG_R Master preparation =================

    private static UIElement BuildClo1a()
    {
        var root = new StackPanel { Margin = new Thickness(0, 6, 10, 0) };
        root.Children.Add(Title("CLO1A ELG_R MASTER PREPARATION PROCESS"));
        var steps = new StackPanel();
        int i = 1;
        foreach (var s in _ref.StepsNew)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var n = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Res("AccentBrush", Brushes.SteelBlue), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = Left() };
            n.Child = new TextBlock { Text = (i++).ToString(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(n, 0);
            var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Res("InkBrush", Brushes.Black), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(t, 1);
            row.Children.Add(n); row.Children.Add(t);
            steps.Children.Add(row);
        }
        if (_ref.StepNote.Length > 0)
            steps.Children.Add(new TextBlock { Text = "NOTE (step 2): " + _ref.StepNote, TextWrapping = TextWrapping.Wrap, Foreground = Res("AccentBrush", Brushes.SteelBlue), FontWeight = FontWeights.SemiBold, Margin = new Thickness(34, 4, 0, 0) });
        root.Children.Add(CardOf(steps, 16));

        if (_ref.StepsOld.Count > 0)
        {
            var old = new StackPanel();
            int j = 1;
            foreach (var s in _ref.StepsOld) old.Children.Add(new TextBlock { Text = (j++) + ".  " + s, TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 0, 0, 4) });
            root.Children.Add(new Expander { Header = "Previous version (OLD)", Content = old, Margin = new Thickness(2, 0, 0, 10), Foreground = Res("InkBrush", Brushes.Black) });
        }

        root.Children.Add(Title("PPCS Delta_H (new)"));
        _ppcsGrid = DeltaGrid(_ref.PpcsDeltaH);
        root.Children.Add(CardOf(_ppcsGrid, 0));
        root.Children.Add(Title("CLO1A Delta_H (new)"));
        _cloGrid = DeltaGrid(_ref.Clo1aDeltaH);
        root.Children.Add(CardOf(_cloGrid, 0));
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }

    private static HorizontalAlignment Left() => HorizontalAlignment.Left;

    private static DataGrid DeltaGrid(List<DeltaHRow> rows)
    {
        var g = DGrid(true); g.MaxHeight = 300;
        g.Columns.Add(Col("Wafer No", nameof(DeltaHRow.Wafer), 100, true));
        g.Columns.Add(Col("LOTS", nameof(DeltaHRow.LotsText), 120, true));
        g.Columns.Add(Col("Machine", nameof(DeltaHRow.Machine), 80, true));
        g.Columns.Add(Col("Row", nameof(DeltaHRow.Row), 50, true));
        g.Columns.Add(Col("Control no", nameof(DeltaHRow.Control), 200, true));
        g.Columns.Add(Col("Parameter", nameof(DeltaHRow.Param), 90, true));
        g.Columns.Add(Col("OK", nameof(DeltaHRow.Ok), 40, true));
        g.Columns.Add(Col("VALUE_1 ... VALUE_n", nameof(DeltaHRow.Values), 900, true));
        g.ItemsSource = rows;
        return g;
    }

    // ================= KPIV / KPOV =================

    private static UIElement BuildKp()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 10, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        string filter = "";
        var g = DGrid(true); g.MaxHeight = double.PositiveInfinity;
        var combo = new ComboBox { Width = 200, Margin = new Thickness(0, 0, 14, 0) };
        var cs = St("ModernCombo"); if (cs != null) combo.Style = cs;
        combo.Items.Add("SSEB"); combo.Items.Add("AMP"); combo.Items.Add("Column dictionary");
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(14, 0, 0, 0) };

        void Load()
        {
            g.Columns.Clear();
            ICollectionView v;
            if (combo.SelectedIndex == 2)
            {
                g.Columns.Add(Col("Column", nameof(ColRow.Column), 260, true));
                g.Columns.Add(Col("Description", nameof(ColRow.Description), 600, true, true));
                v = CollectionViewSource.GetDefaultView(_ref.Columns);
                v.Filter = o => filter.Length == 0 || (o is ColRow c && (c.Column + " " + c.Description).Contains(filter, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                var src = combo.SelectedIndex == 1 ? _ref.Amp : _ref.Sseb;
                g.Columns.Add(Col("Process", nameof(KpRow.Process), 80, true));
                g.Columns.Add(Col("Sub process", nameof(KpRow.Sub), 90, true));
                g.Columns.Add(Col("KPIV", nameof(KpRow.Kpiv), 250, true));
                g.Columns.Add(Col("KPOV", nameof(KpRow.Kpov), 250, true));
                g.Columns.Add(Col("KPOV explanation", nameof(KpRow.Explain), 260, true, true));
                g.Columns.Add(Col(combo.SelectedIndex == 1 ? "Impact QST / AMP" : "Impact DP / SSEB", nameof(KpRow.Impact), 380, true, true));
                v = CollectionViewSource.GetDefaultView(src);
                v.Filter = o => filter.Length == 0 || (o is KpRow k && string.Join(" ", k.Process, k.Sub, k.Kpiv, k.Kpov, k.Explain, k.Impact).Contains(filter, StringComparison.OrdinalIgnoreCase));
            }
            g.ItemsSource = v;
            count.Text = v.Cast<object>().Count() + " rows";
        }

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Table", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = Res("InkBrush", Brushes.Black) });
        bar.Children.Add(combo);
        bar.Children.Add(new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = Res("InkBrush", Brushes.Black) });
        bar.Children.Add(SearchBox(s => { filter = s; if (g.ItemsSource is ICollectionView cv) { cv.Refresh(); count.Text = cv.Cast<object>().Count() + " rows"; } }));
        bar.Children.Add(count);
        combo.SelectionChanged += (_, _) => Load();
        combo.SelectedIndex = 0;
        Grid.SetRow(bar, 0);
        var card = CardOf(g, 0); card.Margin = new Thickness(0);
        Grid.SetRow(card, 1);
        root.Children.Add(bar); root.Children.Add(card);
        root.Height = 560;
        return root;
    }

    // ================= bMWW & HW intro (slides) =================

    private static UIElement BuildSlides()
    {
        const int Total = 30;
        int idx = 1;
        var root = new StackPanel { Margin = new Thickness(0, 6, 10, 0) };
        root.Children.Add(Muted("BMWW and HW targeting introduction (dHDC system, flow generations 0 to 3). Pindot ang PREV / NEXT o ang mga arrow key."));
        var img = new Image { Stretch = Stretch.Uniform, MaxHeight = 640, HorizontalAlignment = HorizontalAlignment.Center };
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(6, 0, 0, 0) };
        void Show()
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri($"pack://application:,,,/Targeting/slides/s-{idx:00}.jpg", UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.EndInit();
                img.Source = bi;
            }
            catch (Exception ex) { DashLog.Error("Targeting slide " + idx, ex); img.Source = null; }
            label.Text = idx + " / " + Total;
        }
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(Btn("PREV", "GhostButton", (_, _) => { idx = idx <= 1 ? Total : idx - 1; Show(); }));
        bar.Children.Add(Btn("NEXT", "GreenButton", (_, _) => { idx = idx >= Total ? 1 : idx + 1; Show(); }));
        bar.Children.Add(label);
        root.Children.Add(bar);
        root.Children.Add(CardOf(img, 8));
        root.Focusable = true;
        root.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Right) { idx = idx >= Total ? 1 : idx + 1; Show(); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.Left) { idx = idx <= 1 ? Total : idx - 1; Show(); e.Handled = true; }
        };
        root.MouseDown += (_, _) => root.Focus();
        Show();
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }
}
