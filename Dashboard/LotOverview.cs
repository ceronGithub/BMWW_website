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

    public void Render(StackPanel host, IReadOnlyList<LotRowVm> shown, Action<LotRowVm> onPick)
    {
        WaferLimitUi.MarkPerWafer(shown);                 // AverageOut ayon sa limit ng sariling wafer ng row
        int ongoing = shown.Count(r => r.Status == "ONGOING");
        int done = shown.Count(r => r.Status == "DONE");
        int outLimit = shown.Count(r => r.AverageOut);
        int overrides = shown.Count(r => r.OverrideReason.Length > 0);      // BARCODE-01: lot na walang barcode pero may override

        var items = new List<Item>();
        foreach (var r in shown.OrderByDescending(x => x.StartTime))
        {
            var why = new List<string>();
            if (r.OverdueShown) why.Add("OVER TIME");
            if (r.AverageOut) why.Add("OUT OF LIMIT");
            if (AttentionTags.Contains(r.Tag, StringComparer.OrdinalIgnoreCase)) why.Add(r.Tag.ToUpperInvariant());
            if (why.Count > 0 && r.Status != "ONGOING") items.Add(new Item(r, why));      // kapareho ng board: ang ongoing ay hindi bilang NEEDS ATTENTION
        }

        var sig = $"{shown.Count}|{ongoing}|{done}|{outLimit}|{overrides}|" + string.Join(";", items.Select(i => i.Row.Key + ":" + string.Join(",", i.Why)));
        if (sig == _sig) return;
        _sig = sig;

        host.Children.Clear();
        var kpis = new UniformGrid { Rows = 1, Columns = 6, Margin = new Thickness(0, 0, -8, 10) };
        kpis.Children.Add(Kpi("LOTS", shown.Count, null));
        kpis.Children.Add(Kpi("ONGOING", ongoing, "AccentBrush"));
        kpis.Children.Add(Kpi("DONE", done, "OkBrush"));
        kpis.Children.Add(Kpi("OUT OF LIMIT", outLimit, outLimit > 0 ? "BadBrush" : null));
        kpis.Children.Add(Kpi("NEEDS ATTENTION", items.Count, items.Count > 0 ? "BadBrush" : null));
        var overrideCard = Kpi("OVERRIDE", overrides, overrides > 0 ? "WarnBrush" : null);
        if (overrides > 0)          // BARCODE-06: i-click para makita ang ulat (sino, kailan, dahilan)
        {
            var overridden = shown.Where(r => r.OverrideReason.Length > 0).ToList();
            overrideCard.Cursor = System.Windows.Input.Cursors.Hand;
            overrideCard.ToolTip = "Click to see who overrode, when, and why";
            overrideCard.MouseLeftButtonUp += (_, _) => OverrideReportWindow.Open(Window.GetWindow(host), overridden);
        }
        kpis.Children.Add(overrideCard);
        host.Children.Add(kpis);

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
