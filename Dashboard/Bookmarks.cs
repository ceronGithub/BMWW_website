using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Mga bookmark sa kaliwang gilid (taas pababa): TARGETING, CYCLE, BSL, CLO1A, BMWW, QST.
/// Bawat isa ay may sariling slide-out panel at sariling view. Ang BMWW ang dashboard (dating itsura, walang binago);
/// ang iba ay may placeholder muna ("Nothing here yet.") hanggang malagay ang laman.
/// Pindot sa ibang bookmark = lilipat sa view niya; pindot ulit = bukas / sara ang panel; pindot sa BMWW = balik sa dashboard.
/// </summary>
public partial class MainWindow
{
    private sealed class Bm
    {
        public Bm(string name, RadioButton tab, Border panelHost, TranslateTransform panelShift, TranslateTransform tabShift, UIElement? view)
        {
            Name = name; Tab = tab; PanelHost = panelHost; PanelShift = panelShift; TabShift = tabShift; View = view;
        }
        public string Name { get; }
        public RadioButton Tab { get; }
        public Border PanelHost { get; }
        public TranslateTransform PanelShift { get; }
        public TranslateTransform TabShift { get; }
        public UIElement? View { get; }     // null = ang dashboard (ContentGrid)
    }

    /// <summary>Host ng Targeting page (dating tab sa BMWW dashboard; ngayon nasa TARGETING bookmark). TargetingPage.Init ang pumupuno.</summary>
    private readonly StackPanel TargetingHost = new();

    private readonly List<Bm> _bms = new();
    private Bm _activeBm = null!;
    private Bm _bmBmww = null!;

    private void InitBookmarks()
    {
        var viewHost = (Grid)QstView.Parent;           // parehong grid ng dashboard content

        TargetingHost.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "InkBrush");

        // TARGETING, CYCLE, BSL, CLO1A: nasa itaas ng BMWW, ayon sa pagkakasunod
        int tabIndex = 0;
        foreach (var name in new[] { "TARGETING", "CYCLE", "BSL", "CLO1A", "CHAT" })
        {
            var panel = BuildBookmarkPanel(name, out var panelShift);
            var tabShift = new TranslateTransform();
            var tab = BuildBookmarkTab(name, tabShift);
            var view = name == "CHAT" ? new DashChat(() => _settings.ServerPath, tab).View : BuildBookmarkView(name);
            tab.Click += Bm_Click;

            BookmarkRail.Children.Insert(BookmarkRail.Children.IndexOf(BookmarkTabs), panel);   // nasa ilalim ng mga tab
            if (name == "CHAT") { tab.Margin = new Thickness(0, 8, 0, 0); BookmarkTabs.Children.Add(tab); }   // nasa ilalim ng QST
            else BookmarkTabs.Children.Insert(tabIndex++, tab);
            viewHost.Children.Add(view);
            _bms.Add(new Bm(name, tab, panel, panelShift, tabShift, view));
        }

        _bmBmww = new Bm("BMWW", BookmarkBmww, RailPanelHost, RailPanelShift, BookmarkShift, null);
        _bms.Add(_bmBmww);
        _bms.Add(new Bm("QST", BookmarkQst, QstPanelHost, QstPanelShift, QstTabShift, QstView));
        _activeBm = _bmBmww;
    }

    private RadioButton BuildBookmarkTab(string name, TranslateTransform shift)
    {
        return new RadioButton
        {
            GroupName = "Bookmark",
            Style = (Style)FindResource("BookmarkTab"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 8),
            ToolTip = name + " (click to open / close)",
            RenderTransform = shift,
            Content = new TextBlock
            {
                Text = name,
                HorizontalAlignment = HorizontalAlignment.Center,
                LayoutTransform = new RotateTransform(270),
            },
        };
    }

    private Border BuildBookmarkPanel(string name, out TranslateTransform shift)
    {
        shift = new TranslateTransform(-RailWidth, 0);

        var badgeText = new TextBlock
        {
            Text = name.Length > 3 ? name[..3] : name,
            Foreground = Brushes.White,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(9),
            VerticalAlignment = VerticalAlignment.Center, Child = badgeText,
        };
        badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 22) };
        head.Children.Add(badge);
        head.Children.Add(new TextBlock
        {
            Text = name, Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0),
        });

        var body = new StackPanel();
        body.Children.Add(head);
        var bottom = new StackPanel();
        if (name == "CLO1A") BuildClo1aNav(body, bottom);          // Dashboard sa itaas, Settings sa ibaba (Clo1aSidebar.cs)
        else if (name != "CHAT" && name != "BSL") body.Children.Add(new TextBlock
        {
            Text = "Nothing here yet.", Foreground = Hex("#8FA3BA"), FontSize = 12,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 0, 0),
        });

        var dock = new DockPanel();          // LastChildFill: ang body ang pumupuno, ang bottom ay nakadikit sa ibaba
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        dock.Children.Add(body);

        return new Border
        {
            Width = RailWidth, HorizontalAlignment = HorizontalAlignment.Left,
            Background = Hex("#0F1A2A"), Padding = new Thickness(14, 22, 14, 22),
            IsHitTestVisible = false, RenderTransform = shift, Child = dock,
        };
    }

    private Grid BuildBookmarkView(string name)
    {
        var view = new Grid { Visibility = Visibility.Collapsed };
        view.SetResourceReference(Panel.BackgroundProperty, "CanvasBrush");
        Grid.SetColumn(view, 1);

        var head = new StackPanel { Margin = new Thickness(40, 22, 28, 0), VerticalAlignment = VerticalAlignment.Top };
        head.Children.Add(new TextBlock { Text = name, FontSize = 22, FontWeight = FontWeights.Bold });
        var sub = new TextBlock { Text = name + " view", Margin = new Thickness(0, 3, 0, 0) };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        head.Children.Add(sub);
        // CLO1A: header na kapareho ng BMWW (Clo1aHeader.cs) + Dashboard / Settings sa ilalim (Clo1aSidebar.cs); ang iba ay simpleng title lang
        if (name == "CLO1A") return BuildClo1aView(view);
        if (name == "TARGETING")
        {
            // Targeting page (TargetingPage.cs): pamagat sa itaas, ang page sa ilalim (kapareho ng dating tab, walang scroll na dinagdag)
            view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var title = new TextBlock { Text = "Targeting", FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(40, 22, 28, 0) };
            TargetingHost.Margin = new Thickness(40, 0, 28, 0);
            Grid.SetRow(TargetingHost, 1);
            view.Children.Add(title);
            view.Children.Add(TargetingHost);
            return view;
        }
        view.Children.Add(head);
        if (name == "BSL")                                  // BslPage.cs
        {
            view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sub.Text = "Incoming / oven tracking";
            var bsl = new BslPage(() => _settings.ServerPath).View;
            bsl.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "InkBrush");
            Grid.SetRow(bsl, 1);
            view.Children.Add(bsl);
            return view;
        }

        var empty = new TextBlock
        {
            Text = "Nothing here yet.", FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        view.Children.Add(empty);
        return view;
    }

    private async void Bm_Click(object sender, RoutedEventArgs e)
    {
        var bm = _bms.FirstOrDefault(b => ReferenceEquals(b.Tab, sender));
        if (bm == null) return;
        if (!ReferenceEquals(bm, _activeBm)) await SwitchBookmark(bm);
        else await SetRail(!_railOpen);
    }

    /// <summary>Lumipat ng bookmark. Kung bukas ang rail, magpapalit ng panel; kung sarado, bubuksan.</summary>
    private async Task SwitchBookmark(Bm target, bool openRail = true)
    {
        if (ReferenceEquals(_activeBm, target)) return;

        var old = _activeBm;
        _activeBm = target;

        ContentGrid.Visibility = target.View == null ? Visibility.Visible : Visibility.Collapsed;
        foreach (var b in _bms)
            if (b.View != null) b.View.Visibility = ReferenceEquals(b, target) ? Visibility.Visible : Visibility.Collapsed;

        if (_railOpen)
        {
            // bukas na ang rail: palitan lang ang panel nang walang animation (hindi dapat mag-slide ulit)
            old.PanelHost.IsHitTestVisible = false;
            target.PanelHost.IsHitTestVisible = true;
            SetShiftNow(old.PanelShift, -RailWidth);
            SetShiftNow(target.PanelShift, 0);
        }
        else if (openRail)
        {
            await SetRail(true);
        }

        if (target.View == null) await RefreshAsync(false);            // balik sa dashboard: i-update ang laman
    }

    /// <summary>Ilagay agad ang panel sa posisyon (itinitigil ang animation), para walang slide.</summary>
    private static void SetShiftNow(TranslateTransform shift, double x)
    {
        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.X = x;
    }
}
