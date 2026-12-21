// FILE: AutoLotTracking.cs
// PURPOSE: AUTO LOT TRACKING - kapag lumabas ang window ng machine software (Settings > Auto lot tracking), lalabas sa harap ng Lot tracking
//          ang prompt: Lot / Trial / Master measurement. Lot: Operator (isang beses lang kada shift, hindi puwedeng blangko) at Barcode
//          (laging CAPITAL, laging naka-focus). Pagkatapos masagutan, pipindutin ng BMWW ang button ng machine window (hal. OK).
//          Ang sagot ay iniipon bilang "pending" at ilalapat ng Lot tracking sa bagong row ng measurement (LotView.TryApplyAutoLot).
//          Gawa sa code, walang XAML (tulad ng BarcodeRequiredWindow).
// DEPENDS: LotTracking.cs (LotFormat, LotConfig), ShiftAssigner.cs, AppSettings.cs, BarcodeRequiredWindow.cs (BarcodeOverrideReasons), Theme.xaml
// VERSION: v1 | 2026-12-20 | bago
//          v2 | 2026-12-21 | R17: full-screen block (kapareho ng Shift handover): madilim na screen sa lahat ng monitor, topmost, laging may focus, naka-block ang Alt+F4 / Alt+Tab / Win key; ang card at ang laman ay hindi ginalaw
//          v3 | 2026-12-22 | walang SKIP kapag LOT MEASUREMENT ang pinili
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace BMWW;

/// <summary>Anong sinusukat: Lot (may Operator at Barcode), Trial (test, walang barcode) o Master (hindi Lot).</summary>
public enum AutoLotMode { Lot, Trial, Master }

/// <summary>Ang window ng machine software na nag-trigger ng prompt (at ang button na pipindutin pagkatapos).</summary>
public sealed record AutoLotRequest(IntPtr Window, string Title, IntPtr Button);

/// <summary>Resulta ng prompt. Barcode / Operator ay may laman lang kapag Lot. SameBarcode = inulit ang barcode ng nakaraang measurement.</summary>
public sealed record AutoLotResult(AutoLotMode Mode, string Operator, string Barcode, bool SameBarcode, bool Retry = false);

/// <summary>Sagot na naghihintay ng bagong row ng measurement sa Lot tracking.</summary>
public sealed class AutoLotPending
{
    public AutoLotMode Mode { get; set; }
    public string Operator { get; set; } = "";
    public string Barcode { get; set; } = "";
    public DateTime At { get; set; }
    /// <summary>Re-measure (error): ang nauna at pumalyang measurement ng parehong barcode ay minamarkahang RETRY.</summary>
    public bool Retry { get; set; }
}

/// <summary>
/// Hawak ang sagot ng operator: Operator (isang beses kada shift), huling Barcode (para sa ulit na measurement ng parehong lot) at ang pending.
/// Naka-save sa [Saving path]\lot_tracking\auto_lot_session.json para hindi mawala kapag na-restart ang app sa gitna ng shift.
/// </summary>
public static class AutoLotSession
{
    /// <summary>Ilang minuto maghihintay ang pending sa bagong row bago itapon (hindi ilalapat sa maling lot).</summary>
    public const int PendingMinutes = 30;

    private static readonly object Gate = new();
    private static SessionFile _d = new();
    private static string _loadedFrom = "";

    private sealed class SessionFile
    {
        public string Operator { get; set; } = "";
        public string OperatorShift { get; set; } = "";
        public string LastBarcode { get; set; } = "";
        public int LastBarcodeCount { get; set; }
        public DateTime? LastBarcodeAt { get; set; }
        public string LastBarcodeShift { get; set; } = "";
        public AutoLotPending? Pending { get; set; }
    }

    private static string FilePath(AppSettings s) =>
        string.IsNullOrWhiteSpace(s.SavingPath) ? "" : Path.Combine(s.SavingPath, LotConfig.Folder, "auto_lot_session.json");

    private static void EnsureLoaded(AppSettings s)
    {
        var path = FilePath(s);
        if (path == _loadedFrom) return;
        _loadedFrom = path;
        _d = new SessionFile();
        try
        {
            if (path.Length > 0 && File.Exists(path))
                _d = JsonSerializer.Deserialize<SessionFile>(File.ReadAllText(path)) ?? new SessionFile();
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot session load", ex); _d = new SessionFile(); }
    }

    private static void Save(AppSettings s)
    {
        var path = FilePath(s);
        if (path.Length == 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(_d, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot session save", ex); }
    }

    /// <summary>Key ng kasalukuyang shift ("yyyy-MM-dd|Morning" / "|Night"), kapareho ng ginagamit ng Lot tracking.</summary>
    public static string ShiftKey(AppSettings s) => ShiftAssigner.Assign(DateTime.Now, s.Shifts).Key;

    /// <summary>Kailangan pang itanong ang Operator: wala pa, o ibang shift na ang pinag-set.</summary>
    public static bool NeedsOperator(AppSettings s)
    {
        lock (Gate)
        {
            EnsureLoaded(s);
            return _d.Operator.Trim().Length == 0 || !string.Equals(_d.OperatorShift, ShiftKey(s), StringComparison.Ordinal);
        }
    }

    public static string CurrentOperator(AppSettings s) { lock (Gate) { EnsureLoaded(s); return _d.Operator; } }
    public static string LastBarcode(AppSettings s) { lock (Gate) { EnsureLoaded(s); return _d.LastBarcode; } }
    public static int LastBarcodeCount(AppSettings s) { lock (Gate) { EnsureLoaded(s); return _d.LastBarcodeCount; } }

    /// <summary>Kailan at sa anong shift huling na-scan ang huling barcode (para itanong kung "same lot pa ba?" kapag matagal na o ibang shift na).</summary>
    public static (DateTime? At, string Shift) LastBarcodeWhen(AppSettings s) { lock (Gate) { EnsureLoaded(s); return (_d.LastBarcodeAt, _d.LastBarcodeShift); } }

    /// <summary>Log ng pagpapalit ng operator (kapareho ng barcode_history): [Saving path]\lot_tracking\auto_lot_operator_history.csv.</summary>
    private static void LogOperator(AppSettings s, string oldName, string newName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(s.SavingPath)) return;
            var dir = Path.Combine(s.SavingPath, LotConfig.Folder);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "auto_lot_operator_history.csv");
            var sb = new System.Text.StringBuilder();
            if (!File.Exists(file)) sb.AppendLine("Time,Shift,OldOperator,NewOperator,PC,WindowsUser");
            static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
            sb.AppendLine(string.Join(",", Q(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), Q(ShiftKey(s)), Q(oldName), Q(newName), Q(Environment.MachineName), Q(Environment.UserName)));
            File.AppendAllText(file, sb.ToString());
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot operator history", ex); }
    }

    /// <summary>Ibabalik ang mensahe ng mali; null = tanggap. Hindi puwedeng blangko, at hindi ang placeholder ng Lot tracking (DS-OPERATOR / NS-OPERATOR).</summary>
    public static string? CheckOperator(string? name)
    {
        var n = NormalizeName(name);
        if (n.Length == 0) return "Operator name cannot be empty. Type your name.";
        if (n.Equals("DS-OPERATOR", StringComparison.OrdinalIgnoreCase) || n.Equals("NS-OPERATOR", StringComparison.OrdinalIgnoreCase))
            return "Type your real name, not DS-OPERATOR / NS-OPERATOR.";
        if (n.Count(char.IsLetter) < 2) return "Type your name (at least 2 letters).";
        return null;
    }

    /// <summary>Alisin ang sobrang espasyo: "  juan   dela  cruz " -> "juan dela cruz".</summary>
    public static string NormalizeName(string? name) =>
        string.Join(" ", (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Itala ang sagot ng operator. Lot: itakda ang Operator ng shift at ang huling barcode; Lot / Trial = may pending para sa bagong row. Master = walang pending (hindi Lot).</summary>
    public static void Resolve(AppSettings s, AutoLotResult r)
    {
        lock (Gate)
        {
            EnsureLoaded(s);
            if (r.Mode == AutoLotMode.Lot)
            {
                var newOp = NormalizeName(r.Operator);
                if (!string.Equals(_d.Operator, newOp, StringComparison.Ordinal) || !string.Equals(_d.OperatorShift, ShiftKey(s), StringComparison.Ordinal))
                    LogOperator(s, _d.Operator, newOp);
                _d.Operator = newOp;
                _d.OperatorShift = ShiftKey(s);
                var code = r.Barcode.Trim().ToUpperInvariant();
                _d.LastBarcodeCount = string.Equals(_d.LastBarcode, code, StringComparison.OrdinalIgnoreCase) ? _d.LastBarcodeCount + 1 : 1;
                _d.LastBarcode = code;
                _d.LastBarcodeAt = DateTime.Now;
                _d.LastBarcodeShift = ShiftKey(s);
            }
            _d.Pending = r.Mode == AutoLotMode.Master ? null : new AutoLotPending
            {
                Mode = r.Mode,
                Operator = r.Mode == AutoLotMode.Lot ? _d.Operator : "",
                Barcode = r.Mode == AutoLotMode.Lot ? _d.LastBarcode : "",
                At = DateTime.Now,
                Retry = r.Mode == AutoLotMode.Lot && r.Retry,
            };
            Save(s);
        }
    }

    /// <summary>Ang pending na naghihintay (null kung wala o lipas na). Hindi ito binubura; tawagin ang <see cref="ClearPending"/> kapag nailapat na.</summary>
    public static AutoLotPending? Peek(AppSettings s)
    {
        lock (Gate)
        {
            EnsureLoaded(s);
            var p = _d.Pending;
            if (p == null) return null;
            if ((DateTime.Now - p.At).TotalMinutes > PendingMinutes) { _d.Pending = null; Save(s); return null; }
            return p;
        }
    }

    public static void ClearPending(AppSettings s)
    {
        lock (Gate)
        {
            EnsureLoaded(s);
            if (_d.Pending == null) return;
            _d.Pending = null;
            Save(s);
        }
    }
}

/// <summary>
/// Ang prompt. Show() lang (hindi ShowDialog) para tuloy ang timer ng Lot tracking. Kinukuha ang focus (sadyang hiniling: dapat naka-focus
/// sa Lot tracking ang operator). Walang SKIP kapag LOT MEASUREMENT ang pinili (BACK lang). Ang SKIP (sa pagpili ng sukat) = walang sagot: walang pipindutin at ang BARCODE REQUIRED popup ng Lot tracking
/// pa rin ang sasalo kung walang barcode ang measurement.
/// </summary>
public sealed class AutoLotWindow : Window
{
    private readonly Action<AutoLotResult> _onResolved;
    private readonly string _last;
    private readonly int _lastCount;
    private bool _needOperator;
    private string _operator;
    private string _confirmedCode = "";
    private bool _done;

    private readonly StackPanel _modePanel = new();
    private readonly StackPanel _lotPanel = new();
    private readonly StackPanel _opPanel = new();
    private readonly StackPanel _opSummary = new();
    private readonly TextBlock _opSummaryText = new();
    private readonly StackPanel _barcodePanel = new();
    private readonly TextBox _opBox = new();
    private readonly TextBox _barcodeBox = new();
    private readonly TextBlock _error = new();
    private readonly CheckBox _retryBox = new();
    private readonly AppSettings _s;
    private readonly Func<string, string?>? _usedWarning;      // babala kung nagamit na ang barcode (galing sa Lot tracking)
    private readonly Func<string, string?>? _openInfo;          // kung hindi pa tapos ang huling lot (galing sa Lot tracking)
    private Button? _firstModeBtn;
    private Button? _skipBtn;                                  // nakatago habang LOT MEASUREMENT

    public AutoLotWindow(AppSettings s, string machineWindowTitle, Action<AutoLotResult> onResolved,
                         Func<string, string?>? usedWarning = null, Func<string, string?>? openInfo = null)
    {
        _s = s;
        _usedWarning = usedWarning;
        _openInfo = openInfo;
        _onResolved = onResolved;
        _needOperator = AutoLotSession.NeedsOperator(s);
        _operator = _needOperator ? "" : AutoLotSession.CurrentOperator(s);
        _last = AutoLotSession.LastBarcode(s);
        _lastCount = AutoLotSession.LastBarcodeCount(s);

        Title = "AUTO LOT TRACKING";
        // R17: full-screen block (kapareho ng ShiftLockWindow ng Shift handover); ang card sa gitna ang may dating laman
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        ShowInTaskbar = false;
        FitToScreens();
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C));

        var shift = ShiftAssigner.Assign(DateTime.Now, s.Shifts);
        var root = new StackPanel { Margin = new Thickness(20), Width = 520 };
        root.Children.Add(new TextBlock
        {
            Text = "AUTO LOT TRACKING", FontSize = 20, FontWeight = FontWeights.Bold,
            Foreground = Res("InkBrush", Brushes.Black), Margin = new Thickness(0, 0, 0, 2),
        });
        root.Children.Add(new TextBlock
        {
            Text = $"Machine window: {machineWindowTitle}     Shift: {shift.Name} ({shift.DayKey})",
            TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 0, 0, 14),
        });

        // --- 1. ano ang sinusukat ---
        _modePanel.Children.Add(Caption("What will you measure?"));
        _firstModeBtn = ModeButton("LOT MEASUREMENT", "PrimaryButton", () => Choose(AutoLotMode.Lot));
        _modePanel.Children.Add(_firstModeBtn);
        _modePanel.Children.Add(ModeButton("TRIAL MEASUREMENT  (test run, no barcode)", "GhostButton", () => Choose(AutoLotMode.Trial)));
        _modePanel.Children.Add(ModeButton("MASTER MEASUREMENT  (not a lot)", "GhostButton", () => Choose(AutoLotMode.Master)));
        root.Children.Add(_modePanel);

        // --- 2. Lot: operator + barcode ---
        _lotPanel.Visibility = Visibility.Collapsed;

        _opPanel.Children.Add(Caption("OPERATOR NAME (required)"));
        _opPanel.Children.Add(new TextBlock
        {
            Text = "Type your full name, then press Enter. It cannot be empty. BMWW asks it only ONCE per shift; every lot you measure in this shift will use this name. It is asked again when the next shift starts.",
            TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 0, 0, 6),
        });
        StyleBox(_opBox);
        _opBox.MaxLength = 60;
        _opBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SetOperator(); } };
        _opPanel.Children.Add(_opBox);
        _opPanel.Children.Add(PrimaryRow("SET OPERATOR", SetOperator));
        _lotPanel.Children.Add(_opPanel);

        _opSummary.Orientation = Orientation.Horizontal;
        _opSummary.Margin = new Thickness(0, 0, 0, 10);
        _opSummaryText.VerticalAlignment = VerticalAlignment.Center;
        _opSummaryText.Foreground = Res("InkBrush", Brushes.Black);
        _opSummaryText.FontWeight = FontWeights.SemiBold;
        _opSummary.Children.Add(_opSummaryText);
        var change = new Button { Content = "CHANGE", MinWidth = 80, MinHeight = 28, Margin = new Thickness(12, 0, 0, 0) };
        ApplyStyle(change, "GhostButton");
        change.Click += (_, _) => { _needOperator = true; _opBox.Text = _operator; ShowOperatorStep(); };
        _opSummary.Children.Add(change);
        _lotPanel.Children.Add(_opSummary);

        _barcodePanel.Children.Add(Caption("BARCODE  (scan or type, then press Enter)"));
        StyleBox(_barcodeBox);
        _barcodeBox.FontSize = 18;
        _barcodeBox.CharacterCasing = CharacterCasing.Upper;          // laging CAPITAL, kahit mag-type ng maliit
        _barcodeBox.MaxLength = 100;       // walang maximum ang barcode; malaking limit lang para hindi bumagal
        _barcodeBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; ConfirmBarcode(); } };
        _barcodePanel.Children.Add(_barcodeBox);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var start = new Button { Content = "START", MinWidth = 110, MinHeight = 36, Margin = new Thickness(0, 0, 10, 0) };
        ApplyStyle(start, "PrimaryButton");
        start.Click += (_, _) => ConfirmBarcode();
        row.Children.Add(start);
        _barcodePanel.Children.Add(row);
        _retryBox.Content = "Re-measure (the previous measurement of this lot failed with an error)";
        _retryBox.Margin = new Thickness(0, 12, 0, 0);
        _retryBox.Visibility = Visibility.Collapsed;
        _barcodePanel.Children.Add(_retryBox);
        _barcodeBox.TextChanged += (_, _) =>
        {
            bool same = _last.Length > 0 && string.Equals(_barcodeBox.Text.Trim(), _last, StringComparison.OrdinalIgnoreCase);
            _retryBox.Visibility = same ? Visibility.Visible : Visibility.Collapsed;
            if (!same) _retryBox.IsChecked = false;
        };
        _barcodePanel.Children.Add(new TextBlock
        {
            Text = _last.Length > 0
                ? $"Always scan the barcode, so we know the right bar is on the machine. Last lot: {_last} (measured {_lastCount}x). Same barcode = same lot continues. A different barcode = a new lot."
                : "Scan the barcode of the lot. Always capital letters.",
            TextWrapping = TextWrapping.Wrap, Foreground = Res("MutedBrush", Brushes.Gray), Margin = new Thickness(0, 10, 0, 0),
        });
        _lotPanel.Children.Add(_barcodePanel);

        var back = new Button { Content = "BACK", MinWidth = 90, MinHeight = 32, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        ApplyStyle(back, "GhostButton");
        back.Click += (_, _) => { _error.Text = ""; _lotPanel.Visibility = Visibility.Collapsed; _modePanel.Visibility = Visibility.Visible; _skipBtn!.Visibility = Visibility.Visible; FocusLater(_firstModeBtn!); };
        _lotPanel.Children.Add(back);
        root.Children.Add(_lotPanel);

        _error.Foreground = Res("BadBrush", Brushes.Red);
        _error.TextWrapping = TextWrapping.Wrap;
        _error.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(_error);

        var skip = new Button { Content = "SKIP (ask me later)", MinWidth = 150, MinHeight = 30, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        ApplyStyle(skip, "GhostButton");
        skip.Click += (_, _) => { _allowClose = true; Close(); };
        root.Children.Add(skip);
        _skipBtn = skip;

        Content = new Border
        {
            Background = Res("PanelBrush", Brushes.White), CornerRadius = new CornerRadius(14), Padding = new Thickness(14),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root,
                MaxHeight = Math.Max(300, SystemParameters.PrimaryScreenHeight - 120),
            },
        };

        // R17: walang X / Alt+F4 / Alt+Tab / Win key; SKIP at ang sagot lang ang nagsasara
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            if ((alt && (key == Key.F4 || key == Key.Tab || key == Key.Space)) || key == Key.Escape || key == Key.LWin || key == Key.RWin)
                e.Handled = true;
        };
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        Deactivated += (_, _) => KeepOnTop();
        Loaded += (_, _) =>
        {
            HandoverKeys.Install();
            _keep.Tick += (_, _) => KeepOnTop();
            _keep.Start();
            ForceForeground();
            FocusLater(_firstModeBtn!);
        };
        Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };
        Closed += (_, _) =>
        {
            _keep.Stop();
            HandoverKeys.Uninstall();
            if (Application.Current != null) Application.Current.SessionEnding -= OnSessionEnding;
        };
        if (Application.Current != null) Application.Current.SessionEnding += OnSessionEnding;
    }

    // ---------- R17: full-screen block ----------

    private bool _allowClose;
    private readonly DispatcherTimer _keep = new() { Interval = TimeSpan.FromMilliseconds(300) };

    /// <summary>Isara kahit hindi pa sinasagot (isinasara ang app). Ang SKIP, sagot at Finish ay dumadaan pa rin sa Close().</summary>
    public void ForceClose() { _allowClose = true; Close(); }

    private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e) => _allowClose = true;     // huwag harangin ang shutdown / log off

    private void FitToScreens()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    private void KeepOnTop()
    {
        if (_allowClose) return;
        try
        {
            if (Math.Abs(Left - SystemParameters.VirtualScreenLeft) > 1 || Math.Abs(Width - SystemParameters.VirtualScreenWidth) > 1 ||
                Math.Abs(Top - SystemParameters.VirtualScreenTop) > 1 || Math.Abs(Height - SystemParameters.VirtualScreenHeight) > 1)
                FitToScreens();                                      // may monitor na isinaksak / inalis
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            HandoverNative.SetWindowPos(h, HandoverNative.HWND_TOPMOST, 0, 0, 0, 0,
                HandoverNative.SWP_NOMOVE | HandoverNative.SWP_NOSIZE | HandoverNative.SWP_NOACTIVATE);
            if (HandoverNative.GetForegroundWindow() != h) ForceForeground();
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot keep on top", ex); }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_SYSCOMMAND = 0x0112;
        if (msg == WM_SYSCOMMAND && !_allowClose)
        {
            int cmd = (int)(wParam.ToInt64() & 0xFFF0);
            if (cmd == 0xF010 || cmd == 0xF020 || cmd == 0xF060 || cmd == 0xF100) handled = true;      // move, minimize, close, key menu
        }
        return IntPtr.Zero;
    }

    // ---------- mga hakbang ----------

    private void Choose(AutoLotMode mode)
    {
        _error.Text = "";
        if (mode == AutoLotMode.Lot) { ShowLot(); return; }
        Finish(new AutoLotResult(mode, "", "", false));          // Trial / Master: walang operator at barcode
    }

    private void ShowLot()
    {
        _modePanel.Visibility = Visibility.Collapsed;
        _lotPanel.Visibility = Visibility.Visible;
        _skipBtn!.Visibility = Visibility.Collapsed;               // walang SKIP sa Lot measurement: kailangan ang Operator at Barcode
        if (_needOperator) ShowOperatorStep(); else ShowBarcodeStep();
    }

    private void ShowOperatorStep()
    {
        _error.Text = "";
        _opPanel.Visibility = Visibility.Visible;
        _opSummary.Visibility = Visibility.Collapsed;
        _barcodePanel.Visibility = Visibility.Collapsed;
        FocusLater(_opBox);
    }

    private void ShowBarcodeStep()
    {
        _error.Text = "";
        _opPanel.Visibility = Visibility.Collapsed;
        _opSummaryText.Text = "Operator: " + _operator + "  (this shift)";
        _opSummary.Visibility = Visibility.Visible;
        _barcodePanel.Visibility = Visibility.Visible;
        _barcodeBox.Clear();
        FocusLater(_barcodeBox);                                  // laging naka-focus sa barcode
    }

    private void SetOperator()
    {
        var bad = AutoLotSession.CheckOperator(_opBox.Text);
        if (bad != null) { _error.Text = bad; _opBox.Focus(); return; }
        _operator = AutoLotSession.NormalizeName(_opBox.Text);
        _needOperator = false;
        ShowBarcodeStep();
    }

    private void ConfirmBarcode()
    {
        var code = _barcodeBox.Text.Trim().ToUpperInvariant();
        if (code.Length == 0) { _error.Text = "Scan or type the barcode first."; _barcodeBox.Focus(); return; }
        var bad = LotFormat.CheckBarcode(code);                   // kapareho ng popup ng BARCODE REQUIRED
        if (bad != null) { _error.Text = bad; _barcodeBox.SelectAll(); _barcodeBox.Focus(); return; }

        bool same = _last.Length > 0 && string.Equals(code, _last, StringComparison.OrdinalIgnoreCase);
        // mga tanong na kailangang kumpirmahin: pindutin ulit ang START (o Enter) para ituloy; palitan ang barcode para itama
        var ask = new List<string>();
        if (same)
        {
            // parehong barcode pero lampas na ng ilang oras o ibang shift na: same lot pa ba?
            var (at, shift) = AutoLotSession.LastBarcodeWhen(_s);
            var nowShift = AutoLotSession.ShiftKey(_s);
            if (at.HasValue && (DateTime.Now - at.Value).TotalHours >= StaleHours)
                ask.Add($"This barcode was last scanned {(DateTime.Now - at.Value).TotalHours:0.#} hours ago.");
            else if (shift.Length > 0 && !string.Equals(shift, nowShift, StringComparison.Ordinal))
                ask.Add("This barcode was last scanned in another shift.");
            if (ask.Count > 0) ask.Add("Is it still the SAME lot? Press START again if yes. If not, scan the correct bar.");
        }
        else
        {
            // bagong lot: tapos na ba ang huling lot? nagamit na ba ang barcode? baka typo (1-2 character lang ang layo)
            if (_last.Length > 0)
            {
                var open = _openInfo?.Invoke(_last);
                if (open != null) ask.Add($"The last lot {_last} may not be finished: {open}. Is that lot finished?");
                if (NearlySame(code, _last)) ask.Add($"This barcode is almost the same as the last lot ({_last}). Maybe a wrong scan?");
            }
            var used = _usedWarning?.Invoke(code);
            if (used != null) ask.Add(used);
            if (ask.Count > 0) ask.Add("Press START again if this is really a NEW lot. If not, scan again.");
        }
        if (ask.Count > 0 && !string.Equals(_confirmedCode, code, StringComparison.Ordinal))
        {
            _confirmedCode = code;
            _error.Text = string.Join("\n", ask);
            _barcodeBox.Focus();
            return;
        }
        Finish(new AutoLotResult(AutoLotMode.Lot, _operator, code, same, same && _retryBox.IsChecked == true));
    }

    /// <summary>Lampas ng ilang oras mula sa huling scan ng parehong barcode, itatanong na kung same lot pa.</summary>
    private const double StaleHours = 4;

    private static bool NearlySame(string a, string b)
    {
        if (a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) if (char.ToUpperInvariant(a[i]) != char.ToUpperInvariant(b[i])) diff++;
        return diff > 0 && diff <= 2;
    }

    private void Finish(AutoLotResult result)
    {
        if (_done) return;
        _done = true;
        try { _onResolved(result); }
        catch (Exception ex) { ErrorTrap.Log("Auto lot tracking", ex); }
        _allowClose = true;
        Close();
    }

    // ---------- focus ----------

    private void FocusLater(IInputElement el)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            Keyboard.Focus(el);
            if (el is TextBox tb) { tb.Focus(); tb.SelectAll(); } else if (el is UIElement ui) ui.Focus();
        }), DispatcherPriority.Input);
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// <summary>Hiniling ng user: dapat kunin ng prompt ang focus. Hindi basta nagpapalit ng foreground ang Windows, kaya sasabay sa input thread ng kasalukuyang window.</summary>
    private void ForceForeground()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            uint me = GetCurrentThreadId();
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            if (fgThread != 0 && fgThread != me) AttachThreadInput(me, fgThread, true);
            ShowWindow(hwnd, 9);                                   // SW_RESTORE
            SetForegroundWindow(hwnd);
            if (fgThread != 0 && fgThread != me) AttachThreadInput(me, fgThread, false);
            Activate();
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot focus", ex); }
    }

    // ---------- maliliit na gawa ng UI ----------

    private static TextBlock Caption(string text) => new()
    {
        Text = text, FontWeight = FontWeights.SemiBold, Foreground = Res("InkBrush", Brushes.Black), Margin = new Thickness(0, 0, 0, 6),
    };

    private static void StyleBox(TextBox b)
    {
        b.FontSize = 16;
        b.Padding = new Thickness(6, 4, 6, 4);
        b.MinHeight = 36;
    }

    private static Button ModeButton(string text, string style, Action click)
    {
        var b = new Button
        {
            Content = text, MinHeight = 46, FontSize = 15, Margin = new Thickness(0, 0, 0, 8),
            HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 0, 16, 0),
        };
        ApplyStyle(b, style);
        b.Click += (_, _) => click();
        return b;
    }

    private static StackPanel PrimaryRow(string text, Action click)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var b = new Button { Content = text, MinWidth = 150, MinHeight = 36 };
        ApplyStyle(b, "PrimaryButton");
        b.Click += (_, _) => click();
        p.Children.Add(b);
        return p;
    }

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    private static void ApplyStyle(Button b, string key)
    {
        if (Application.Current.TryFindResource(key) is System.Windows.Style st) b.Style = st;
    }
}
