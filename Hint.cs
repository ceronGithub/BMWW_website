// FILE: Hint.cs
// PURPOSE: Placeholder (mapusyaw na sample text) para sa TextBox na blangko: local:Hint.Text="e.g. ...". Hindi ito laman ng box: hindi nase-save,
//          hindi nababasa ng code at nawawala kapag may tinype. Adorner lang ito, kaya walang binabago sa Text, Binding o sa style ng TextBox.
// VERSION: v1 | 2026-12-20 | bago (Settings)
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace BMWW;

public static class Hint
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Hint), new PropertyMetadata("", OnTextChanged));

    public static string GetText(DependencyObject d) => (string)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string value) => d.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox tb) return;
        tb.Loaded -= OnLoaded;
        tb.Loaded += OnLoaded;
        if (tb.IsLoaded) Attach(tb);
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => Attach((TextBox)sender);

    private static void Attach(TextBox tb)
    {
        var layer = AdornerLayer.GetAdornerLayer(tb);
        if (layer == null) return;
        var existing = layer.GetAdorners(tb);
        if (existing != null && existing.OfType<HintAdorner>().Any()) return;
        layer.Add(new HintAdorner(tb));
    }
}

internal sealed class HintAdorner : Adorner
{
    private readonly TextBox _tb;

    public HintAdorner(TextBox tb) : base(tb)
    {
        _tb = tb;
        IsHitTestVisible = false;                         // ang click ay napupunta sa TextBox
        tb.TextChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var hint = Hint.GetText(_tb);
        if (string.IsNullOrEmpty(hint) || _tb.Text.Length > 0) return;

        var brush = (Application.Current?.TryFindResource("MutedBrush") as Brush ?? Brushes.Gray).Clone();
        brush.Opacity = 0.65;
        bool multi = _tb.AcceptsReturn;
        var pad = _tb.Padding;
        var bt = _tb.BorderThickness;
        double left = bt.Left + pad.Left + 2;
        double width = Math.Max(1, ActualWidth - left - bt.Right - pad.Right - 2);

        var ft = new FormattedText(hint, CultureInfo.CurrentUICulture, _tb.FlowDirection,
            new Typeface(_tb.FontFamily, FontStyles.Italic, _tb.FontWeight, _tb.FontStretch),
            _tb.FontSize, brush, VisualTreeHelper.GetDpi(_tb).PixelsPerDip)
        {
            MaxTextWidth = width,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (!multi) ft.MaxLineCount = 1;
        else ft.MaxTextHeight = Math.Max(ft.Height, ActualHeight - bt.Top - bt.Bottom - pad.Top - pad.Bottom);

        double top = multi ? bt.Top + pad.Top : Math.Max(0, (ActualHeight - ft.Height) / 2);
        dc.DrawText(ft, new Point(left, top));
    }
}
