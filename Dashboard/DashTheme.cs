using System.Windows;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Ang look ng Dashboard: "Clean Console" (light, navy sidebar).
/// Kinukulayan lang ang mga brush ng Theme.xaml habang tumatakbo ang Dashboard (hindi binabago ang Theme.xaml,
/// kaya hindi apektado ang TDK-TPC). 
/// </summary>
public static class DashTheme
{

    private static readonly Dictionary<string, string> CleanColors = new()
    {
        ["PlateBrush"] = "#E6E9EC", ["PanelBrush"] = "#FFFFFF", ["InkBrush"] = "#0F1A2A", ["MutedBrush"] = "#5A6678",
        ["RuleBrush"] = "#CBD2D8", ["BarBrush"] = "#0F1A2A", ["BarMutedBrush"] = "#9FB0C6", ["AccentBrush"] = "#2F6FED",
        ["OkBrush"] = "#1C7A47", ["WarnBrush"] = "#B7791F", ["BadBrush"] = "#C4382E",
        ["CanvasBrush"] = "#F3F5F8", ["CardEdgeBrush"] = "#E4E8EE", ["SubtleBrush"] = "#F7F9FB", ["HoverRowBrush"] = "#F1F5F9",
        ["SelectRowBrush"] = "#E3EEFC", ["AccentSoftBrush"] = "#E6EFFC", ["OkSoftBrush"] = "#E3F4EA",
        ["WarnSoftBrush"] = "#FAEFD9", ["BadSoftBrush"] = "#FAE6E3", ["RowLineBrush"] = "#EEF1F5",
    };

    public static void Apply()
    {
        try
        {
            var set = CleanColors;
            var res = Application.Current.Resources;

            foreach (var (key, hex) in set)
            {
                if (res[key] is SolidColorBrush b && !b.IsFrozen)
                    b.Color = (Color)ColorConverter.ConvertFromString(hex);
            }

            if (res["HeaderGradientBrush"] is LinearGradientBrush g && !g.IsFrozen && g.GradientStops.Count >= 2)
            {
                g.GradientStops[0].Color = (Color)ColorConverter.ConvertFromString("#0F1A2A");
                g.GradientStops[1].Color = (Color)ColorConverter.ConvertFromString("#1E2D45");
            }
        }
        catch (Exception ex) { DashLog.Error("Apply theme", ex); }
    }
}
