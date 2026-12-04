using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Mga layout ng Dashboard. Ang Classic ay ang dating itsura (walang binago).
/// Ang 5 bagong layout ay inaayos lang ang pwesto at itsura ng parehong mga element (header, toolbar, KPI, tabs),
/// kaya walang nagbago sa logic ng refresh o ng data. Ang BMWW sliding bar / sidebar ay hindi ginagalaw ng alinmang layout.
/// Palitan: "Layout" button sa sidebar. Naka-save sa dashboard_settings.json (Layout).
/// </summary>
public partial class MainWindow
{
    private static readonly string[] LayoutNames =
    {
        "Classic", "Compact Bar", "Right Panel", "Hero Banner", "Tab Strip", "Dark Console",
    };

    private int _layout = -1;
    private readonly List<RadioButton> _stripTabs = new();

    private Border[] KpiCards => new[] { Kpi1, Kpi2, Kpi3, Kpi4, Kpi5 };

    // Kulay ng value ng bawat KPI sa Classic (index 0 = default na kulay ng text)
    private static readonly string?[] KpiValueBrushKeys = { null, "OkBrush", "BadBrush", "WarnBrush", "AccentBrush" };

    private static SolidColorBrush Hex(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    private void InitLayouts()
    {
        BuildTopTabs();
        MainTabs.SelectionChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, MainTabs)) SyncTopTabs();
        };
        ApplyLayout(_settings.Layout);
    }

    /// <summary>Layout button sa sidebar: susunod na layout (paikot).</summary>
    private void Layout_Click(object sender, RoutedEventArgs e)
    {
        ApplyLayout((_layout + 1) % LayoutNames.Length);
        _settings.Save();
        Toast("Layout: " + LayoutNames[_layout], ToastKind.Info);
    }

    // ---------- tab strip (Tab Strip layout) ----------

    private void BuildTopTabs()
    {
        TopTabsPanel.Children.Clear();
        _stripTabs.Clear();
        for (int i = 0; i < MainTabs.Items.Count; i++)
        {
            int index = i;
            var rb = new RadioButton
            {
                GroupName = "Strip",
                Content = (MainTabs.Items[i] as TabItem)?.Header as string ?? "",
                Style = (Style)FindResource("PillTab"),
            };
            rb.Click += (_, _) => SelectTab(index);
            _stripTabs.Add(rb);
            TopTabsPanel.Children.Add(rb);
        }
        SyncTopTabs();
    }

    /// <summary>Pindot sa strip: ang sidebar item ang ina-check, kaya sabay ang sidebar at ang strip.</summary>
    private void SelectTab(int index)
    {
        var nav = LogicalDescendants<RadioButton>(RailPanelHost)
            .FirstOrDefault(r => r.GroupName == "Nav" && (r.Tag as string) == index.ToString());
        if (nav != null) nav.IsChecked = true;                 // tatawag sa Nav_Checked -> MainTabs
        else MainTabs.SelectedIndex = index;
    }

    private void SyncTopTabs()
    {
        int i = MainTabs.SelectedIndex;
        if (i >= 0 && i < _stripTabs.Count) _stripTabs[i].IsChecked = true;
    }

    private static IEnumerable<T> LogicalDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject d) continue;
            if (d is T t) yield return t;
            foreach (var inner in LogicalDescendants<T>(d)) yield return inner;
        }
    }

    // ---------- apply ----------

    private void ApplyLayout(int n)
    {
        n = Math.Clamp(n, 0, LayoutNames.Length - 1);
        ResetLayout();
        switch (n)
        {
            case 1: LayoutCompactBar(); break;
            case 2: LayoutRightPanel(); break;
            case 3: LayoutHeroBanner(); break;
            case 4: LayoutTabStrip(); break;
            case 5: LayoutDarkConsole(); break;
        }
        _layout = n;
        _settings.Layout = n;
        LayoutBtn.Content = "Layout: " + LayoutNames[n];
        SyncTopTabs();
    }

    private static void Place(FrameworkElement el, int row, int col, int rowSpan = 1, int colSpan = 1)
    {
        Grid.SetRow(el, row);
        Grid.SetColumn(el, col);
        Grid.SetRowSpan(el, rowSpan);
        Grid.SetColumnSpan(el, colSpan);
    }

    private void SetContentColumns(params GridLength[] widths)
    {
        ContentGrid.ColumnDefinitions.Clear();
        foreach (var w in widths) ContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
    }

    private void SetKpiGrid(bool vertical)
    {
        KpiGrid.ColumnDefinitions.Clear();
        KpiGrid.RowDefinitions.Clear();
        var cards = KpiCards;
        if (vertical)
        {
            KpiGrid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < cards.Length; i++)
            {
                KpiGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(cards[i], i);
                Grid.SetColumn(cards[i], 0);
            }
        }
        else
        {
            for (int i = 0; i < cards.Length; i++)
            {
                KpiGrid.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetRow(cards[i], 0);
                Grid.SetColumn(cards[i], i);
            }
        }
    }

    private static (StackPanel Root, TextBlock Label, TextBlock Value) KpiParts(Border card)
    {
        var root = (StackPanel)card.Child;
        var labelRow = (StackPanel)root.Children[0];
        return (root, (TextBlock)labelRow.Children[1], (TextBlock)root.Children[1]);
    }

    /// <summary>Ibalik ang lahat sa dating (Classic) na itsura bago maglagay ng ibang layout.</summary>
    private void ResetLayout()
    {
        SetContentColumns(new GridLength(1, GridUnitType.Star));

        BannerHost.Visibility = Visibility.Collapsed;
        BannerHost.Background = null;
        BannerHost.CornerRadius = new CornerRadius(0);
        BannerHost.Margin = new Thickness(0);
        Place(BannerHost, 0, 0, 3, 1);

        TopTabsHost.Visibility = Visibility.Collapsed;
        TopTabsHost.Margin = new Thickness(28, 14, 28, 0);
        Place(TopTabsHost, 3, 0);

        HeaderBar.Padding = new Thickness(28, 22, 28, 0);
        Place(HeaderBar, 0, 0);
        PageTitle.FontSize = 22;
        PageTitle.ClearValue(TextBlock.ForegroundProperty);
        ServerPathText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        LastRefreshText.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        ToolbarBar.Margin = new Thickness(28, 16, 28, 0);
        ToolbarBar.VerticalAlignment = VerticalAlignment.Stretch;
        ToolbarBar.HorizontalAlignment = HorizontalAlignment.Stretch;
        Place(ToolbarBar, 1, 0);
        AutoRefreshBox.SetResourceReference(Control.ForegroundProperty, "MutedBrush");

        KpiGrid.Margin = new Thickness(28, 16, 28, 0);
        KpiGrid.VerticalAlignment = VerticalAlignment.Stretch;
        Place(KpiGrid, 2, 0);
        SetKpiGrid(false);

        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.Padding = new Thickness(18, 14, 18, 14);
            k.Margin = new Thickness(0, 0, i == cards.Length - 1 ? 0 : 12, 0);
            k.ClearValue(Border.BackgroundProperty);
            k.ClearValue(Border.BorderBrushProperty);
            k.ClearValue(Border.BorderThicknessProperty);
            k.ClearValue(Border.CornerRadiusProperty);

            var (root, label, value) = KpiParts(k);
            root.Orientation = Orientation.Vertical;
            label.ClearValue(TextBlock.ForegroundProperty);
            value.FontSize = 30;
            value.Margin = new Thickness(0, 6, 0, 0);
            value.VerticalAlignment = VerticalAlignment.Stretch;
            var key = KpiValueBrushKeys[i];
            if (key == null) value.ClearValue(TextBlock.ForegroundProperty);
            else value.SetResourceReference(TextBlock.ForegroundProperty, key);
        }

        TabsHost.Margin = new Thickness(28, 18, 28, 24);
        Place(TabsHost, 4, 0);
    }

    // ---------- 1. Compact Bar: manipis na KPI chips + toolbar sa iisang hilera, mas maluwag ang tables ----------

    private void LayoutCompactBar()
    {
        SetContentColumns(new GridLength(1, GridUnitType.Star), GridLength.Auto);

        HeaderBar.Padding = new Thickness(28, 14, 28, 0);
        Place(HeaderBar, 0, 0, 1, 2);
        PageTitle.FontSize = 18;

        Place(KpiGrid, 1, 0);
        KpiGrid.Margin = new Thickness(28, 10, 12, 0);
        Place(ToolbarBar, 1, 1);
        ToolbarBar.Margin = new Thickness(0, 10, 28, 0);
        ToolbarBar.VerticalAlignment = VerticalAlignment.Center;

        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.Padding = new Thickness(12, 6, 12, 6);
            k.Margin = new Thickness(0, 0, i == cards.Length - 1 ? 0 : 8, 0);
            var (root, _, value) = KpiParts(k);
            root.Orientation = Orientation.Horizontal;
            value.FontSize = 17;
            value.Margin = new Thickness(12, 0, 0, 0);
            value.VerticalAlignment = VerticalAlignment.Center;
        }

        Place(TabsHost, 4, 0, 1, 2);
        TabsHost.Margin = new Thickness(28, 10, 28, 18);
    }

    // ---------- 2. Right Panel: KPI nakatayo sa kanan, tabs sa kaliwa ----------

    private void LayoutRightPanel()
    {
        SetContentColumns(new GridLength(1, GridUnitType.Star), new GridLength(230));

        Place(HeaderBar, 0, 0, 1, 2);

        Place(ToolbarBar, 1, 0);

        SetKpiGrid(true);
        Place(KpiGrid, 1, 1, 4, 1);
        KpiGrid.Margin = new Thickness(0, 16, 28, 24);
        KpiGrid.VerticalAlignment = VerticalAlignment.Top;

        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.Margin = new Thickness(0, 0, 0, i == cards.Length - 1 ? 0 : 12);
            var (_, _, value) = KpiParts(k);
            value.FontSize = 34;
        }

        Place(TabsHost, 4, 0);
        TabsHost.Margin = new Thickness(28, 18, 16, 24);
    }

    // ---------- 3. Hero Banner: gradient banner na may header, toolbar at glass KPI cards ----------

    private void LayoutHeroBanner()
    {
        var soft = Hex("#B9C7D6");

        BannerHost.Visibility = Visibility.Visible;
        BannerHost.SetResourceReference(Border.BackgroundProperty, "HeaderGradientBrush");
        BannerHost.CornerRadius = new CornerRadius(16);
        BannerHost.Margin = new Thickness(28, 18, 28, 0);

        HeaderBar.Padding = new Thickness(54, 40, 54, 0);
        PageTitle.FontSize = 26;
        PageTitle.Foreground = Brushes.White;
        ServerPathText.Foreground = soft;
        LastRefreshText.Foreground = soft;

        ToolbarBar.Margin = new Thickness(54, 12, 54, 0);
        AutoRefreshBox.Foreground = soft;

        KpiGrid.Margin = new Thickness(54, 16, 54, 26);

        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.SetResourceReference(Border.BackgroundProperty, "OverlayLightBrush");
            k.BorderBrush = Brushes.Transparent;
            k.BorderThickness = new Thickness(0);
            k.CornerRadius = new CornerRadius(12);
            var (_, label, value) = KpiParts(k);
            label.Foreground = soft;
            value.Foreground = Brushes.White;
        }

        TabsHost.Margin = new Thickness(28, 18, 28, 24);
    }

    // ---------- 4. Tab Strip: pill tabs sa taas (sync sa sidebar), refresh sa kanan ----------

    private void LayoutTabStrip()
    {
        SetContentColumns(new GridLength(1, GridUnitType.Star), GridLength.Auto);

        Place(HeaderBar, 0, 0, 1, 2);

        TopTabsHost.Visibility = Visibility.Visible;
        Place(TopTabsHost, 1, 0);
        TopTabsHost.Margin = new Thickness(28, 14, 12, 0);

        Place(ToolbarBar, 1, 1);
        ToolbarBar.Margin = new Thickness(0, 14, 28, 0);
        ToolbarBar.VerticalAlignment = VerticalAlignment.Center;

        Place(KpiGrid, 2, 0, 1, 2);
        KpiGrid.Margin = new Thickness(28, 14, 28, 0);

        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.Padding = new Thickness(16, 10, 16, 10);
            var (_, _, value) = KpiParts(k);
            value.FontSize = 24;
            value.Margin = new Thickness(0, 4, 0, 0);
        }

        Place(TabsHost, 4, 0, 1, 2);
        TabsHost.Margin = new Thickness(28, 14, 28, 24);
    }

    // ---------- 5. Dark Console: madilim na full-width na taas (kapareho ng sidebar), KPI na may kulay na guhit ----------

    private void LayoutDarkConsole()
    {
        var soft = Hex("#8FA3BA");

        BannerHost.Visibility = Visibility.Visible;
        BannerHost.Background = Hex("#0F1A2A");

        HeaderBar.Padding = new Thickness(46, 20, 28, 0);
        PageTitle.Foreground = Brushes.White;
        ServerPathText.Foreground = soft;
        LastRefreshText.Foreground = soft;

        ToolbarBar.Margin = new Thickness(46, 10, 28, 0);
        AutoRefreshBox.Foreground = soft;

        KpiGrid.Margin = new Thickness(46, 14, 28, 20);

        // guhit sa taas ng bawat KPI + maliwanag na kulay ng value (nababasa sa madilim)
        string[] edge = { "#8FA3BA", "#4CC38A", "#FF7A6B", "#F0B84F", "#5AA2FF" };
        var cards = KpiCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var k = cards[i];
            k.Background = Hex("#16243A");
            k.BorderBrush = Hex(edge[i]);
            k.BorderThickness = new Thickness(0, 3, 0, 0);
            k.CornerRadius = new CornerRadius(8);
            var (_, label, value) = KpiParts(k);
            label.Foreground = soft;
            value.Foreground = i == 0 ? Brushes.White : Hex(edge[i]);
        }

        TabsHost.Margin = new Thickness(28, 18, 28, 24);
    }
}
