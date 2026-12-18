// FILE: Dashboard/OverrideReport.cs
// PURPOSE: BARCODE-06 - ulat ng lahat ng OVERRIDE (lot na walang barcode pero pinayagan): machine, lot, kailan, sino (PC / user), dahilan.
//          Bubukas kapag na-click ang OVERRIDE card sa Dashboard Lot tracking. Basahan lang; walang sinusulat sa server.
//          Ang buong history (kasama ang SET / CHANGE ng barcode) ay nasa barcode_history.csv ng machine.
// DEPENDS: DashModels.cs (LotRowVm), Theme.xaml
// VERSION: v1 | 2026-12-19 | bago
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Dashboard;

public sealed class OverrideReportWindow : Window
{
    private sealed record Line(string When, string Machine, string Started, string Lot, string By, string Reason);

    public static void Open(Window? owner, IReadOnlyList<LotRowVm> rows)
    {
        var w = new OverrideReportWindow(rows);
        if (owner != null) w.Owner = owner;
        w.Show();
    }

    private OverrideReportWindow(IReadOnlyList<LotRowVm> rows)
    {
        Title = "OVERRIDE report";
        Width = 920;
        Height = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        var lines = rows
            .OrderByDescending(r => r.OverrideAt ?? r.StartTime)
            .Select(r => new Line(
                r.OverrideAt.HasValue ? r.OverrideAt.Value.ToString("yyyy-MM-dd hh:mm tt") : "(unknown)",
                r.Machine,
                r.StartTime.ToString("yyyy-MM-dd hh:mm tt"),
                r.RawBarcode,
                string.IsNullOrWhiteSpace(r.OverrideBy) ? "(unknown)" : r.OverrideBy,
                r.OverrideReason))
            .ToList();

        var grid = new DataGrid
        {
            ItemsSource = lines, AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            Margin = new Thickness(0, 8, 0, 0),
        };
        void Col(string header, string path, double width) =>
            grid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(path), Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star) });
        Col("WHEN", nameof(Line.When), 150);
        Col("MACHINE", nameof(Line.Machine), 110);
        Col("LOT STARTED", nameof(Line.Started), 150);
        Col("LOT", nameof(Line.Lot), 110);
        Col("BY (PC / USER)", nameof(Line.By), 170);
        Col("REASON", nameof(Line.Reason), 0);

        var root = new DockPanel { Margin = new Thickness(20, 16, 20, 16) };
        var head = new StackPanel();
        head.Children.Add(new TextBlock { Text = $"OVERRIDE report  ({lines.Count} lot{(lines.Count == 1 ? "" : "s")})", FontWeight = FontWeights.SemiBold, FontSize = 16 });
        head.Children.Add(new TextBlock
        {
            Text = "Lots that ran without a barcode and were allowed with a reason. Test / trial run and vague reasons are worth a second look. Full history: barcode_history.csv in each machine's lot_tracking folder.",
            Foreground = (Brush)Application.Current.FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
        });
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(grid);
        Content = root;
    }
}
