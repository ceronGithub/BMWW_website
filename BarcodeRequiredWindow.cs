// FILE: BarcodeRequiredWindow.cs
// PURPOSE: BARCODE-01 - popup na lumalabas kapag may ONGOING na lot na walang barcode (UNKNOWN-n). Hindi maisasara
//          hangga't walang barcode (scan / type + Enter) o OVERRIDE na may dahilan. Gawa sa code, walang XAML.
//          Hindi ito nagnanakaw ng focus (ShowActivated = false): ang tina-type o sina-scan sa ibang window ay hindi mapupunta rito.
//          Tunog at kislap ng taskbar ang paalala; ang operator ang magki-click dito bago mag-scan.
// DEPENDS: LotTracking.cs (LotRow, LotFormat), Theme.xaml (brushes at button styles)
// VERSION: v1 | 2026-12-19 | bago
//          v2 | 2026-12-19 | BARCODE-04: walang focus steal (ShowActivated false), sa kanang-itaas ng screen, may tunog at kislap
//          v3 | 2026-12-19 | BARCODE-05: para rin sa DONE na lot na NO BARCODE (#1); mas mahigpit na barcode at dahilan ng override (#5, #6); babala kapag ginagamit na ang barcode (#6)
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace BMWW;

/// <summary>Mga dahilan sa OVERRIDE dropdown. Ang huli ("Other") ay nangangailangan ng sariling sulat.</summary>
public static class BarcodeOverrideReasons
{
    public const string Other = "Other (type the reason)";
    public const int MinOtherLength = 8;       // BARCODE-05 (#5): dati 3 ("aaa" ay tinatanggap)

    /// <summary>BARCODE-05 (#5): suriin ang dahilan. Ibinabalik ang mensahe ng mali; null = tanggap. Ang pinili sa listahan ay laging tanggap.</summary>
    public static string? Check(string? reason)
    {
        var r = (reason ?? "").Trim();
        if (r.Length == 0) return "Choose or type the reason first.";
        if (All.Contains(r, StringComparer.OrdinalIgnoreCase) && !r.Equals(Other, StringComparison.OrdinalIgnoreCase)) return null;
        if (r.Length < MinOtherLength || r.Count(char.IsLetter) < 4 || r.ToUpperInvariant().Distinct().Count() < 4)
            return $"Type a real reason (at least {MinOtherLength} characters, for example: \"scanner broken, label torn\").";
        return null;
    }

    public static readonly string[] All =
    {
        "Barcode label damaged or unreadable",
        "No label on the bar",
        "Test / trial run",
        Other,
    };
}

/// <summary>Resulta ng popup: may Barcode, o may OverrideReason (isa lang sa dalawa).</summary>
public sealed record BarcodeChoice(string? Barcode, string? OverrideReason);

/// <summary>
/// Popup ng BARCODE REQUIRED. Show() lang (hindi ShowDialog) para tuloy ang timer ng Lot tracking.
/// Ang Closing ay kinakansela hangga't hindi naaayos (o hangga't hindi isinasara ang app: ForceClose).
/// </summary>
public sealed class BarcodeRequiredWindow : Window
{
    private readonly TextBox _barcodeBox = new();
    private readonly TextBlock _error = new();
    private readonly StackPanel _barcodePanel = new();
    private readonly StackPanel _overridePanel = new();
    private readonly ComboBox _reasonBox = new();
    private readonly TextBox _otherBox = new();
    private readonly Action<BarcodeChoice> _onResolved;
    private readonly Func<string, string?>? _inUseWarning;     // BARCODE-05 (#6): ibabalik ang babala kung ginagamit na ang barcode ng ibang lot
    private string _confirmedCode = "";
    private bool _allowClose;

    /// <summary>Ang row na hinihingian ng barcode (para malaman ng LotView kung naayos na sa ibang paraan).</summary>
    public LotRow Row { get; }

    public BarcodeRequiredWindow(LotRow row, Action<BarcodeChoice> onResolved, Func<string, string?>? inUseWarning = null)
    {
        Row = row;
        _onResolved = onResolved;
        _inUseWarning = inUseWarning;

        Title = "BARCODE REQUIRED";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;     // kanang-itaas ng screen, hindi sa gitna para hindi matakpan ang machine software
        Left = Math.Max(0, SystemParameters.WorkArea.Right - Width - EdgeGap);
        Top = SystemParameters.WorkArea.Top + EdgeGap;
        Topmost = true;
        ShowInTaskbar = true;
        ShowActivated = false;                                    // BARCODE-04: huwag kunin ang keyboard focus (mapupunta rito ang tina-type sa machine software)
        Background = Res("PanelBrush", Brushes.White);

        var root = new StackPanel { Margin = new Thickness(20) };

        root.Children.Add(new TextBlock
        {
            Text = "BARCODE REQUIRED",
            FontSize = 20, FontWeight = FontWeights.Bold,
            Foreground = Res("BadBrush", Brushes.Red),
            Margin = new Thickness(0, 0, 0, 6),
        });
        root.Children.Add(new TextBlock
        {
            Text = (row.IsOngoing ? "A measurement is running without a barcode." : "A measurement FINISHED without a barcode. It is NOT included in the group Excel / Endorsement until you fix it.")
                   + $"\nMachine: {(row.Machine.Length > 0 ? row.Machine : "-")}     Started: {row.StartText}     ({row.Barcode})",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("InkBrush", Brushes.Black),
            Margin = new Thickness(0, 0, 0, 12),
        });

        // --- barcode ---
        _barcodePanel.Children.Add(new TextBlock { Text = "Click this window first, then scan the barcode (or type it and press Enter):", Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 0, 0, 4) });
        _barcodeBox.FontSize = 16;
        _barcodeBox.Padding = new Thickness(6, 4, 6, 4);
        _barcodeBox.MinHeight = 36;
        _barcodeBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SetBarcode(); } };
        _barcodePanel.Children.Add(_barcodeBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "SET BARCODE", MinWidth = 140, MinHeight = 36, Margin = new Thickness(0, 0, 10, 0) };
        ApplyStyle(ok, "PrimaryButton");
        ok.Click += (_, _) => SetBarcode();
        var ovr = new Button { Content = "OVERRIDE (no barcode)...", MinWidth = 180, MinHeight = 36 };
        ApplyStyle(ovr, "GhostButton");
        ovr.Click += (_, _) => ShowOverride(true);
        buttons.Children.Add(ok);
        buttons.Children.Add(ovr);
        _barcodePanel.Children.Add(buttons);
        root.Children.Add(_barcodePanel);

        // --- override (nakatago hanggang pindutin ang OVERRIDE) ---
        _overridePanel.Visibility = Visibility.Collapsed;
        _overridePanel.Children.Add(new TextBlock { Text = "Why is there no barcode? (required)", Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 0, 0, 4) });
        _reasonBox.ItemsSource = BarcodeOverrideReasons.All;
        _reasonBox.MinHeight = 34;
        _reasonBox.SelectionChanged += (_, _) =>
        {
            bool other = _reasonBox.SelectedItem as string == BarcodeOverrideReasons.Other;
            _otherBox.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
            if (other) _otherBox.Focus();
        };
        _overridePanel.Children.Add(_reasonBox);
        _otherBox.Visibility = Visibility.Collapsed;
        _otherBox.Margin = new Thickness(0, 8, 0, 0);
        _otherBox.Padding = new Thickness(6, 4, 6, 4);
        _otherBox.MinHeight = 34;
        _overridePanel.Children.Add(_otherBox);

        var ovrButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var confirm = new Button { Content = "CONFIRM OVERRIDE", MinWidth = 170, MinHeight = 36, Margin = new Thickness(0, 0, 10, 0) };
        ApplyStyle(confirm, "PrimaryButton");
        confirm.Click += (_, _) => ConfirmOverride();
        var back = new Button { Content = "BACK", MinWidth = 90, MinHeight = 36 };
        ApplyStyle(back, "GhostButton");
        back.Click += (_, _) => ShowOverride(false);
        ovrButtons.Children.Add(confirm);
        ovrButtons.Children.Add(back);
        _overridePanel.Children.Add(ovrButtons);
        root.Children.Add(_overridePanel);

        _error.Foreground = Res("BadBrush", Brushes.Red);
        _error.TextWrapping = TextWrapping.Wrap;
        _error.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(_error);

        Content = root;
        Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };      // walang paraan para isara nang hindi naaayos
        Loaded += (_, _) => { SystemSounds.Exclamation.Play(); Flash(); };        // paalala lang; walang Activate()
        Activated += (_, _) => _barcodeBox.Focus();                                // ang operator mismo ang nag-click: ngayon lang kukunin ang focus
    }

    private const double EdgeGap = 20;     // layo sa gilid ng screen

    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    /// <summary>Kumikislap ang taskbar button hanggang i-click ng user ang popup (FLASHW_ALL | FLASHW_TIMERNOFG).</summary>
    private void Flash()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var fi = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = hwnd, dwFlags = 3 | 12, uCount = uint.MaxValue, dwTimeout = 0 };
        FlashWindowEx(ref fi);
    }

    /// <summary>Isara kahit hindi naaayos (naayos na sa ibang paraan, o isinasara ang app).</summary>
    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void ShowOverride(bool on)
    {
        _error.Text = "";
        _overridePanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _barcodePanel.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) _reasonBox.Focus(); else _barcodeBox.Focus();
    }

    private void SetBarcode()
    {
        var code = _barcodeBox.Text.Trim();
        if (code.Length == 0) { _error.Text = "Scan or type the barcode first."; return; }
        // Kapareho ng ginagamit ng Lot tracking: BARCODE-06: titik / numero lang, hindi bababa sa 5 (hal. P2530); walang hugis na hinihingi
        var bad = LotFormat.CheckBarcode(code);
        if (bad != null)
        {
            _error.Text = bad;
            _barcodeBox.SelectAll();
            _barcodeBox.Focus();
            return;
        }
        // BARCODE-05 (#6): ginagamit na ng ibang ONGOING / bagong lot = babala; pindutin ulit ang SET BARCODE para ituloy
        var warn = _inUseWarning?.Invoke(code);
        if (warn != null && !string.Equals(_confirmedCode, code, StringComparison.OrdinalIgnoreCase))
        {
            _confirmedCode = code;
            _error.Text = warn + "\nPress SET BARCODE again if this is really the right barcode.";
            return;
        }
        Finish(new BarcodeChoice(code, null));
    }

    private void ConfirmOverride()
    {
        var picked = _reasonBox.SelectedItem as string;
        if (picked == null) { _error.Text = "Choose the reason first."; return; }
        var reason = picked;
        if (picked == BarcodeOverrideReasons.Other) reason = _otherBox.Text.Trim();
        var badReason = BarcodeOverrideReasons.Check(reason);       // BARCODE-05 (#5): hindi tatanggapin ang "aaa"
        if (badReason != null) { _error.Text = badReason; if (picked == BarcodeOverrideReasons.Other) _otherBox.Focus(); return; }
        Finish(new BarcodeChoice(null, reason));
    }

    private void Finish(BarcodeChoice choice)
    {
        _allowClose = true;
        _onResolved(choice);
        Close();
    }

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    private static void ApplyStyle(Button b, string key)
    {
        if (Application.Current.TryFindResource(key) is System.Windows.Style st) b.Style = st;
    }
}
