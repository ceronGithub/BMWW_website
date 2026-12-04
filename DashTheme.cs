using System.Windows;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Ang look ng Dashboard: "Dark Console" (madilim na console, navy sidebar). Ang dating "Clean Console" (light) ay nasa CleanColors pa rin.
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

    // Dark console: malalim na itim-asul na background, malinaw na teksto, malinaw na kulay ng status (Ok/Warn/Bad).
    private static readonly Dictionary<string, string> DarkColors = new()
    {
        ["PlateBrush"] = "#0B0F14", ["PanelBrush"] = "#131A22", ["InkBrush"] = "#E6EDF3", ["MutedBrush"] = "#8B98A8",
        ["RuleBrush"] = "#243040", ["BarBrush"] = "#0A0E13", ["BarMutedBrush"] = "#5B6878", ["AccentBrush"] = "#3B82F6",
        ["OkBrush"] = "#2EA043", ["WarnBrush"] = "#D29922", ["BadBrush"] = "#E5484D",
        ["CanvasBrush"] = "#0B0F14", ["CardEdgeBrush"] = "#1F2A37", ["SubtleBrush"] = "#101720", ["HoverRowBrush"] = "#182230",
        ["SelectRowBrush"] = "#17304F", ["AccentSoftBrush"] = "#14284A", ["OkSoftBrush"] = "#12301E",
        ["WarnSoftBrush"] = "#3A2D10", ["BadSoftBrush"] = "#3C1A18", ["RowLineBrush"] = "#1B2531",
    };

    public static void Apply()
    {
        try
        {
            var set = DarkColors;
            var res = Application.Current.Resources;

            foreach (var (key, hex) in set)
            {
                if (res[key] is SolidColorBrush b && !b.IsFrozen)
                    b.Color = (Color)ColorConverter.ConvertFromString(hex);
            }

            if (res["HeaderGradientBrush"] is LinearGradientBrush g && !g.IsFrozen && g.GradientStops.Count >= 2)
            {
                g.GradientStops[0].Color = (Color)ColorConverter.ConvertFromString("#0A0E13");
                g.GradientStops[1].Color = (Color)ColorConverter.ConvertFromString("#16202D");
            }
        }
        catch (Exception ex) { DashLog.Error("Apply theme", ex); }
    }
}
