// FILE:    Dashboard\ViewerMode.cs
// PURPOSE: VW-01: isang depinisyon ng VIEWER PC (may Server path, WALANG Saving path = nanonood lang, read only) at ang badge sa header ng BMWW at ng CLO1A.
// DEPENDS: DashSaving, Clo1aServerCorrel
// VERSION: v1 | 2026-12-13 | bago (VW-01)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Viewer PC = may Server path at walang Saving path. Ang main PC (may Saving path) ay hindi viewer.
/// BMWW: ang Saving path ng BMWW Dashboard (DashSaving). CLO1A: ang CLO1A Saving path (Clo1aSaving; parehong depinisyon ng SRV-03, Clo1aServerCorrel.IsViewer).
/// Ang VW-01 ay badge lang; ang pagpatay ng mga sulat (VW-02) at pag-disable ng mga edit (VW-03) ay hiwalay na task.
/// </summary>
public static class ViewerMode
{
    public const string BadgeText = "VIEWER PC (read only)";

    /// <summary>VW-02: ang huling resulta ng IsBmwwViewer sa PC na ito (ina-update ng MainWindow.UpdatePathText kapag nagbago ang Server path o Saving path).
    /// Naka-cache para ang mga sulat (DesktopLotCopy, GroupExcelPatch) ay hindi magbabasa ng file kada tawag.</summary>
    public static volatile bool BmwwViewer;

    /// <summary>BMWW Dashboard: may Server path at walang Saving path (Settings > About and Paths).</summary>
    public static bool IsBmwwViewer(string? server)
    {
        if (string.IsNullOrWhiteSpace(server)) return false;
        return DashSaving.Load().Saving.Length == 0;
    }

    /// <summary>Dashboard CLO1A: may Server path at walang CLO1A Saving path.</summary>
    public static bool IsClo1aViewer(string? server) => Clo1aServerCorrel.IsViewer((server ?? "").Trim());

    /// <summary>VW-03: mensahe kapag may sinubukang isulat sa Server ang viewer PC.</summary>
    public const string ReadOnlyMessage = "This is a viewer PC (read only): it has a Server path but no Saving path. Set the Saving path in Settings to make changes.";

    /// <summary>VW-03: hadlang ng mga store na sumusulat sa Server. Itinatapon ang exception na ipinapakita ng caller bilang error (ang UI ay naka-disable na rin).</summary>
    public static void ThrowIfViewer()
    {
        if (BmwwViewer) throw new InvalidOperationException(ReadOnlyMessage);
    }

    public static string Tip(bool clo1a) => clo1a
        ? "This PC has a Server path but no CLO1A Saving path, so it only reads from the Server (read only).\nSet the CLO1A Saving path in CLO1A > Settings to make it the main PC."
        : "This PC has a Server path but no Saving path, so it only reads from the Server (read only).\nSet the Saving path in Settings > About and Paths to make it a main PC.";

    /// <summary>Badge para sa header (code); nakatago (Collapsed) hanggang i-set ang Visibility.</summary>
    public static Border CreateBadge(bool clo1a)
    {
        var warn = Application.Current.TryFindResource("WarnBrush") as Brush ?? Brushes.DarkOrange;
        return new Border
        {
            Background = warn, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 4, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, ToolTip = Tip(clo1a),
            Child = new TextBlock { Text = BadgeText, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 }
        };
    }
}
