// FILE:    Dashboard\Clo1aShiftSettings.cs
// PURPOSE: Card na "Shift" sa CLO1A > Settings (kopya ng Settings > Shift ng BMWW): Day/Night start at end, Save, Reset to default.
// DEPENDS: Clo1aShift, Clo1aSidebar (C1Card / C1Muted / C1Button), Palette, Toast
// VERSION: v1 | 2026-12-10 | bago (CM-5)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

public partial class MainWindow
{
    private TextBox[] _c1ShiftBox = Array.Empty<TextBox>();
    private Border[] _c1ShiftFrame = Array.Empty<Border>();
    private TextBlock _c1ShiftMsg = null!;

    /// <summary>Idinadagdag ng BuildClo1aSettings sa dulo ng Settings page ng CLO1A.</summary>
    private void BuildClo1aShiftCard(Panel host)
    {
        var card = new StackPanel();
        card.Children.Add(C1Muted("Shift times (hh:mm:ss AM/PM, for example 07:30:02 AM) for the CLO1A view. The start times are used everywhere; the end times are for Master Repeatability only. Keep them the same as the Shift in the BMWW Settings.", new Thickness(0, 0, 0, 10)));

        string[] labels = { "Day (Morning): start", "Day (Morning): end (Master only)", "Night: start", "Night: end (Master only)" };
        var saved = Clo1aShift.Load();
        string[] values = { saved.DayStart, saved.DayEnd, saved.NightStart, saved.NightEnd };

        _c1ShiftBox = new TextBox[4];
        _c1ShiftFrame = new Border[4];
        for (int i = 0; i < 4; i++)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock { Text = labels[i], FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var box = new TextBox
            {
                Width = 130, MaxLength = 11, Text = Clo1aShift.FormatClock12(values[i]),
                VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 4, 6, 4),
            };
            var frame = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = box };
            box.TextChanged += (_, _) => frame.BorderBrush = Brushes.Transparent;      // pag tinype ulit, mawawala ang pulang frame
            Grid.SetColumn(frame, 1);
            grid.Children.Add(label);
            grid.Children.Add(frame);
            card.Children.Add(grid);

            _c1ShiftBox[i] = box;
            _c1ShiftFrame[i] = frame;
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.Add(C1Button("Save", Clo1aShiftSave_Click, 0));
        buttons.Children.Add(C1Button("Reset to default", Clo1aShiftReset_Click, 8));
        card.Children.Add(buttons);

        _c1ShiftMsg = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Margin = new Thickness(0, 8, 0, 0), FontSize = 12 };
        card.Children.Add(_c1ShiftMsg);
        ShowClo1aShiftMsg();

        host.Children.Add(C1Card("Shift", card));
    }

    /// <summary>Ipakita ang shift na ginagamit ngayon (ang naka-save).</summary>
    private void ShowClo1aShiftMsg()
    {
        if (_c1ShiftMsg == null) return;
        var t = Clo1aShift.Load();
        _c1ShiftMsg.Text = $"In use: Day {Clo1aShift.FormatClock12(t.DayStart)} - {Clo1aShift.FormatClock12(t.DayEnd)}, Night {Clo1aShift.FormatClock12(t.NightStart)} - {Clo1aShift.FormatClock12(t.NightEnd)}";
        _c1ShiftMsg.Foreground = C1Res("MutedBrush");
    }

    private void ClearClo1aShiftErrors()
    {
        foreach (var frame in _c1ShiftFrame) frame.BorderBrush = Brushes.Transparent;
    }

    private void Clo1aShiftSave_Click(object sender, RoutedEventArgs e)
    {
        ClearClo1aShiftErrors();
        var texts = _c1ShiftBox.Select(b => b.Text).ToArray();
        if (!Clo1aShift.Check(texts, out var shifts, out var bad, out var error))
        {
            foreach (var i in bad) _c1ShiftFrame[i].BorderBrush = Palette.Get("BadBrush");
            _c1ShiftMsg.Text = error;
            _c1ShiftMsg.Foreground = Palette.Get("BadBrush");
            return;
        }

        try
        {
            Clo1aShift.Save(shifts);
        }
        catch (Exception ex)
        {
            DashLog.Error("CLO1A settings save shift", ex);
            _c1ShiftMsg.Text = "Cannot save the shift times: " + ex.Message;
            _c1ShiftMsg.Foreground = Palette.Get("BadBrush");
            return;
        }

        // ipakita ulit sa box ang naka-save na anyo (hh:mm:ss AM/PM), kahit 24-hour ang tinype
        var saved = Clo1aShift.Load();
        string[] values = { saved.DayStart, saved.DayEnd, saved.NightStart, saved.NightEnd };
        for (int i = 0; i < 4; i++) _c1ShiftBox[i].Text = Clo1aShift.FormatClock12(values[i]);
        ClearClo1aShiftErrors();
        ShowClo1aShiftMsg();
        Toast("CLO1A shift times saved.", ToastKind.Ok);
    }

    /// <summary>Ang default na oras lang ang inilalagay sa mga box (kapareho ng BMWW); mag-Save para magamit.</summary>
    private void Clo1aShiftReset_Click(object sender, RoutedEventArgs e)
    {
        var d = new ShiftTimesJson();
        string[] values = { d.DayStart, d.DayEnd, d.NightStart, d.NightEnd };
        for (int i = 0; i < 4; i++) _c1ShiftBox[i].Text = Clo1aShift.FormatClock12(values[i]);
        ClearClo1aShiftErrors();
        _c1ShiftMsg.Text = "The default times are filled in. Click Save to use them.";
        _c1ShiftMsg.Foreground = C1Res("MutedBrush");
    }
}
