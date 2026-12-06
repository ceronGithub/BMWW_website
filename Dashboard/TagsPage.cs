using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// S4-22 (AB681): TAGS sa sidebar. Pill badge na may kulay at icon kada tag, bilang ng lot na may tag, at bar ng bahagi sa lahat ng lot.
/// Read-only: ang tag ay itinatakda pa rin sa Lot tracking (Per shift TAG dropdown) o sa Slider_lapping. Ang pinagmulan ay ang mga lot na
/// nasa Dashboard na (walang bagong file, walang sinusulat). Binubuo lang ulit kapag nagbago ang bilang kada tag (hindi nare-reset ang animation kada refresh).
/// </summary>
public static class TagsPage
{
    // kapareho ng LotShiftView.BaseTags: lagi itong nakikita kahit wala pang lot
    private static readonly string[] BaseTags = { "Incomplete", "Passed with remark", "Re-measure", "Rework", "On hold" };
    private const string NoTag = "NO TAG";

    /// <summary>Kulay ng tag: Incomplete = pula, Passed with remark = amber, Re-measure = asul, Rework = lila, On hold = abuhin, NO TAG = mapusyaw, iba = berde-asul.</summary>
    public static Color TagColor(string tag) => tag.Trim().ToLowerInvariant() switch
    {
        "incomplete" => Color.FromRgb(0xC0, 0x39, 0x2B),
        "passed with remark" => Color.FromRgb(0xD9, 0x8E, 0x04),
        "re-measure" => Color.FromRgb(0x1E, 0x6F, 0xD9),
        "rework" => Color.FromRgb(0x8E, 0x44, 0xAD),
        "on hold" => Color.FromRgb(0x5B, 0x6F, 0x86),
        "no tag" or "" => Color.FromRgb(0x8A, 0x97, 0xA6),
        _ => Color.FromRgb(0x16, 0x8F, 0x86)
    };

    private static string TagIcon(string tag) => tag.Trim().ToLowerInvariant() switch
    {
        "incomplete" => "\uE7BA",          // warning
        "passed with remark" => "\uE73E",  // check
        "re-measure" => "\uE72C",          // refresh
        "rework" => "\uE90F",              // tools
        "on hold" => "\uE769",             // pause
        _ => "\uE8EC"                      // tag
    };

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    /// <summary>Isulat ang laman ng host. Ibinabalik ang signature; kung pareho sa dating signature, hindi na ire-render.</summary>
    public static string Render(Panel host, IReadOnlyCollection<LotRowVm> lots, string previousSignature)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in BaseTags) counts[t] = 0;
        foreach (var l in lots)
        {
            var t = string.IsNullOrWhiteSpace(l.Tag) ? NoTag : l.Tag.Trim();
            counts[t] = counts.TryGetValue(t, out var n) ? n + 1 : 1;
        }

        var order = counts.OrderBy(k => k.Key.Equals(NoTag, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                          .ThenByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var sig = lots.Count + "|" + string.Join("|", order.Select(k => k.Key + "=" + k.Value));
        if (sig == previousSignature) return sig;

        host.Children.Clear();
        int total = Math.Max(1, lots.Count);
        int i = 0;
        foreach (var (name, count) in order)
        {
            var color = TagColor(name);
            var card = Card(name, count, total, color);
            // fade-in + dulas pataas, isa-isang lumalabas
            card.Opacity = 0;
            var move = new TranslateTransform(0, 14);
            card.RenderTransform = move;
            var begin = TimeSpan.FromMilliseconds(60 * i++);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(380)) { BeginTime = begin, EasingFunction = ease });
            host.Children.Add(card);
        }
        return sig;
    }

    private static Border Card(string name, int count, int total, Color color)
    {
        var ink = Res("InkBrush", Brushes.Black);
        var muted = Res("MutedBrush", Brushes.Gray);

        // pill badge: icon + pangalan
        var pill = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(color),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = TagIcon(name), FontFamily = new FontFamily("Segoe MDL2 Assets"), Foreground = Brushes.White, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) },
                    new TextBlock { Text = name, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };

        // bar ng bahagi sa lahat ng lot (lumalaki mula 0)
        double share = count / (double)total;
        var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Res("RowLineBrush", Brushes.LightGray), Margin = new Thickness(0, 12, 0, 0), ClipToBounds = true };
        var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(color), HorizontalAlignment = HorizontalAlignment.Left };
        var scale = new ScaleTransform(0, 1);
        fill.RenderTransform = scale;
        fill.Width = 400;                      // ang tunay na lapad ay mula sa ScaleX = share (ClipToBounds ng track)
        track.Child = fill;
        track.SizeChanged += (_, e) =>
        {
            fill.Width = e.NewSize.Width;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(share, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        };

        var countText = new TextBlock { Text = count.ToString(), FontSize = 30, FontWeight = FontWeights.Bold, Foreground = ink, Margin = new Thickness(0, 12, 0, 0) };
        var sub = new TextBlock { Text = count == 1 ? $"lot  -  {share:P0} of all" : $"lots  -  {share:P0} of all", Foreground = muted, FontSize = 12 };

        return new Border
        {
            Width = 230, Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(16, 14, 16, 16), CornerRadius = new CornerRadius(12),
            Background = Res("PanelBrush", Brushes.White), BorderBrush = Res("CardEdgeBrush", Brushes.LightGray), BorderThickness = new Thickness(1),
            Child = new StackPanel { Children = { pill, countText, sub, track } }
        };
    }
}
