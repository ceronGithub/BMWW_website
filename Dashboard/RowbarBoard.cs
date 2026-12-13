using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Lot tracking > Rowbar: board na 3 column (ONGOING | DONE | NEEDS ATTENTION). View lang; walang sinusulat sa server.
/// Isang column lang ang bawat rowbar: ONGOING muna (kahit may babala, badge lang); sa hindi ongoing, NEEDS ATTENTION (OUT OF LIMIT, OUT OF LIMIT, TAG na Incomplete / Re-measure / Rework / On hold,
/// o FOR CONTINUE na alarm), kung wala, ayon sa Status. Ang pag-click ng card ay nagbubukas ng RowbarDetailWindow (lahat ng detalye).
/// Ang dating table (LotsGrid) ay nandoon pa rin; may toggle sa Rowbar tab.
/// </summary>
public sealed class RowbarBoardView
{
    private static readonly string[] AttentionTags = { "Incomplete", "Re-measure", "Rework", "On hold" };
    private string _sig = "\u0001";

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public static List<string> Why(LotRowVm r)
    {
        var why = new List<string>();
        if (r.OverdueShown) why.Add("OVER TIME");
        if (r.AverageOut) why.Add("OUT OF LIMIT");
        if (AttentionTags.Contains(r.Tag, StringComparer.OrdinalIgnoreCase)) why.Add(r.Tag.ToUpperInvariant());
        if (r.AlarmText == "FOR CONTINUE") why.Add("FOR CONTINUE");
        return why;
    }

    public void Render(Panel host, IReadOnlyList<LotRowVm> shown, IReadOnlyList<LotRowVm> all, ShiftTimesJson shifts, Action<LotRowVm> onPick)
    {
        var ordered = shown.OrderByDescending(x => x.StartTime).ToList();
        var ongoing = new List<LotRowVm>(); var done = new List<LotRowVm>(); var attn = new List<LotRowVm>();
        foreach (var r in ordered)
        {
            if (r.Status == "ONGOING") ongoing.Add(r);          // may ongoing = laging nasa ONGOING column (ang babala ay badge sa card)
            else if (Why(r).Count > 0) attn.Add(r);
            else done.Add(r);
        }

        // PREVIOUS: ang talagang na-measure lang sa DS ng araw na ito (night shift: DS ng parehong petsa ng shift)
        var dsDay = DashShift.KeyNow(shifts).Split('|')[0];
        var previous = PreviousOf(ordered, all)
            .Where(r => r.Status == "DONE" && !r.Tag.Equals("Incomplete", StringComparison.OrdinalIgnoreCase))
            .Where(r => LotGroupsView.ShiftOf(r.StartTime, shifts) == ("Morning", dsDay))
            .ToList();
        WaferLimitUi.MarkPerWafer(previous);

        var sig = string.Join(";", ordered.Concat(previous).Select(r => $"{r.Key}:{r.StatusText}:{r.AlarmText}:{r.Tag}:{r.Average}:{r.AverageOut}:{r.Operator}:{r.BarType}:{r.End}:{r.Note}"));
        if (sig == _sig) return;                           // huwag muling iguhit kung walang nagbago (2 s ang refresh)
        _sig = sig;

        var grid = new Grid();
        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddColumn(grid, 0, "ONGOING", "AccentBrush", ongoing, onPick);
        AddColumn(grid, 1, "DONE", "OkBrush", done, onPick);
        AddColumn(grid, 2, "NEEDS ATTENTION", "BadBrush", attn, onPick);
        AddColumn(grid, 3, "PREVIOUS LOT MEASUREMENT", "BarMutedBrush", previous, onPick, true);
        host.Children.Clear();
        host.Children.Add(grid);
    }

    /// <summary>
    /// PREVIOUS LOT MEASUREMENT: mas naunang rowbar ng parehong wafer (lahat ng machine; sinasala sa DS ngayon sa Render) ng kasalukuyang lot:
    /// ang mga ONGOING, at sa machine na walang ONGOING, ang pinakahuling lot nito. Kada rowbar ang AVERAGE (hindi pinagsasama).
    /// </summary>
    private static List<LotRowVm> PreviousOf(List<LotRowVm> newestFirst, IReadOnlyList<LotRowVm> all)
    {
        var current = newestFirst.GroupBy(r => r.Machine, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => g.Any(r => r.Status == "ONGOING") ? g.Where(r => r.Status == "ONGOING") : g.Take(1))
            .Where(r => r.Wafer.Length > 0)
            .ToList();
        var keys = new HashSet<string>(current.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
        return all
            .Where(r => !keys.Contains(r.Key) && current.Any(c => c.Wafer.Equals(r.Wafer, StringComparison.OrdinalIgnoreCase) && r.StartTime < c.StartTime))
            .OrderByDescending(r => r.StartTime)
            .ToList();
    }

    private static void AddColumn(Grid grid, int col, string title, string brushKey, List<LotRowVm> rows, Action<LotRowVm> onPick, bool showAverage = false)
    {
        var list = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 8) };
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = Res("MutedBrush"), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new Border
        {
            Background = Res(brushKey), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(8, 0, 0, 0),
            Child = new TextBlock { Text = rows.Count.ToString(CultureInfo.InvariantCulture), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold }
        });
        list.Children.Add(head);
        if (rows.Count == 0) list.Children.Add(new TextBlock { Text = "Nothing here.", Foreground = Res("MutedBrush"), Margin = new Thickness(4, 0, 0, 0) });
        foreach (var r in rows) list.Children.Add(Card(r, onPick, showAverage));

        var cell = new Border { Style = (Style)Application.Current.FindResource("Card"), Padding = new Thickness(10, 10, 10, 6), Margin = new Thickness(col == 0 ? 0 : 8, 0, col == 2 ? 0 : 0, 0), Child = list };
        Grid.SetColumn(cell, col);
        grid.Children.Add(cell);
    }

    private static FrameworkElement Card(LotRowVm r, Action<LotRowVm> onPick, bool showAverage)
    {
        var sp = new StackPanel();
        var l1 = new StackPanel { Orientation = Orientation.Horizontal };
        l1.Children.Add(new TextBlock { Text = $"{(r.RowbarNo.Length > 0 ? r.RowbarNo + r.Block : "-")}  \u00B7  {(r.Wafer.Length > 0 ? r.Wafer : "-")}", FontWeight = FontWeights.SemiBold });
        sp.Children.Add(l1);
        sp.Children.Add(new TextBlock { Text = $"{r.Machine}  \u00B7  {r.Start}", Foreground = Res("MutedBrush"), FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });

        if (showAverage)
            sp.Children.Add(new TextBlock { Text = "AVERAGE " + (r.AverageValue.HasValue ? r.Average : "-"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });

        var badges = new WrapPanel();
        badges.Children.Add(Badge(r.StatusText, r.StatusBrush));
        foreach (var w in Why(r))
            badges.Children.Add(Badge(w, w == "OUT OF LIMIT" || w == "INCOMPLETE" || w == "FOR CONTINUE" ? Res("BadBrush") : new SolidColorBrush(Color.FromRgb(0xE6, 0x7E, 0x22))));
        sp.Children.Add(badges);

        var stripe = r.StatusBrush;
        var card = new Border
        {
            Background = Brushes.Transparent, BorderBrush = stripe, BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6), Cursor = System.Windows.Input.Cursors.Hand, Child = sp,
            ToolTip = "Click to see all the details of this rowbar"
        };
        var hover = Application.Current.TryFindResource("SubtleBrush") as Brush ?? Brushes.Transparent;
        card.MouseEnter += (_, _) => card.Background = hover;
        card.MouseLeave += (_, _) => card.Background = Brushes.Transparent;
        card.MouseLeftButtonUp += (_, _) => onPick(r);
        return card;
    }

    private static Border Badge(string text, Brush bg) => new()
    {
        Background = bg, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 2),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.SemiBold }
    };
}

/// <summary>Dialog na nagpapakita ng LAHAT ng detalye ng isang rowbar (read-only). Esc = isara.</summary>
public sealed class RowbarDetailWindow : Window
{
    public RowbarDetailWindow(LotRowVm r, Action<string>? openImage)
    {
        Title = $"Rowbar {r.RowbarNo}{r.Block}  \u00B7  {r.Machine}";
        Width = 520; Height = 640; MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };

        var root = new Grid { Margin = new Thickness(22, 18, 22, 18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        head.Children.Add(new TextBlock { Text = $"{(r.LotUnit.Length > 0 ? r.LotUnit : "UNKNOWN")}  \u00B7  rowbar {r.RowbarNo}{r.Block}", FontSize = 17, FontWeight = FontWeights.SemiBold });
        var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        chips.Children.Add(Chip(r.StatusText, r.StatusBrush));
        foreach (var w in RowbarBoardView.Why(r)) chips.Children.Add(Chip(w, Res("BadBrush")));
        head.Children.Add(chips);
        Grid.SetRow(head, 0); root.Children.Add(head);

        var body = new StackPanel();
        void Sec(string t) => body.Children.Add(new TextBlock { Text = t, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("MutedBrush"), Margin = new Thickness(0, 12, 0, 4) });
        void Line(string k, string v) => body.Children.Add(Pair(k, v));
        string Num(double? d) => d.HasValue ? d.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "-";

        Sec("LOT");
        Line("Date", r.Date); Line("Lot unit", r.LotUnit); Line("Wafer", r.Wafer); Line("Rowbar no.", r.RowbarNo); Line("Block", r.Block);
        Line("Meas. no.", r.MeasNoText); Line("Barcode", r.RawBarcode); Line("Group", r.Group);
        Sec("MEASUREMENT");
        Line("Machine", r.Machine); Line("Start measuring time", r.Start); Line("End measuring time", r.End);
        Line("Status", r.StatusText); Line("Alarm", r.AlarmText);
        if (r.TypicalMinutes > 0) Line("Typical time", r.TypicalMinutes.ToString("0.#", CultureInfo.InvariantCulture) + " min");
        Sec("RESULT");
        Line("Average", r.Average);
        Line("Limits (UCL / CL / LCL)", r.Limit == null || r.Limit.IsEmpty ? "not set for this wafer" : $"{Num(r.Limit.Ucl)} / {Num(r.Limit.Cl)} / {Num(r.Limit.Lcl)}");
        Line("Out of limit", r.AverageOut ? "YES" : "no");
        Sec("PEOPLE AND REMARKS");
        Line("Operator", r.Operator); Line("Bar type", r.BarType); Line("Tag", r.Tag);
        if (r.TagBy.Length > 0) Line("Tag set by", r.TagBy);
        Line("Remarks", r.Note);
        if (r.IsPrevious) Line("From", r.PrevFrom);
        Sec("SOURCE");
        Line("Row id", r.Id);
        Line("Image", r.HasImage ? r.ImagePath : "none");
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Grid.SetRow(scroll, 1); root.Children.Add(scroll);

        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        if (r.HasImage && openImage != null)
        {
            var img = new Button { Content = "VIEW IMAGE", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 100, Margin = new Thickness(0, 0, 8, 0) };
            img.Click += (_, _) => openImage(r.ImagePath);
            foot.Children.Add(img);
        }
        var close = new Button { Content = "CLOSE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 100, IsDefault = true, IsCancel = true };
        close.Click += (_, _) => Close();                       // modeless ang window (Show): hindi nagsasara ang IsCancel lang
        foot.Children.Add(close);
        Grid.SetRow(foot, 2); root.Children.Add(foot);
        Content = root;
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private static Border Chip(string text, Brush bg) => new()
    {
        Background = bg, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 4),
        Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold }
    };

    private static FrameworkElement Pair(string k, string v)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new TextBlock { Text = k, Foreground = Res("MutedBrush") });
        var val = new TextBlock { Text = string.IsNullOrWhiteSpace(v) ? "-" : v, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(val, 1);
        g.Children.Add(val);
        return g;
    }
}
