// FILE: Dashboard/BarcodeFix.cs
// PURPOSE: BARCODE-05 (#3) - "Fix" ng NO BARCODE na lot sa Dashboard: maglagay ng barcode o OVERRIDE na may dahilan.
//          Isinusulat sa row_edits.json (Barcode / OverrideReason / By) gaya ng Operator, Bar type at Tag; ang BMWW ng machine ang naglalapat
//          (LotTracker.ApplyRowEdits) at nagtatala sa barcode_history.csv. Ang row ay itinuturing na naayos agad dito (nakabinbing edit).
//          Ang tuntunin ng barcode at ng dahilan ay kapareho ng BMWW (LotFormat.CheckBarcode, BarcodeOverrideReasons.Check).
// DEPENDS: RowEdits.cs (RowEditStore), DashModels.cs (LotRowVm), ViewerMode.cs, Theme.xaml
// VERSION: v1 | 2026-12-19 | BARCODE-05 | bago
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

public sealed class BarcodeFixWindow : Window
{
    private const string OtherText = "Other (type the reason)";
    private const int MinOtherLength = 8;
    private static readonly string[] Reasons =
    {
        "Barcode label damaged or unreadable",
        "No label on the bar",
        "Test / trial run",
        OtherText,
    };
    private static readonly Regex Shape = new("^[A-Za-z0-9]{8}$", RegexOptions.Compiled);
    private static readonly TimeSpan RecentWindow = TimeSpan.FromHours(24);

    /// <summary>Lahat ng lot na huling nakita ng alert watch (para sa babala ng barcode na ginagamit na).</summary>
    public static IReadOnlyList<LotRowVm>? KnownLots { get; set; }

    private readonly LotRowVm _row;
    private readonly TextBox _codeBox = new() { FontSize = 15, Padding = new Thickness(6, 4, 6, 4), MinHeight = 34, MaxLength = 40 };
    private readonly ComboBox _reasonBox = new() { MinHeight = 32 };
    private readonly TextBox _otherBox = new() { Padding = new Thickness(6, 4, 6, 4), MinHeight = 32, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), FontWeight = FontWeights.SemiBold };
    private string _confirmedCode = "";

    public static void Open(Window? owner, LotRowVm row)
    {
        if (ViewerMode.BmwwViewer)
        {
            if (owner != null) MessageBox.Show(owner, ViewerMode.ReadOnlyMessage, "Fix barcode", MessageBoxButton.OK, MessageBoxImage.Information);
            else MessageBox.Show(ViewerMode.ReadOnlyMessage, "Fix barcode", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var w = new BarcodeFixWindow(row);
        if (owner != null) w.Owner = owner;
        w.ShowDialog();
    }

    private BarcodeFixWindow(LotRowVm row)
    {
        _row = row;
        Title = "Fix NO BARCODE";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        Brush Muted() => (Brush)Application.Current.FindResource("MutedBrush");
        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        panel.Children.Add(new TextBlock { Text = "Fix NO BARCODE", FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock
        {
            Text = $"{row.Machine}  \u00B7  started {row.StartTime:yyyy-MM-dd hh:mm tt}  \u00B7  {(row.Status == "ONGOING" ? "ongoing" : "finished")}\n{row.RawBarcode}",
            Foreground = Muted(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });

        // --- barcode ---
        panel.Children.Add(new TextBlock { Text = "Barcode (scan or type)", Foreground = Muted(), FontSize = 11 });
        panel.Children.Add(_codeBox);
        var setBtn = new Button { Content = "SET BARCODE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        setBtn.Click += (_, _) => SetBarcode();
        panel.Children.Add(setBtn);

        // --- override ---
        panel.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.FindResource("MutedBrush"), Opacity = 0.3, Margin = new Thickness(0, 16, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "No barcode at all? OVERRIDE with a reason (it is listed in the barcode history)", Foreground = Muted(), FontSize = 11, TextWrapping = TextWrapping.Wrap });
        _reasonBox.ItemsSource = Reasons;
        _reasonBox.Margin = new Thickness(0, 2, 0, 0);
        _reasonBox.SelectionChanged += (_, _) =>
            _otherBox.Visibility = _reasonBox.SelectedItem as string == OtherText ? Visibility.Visible : Visibility.Collapsed;
        panel.Children.Add(_reasonBox);
        panel.Children.Add(_otherBox);
        var ovrBtn = new Button { Content = "OVERRIDE", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        ovrBtn.Click += (_, _) => Override();
        panel.Children.Add(ovrBtn);

        panel.Children.Add(_msg);
        var close = new Button { Content = "Close", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), IsCancel = true };
        panel.Children.Add(close);
        Content = panel;
        Loaded += (_, _) => _codeBox.Focus();
    }

    private void Say(string text, bool bad = true)
    {
        _msg.Text = text;
        _msg.Foreground = (Brush)Application.Current.FindResource(bad ? "BadBrush" : "OkBrush");
    }

    /// <summary>Kapareho ng LotFormat.CheckBarcode ng BMWW.</summary>
    private static string? CheckBarcode(string code)
    {
        if (!Shape.IsMatch(code)) return "This is not a valid lot barcode (example: 4A25C20A). Scan again, or use OVERRIDE if the bar really has no barcode.";
        if (code.ToUpperInvariant().Distinct().Count() < 3) return "This barcode looks wrong (almost all the same character, like AAAAAAAA). Scan again.";
        return null;
    }

    /// <summary>Kapareho ng BarcodeOverrideReasons.Check ng BMWW.</summary>
    private static string? CheckReason(string reason)
    {
        var r = reason.Trim();
        if (r.Length == 0) return "Choose or type the reason first.";
        if (Reasons.Contains(r, StringComparer.OrdinalIgnoreCase) && !r.Equals(OtherText, StringComparison.OrdinalIgnoreCase)) return null;
        if (r.Length < MinOtherLength || r.Count(char.IsLetter) < 4 || r.ToUpperInvariant().Distinct().Count() < 4)
            return $"Type a real reason (at least {MinOtherLength} characters, for example: \"scanner broken, label torn\").";
        return null;
    }

    /// <summary>Ibang ONGOING o bagong lot (huling 24 oras) sa kahit anong machine na gumagamit na ng barcode. Babala lang.</summary>
    private string? InUseWarning(string code)
    {
        var other = (KnownLots ?? Array.Empty<LotRowVm>())
            .Where(l => l.Key != _row.Key && !string.IsNullOrEmpty(l.RawBarcode) && string.Equals(l.RawBarcode, code, StringComparison.OrdinalIgnoreCase)
                        && (l.Status == "ONGOING" || DateTime.Now - l.StartTime <= RecentWindow))
            .OrderByDescending(l => l.StartTime).FirstOrDefault();
        return other == null ? null
            : $"This barcode is already used by another {(other.Status == "ONGOING" ? "ONGOING" : "recent")} lot ({other.Machine}, started {other.StartTime:yyyy-MM-dd hh:mm tt}).";
    }

    private void SetBarcode()
    {
        var code = _codeBox.Text.Trim();
        if (code.Length == 0) { Say("Scan or type the barcode first."); return; }
        var bad = CheckBarcode(code);
        if (bad != null) { Say(bad); _codeBox.SelectAll(); _codeBox.Focus(); return; }
        var warn = InUseWarning(code);
        if (warn != null && !string.Equals(_confirmedCode, code, StringComparison.OrdinalIgnoreCase))
        {
            _confirmedCode = code;
            Say(warn + "\nPress SET BARCODE again if this is really the right barcode.");
            return;
        }
        Save(e => { e.Barcode = code; e.OverrideReason = null; });
    }

    private void Override()
    {
        var picked = _reasonBox.SelectedItem as string;
        if (picked == null) { Say("Choose the reason first."); return; }
        var reason = picked == OtherText ? _otherBox.Text.Trim() : picked;
        var bad = CheckReason(reason);
        if (bad != null) { Say(bad); if (picked == OtherText) _otherBox.Focus(); return; }
        Save(e => { e.OverrideReason = reason; e.Barcode = null; });
    }

    /// <summary>Isulat sa row_edits.json ng machine. Ang BMWW ang maglalapat at magtatala ng history.</summary>
    private void Save(Action<RowEdit> set)
    {
        try
        {
            RowEditStore.Update(_row.SenderDir, d =>
            {
                var e = d.Row(_row.Id);
                set(e);
                e.By = RowEditStore.Who;
            });
            _row.NeedsBarcode = false;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            DashLog.Error("Fix barcode", ex);
            Say("Could not save to the server: " + ex.Message);
        }
    }
}
