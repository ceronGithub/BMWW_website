// FILE: Dashboard/GridWheel.cs
// PURPOSE: Kapag ang mouse wheel ay nasa loob ng DataGrid na nasa loob ng ScrollViewer (hal. Lot tracking page) at dulo na ang grid, ang page ang gagalaw (hindi na nai-stuck).
// DEPENDS: wala (WPF lang)
// VERSION: v1 | 2026-12-06 | bago
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dashboard;

public static class GridWheel
{
    private static bool _registered;

    /// <summary>Isang beses lang tinatawag (MainWindow). Para sa lahat ng DataGrid ng app.</summary>
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(DataGrid), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnWheel));
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not DataGrid grid) return;
        var inner = FindScrollViewer(grid);
        if (inner == null) return;

        bool up = e.Delta > 0;
        bool canMove = inner.ScrollableHeight > 0 && (up ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight);
        if (canMove) return;                                   // gagalaw pa ang grid mismo

        DependencyObject? parent = VisualTreeHelper.GetParent(grid);
        while (parent != null && parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
        if (parent is not ScrollViewer page) return;           // walang page na magagalaw: iwanan ang dating asal

        e.Handled = true;
        page.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = grid });
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv) return sv;
            var deeper = FindScrollViewer(child);
            if (deeper != null) return deeper;
        }
        return null;
    }
}
