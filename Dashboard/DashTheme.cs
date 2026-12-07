using System.Windows;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Ang look ng Dashboard: "Dark Console" (slate na console, sky-blue accent). Ang dating "Clean Console" (light) ay nasa CleanColors pa rin.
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

    // Dark console (bagong palette, buong Dashboard): slate na background, sky-blue accent; green = OK / CL, amber = ONGOING, red = UCL / LCL / OUT OF LIMIT.
    private static readonly Dictionary<string, string> DarkColors = new()
    {
        ["PlateBrush"] = "#0A1016", ["PanelBrush"] = "#111B24", ["InkBrush"] = "#E8F0F6", ["MutedBrush"] = "#8CA0B2",
        ["RuleBrush"] = "#223444", ["BarBrush"] = "#080D12", ["BarMutedBrush"] = "#5F7284", ["AccentBrush"] = "#38BDF8",
        ["OkBrush"] = "#34D399", ["WarnBrush"] = "#FBBF24", ["BadBrush"] = "#F87171",
        ["CanvasBrush"] = "#0A1016", ["CardEdgeBrush"] = "#223444", ["SubtleBrush"] = "#0E1720", ["HoverRowBrush"] = "#16232F",
        ["SelectRowBrush"] = "#0E2E42", ["AccentSoftBrush"] = "#0E2E42", ["OkSoftBrush"] = "#0F3326",
        ["WarnSoftBrush"] = "#3A2D0B", ["BadSoftBrush"] = "#3E1B1B", ["RowLineBrush"] = "#16232F", ["InputBrush"] = "#0C141C",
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
                g.GradientStops[0].Color = (Color)ColorConverter.ConvertFromString("#080D12");
                g.GradientStops[1].Color = (Color)ColorConverter.ConvertFromString("#13212D");
            }
        }
        catch (Exception ex) { DashLog.Error("Apply theme", ex); }
    }
}
