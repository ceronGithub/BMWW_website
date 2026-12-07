using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Lot tracking: buod sa taas (LOTS / ONGOING / DONE / OUT OF LIMIT / NEEDS ATTENTION) at listahan ng NEEDS ATTENTION.
/// Ang binibilang ay ang naka-filter na lot (kapareho ng "x of y lots"). View lang ito; walang sinusulat sa server.
/// Needs attention = ONGOING na lampas sa karaniwang oras, average na labas sa UCL / LCL ng wafer, o TAG na Incomplete / Re-measure / Rework / On hold.
/// Ang pag-click ng item ay pumipili ng row sa ALL MEASURE ROWBAR.
/// </summary>
public sealed class LotOverviewView
{
    private const int MaxItems = 8;
    private static readonly string[] AttentionTags = { "Incomplete", "Re-measure", "Rework", "On hold" };
    private string _sig = "\u0001";                       // huwag muling iguhit kung walang nagbago (2 s ang refresh)

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private sealed record Item(LotRowVm Row, List<string> Why);

    public void Render(StackPanel host, IReadOnlyList<LotRowVm> shown, Action<LotRowVm> onPick, StackPanel? attentionHost = null)
    {
        WaferLimitUi.MarkPerWafer(shown);                 // AverageOut ayon sa limit ng sariling wafer ng row
        int ongoing = shown.Count(r => r.Status == "ONGOING");
        int done = shown.Count(r => r.Status == "DONE");
        int outLimit = shown.Count(r => r.AverageOut);

        var items = new List<Item>();
        foreach (var r in shown.OrderByDescending(x => x.StartTime))
        {
            var why = new List<string>();
            if (r.OverdueShown) why.Add("OVER TIME");
            if (r.AverageOut) why.Add("OUT OF LIMIT");
            if (AttentionTags.Contains(r.Tag, StringComparer.OrdinalIgnoreCase)) why.Add(r.Tag.ToUpperInvariant());
            if (why.Count > 0) items.Add(new Item(r, why));
        }

        var sig = $"{shown.Count}|{ongoing}|{done}|{outLimit}|" + string.Join(";", items.Select(i => i.Row.Key + ":" + string.Join(",", i.Why)));
        if (sig == _sig) return;
        _sig = sig;

        host.Children.Clear();
        var kpis = new UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(0, 0, -8, 10) };
        kpis.Children.Add(Kpi("LOTS", shown.Count, null));
        kpis.Children.Add(Kpi("ONGOING", ongoing, "AccentBrush"));
        kpis.Children.Add(Kpi("DONE", done, "OkBrush"));
        kpis.Children.Add(Kpi("OUT OF LIMIT", outLimit, outLimit > 0 ? "BadBrush" : null));
        kpis.Children.Add(Kpi("NEEDS ATTENTION", items.Count, items.Count > 0 ? "BadBrush" : null));
        host.Children.Add(kpis);

        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = "NEEDS ATTENTION", Style = (Style)Application.Current.FindResource("SectionTitle"), Margin = new Thickness(2, 0, 0, 6) });
        if (items.Count == 0)
            box.Children.Add(new TextBlock { Text = "Nothing needs attention.", Foreground = Res("MutedBrush"), Margin = new Thickness(2, 0, 0, 2) });
        foreach (var it in items.Take(MaxItems)) box.Children.Add(BuildItem(it, onPick));
        if (items.Count > MaxItems)
            box.Children.Add(new TextBlock { Text = $"+ {items.Count - MaxItems} more. Use the filters to narrow the list.", Foreground = Res("MutedBrush"), Margin = new Thickness(6, 4, 0, 0) });
        var card = new Border { Style = (Style)Application.Current.FindResource("Card"), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 12), Child = box };
        if (attentionHost != null) { attentionHost.Children.Clear(); attentionHost.Children.Add(card); }   // Layout 7: nasa sariling sub-tab
        else host.Children.Add(card);
    }

    private static FrameworkElement Kpi(string label, int value, string? brushKey)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("MutedBrush") });
        var num = new TextBlock { Text = value.ToString(), FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 0) };
        if (brushKey != null) num.Foreground = Res(brushKey);
        sp.Children.Add(num);
        return new Border { Style = (Style)Application.Current.FindResource("Card"), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0), Child = sp };
    }

    private static FrameworkElement BuildItem(Item it, Action<LotRowVm> onPick)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var w in it.Why)
        {
            bool hard = w == "OUT OF LIMIT" || w == "INCOMPLETE";
            line.Children.Add(new Border
            {
                Background = hard ? Res("BadBrush") : new SolidColorBrush(Color.FromRgb(0xE6, 0x7E, 0x22)),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = w, Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold },
            });
        }
        var r = it.Row;
        line.Children.Add(new TextBlock
        {
            Text = $"{r.Machine}  \u00B7  {r.Wafer}  \u00B7  {r.RowbarNo}{r.Block}  \u00B7  {r.Start}",
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Foreground = Res("InkBrush"),
        });
        var row = new Border { Background = Brushes.Transparent, Padding = new Thickness(6, 4, 6, 4), CornerRadius = new CornerRadius(4), Cursor = System.Windows.Input.Cursors.Hand, Child = line, ToolTip = "Select this lot in ALL MEASURE ROWBAR" };
        var hover = Application.Current.TryFindResource("SubtleBrush") as Brush ?? Brushes.Transparent;
        row.MouseEnter += (_, _) => row.Background = hover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) => onPick(r);
        return row;
    }
}
