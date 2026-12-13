using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dashboard;

/// <summary>
/// Per shift: isang table kada SHIFT + PETSA sa ilalim ng Lot tracking. Nasa loob ang lahat ng wafer at lahat ng machine sa shift na iyon
/// (ibang-iba sa group table na kada wafer at kada machine). Naka-filter ayon sa Lot tracking filters. View lang ito; walang sinusulat sa server.
/// Ang pagtukoy ng shift ay kapareho ng group tables (LotGroupsView.ShiftOf).
/// Combined: ang mga group table (kada wafer at kada machine) ay nasa loob na ng shift card nila (isang table na lang kada group, may AVERAGE, BAR TYPE at TAG),
/// kaya wala nang hiwalay na Groups section.
/// </summary>
public sealed class LotShiftView
{
    private const bool LaneChart = true;                // true = overview + lane kada group (layout 7); false = dating iisang chart ng shift
    private static readonly bool ViewOnly = true;       // improvement #9: basahan lang ang Per shift (walang MODIFY / BAR TYPE / TAG / operator prompt)
    private const int MaxShown = 30;                     // mabigat ang daan-daang DataGrid; ang mas luma ay makikita sa filter
    private readonly Dictionary<string, bool> _open = new(StringComparer.OrdinalIgnoreCase);     // bukas/sara na pinili ng user
    private static IReadOnlyList<LotRowVm> _allRows = Array.Empty<LotRowVm>();                  // S5-03: lahat ng lot ng lahat ng machine; pinagkukunan ng PREVIOUS ng wafer

    public sealed record ShiftGrp(string Key, string Shift, string Day, List<LotRowVm> Rows);

    public static List<ShiftGrp> Build(IEnumerable<LotRowVm> rows, ShiftTimesJson shifts)
    {
        var map = new Dictionary<string, ShiftGrp>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows.OrderBy(x => x.StartTime))
        {
            var (shift, day) = LotGroupsView.ShiftOf(r.StartTime, shifts);
            var key = day + "|" + shift;
            if (!map.TryGetValue(key, out var g)) map[key] = g = new ShiftGrp(key, shift, day, new List<LotRowVm>());
            g.Rows.Add(r);
        }
        return map.Values.OrderByDescending(g => g.Rows.Max(x => x.StartTime)).ToList();     // pinakabago sa taas
    }

    public void Render(StackPanel host, IReadOnlyList<LotRowVm> all, IReadOnlyList<LotRowVm> shown, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged)
    {
        groupsView.Track(all, shifts);                   // NEW chip ng mga group
        _allRows = all;
        groupsView.ClearCards();
        var groups = Build(shown, shifts);
        int hidden = Math.Max(0, groups.Count - MaxShown);
        if (hidden > 0) groups = groups.Take(MaxShown).ToList();
        host.Children.Clear();
        foreach (var g in groups)
        {
            FillOperators(g);
            if (ShiftDialogs.TryGetValue(g.Key, out var shiftWin)) shiftWin.Fill(BuildShiftDialogBody(g, shifts, owner, onChanged));
            var sg = g;
            foreach (var grp in LotGroupsView.Build(sg.Rows, shifts))      // bukas na dialog ng group = bagong laman
                groupsView.RefreshDialog(LotGroupsView.WithPrevious(grp, all, shifts), owner, onChanged, gp => BuildGrid(sg, gp.Rows, true));
        }
        if (groups.Count > 0) host.Children.Add(BuildTimeline(groups, shifts, groupsView, owner, onChanged));          // Layout 7: Timeline
        var muted = (Brush)Application.Current.FindResource("MutedBrush");
        if (hidden > 0)
            host.Children.Add(new TextBlock { Text = $"Showing the latest {MaxShown} shifts ({hidden} older hidden). Use the filters or Search wafer to find older ones.", Foreground = muted, Margin = new Thickness(4, 0, 0, 8) });
        if (groups.Count == 0)
            host.Children.Add(new TextBlock { Text = "No shifts yet.", Foreground = muted, Margin = new Thickness(4, 0, 0, 8) });
    }

    private string _selected = "";                                                  // napiling shift sa listahan (master-detail)
    private readonly Dictionary<string, bool> _groupOpen = new(StringComparer.OrdinalIgnoreCase);     // bukas/sara ng group accordion

    /// <summary>Master-detail: sa kaliwa ang listahan ng shift, sa kanan ang mga group (accordion) ng napiling shift.</summary>
    private FrameworkElement BuildMasterDetail(List<ShiftGrp> groups, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged)
    {
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        if (!groups.Any(x => x.Key == _selected))
            _selected = (groups.FirstOrDefault(x => x.Rows.Any(r => r.Status == "ONGOING")) ?? groups[0]).Key;

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 });
        var list = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        var detail = new Border { VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(detail, 1);
        var items = new Dictionary<string, Border>();

        void ShowDetail()
        {
            var g = groups.First(x => x.Key == _selected);
            groupsView.ClearCards();
            detail.Child = BuildCard(g, shifts, groupsView, owner, onChanged, true);
        }
        void Paint()
        {
            foreach (var (key, b) in items)
            {
                bool sel = key == _selected;
                b.Background = sel ? R("AccentSoftBrush") : R("PanelBrush");
                b.BorderBrush = sel ? R("AccentBrush") : R("CardEdgeBrush");
            }
        }

        foreach (var g in groups)
        {
            var key = g.Key;
            int done = g.Rows.Count(r => r.Status == "DONE");
            int ongoing = g.Rows.Count(r => r.Status == "ONGOING");
            int outN = g.Rows.Count(r => r.AverageOut);
            int machines = g.Rows.Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            bool isNew = LotGroupsView.Build(g.Rows, shifts).Any(x => groupsView.IsNew(x.Key));

            var line1 = new StackPanel { Orientation = Orientation.Horizontal };
            line1.Children.Add(new TextBlock { Text = $"{g.Shift} | {g.Day}", FontWeight = FontWeights.SemiBold, FontSize = 13 });
            if (isNew)
                line1.Children.Add(new Border
                {
                    Background = R("BadBrush"), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(8, 0, 0, 0),
                    Child = new TextBlock { Text = "NEW", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 10 },
                });
            var line2 = new TextBlock { Foreground = R("MutedBrush"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            line2.Inlines.Add($"{g.Rows.Count} lots  \u00B7  {machines} {(machines == 1 ? "machine" : "machines")}  \u00B7  {done} DONE");
            if (ongoing > 0) line2.Inlines.Add(new System.Windows.Documents.Run($"  \u00B7  {ongoing} ONGOING") { Foreground = R("WarnBrush") });
            if (outN > 0) line2.Inlines.Add(new System.Windows.Documents.Run($"  \u00B7  {outN} OUT") { Foreground = R("BadBrush"), FontWeight = FontWeights.SemiBold });
            var inner = new StackPanel();
            inner.Children.Add(line1);
            inner.Children.Add(line2);
            var item = new Border
            {
                Child = inner, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 6), Cursor = System.Windows.Input.Cursors.Hand,
            };
            item.MouseLeftButtonUp += (_, _) => { if (_selected == key) return; _selected = key; ShowDetail(); Paint(); };
            items[key] = item;
            list.Children.Add(item);
        }
        root.Children.Add(list);
        root.Children.Add(detail);
        ShowDetail();
        Paint();
        return root;
    }

    private readonly HashSet<string> _seenShifts = new(StringComparer.OrdinalIgnoreCase);       // animation: isang beses lang kada shift (hindi inuulit sa bawat refresh)

    /// <summary>Timeline: lahat ng shift sa isang patayong linya (pinakabago sa taas). Bawat shift ay card na may mga group (chart + table, kasama ang previous). Bukas ang pinakabago.</summary>
    private FrameworkElement BuildTimeline(List<ShiftGrp> groups, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged)
    {
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        var root = new StackPanel();
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            var card = BuildCard(g, shifts, groupsView, owner, onChanged, false, i == 0);
            var item = new Grid();
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 });
            item.Children.Add(new Border { Width = 2, Background = R("CardEdgeBrush"), HorizontalAlignment = HorizontalAlignment.Center });
            item.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 12, Height = 12, Fill = R("AccentBrush"), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 0, 0),
            });
            Grid.SetColumn(card, 1);
            item.Children.Add(card);
            if (_seenShifts.Add(g.Key)) FadeIn(item, i);
            root.Children.Add(item);
        }
        return root;
    }

    /// <summary>Animation: lumilitaw (fade) at umaangat nang bahagya. Ang sunod-sunod na item ay may kaunting delay.</summary>
    private static void FadeIn(FrameworkElement el, int index)
    {
        var tt = new TranslateTransform(0, 14);
        el.RenderTransform = tt;
        el.Opacity = 0;
        var delay = TimeSpan.FromMilliseconds(Math.Min(index, 8) * 70);
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)) { BeginTime = delay });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(350)) { BeginTime = delay, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Accordion ng isang group (wafer + machine): header na may UCL / CL / LCL at bilang ng OUT; sa loob ang limits editor, chart at table na may VS LIMITS gauge.</summary>
    private FrameworkElement BuildGroupAccordion(ShiftGrp g, LotGroupsView.Grp grp, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged, bool modifyPanel = false)
    {
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        string Num(double? v) => v.HasValue ? v.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : "-";
        bool known = grp.LotUnit != "UNKNOWN";
        var limit = known ? WaferLimitStore.Read(grp.SenderDir, grp.LotUnit) : new WaferLimit();
        WaferLimitUi.Mark(grp.Rows, limit);
        int outN = grp.Rows.Count(r => r.AverageOut);
        int done = grp.Rows.Count(r => r.Status == "DONE");
        int ongoing = grp.Rows.Count(r => r.Status == "ONGOING");
        bool isNew = groupsView.IsNew(grp.Key);
        var latest = grp.Rows.Where(r => !r.IsPrevious).ToList();          // S5-03: ang previous ay hindi nagpapabukas ng group
        int previousN = grp.Rows.Count - latest.Count;
        bool isOpen = _groupOpen.TryGetValue(grp.Key, out var chosen) ? chosen : (isNew || latest.Any(r => r.Status == "ONGOING" || r.AverageOut));

        var toggle = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Width = 30, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Show / hide the limits, chart and table of this group" };
        var title = new TextBlock
        {
            Text = $"{grp.LotUnit} | {grp.Machine} | {grp.Date}", FontWeight = FontWeights.SemiBold, FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand,
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(toggle);
        head.Children.Add(title);
        if (isNew)
            head.Children.Add(new Border
            {
                Background = R("BadBrush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 1, 9, 1), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "NEW", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 },
            });
        if (!limit.IsEmpty)
        {
            var chip = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            chip.Inlines.Add(new System.Windows.Documents.Run("UCL " + Num(limit.Ucl)) { Foreground = R("BadBrush") });
            chip.Inlines.Add("   ");
            chip.Inlines.Add(new System.Windows.Documents.Run("CL " + Num(limit.Cl)) { Foreground = R("OkBrush") });
            chip.Inlines.Add("   ");
            chip.Inlines.Add(new System.Windows.Documents.Run("LCL " + Num(limit.Lcl)) { Foreground = R("BadBrush") });
            head.Children.Add(new Border
            {
                Child = chip, BorderBrush = R("CardEdgeBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var sum = new TextBlock { Foreground = R("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        sum.Inlines.Add((previousN > 0 ? $"{grp.Rows.Count} lots ({latest.Count} latest + {previousN} previous)" : $"{grp.Rows.Count} lots") + $"  \u00B7  {done} DONE" + (ongoing > 0 ? $"  \u00B7  {ongoing} ONGOING" : ""));
        if (outN > 0) sum.Inlines.Add(new System.Windows.Documents.Run($"  \u00B7  {outN} OUT OF LIMIT") { Foreground = R("BadBrush"), FontWeight = FontWeights.SemiBold });
        sum.Inlines.Add("  \u00B7  " + LotGroupsView.ExcelStamp(grp));          // S5-03b: kailan huling na-update ang Excel ng group
        sum.ToolTip = "Excel file of this group (updated by BMWW):\n" + LotGroupsView.ExcelPath(grp);
        head.Children.Add(sum);

        var bodyHost = new Border { Margin = new Thickness(0, 6, 0, 0) };
        FrameworkElement? body = null;
        void Show()
        {
            if (isOpen && body == null)
            {
                if (!modifyPanel) body = LotGroupsView.BuildBody(grp, owner, onChanged, x => BuildGrid(g, x.Rows, true), chartLeft: true);
                else
                {
                    // layout 25: table sa kaliwa, MODIFY panel sa kanan ng BAWAT group (laging kasama ng table kahit mag-scroll)
                    var (pnl, pick) = BuildModifyPanel(g);
                    var inner = LotGroupsView.BuildBody(grp, owner, onChanged, x => BuildGrid(g, x.Rows, true, false, pick), chartLeft: true);
                    var wrap = new Grid();
                    wrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 });
                    wrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
                    wrap.Children.Add(inner);
                    Grid.SetColumn(pnl, 1);
                    wrap.Children.Add(pnl);
                    body = wrap;
                }
            }
            bodyHost.Child = isOpen ? body : null;
            toggle.Content = isOpen ? "\u25BE" : "\u25B8";
        }
        void Toggle() { isOpen = !isOpen; _groupOpen[grp.Key] = isOpen; Show(); }
        Show();
        toggle.Click += (_, _) => Toggle();
        title.MouseLeftButtonUp += (_, _) => Toggle();

        var box = new StackPanel();
        box.Children.Add(head);
        box.Children.Add(bodyHost);
        var card = new Border
        {
            Child = box, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 4, 0, 6),
            Background = Application.Current.TryFindResource("SubtleBrush") as Brush, BorderBrush = Application.Current.TryFindResource("CardEdgeBrush") as Brush, BorderThickness = new Thickness(1),
        };
        card.MouseLeftButtonUp += (_, _) => { if (groupsView.MarkSeen(grp.Key)) onChanged(); };
        groupsView.RegisterCard(grp.Key, card);
        try { BMWW.ButtonIcons.Apply(card); } catch { /* icon lang; ligtas laktawan */ }
        return card;
    }

    private FrameworkElement BuildCard(ShiftGrp g, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged, bool detail = false, bool openDefault = false)
    {
        int done = g.Rows.Count(r => r.Status == "DONE");
        int ongoing = g.Rows.Count(r => r.Status == "ONGOING");
        int machines = g.Rows.Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var groupList = LotGroupsView.Build(g.Rows, shifts).Select(x => LotGroupsView.WithPrevious(x, _allRows, shifts)).ToList();     // S5-03: kasama ang previous ng wafer
        // ang shift na may ONGOING (o may NEW na group) ang bukas sa umpisa; ang pinili ng user ang nananatili kahit mag-refresh
        bool isOpen = detail || (_open.TryGetValue(g.Key, out var chosen) ? chosen : (openDefault || ongoing > 0 || groupList.Any(x => groupsView.IsNew(x.Key))));

        var toggle = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Width = 30, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Show / hide the table of this shift" };
        var title = new TextBlock
        {
            Text = $"{g.Shift} | {g.Day}", FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        var summary = new TextBlock
        {
            Text = $"{g.Rows.Count} lots  \u00B7  {machines} {(machines == 1 ? "machine" : "machines")}  \u00B7  {groupList.Count} {(groupList.Count == 1 ? "group" : "groups")}  \u00B7  {done} DONE" + (ongoing > 0 ? $"  \u00B7  {ongoing} ONGOING" : ""),
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 6) };
        if (!detail) head.Children.Add(toggle);          // master-detail: laging bukas ang napiling shift
        head.Children.Add(title);
        head.Children.Add(summary);
        var spark = BuildSparkline(g.Rows);          // layout 18: mini trend ng average ng shift + average + bilang ng OUT
        if (spark != null) head.Children.Add(spark);
        var openShift = new Button { Content = "MODIFY", MinWidth = 76, Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(14, 0, 0, 0), ToolTip = "Modify this shift in a window: the Operator, Bar type, Remarks and Tag of every rowbar, with the limits (UCL / CL / LCL) and chart of every wafer and machine" };
        openShift.Click += (_, _) => ShowShiftDialog(g, shifts, owner, onChanged);
        if (!ViewOnly) head.Children.Add(openShift);

        // OPEN FILE LOCATION at EXPORT: katabi ng MODIFY. (Inalis na ang RENAME button.) Isang group = diretso; marami = lalabas ang listahan ng group ng shift
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        Button ToolBtn(string text, string tip, Action<LotGroupsView.Grp> act)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(8, 0, 0, 0), ToolTip = tip };
            b.Click += (_, _) =>
            {
                if (groupList.Count == 0) return;
                if (groupList.Count == 1) { act(groupList[0]); return; }
                var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach (var gp in groupList)
                {
                    var x = gp;
                    var mi = new MenuItem { Header = $"{x.LotUnit} | {x.Machine} | {x.Date}" };
                    mi.Click += (_, _) => act(x);
                    menu.Items.Add(mi);
                }
                menu.IsOpen = true;
            };
            return b;
        }
        tools.Children.Add(ToolBtn("OPEN FILE LOCATION", "Open the folder of the group's Excel file in File Explorer", gp => LotGroupsView.OpenGroupLocation(gp, owner)));
        tools.Children.Add(ToolBtn("EXPORT TO EXCEL", "Export the group (with previous data of the wafer) to an Excel file you choose", gp => GroupExcelExport.Export(gp, owner)));      // S5-03e
        try { BMWW.ButtonIcons.Apply(tools); } catch { /* icon lang; ligtas laktawan */ }
        head.Children.Add(tools);

        var bodyHost = new Border();
        FrameworkElement? body = null;
        void Show()
        {
            if (isOpen && body == null) body = BuildBody(g, groupList, shifts, groupsView, owner, onChanged);
            bodyHost.Child = isOpen ? body : null;
            toggle.Content = isOpen ? "\u25BE" : "\u25B8";
        }
        void Toggle() { isOpen = !isOpen; _open[g.Key] = isOpen; Show(); }
        Show();
        toggle.Click += (_, _) => Toggle();
        title.MouseLeftButtonUp += (_, _) => { if (!detail) Toggle(); };

        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        box.Children.Add(head);
        box.Children.Add(bodyHost);
        return new Border { Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(8), Child = box, Background = (Brush)Application.Current.FindResource("PanelBrush"), Margin = new Thickness(0, 0, 0, 10) };
    }

    /// <summary>Layout 18 (sparkline rows): maliit na linya ng average ng mga lot ng shift (ayon sa oras ng start), ang average ng shift at ang bilang ng OUT. View lang; walang ginagalaw sa data.</summary>
    private static FrameworkElement? BuildSparkline(List<LotRowVm> rows)
    {
        var vals = rows.Where(r => r.AverageValue.HasValue).OrderBy(r => r.StartTime).Select(r => r.AverageValue!.Value).ToList();
        if (vals.Count == 0) return null;
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        const double W = 90, H = 22;
        double mn = vals.Min(), span = vals.Max() - mn;
        if (span < 1e-12) span = 1;
        var canvas = new Canvas { Width = W, Height = H, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var pts = new PointCollection();
        for (int i = 0; i < vals.Count; i++)
            pts.Add(new Point(vals.Count == 1 ? W / 2 : 2 + i * (W - 4) / (vals.Count - 1), H - 3 - (vals[i] - mn) / span * (H - 6)));
        if (pts.Count > 1)
            canvas.Children.Add(new System.Windows.Shapes.Polyline { Points = pts, Stroke = R("AccentBrush"), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round });
        else
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = R("AccentBrush") };
            Canvas.SetLeft(dot, pts[0].X - 3);
            Canvas.SetTop(dot, pts[0].Y - 3);
            canvas.Children.Add(dot);
        }
        var box = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Average of the lots of this shift (trend by start time)" };
        box.Children.Add(canvas);
        box.Children.Add(new TextBlock
        {
            Text = vals.Average().ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        int outN = rows.Count(r => r.AverageOut);
        if (outN > 0)
            box.Children.Add(new Border
            {
                Background = R("BadBrush"), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = outN + " OUT", Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 },
            });
        return box;
    }

    // S4-16: iisa ang operator ng isang shift sa isang machine. Kung may nakatakda na (Dashboard o BMWW), iyon ang gagamitin ng mga row na blangko.
    private static void FillOperators(ShiftGrp g)
    {
        foreach (var byMachine in g.Rows.Where(r => r.SenderDir.Length > 0).GroupBy(r => r.SenderDir, StringComparer.OrdinalIgnoreCase))
        {
            string name = byMachine.Select(r => r.ShiftOps.TryGetValue(g.Key, out var o) ? o : "").FirstOrDefault(o => o.Length > 0)
                          ?? byMachine.Select(r => r.Operator).FirstOrDefault(o => o.Length > 0) ?? "";
            if (name.Length == 0) continue;
            foreach (var r in byMachine) if (r.Operator.Length == 0) r.Operator = name;
        }
    }

    // ---------- OPEN SHIFT TABLE: dialog ng buong shift (lahat ng wafer at machine); isa lang kada shift; nare-refresh ----------

    private static readonly Dictionary<string, GroupDetailWindow> ShiftDialogs = new(StringComparer.OrdinalIgnoreCase);

    private static FrameworkElement BuildShiftDialogBody(ShiftGrp g, ShiftTimesJson shifts, Window owner, Action onChanged)
    {
        WaferLimitUi.MarkPerWafer(g.Rows);
        var body = new StackPanel();
        body.Children.Add(new TextBlock
        {
            Text = "MODIFY: double-click a rowbar to edit its Operator, Bar type, Remarks and Tag. PREVIOUS rows are locked.",
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(2, 0, 0, 2), TextWrapping = TextWrapping.Wrap,
        });
        // iisang OPEN: kada group (wafer + machine) ang limits (UCL / CL / LCL), chart at table
        foreach (var grp in LotGroupsView.Build(g.Rows, shifts).Select(x => LotGroupsView.WithPrevious(x, _allRows, shifts)))
        {
            body.Children.Add(new TextBlock
            {
                Text = $"{grp.Shift} | {grp.LotUnit} | {grp.Machine} | {grp.Date}", FontWeight = FontWeights.SemiBold, FontSize = 14,
                Margin = new Thickness(2, 14, 0, 6),
            });
            var gp = grp;
            body.Children.Add(LotGroupsView.BuildBody(gp, owner, onChanged, x => BuildGrid(g, x.Rows, true, true, null, true)));
        }
        return body;
    }

    private static void ShowShiftDialog(ShiftGrp g, ShiftTimesJson shifts, Window owner, Action onChanged)
    {
        if (ShiftDialogs.TryGetValue(g.Key, out var open))
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var win = new GroupDetailWindow($"MODIFY | {g.Shift} | {g.Day}", owner);
        ShiftDialogs[g.Key] = win;
        win.WindowState = WindowState.Maximized;          // full screen
        win.Closed += (_, _) => ShiftDialogs.Remove(g.Key);
        var dialogBody = BuildShiftDialogBody(g, shifts, owner, onChanged);
        win.Fill(dialogBody);
        FadeIn(dialogBody, 0);
        win.Show();
    }

    /// <summary>MODIFY window (design 6): maliit na dialog na may Operator, Bar type, Remarks at Tag ng isang rowbar. Gamit ang parehong panel at saving ng BuildModifyPanel.</summary>
    private static void ShowEditDialog(ShiftGrp g, LotRowVm r, DataGrid grid)
    {
        try
        {
            var (panel, pick) = BuildModifyPanel(g);
            pick(r, grid);
            panel.Margin = new Thickness(0);
            var close = new Button { Content = "CLOSE", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsCancel = true };
            var win = new Window
            {
                Title = $"Edit rowbar {r.RowbarNo}{r.Block}  \u00B7  {r.Machine}", Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Window.GetWindow(grid),
                Style = (Style)Application.Current.FindResource("AppWindow"),
                Content = new StackPanel { Margin = new Thickness(22, 18, 22, 18), Children = { panel, close } },
            };
            win.Closing += (_, _) => System.Windows.Input.Keyboard.ClearFocus();        // i-save ang tina-type (LostFocus) bago magsara
            win.Closed += (_, _) => { _picked = null; _pickedGrid = null; try { grid.Items.Refresh(); } catch { /* nasara na ang window */ } };
            win.ShowDialog();
        }
        catch (Exception ex) { DashLog.Error("Edit dialog", ex); }
    }

    private static bool _prompting;

    /// <summary>Isang beses lang: kapag may napiling row at wala pang operator ang shift + machine na iyon, hihingin ito. Kapag nakuha na, hindi na hihingin ulit.</summary>
    private static void PromptOperator(DataGrid grid, ShiftGrp g, LotRowVm row)
    {
        if (_prompting || row.SenderDir.Length == 0 || ViewerMode.BmwwViewer) return;       // VW-03: viewer PC = hindi hihingan / hindi magsusulat ng operator
        if (g.Rows.Any(r => r.SenderDir == row.SenderDir && r.Operator.Length > 0)) return;
        _prompting = true;
        try
        {
            var win = new OperatorWindow(row.Machine, $"{g.Shift} | {g.Day}") { Owner = Window.GetWindow(grid) };
            if (win.ShowDialog() != true) return;

            var name = win.OperatorName;
            var blanks = g.Rows.Where(r => r.SenderDir == row.SenderDir && r.Operator.Length == 0).ToList();
            RowEditStore.Update(row.SenderDir, d =>
            {
                d.ShiftOperators[g.Key] = name;                                // para sa mga susunod na row ng shift na ito
                foreach (var b in blanks) d.Row(b.Id).Operator = name;         // ilalapat ng BMWW sa lot_tracking.json
            });
            foreach (var b in blanks) { b.Operator = name; b.ShiftOps[g.Key] = name; GroupExcelPatch.PatchRowAsync(b.SenderDir, b.Barcode, b.Start, name, null, null); }
            grid.Items.Refresh();
        }
        catch (Exception ex)
        {
            DashLog.Error("Operator prompt", ex);
            MessageBox.Show(Window.GetWindow(grid), "Could not save the operator to the server:\n" + ex.Message, "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _prompting = false; }
    }

    private static readonly string[] BarTypes = { "LB", "MB" };
    private static LotRowVm? _picked;           // layout 25: ang row na minomodify sa MODIFY panel (naka-highlight sa table)
    private static DataGrid? _pickedGrid;
    private static readonly string[] BaseTags = { "NO TAG", "Incomplete", "Re-measure", "Rework", "On hold", "Passed with remark" };

    /// <summary>Column na dropdown (BAR TYPE, TAG). Ang pinili ay isinusulat sa row_edits.json ng machine (read-only ang iba pang column).</summary>
    private static DataGridTemplateColumn ComboColumn(string header, double minWidth, Func<LotRowVm, IEnumerable<string>> options,
        Func<LotRowVm, string> current, Action<LotRowVm, string> apply, bool lockPrevious = false)
    {
        var factory = new FrameworkElementFactory(typeof(ComboBox));
        factory.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
        factory.SetValue(FrameworkElement.MinWidthProperty, minWidth - 14);
        factory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is not ComboBox cb || cb.DataContext is not LotRowVm r) return;
            cb.Tag = true;                                   // hindi pa user ang nagpapalit
            if (lockPrevious && r.IsPrevious) cb.IsEnabled = false;          // MODIFY: naka-lock ang PREVIOUS
            var list = options(r).ToList();
            var cur = current(r);
            if (cur.Length > 0 && !list.Contains(cur)) list.Insert(0, cur);
            cb.ItemsSource = list;
            cb.SelectedItem = cur.Length > 0 ? cur : null;
            cb.Tag = false;
        }));
        factory.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) =>
        {
            if (s is not ComboBox cb || cb.Tag is not false || cb.DataContext is not LotRowVm r || cb.SelectedItem is not string v) return;
            if (v == current(r)) return;
            try { apply(r, v); }
            catch (Exception ex)
            {
                DashLog.Error("Row edit " + header, ex);
                MessageBox.Show(Window.GetWindow(cb), "Could not save the change to the server:\n" + ex.Message, "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
                cb.Tag = true; cb.SelectedItem = current(r); cb.Tag = false;
            }
            e.Handled = true;
        }));
        return new DataGridTemplateColumn
        {
            Header = header, MinWidth = minWidth, CanUserSort = false, Width = new DataGridLength(1, DataGridLengthUnitType.Auto),
            CellTemplate = new DataTemplate { VisualTree = factory }
        };
    }

    /// <summary>Column na mae-edit na text (OPERATOR, REMARKS) sa MODIFY dialog. Isinusulat kapag umalis sa cell o pinindot ang Enter; naka-lock ang PREVIOUS na row.</summary>
    private static DataGridTemplateColumn TextColumn(string header, double minWidth, Func<LotRowVm, string> current, Action<LotRowVm, string> apply, bool fill = false)
    {
        var factory = new FrameworkElementFactory(typeof(TextBox));
        factory.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
        factory.SetValue(FrameworkElement.MinWidthProperty, minWidth - 14);
        factory.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
        factory.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is not TextBox tb || tb.DataContext is not LotRowVm r) return;
            tb.Text = current(r);
            tb.IsEnabled = !r.IsPrevious;
        }));
        void Commit(TextBox tb)
        {
            if (tb.DataContext is not LotRowVm r || r.IsPrevious) return;
            var v = tb.Text.Trim();
            if (v == current(r)) return;
            try { apply(r, v); }
            catch (Exception ex)
            {
                DashLog.Error("Row edit " + header, ex);
                MessageBox.Show(Window.GetWindow(tb), "Could not save the change to the server:\n" + ex.Message, "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
                tb.Text = current(r);
            }
        }
        factory.AddHandler(FrameworkElement.LostFocusEvent, new RoutedEventHandler((s, _) => { if (s is TextBox tb) Commit(tb); }));
        factory.AddHandler(UIElement.PreviewKeyDownEvent, new System.Windows.Input.KeyEventHandler((s, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || s is not TextBox tb) return;
            Commit(tb);
            System.Windows.Input.Keyboard.ClearFocus();
            e.Handled = true;
        }));
        return new DataGridTemplateColumn
        {
            Header = header, MinWidth = minWidth, CanUserSort = false,
            Width = new DataGridLength(1, fill ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Auto),
            CellTemplate = new DataTemplate { VisualTree = factory },
        };
    }

    /// <summary>S4-15: chart ng AVERAGE ng bawat rowbar ng shift (pula = labas sa limit ng wafer nito), at sa ilalim ang table.</summary>
    private FrameworkElement BuildBody(ShiftGrp g, List<LotGroupsView.Grp> groupList, ShiftTimesJson shifts, LotGroupsView groupsView, Window owner, Action onChanged)
    {
        WaferLimitUi.MarkPerWafer(g.Rows);
        // layout 25: sa taas ang mga table (kaliwa) at MODIFY panel (kanan); ang chart ng buong shift ay nasa ilalim
        var chartBlock = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (LaneChart)
        {
            // layout 7: overview (normalized) at isang lane kada group (wafer + machine) na may sariling limits; kasama ang previous / latest
            var lanes = groupList.Select(grp => new ShiftLaneChart.Lane(grp.LotUnit, grp.Machine,
                grp.LotUnit == "UNKNOWN" ? new WaferLimit() : WaferLimitStore.Read(grp.SenderDir, grp.LotUnit), grp.Rows)).ToList();
            FrameworkElement? laneChart = null;
            try { laneChart = ShiftLaneChart.Build(lanes); }
            catch (Exception ex) { DashLog.Error("Per shift chart", ex); }
            if (laneChart == null)
                chartBlock.Children.Add(new TextBlock
                {
                    Text = "No chart yet: no rowbar of this shift has an AVERAGE (it appears once a rowbar is DONE and BMWW has read its DATA file).",
                    Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(2, 0, 0, 4), TextWrapping = TextWrapping.Wrap,
                });
            else
            {
                chartBlock.Children.Add(new TextBlock
                {
                    Text = "AVERAGE per rowbar of the whole shift (red = outside the limits of its wafer; hollow = previous, filled = latest)",
                    Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(2, 0, 0, 4), TextWrapping = TextWrapping.Wrap,
                });
                chartBlock.Children.Add(laneChart);
            }
        }
        else
        {
            var chart = WaferLimitUi.BuildChart(g.Rows, new WaferLimit());
            if (chart != null)
            {
                chartBlock.Children.Add(new TextBlock
                {
                    Text = "AVERAGE per rowbar (red = outside the limits of its wafer; set the limits in the wafer group tables below)",
                    Foreground = (Brush)Application.Current.FindResource("MutedBrush"), Margin = new Thickness(2, 0, 0, 4),
                });
                chartBlock.Children.Add(chart);
            }
        }
        // combined: isang table kada group (wafer + machine) ng shift na ito; ang limits, rename at open file location ay nasa group card.
        // Layout 25: bawat group ay may sariling MODIFY panel sa kanan ng table; ang chart ng buong shift ay nasa ilalim.
        var body = new StackPanel();
        foreach (var grp in groupList)
            body.Children.Add(BuildGroupAccordion(g, grp, shifts, groupsView, owner, onChanged, !ViewOnly));
        body.Children.Add(chartBlock);
        return body;
    }

    /// <summary>Layout 25: MODIFY panel sa kanan ng mga table. Piliin ang row sa table: BAR TYPE at TAG ay nase-save agad sa pagpili; OPERATOR at REMARKS ay sa SAVE (o Enter / click away). Naka-lock ang PREVIOUS rows.</summary>
    private static (FrameworkElement Panel, Action<LotRowVm, DataGrid> OnPick) BuildModifyPanel(ShiftGrp g)
    {
        Brush R(string k) => (Brush)Application.Current.FindResource(k);
        LotRowVm? cur = null;
        DataGrid? curGrid = null;
        bool loading = false;
        var hint = new TextBlock { Foreground = R("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8), Text = "Click a row in a table to change its Operator, Bar type, Remarks and Tag." };
        var rowName = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        TextBlock Label(string t) => new TextBlock { Text = t, Foreground = R("MutedBrush"), FontSize = 11 };
        var op = new TextBox { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(4, 3, 4, 3) };
        var rem = new TextBox { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(4, 3, 4, 3) };
        var barBox = new ComboBox { Style = (Style)Application.Current.FindResource("ModernCombo"), Margin = new Thickness(0, 2, 0, 8) };
        var tagBox = new ComboBox { Style = (Style)Application.Current.FindResource("ModernCombo"), Margin = new Thickness(0, 2, 0, 8) };
        var tagOptions = BaseTags.Concat(g.Rows.Select(r => r.Tag)).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var save = new Button { Content = "SAVE", Style = (Style)Application.Current.FindResource("GreenButton"), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 76, Margin = new Thickness(0, 2, 0, 0) };
        var status = new TextBlock { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        var fields = new StackPanel { IsEnabled = false };
        fields.Children.Add(rowName);
        fields.Children.Add(Label("OPERATOR")); fields.Children.Add(op);
        fields.Children.Add(Label("BAR TYPE")); fields.Children.Add(barBox);
        fields.Children.Add(Label("REMARKS")); fields.Children.Add(rem);
        fields.Children.Add(Label("TAG")); fields.Children.Add(tagBox);
        fields.Children.Add(save);
        fields.Children.Add(status);

        void Say(string text, bool bad = false) { status.Text = text; status.Foreground = R(bad ? "BadBrush" : "OkBrush"); }
        void Redraw() { var gr = curGrid; gr?.Dispatcher.BeginInvoke(new Action(() => gr.Items.Refresh())); }
        bool Guard(string what, Action act)
        {
            try { act(); return true; }
            catch (Exception ex)
            {
                DashLog.Error("MODIFY panel " + what, ex);
                Say("Could not save: " + ex.Message, true);
                MessageBox.Show(Window.GetWindow(fields), "Could not save the change to the server:\n" + ex.Message, "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }
        void CommitText()
        {
            var r = cur; if (r == null || loading || r.IsPrevious) return;
            bool changed = false;
            var vo = op.Text.Trim();
            if (vo != r.Operator && Guard("operator", () =>
            {
                RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).Operator = vo);
                r.Operator = vo;
                GroupExcelPatch.PatchRowAsync(r.SenderDir, r.Barcode, r.Start, vo, null, null);
            })) changed = true;
            var vr = rem.Text;
            if (vr != r.Note && Guard("remarks", () =>
            {
                RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).Remarks = vr);
                r.Note = vr;
            })) changed = true;
            if (changed) { Say("Saved"); Redraw(); }
        }
        save.Click += (_, _) => CommitText();
        op.LostFocus += (_, _) => CommitText();
        rem.LostFocus += (_, _) => CommitText();
        op.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) CommitText(); };
        rem.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) CommitText(); };
        barBox.SelectionChanged += (_, _) =>
        {
            var r = cur; if (r == null || loading || r.IsPrevious || barBox.SelectedItem is not string v || v == r.BarType) return;
            if (Guard("bar type", () =>
            {
                RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).BarType = v);
                r.BarType = v;
                GroupExcelPatch.PatchRowAsync(r.SenderDir, r.Barcode, r.Start, null, v, null);
            })) { Say("Saved"); Redraw(); }
        };
        tagBox.SelectionChanged += (_, _) =>
        {
            var r = cur; var gr = curGrid;
            if (r == null || gr == null || loading || r.IsPrevious || tagBox.SelectedItem is not string v) return;
            if (v == (r.Tag.Length == 0 ? "NO TAG" : r.Tag)) return;
            if (Guard("tag", () => SetTagWithConflict(gr, r, v))) Say("Saved");
            loading = true; tagBox.SelectedItem = r.Tag.Length == 0 ? "NO TAG" : r.Tag; loading = false;     // ipakita ang tunay na tag (kung ibang user ang nanalo)
        };

        void Pick(LotRowVm r, DataGrid grid)
        {
            if (ReferenceEquals(cur, r) && fields.IsKeyboardFocusWithin) return;          // huwag burahin ang tina-type
            if (!ReferenceEquals(cur, r)) CommitText();                                   // i-save muna ang tina-type sa naunang row
            cur = r; curGrid = grid;
            if (!ReferenceEquals(_picked, r))
            {
                var oldGrid = _pickedGrid; _picked = r; _pickedGrid = grid;
                grid.Dispatcher.BeginInvoke(new Action(() =>          // ulitin ang kulay ng mga row: tanggalin ang highlight sa luma, ilagay sa bago
                {
                    if (oldGrid != null && !ReferenceEquals(oldGrid, grid)) oldGrid.Items.Refresh();
                    grid.Items.Refresh();
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            loading = true;
            try
            {
            rowName.Text = $"{(r.LotUnit.Length > 0 ? r.LotUnit : "UNKNOWN")} | {r.Machine} | rowbar {r.RowbarNo} | {r.Start}";
            op.Text = r.Operator; rem.Text = r.Note;
            var bars = BarTypes.ToList(); if (r.BarType.Length > 0 && !bars.Contains(r.BarType)) bars.Insert(0, r.BarType);      // kapareho ng BAR TYPE column
            barBox.ItemsSource = bars; barBox.SelectedItem = r.BarType.Length > 0 ? r.BarType : null;
            var tags = tagOptions.ToList(); if (r.Tag.Length > 0 && !tags.Contains(r.Tag)) tags.Add(r.Tag);
            tagBox.ItemsSource = tags; tagBox.SelectedItem = r.Tag.Length == 0 ? "NO TAG" : r.Tag;
            }
            finally { loading = false; }
            fields.IsEnabled = !r.IsPrevious && !ViewerMode.BmwwViewer;       // VW-03: viewer PC = naka-disable ang MODIFY
            status.Text = "";
            hint.Text = ViewerMode.BmwwViewer ? ViewerMode.ReadOnlyMessage : r.IsPrevious ? "This is a PREVIOUS row (earlier shift or machine): locked. Click a latest row to modify it." : "Bar type and Tag save when you pick; Operator and Remarks save with SAVE (or Enter / click away).";
        }

        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = "MODIFY", FontWeight = FontWeights.SemiBold, FontSize = 13 });
        box.Children.Add(hint);
        box.Children.Add(fields);
        var panel = new Border
        {
            Child = box, Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 4, 0, 6), VerticalAlignment = VerticalAlignment.Top,
            Background = Application.Current.TryFindResource("SubtleBrush") as Brush, BorderBrush = Application.Current.TryFindResource("CardEdgeBrush") as Brush, BorderThickness = new Thickness(1),
        };
        return (panel, Pick);
    }

    /// <summary>
    /// Scroll ng table: gumagalaw ang sariling vertical scroll ng table hangga't may natitirang row; kapag nasa taas / baba na (o kasya na ang lahat)
    /// ipinapasa ang mouse wheel sa page para hindi ma-stuck ang scroll ng window. Ang horizontal scroll ay may scrollbar sa ilalim ng table (Shift + wheel din).
    /// </summary>
    private static void ForwardWheel(DataGrid grid)
    {
        grid.PreviewMouseWheel += (_, e) =>
        {
            if (e.Handled || System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift) return;
            var sv = FindScroll(grid);
            if (sv != null && sv.ScrollableHeight > 0)
            {
                bool atTop = sv.VerticalOffset <= 0 && e.Delta > 0;
                bool atBottom = sv.VerticalOffset >= sv.ScrollableHeight && e.Delta < 0;
                if (!atTop && !atBottom) return;
            }
            if (grid.Parent is not UIElement parent) return;
            e.Handled = true;
            parent.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = grid });
        };
    }

    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            var deeper = FindScroll(child);
            if (deeper != null) return deeper;
        }
        return null;
    }

    /// <summary>S6-04: ALARM column (ayon sa Alarm ng BMWW > Settings): pula FOR CONTINUE = may window na naghihintay ng user; berde CONTINUE RUNNING; blangko kapag hindi ONGOING.</summary>
    private static DataGridTemplateColumn AlarmColumn()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(LotRowVm.AlarmText)));
        text.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        text.SetValue(TextBlock.FontSizeProperty, 11.0);
        var pill = new FrameworkElementFactory(typeof(Border));
        pill.SetBinding(Border.BackgroundProperty, new Binding(nameof(LotRowVm.AlarmBrush)));
        pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        pill.SetValue(Border.PaddingProperty, new Thickness(10, 2, 10, 2));
        pill.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        pill.AppendChild(text);
        var hide = new DataTrigger { Binding = new Binding(nameof(LotRowVm.AlarmText)), Value = "" };
        hide.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "pill"));
        pill.Name = "pill";
        var tpl = new DataTemplate { VisualTree = pill };
        tpl.Triggers.Add(hide);
        return new DataGridTemplateColumn { Header = "ALARM", MinWidth = 175, CanUserSort = false, Width = new DataGridLength(1, DataGridLengthUnitType.Auto), CellTemplate = tpl };
    }

    /// <summary>TAG ng isang row (may babala kapag ibang Dashboard ang nagpalit). Ginagamit ng TAG column at ng MODIFY panel.</summary>
    private static void SetTagWithConflict(DataGrid grid, LotRowVm r, string v)
    {
        // S5 (multi-user): kung may ibang Dashboard na nagpalit ng TAG ng row na ito mula nang makita mo ito, magbabala bago mag-overwrite
        var newTag = v == "NO TAG" ? "" : v;
        var conflict = RowEditStore.SetTag(r.SenderDir, r.Id, newTag, r.TagVersion, false, out var version);
        if (conflict != null)
        {
            var theirs = string.IsNullOrWhiteSpace(conflict.Theirs.Tag) ? "NO TAG" : conflict.Theirs.Tag;
            var who = conflict.Theirs.By.Length > 0 ? conflict.Theirs.By : "Another Dashboard";
            var ans = MessageBox.Show(Window.GetWindow(grid),
                "TAG CONFLICT\n\n" + who + " changed the TAG of " + (r.LotUnit.Length > 0 ? r.LotUnit : r.RawBarcode) + " (" + r.Machine + ") to \"" + theirs + "\" at " +
                conflict.Theirs.At.ToString("hh:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture) + ".\n" +
                "You are setting it to \"" + v + "\" (you were looking at \"" + r.Tag + "\").\n\n" +
                "Yes = overwrite with your TAG\nNo = keep theirs",
                "BMWW", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (ans == MessageBoxResult.Yes) conflict = RowEditStore.SetTag(r.SenderDir, r.Id, newTag, r.TagVersion, true, out version);
            else
            {
                r.Tag = theirs; r.TagVersion = conflict.Theirs.Version; r.TagInstance = conflict.Theirs.Instance; r.TagBy = conflict.Theirs.By;
                grid.Dispatcher.BeginInvoke(new Action(() => grid.Items.Refresh()));
                return;
            }
        }
        r.Tag = v;
        GroupExcelPatch.PatchRowAsync(r.SenderDir, r.Barcode, r.Start, null, null, newTag);     // S5-03d
        r.TagVersion = version; r.TagInstance = RowEditStore.InstanceId; r.TagBy = RowEditStore.Who;
        AlertWatch.NoteMyTag(r, version, v);
        // ang kulay ng row (Incomplete = pula) ay inuulit pagkatapos ng pagpili
        grid.Dispatcher.BeginInvoke(new Action(() => grid.Items.Refresh()));
    }

    /// <summary>groupMode = table ng isang group: wala ang DATE, MACHINE at WAFER (nasa header ng group). May AVERAGE ang dalawa (pula kapag labas sa limit ng wafer).</summary>
    private static DataGrid BuildGrid(ShiftGrp g, IEnumerable<LotRowVm> rows, bool groupMode, bool modify = false, Action<LotRowVm, DataGrid>? onPick = null, bool dialogEdit = false)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column, MaxHeight = groupMode ? 320 : 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ItemsSource = rows.OrderByDescending(r => r.StartTime).ToList(),
        };
        // Auto = kasya ang header at laman (walang cut-off); ang REMARKS ang pumupuno sa sobrang lapad
        void Col(string header, string path, double minWidth, bool fill = false) =>
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path), MinWidth = minWidth, CanUserSort = false,
                Width = new DataGridLength(1, fill ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Auto),
            });
        ForwardWheel(grid);
        if (!groupMode)
        {
            Col("DATE", nameof(LotRowVm.Date), 110);
            Col("MACHINE", nameof(LotRowVm.Machine), 150);
            Col("WAFER", nameof(LotRowVm.Wafer), 90);
        }
        else if (rows.Any(r => r.IsPrevious)) Col("FROM", nameof(LotRowVm.FromText), 200);      // S5-03: PREV = galing sa mas naunang shift / ibang machine
        Col("ROWBAR NO.", nameof(LotRowVm.RowbarNo), 115);
        Col("BLOCK", nameof(LotRowVm.Block), 80);
        Col("MEAS. NO.", nameof(LotRowVm.MeasNoText), 105);
        Col("START MEASURING TIME", nameof(LotRowVm.Start), 205);
        Col("END MEASURING TIME", nameof(LotRowVm.End), 205);
        Col("BARCODE", nameof(LotRowVm.RawBarcode), 140);
        {
            // S4-15: AVERAGE ng rowbar; pulang cell na puti ang font kapag labas sa UCL / LCL ng wafer (sariling wafer ng row sa shift table)
            var avgStyle = new Style(typeof(TextBlock));
            var outside = new DataTrigger { Binding = new Binding(nameof(LotRowVm.AverageOut)), Value = true };
            outside.Setters.Add(new Setter(TextBlock.BackgroundProperty, Application.Current.FindResource("BadBrush")));
            outside.Setters.Add(new Setter(TextBlock.ForegroundProperty, Brushes.White));
            outside.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
            avgStyle.Triggers.Add(outside);
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = "AVERAGE", Binding = new Binding(nameof(LotRowVm.Average)), ElementStyle = avgStyle, MinWidth = 100, CanUserSort = false,
                Width = new DataGridLength(1, DataGridLengthUnitType.Auto),
            });
        }
        grid.Columns.Add(LotGroupsView.MasterUnitColumn());
        grid.Columns.Add(new DataGridTemplateColumn      // VS LIMITS (gauge laban sa UCL / CL / LCL ng wafer)
        {
            Header = "VS LIMITS", MinWidth = 160, CanUserSort = false, Width = new DataGridLength(1, DataGridLengthUnitType.Auto),
            CellTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(LimitGauge)) },
        });
        if (modify && !dialogEdit && !ViewerMode.BmwwViewer)          // dialogEdit (MODIFY window): read-only ang table; double-click = dialog ng pag-edit; VW-03: viewer = read-only
            grid.Columns.Add(TextColumn("OPERATOR", 120, r => r.Operator, (r, v) =>
            {
                RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).Operator = v);
                r.Operator = v;
                GroupExcelPatch.PatchRowAsync(r.SenderDir, r.Barcode, r.Start, v, null, null);
            }));
        else Col("OPERATOR", nameof(LotRowVm.Operator), 120);
        if (!ViewOnly && onPick == null && !dialogEdit && !ViewerMode.BmwwViewer) grid.Columns.Add(ComboColumn("BAR TYPE", 110, _ => BarTypes, r => r.BarType, (r, v) =>
        {
            RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).BarType = v);
            r.BarType = v;
            GroupExcelPatch.PatchRowAsync(r.SenderDir, r.Barcode, r.Start, null, v, null);     // S5-03d
        }, modify));
        else Col("BAR TYPE", nameof(LotRowVm.BarType), 110);          // layout 25: sa shift card, MODIFY panel lang ang nag-eedit
        if (modify && !dialogEdit && !ViewerMode.BmwwViewer)
            grid.Columns.Add(TextColumn("REMARKS", 160, r => r.Note, (r, v) =>
            {
                RowEditStore.Update(r.SenderDir, d => d.Row(r.Id).Remarks = v);          // ilalapat ng BMWW sa lot_tracking.json (Note)
                r.Note = v;
            }, fill: true));
        else Col("REMARKS", nameof(LotRowVm.Note), 160, fill: true);
        Col("STATUS", nameof(LotRowVm.StatusText), 170);
        grid.Columns.Add(AlarmColumn());          // S6-04: ALARM (FOR CONTINUE / CONTINUE RUNNING) kapareho ng Rowbar table
        var tagOptions = BaseTags.Concat(g.Rows.Select(r => r.Tag)).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!ViewOnly && onPick == null && !dialogEdit && !ViewerMode.BmwwViewer) grid.Columns.Add(ComboColumn("TAG", 190, _ => tagOptions, r => r.Tag, (r, v) => SetTagWithConflict(grid, r, v), modify));
        else Col("TAG", nameof(LotRowVm.Tag), 190);                   // layout 25: read-only sa table; MODIFY panel lang ang nag-eedit
        // S4-16: pagpili ng row = hihingin ang operator ng shift (isang beses lang)
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is not LotRowVm picked) return;
            onPick?.Invoke(picked, grid);          // layout 25: MODIFY panel sa kanan sinusundan ang napiling row
            if (ViewOnly || modify || picked.IsPrevious) return;        // MODIFY: operator ay mae-edit sa bawat row; S5-03: previous = ibang shift o machine; hindi hihingan ng operator dito
            grid.Dispatcher.BeginInvoke(new Action(() => PromptOperator(grid, g, picked)));
        };
        if (onPick != null)
        {
            // layout 25: sinusundan ng MODIFY panel ang row na pinindot (pati ang combo cell ng BAR TYPE / TAG), hindi lang ang selection
            void PickFrom(object? src)
            {
                for (var d = src as DependencyObject; d != null; d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                    if (d is DataGridRow row) { if (row.Item is LotRowVm rv) onPick(rv, grid); return; }
            }
            grid.PreviewMouseLeftButtonDown += (_, e) => PickFrom(e.OriginalSource);
            grid.GotKeyboardFocus += (_, e) => PickFrom(e.OriginalSource);
        }
        if (dialogEdit)
        {
            // MODIFY window: double-click ng rowbar = maliit na dialog para sa Operator, Bar type, Remarks at Tag
            grid.ToolTip = "Double-click a rowbar to edit it";
            grid.MouseDoubleClick += (_, e) =>
            {
                for (var d = e.OriginalSource as DependencyObject; d != null; d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                    if (d is DataGridRow row) { if (row.Item is LotRowVm rv) { e.Handled = true; ShowEditDialog(g, rv, grid); } return; }
            };
        }
        // green = DONE, red = ONGOING (kapareho ng main table)
        grid.LoadingRow += (_, e) =>
        {
            if (e.Row.Item is not LotRowVm r) return;
            e.Row.Background = r.Status == "DONE" ? new SolidColorBrush(Color.FromArgb(0x26, 0x2E, 0x7D, 0x4F))
                             : r.Status == "ONGOING" ? new SolidColorBrush(Color.FromArgb(0x33, 0xC0, 0x39, 0x2B)) : e.Row.Background;
            // S5-03: PREVIOUS = malabo ang font; asul ang DONE na row
            if (r.IsPrevious)
            {
                e.Row.Foreground = (Brush)Application.Current.FindResource("MutedBrush");
                if (r.Status == "DONE") e.Row.Background = new SolidColorBrush(Color.FromArgb(0x24, 0x38, 0xBD, 0xF8));
            }
            // S5: ONGOING na lampas sa karaniwang oras ng pagsukat = kahel na row, puting font
            if (r.OverdueShown) { e.Row.Background = new SolidColorBrush(Color.FromRgb(0xE6, 0x7E, 0x22)); e.Row.Foreground = Brushes.White; e.Row.FontWeight = FontWeights.SemiBold; }
            // S4-13: Incomplete = pulang row, puting font
            if (r.Tag == "Incomplete") { e.Row.Background = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)); e.Row.Foreground = Brushes.White; }
            // layout 25: ang minomodify na row = asul na highlight, puting bold na font (para alam ng operator kung alin ang binabago)
            if (ReferenceEquals(r, _picked)) { e.Row.Background = (Brush)Application.Current.FindResource("AccentBrush"); e.Row.Foreground = Brushes.White; e.Row.FontWeight = FontWeights.Bold; }
        };
        return grid;
    }
}
