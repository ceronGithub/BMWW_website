using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Dashboard > Machines: lahat ng sinukat na rowbar ng lahat ng machine, naka-group kada shift (pinakabago sa taas).
/// Layout #6 (Full-width strip): ROWBAR · WAFER | MACHINE | START → END | AVERAGE | STATUS. View lang; walang sinusulat sa server.
/// Ang pag-click ng strip ay nagbubukas ng RowbarDetailWindow (parehong dialog ng Lot tracking > Rowbar).
/// Hindi ginalaw ang MachinesGrid; nasa ilalim niya ito.
/// </summary>
public sealed class MachineRowbarStripView
{
    private string _sig = "\u0001";

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    public void Render(Panel host, IReadOnlyList<LotRowVm> rows, ShiftTimesJson shifts, Action<LotRowVm> onPick)
    {
        var sig = string.Join(";", rows.Select(r => $"{r.Key}:{r.StatusText}:{r.AlarmText}:{r.Tag}:{r.Average}:{r.AverageOut}:{r.End}:{r.Machine}"));
        if (sig == _sig) return;                           // huwag muling iguhit kung walang nagbago (2 s ang refresh)
        _sig = sig;

        host.Children.Clear();
        host.Children.Add(new TextBlock { Text = "MEASURED ROWBARS PER SHIFT (all machines)", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("MutedBrush"), Margin = new Thickness(2, 14, 0, 8) });
        var groups = LotShiftView.Build(rows.Where(r => !r.IsPrevious), shifts);
        if (groups.Count == 0)
        {
            host.Children.Add(new TextBlock { Text = "No measured rowbar yet.", Foreground = Res("MutedBrush"), Margin = new Thickness(4, 0, 0, 0) });
            return;
        }
        foreach (var g in groups)
        {
            var list = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 6) };
            head.Children.Add(new TextBlock { Text = $"{g.Shift} | {g.Day}", FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(new Border
            {
                Background = Res("AccentBrush"), CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = g.Rows.Count.ToString(CultureInfo.InvariantCulture), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold }
            });
            list.Children.Add(head);
            foreach (var r in g.Rows.OrderByDescending(x => x.StartTime)) list.Children.Add(Strip(r, onPick));
            host.Children.Add(new Border { Style = (Style)Application.Current.FindResource("Card"), Padding = new Thickness(10, 10, 10, 6), Margin = new Thickness(0, 0, 0, 8), Child = list });
        }
    }

    private static FrameworkElement Strip(LotRowVm r, Action<LotRowVm> onPick)
    {
        var grid = new Grid();
        double[] w = { 150, 150, 170, 90 };
        foreach (var x in w) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(x) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        void Put(UIElement e, int col) { Grid.SetColumn(e, col); grid.Children.Add(e); }
        TextBlock Tb(string t, bool bold = false, bool muted = false) => new()
        {
            Text = string.IsNullOrWhiteSpace(t) ? "-" : t, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = muted ? Res("MutedBrush") : Res("InkBrush"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0)
        };
        Put(Tb($"{(r.RowbarNo.Length > 0 ? r.RowbarNo + r.Block : "-")}  \u00B7  {(r.Wafer.Length > 0 ? r.Wafer : "-")}", bold: true), 0);
        Put(Tb(r.Machine), 1);
        Put(Tb($"{r.Start}  \u2192  {(r.End.Length > 0 ? r.End : "...")}", muted: true), 2);
        Put(Tb(r.Average), 3);

        var badges = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        badges.Children.Add(Badge(r.StatusText, r.StatusBrush));
        foreach (var why in RowbarBoardView.Why(r))
            badges.Children.Add(Badge(why, why == "OUT OF LIMIT" || why == "FOR CONTINUE" ? Res("BadBrush") : Res("WarnBrush")));
        Put(badges, 4);

        var card = new Border
        {
            Background = Brushes.Transparent, BorderBrush = r.StatusBrush, BorderThickness = new Thickness(3, 0, 0, 0), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 6, 8, 6), Margin = new Thickness(0, 0, 0, 4), Cursor = System.Windows.Input.Cursors.Hand, Child = grid,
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
