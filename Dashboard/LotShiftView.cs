using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Per shift: isang table kada SHIFT + PETSA sa ilalim ng Lot tracking. Nasa loob ang lahat ng wafer at lahat ng machine sa shift na iyon
/// (ibang-iba sa group table na kada wafer at kada machine). Naka-filter ayon sa Lot tracking filters. View lang ito; walang sinusulat sa server.
/// Ang pagtukoy ng shift ay kapareho ng group tables (LotGroupsView.ShiftOf).
/// </summary>
public sealed class LotShiftView
{
    private const int MaxShown = 30;                     // mabigat ang daan-daang DataGrid; ang mas luma ay makikita sa filter
    private readonly Dictionary<string, bool> _open = new(StringComparer.OrdinalIgnoreCase);     // bukas/sara na pinili ng user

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

    public void Render(StackPanel host, IReadOnlyList<LotRowVm> shown, ShiftTimesJson shifts)
    {
        var groups = Build(shown, shifts);
        int hidden = Math.Max(0, groups.Count - MaxShown);
        if (hidden > 0) groups = groups.Take(MaxShown).ToList();
        host.Children.Clear();
        foreach (var g in groups) host.Children.Add(BuildCard(g));
        var muted = (Brush)Application.Current.FindResource("MutedBrush");
        if (hidden > 0)
            host.Children.Add(new TextBlock { Text = $"Showing the latest {MaxShown} shifts ({hidden} older hidden). Use the filters or Search wafer to find older ones.", Foreground = muted, Margin = new Thickness(4, 0, 0, 8) });
        if (groups.Count == 0)
            host.Children.Add(new TextBlock { Text = "No shifts yet.", Foreground = muted, Margin = new Thickness(4, 0, 0, 8) });
    }

    private FrameworkElement BuildCard(ShiftGrp g)
    {
        int done = g.Rows.Count(r => r.Status == "DONE");
        int ongoing = g.Rows.Count(r => r.Status == "ONGOING");
        int machines = g.Rows.Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        // ang shift na may ONGOING ang bukas sa umpisa; ang pinili ng user ang nananatili kahit mag-refresh
        bool isOpen = _open.TryGetValue(g.Key, out var chosen) ? chosen : ongoing > 0;

        var toggle = new Button { Style = (Style)Application.Current.FindResource("GhostButton"), Width = 30, Height = 26, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Show / hide the table of this shift" };
        var title = new TextBlock
        {
            Text = $"{g.Shift} | {g.Day}", FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        var summary = new TextBlock
        {
            Text = $"{g.Rows.Count} lots  \u00B7  {machines} {(machines == 1 ? "machine" : "machines")}  \u00B7  {done} DONE" + (ongoing > 0 ? $"  \u00B7  {ongoing} ONGOING" : ""),
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0),
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 6) };
        head.Children.Add(toggle);
        head.Children.Add(title);
        head.Children.Add(summary);

        var bodyHost = new Border();
        DataGrid? grid = null;
        void Show()
        {
            if (isOpen && grid == null) grid = BuildGrid(g);
            bodyHost.Child = isOpen ? grid : null;
            toggle.Content = isOpen ? "\u25BE" : "\u25B8";
        }
        void Toggle() { isOpen = !isOpen; _open[g.Key] = isOpen; Show(); }
        Show();
        toggle.Click += (_, _) => Toggle();
        title.MouseLeftButtonUp += (_, _) => Toggle();

        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        box.Children.Add(head);
        box.Children.Add(bodyHost);
        return new Border { Padding = new Thickness(10, 8, 10, 10), CornerRadius = new CornerRadius(8), Child = box, Background = (Brush)Application.Current.FindResource("PanelBrush"), Margin = new Thickness(0, 0, 0, 10) };
    }

    private static DataGrid BuildGrid(ShiftGrp g)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column, MaxHeight = 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            ItemsSource = g.Rows.OrderByDescending(r => r.StartTime).ToList(),
        };
        // Auto = kasya ang header at laman (walang cut-off); ang REMARKS ang pumupuno sa sobrang lapad
        void Col(string header, string path, double minWidth, bool fill = false) =>
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path), MinWidth = minWidth, CanUserSort = false,
                Width = new DataGridLength(1, fill ? DataGridLengthUnitType.Star : DataGridLengthUnitType.Auto),
            });
        Col("DATE", nameof(LotRowVm.Date), 110);
        Col("MACHINE", nameof(LotRowVm.Machine), 150);
        Col("WAFER", nameof(LotRowVm.Wafer), 90);
        Col("ROWBAR NO.", nameof(LotRowVm.RowbarNo), 115);
        Col("BLOCK", nameof(LotRowVm.Block), 80);
        Col("MEAS. NO.", nameof(LotRowVm.MeasNoText), 105);
        Col("START MEASURING TIME", nameof(LotRowVm.Start), 205);
        Col("END MEASURING TIME", nameof(LotRowVm.End), 205);
        Col("BARCODE", nameof(LotRowVm.RawBarcode), 140);
        Col("OPERATOR", nameof(LotRowVm.Operator), 120);
        Col("BAR TYPE", nameof(LotRowVm.BarType), 100);
        Col("REMARKS", nameof(LotRowVm.Note), 160, fill: true);
        Col("STATUS", nameof(LotRowVm.StatusText), 170);
        Col("TAG", nameof(LotRowVm.Tag), 130);
        // green = DONE, red = ONGOING (kapareho ng main table)
        grid.LoadingRow += (_, e) =>
        {
            if (e.Row.Item is not LotRowVm r) return;
            e.Row.Background = r.Status == "DONE" ? new SolidColorBrush(Color.FromArgb(0x26, 0x2E, 0x7D, 0x4F))
                             : r.Status == "ONGOING" ? new SolidColorBrush(Color.FromArgb(0x33, 0xC0, 0x39, 0x2B)) : e.Row.Background;
            // S4-13: Incomplete = pulang row, puting font
            if (r.Tag == "Incomplete") { e.Row.Background = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)); e.Row.Foreground = Brushes.White; }
        };
        return grid;
    }
}
