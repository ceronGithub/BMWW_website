using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BMWW;

/// <summary>
/// S4-09 / S4-29 (GOLDEN RULE: may icons, smooth animation) - lalagyan ng icon ang mga button na teksto lang ang laman, at ang icon ay
/// lumalaki nang smooth (1.25x) kapag hinover at bumabalik kapag umalis ang mouse. Code lang (walang binago sa XAML / Theme ng mga page):
/// tinatawag ito ng page pagkatapos mag-Loaded. Ligtas ulitin: ang button na ang Content ay hindi na teksto (may icon na) ay nilalaktawan.
/// Ang Tag, Style, Click at Width ng button ay hindi ginagalaw. Walang icon = hindi ginagalaw ang button.
/// </summary>
public static class ButtonIcons
{
    private static readonly FontFamily SymbolFont = new("Segoe UI Symbol");

    /// <summary>Icon (glyph ng Segoe UI Symbol) para sa label ng button; null kung walang nakatakda.</summary>
    public static string? IconFor(string label)
    {
        var t = label.Trim().TrimEnd('.', '…').ToUpperInvariant();
        switch (t)
        {
            case "REFRESH": return "⟳";
            case "SET BARCODE": return "▦";
            case "SET TAG": return "⚑";
            case "SET OPERATOR": return "☺";
            case "SET BAR TYPE": return "▭";
            case "SET STATUS": return "◉";
            case "SET REMARKS": return "✎";
            case "ATTACH IMAGE": return "▣";
            case "ADD GROUP": return "✚";
            case "SAVE CHANGES": case "SAVE": case "APPLY": return "✔";
            case "CANCEL": return "✕";
            case "BROWSE": case "OPEN PATH DIRECTORY": case "OPEN SAVING FOLDER": case "OPEN SERVER FOLDER": return "▤";
            case "RESET TO DEFAULT": case "RESET GAMES PASSWORD TO DEFAULT": return "↺";
            case "CHANGE SETTINGS": return "⚙";
            case "CREATE DESKTOP SHORTCUT": return "❖";
            case "UNINSTALL BMWW": return "✖";
            case "SEARCH": return "⌕";                  // S4-29: Search Files
            case "STOP": return "■";
            case "CLEAR": return "⌫";
            case "SEND": return "➤";
            case "OPEN": return "↗";
            case "MASTER CORREL": case "CALIBRATION CORREL": return "◎";           // S4-29: Master, Calibration, Trend
            case "MASTER REPEATABILITY": case "CALIBRATION REPEATABILITY": return "≋";
            case "COMPARE VS PREVIOUS": return "⇄";
            case "EXPORT TO EXCEL": return "⬇";
            case "USE THIS RECORD": return "✔";
            case "RUN TREND": return "▶";
            case "RESET ALL SET": return "↺";
            case "RECORDS OF THE DAY": return "☰";
            case "UPDATE MASTER_TREND": return "⟳";
            case "OPEN FOLDER": return "▤";                                         // S4-29: Dashboard
            case "VIEW": return "▣";
            case "REMOVE": return "✕";
            case "REMOVE FROM GROUP": return "⊖";
            case "ADD": case "CREATE GROUP": return "✚";
            case "GAMES": case "ADVANCE-SETTINGS": return "♟";
            case "SETTINGS": return "⚙";
            case "UNINSTALL DASHBOARD": return "✖";
            case "OPEN BAT": return "▶";
            case "RENAME": return "✎";
            case "SAVE LIMITS": return "✔";
        }
        if (t.StartsWith("OPEN ") && t.EndsWith(" LOCATION")) return "▤";
        return null;
    }

    /// <summary>Lagyan ng icon ang lahat ng text-only na Button sa loob ng root (logical tree).</summary>
    public static void Apply(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject d) continue;
            if (d is Button b && b.Content is string label)
            {
                var icon = IconFor(label);
                if (icon != null) Decorate(b, icon, label);
            }
            Apply(d);
        }
    }

    /// <summary>
    /// Palitan ang teksto ng button nang hindi nawawala ang icon (hal. SEND -> SENDING...). Kapag walang icon ang button,
    /// ang Content ang pinapalitan gaya ng dati.
    /// </summary>
    public static void SetLabel(Button b, string label)
    {
        if (b.Content is StackPanel sp && sp.Children.Count == 2 && sp.Children[1] is TextBlock t) t.Text = label;
        else b.Content = label;
    }

    private static void Decorate(Button b, string icon, string label)
    {
        var scale = new ScaleTransform(1, 1);
        var glyph = new TextBlock
        {
            Text = icon,
            FontFamily = SymbolFont,
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = scale,
        };
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(glyph);
        panel.Children.Add(text);
        b.Content = panel;

        b.MouseEnter += (_, _) => Animate(scale, 1.25, 160);
        b.MouseLeave += (_, _) => Animate(scale, 1.0, 200);
    }

    private static void Animate(ScaleTransform s, double to, int ms)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
