// FILE    : ShiftHandover.cs
// PURPOSE : SHIFT HANDOVER. Note ng nakaraang shift + auto recommendation, na lumalabas bilang full-screen LOCKDOWN dialog sa simula ng bagong shift
//           (UNDERSTOOD lang ang daan palabas), at reminder banner sa buong shift pagkatapos nito. Pareho sa BMWW at sa Dashboard (naka-link sa Dashboard.csproj).
// DEPENDS : EndorsementCard (EndorsementCard.cs). Ang note ay isinusulat ng Dashboard (Dashboard\ShiftNotes.cs: [Server]\endorsement\shift_notes.json).
// VERSION : v1 | 2026-12-19 | bago
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace BMWW;

/// <summary>Isang note para sa susunod na shift (kapareho ng laman ng shift_notes.json). Key = shift kung saan isinulat, hal. "2026-12-08|Night".</summary>
public class HandoverNote
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public string By { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>Sino ang nag-click ng UNDERSTOOD, sa anong PC at anong oras, para sa isang shift.</summary>
public class HandoverAck
{
    public string Key { get; set; } = "";
    public string App { get; set; } = "";
    public string Pc { get; set; } = "";
    public string User { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>
/// Basa ng note sa Server path at tala ng UNDERSTOOD.
///   [Server]\endorsement\shift_notes.json   = mga note (basa lang dito; ang Dashboard ang sumusulat)
///   %APPDATA%\[Dashboard | BMWW]\shift_ack.json = UNDERSTOOD ng PC na ito (isang beses kada shift kada PC)
///   [Server]\endorsement\shift_acks.json    = tala kung sino / kailan nag-UNDERSTOOD (log lang; hindi ito ang basehan ng popup)
/// </summary>
public static class ShiftHandoverStore
{
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private const int KeepLocal = 30;
    private const int KeepLog = 300;

    public static string NotesPath(string server) => Path.Combine(server.Trim(), "endorsement", "shift_notes.json");
    public static string AckLogPath(string server) => Path.Combine(server.Trim(), "endorsement", "shift_acks.json");

    private static string LocalAckPath(string app) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), app, "shift_ack.json");

    /// <summary>"2026-12-19|Morning" -> "2026-12-18|Night"; "2026-12-19|Night" -> "2026-12-19|Morning". Blangko kung hindi mabasa.</summary>
    public static string PreviousKey(string? key)
    {
        var p = (key ?? "").Split('|');
        if (p.Length != 2 || !DateTime.TryParseExact(p[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return "";
        bool night = p[1].StartsWith("N", StringComparison.OrdinalIgnoreCase);
        return night ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|Morning"
                     : d.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|Night";
    }

    /// <summary>"2026-12-18|Night" -> "Night shift  |  2026-12-18".</summary>
    public static string Label(string key)
    {
        var p = (key ?? "").Split('|');
        return p.Length == 2 ? $"{p[1]} shift  |  {p[0]}" : key ?? "";
    }

    /// <summary>
    /// Note ng shift na may key na ito (pinakabago, may laman). True = nabasa ang server (note = null kung walang note);
    /// False = hindi mabasa ang file (naka-lock / network): huwag magpasya, subukan ulit.
    /// </summary>
    public static bool TryNoteOf(string server, string key, out HandoverNote? note)
    {
        note = null;
        try
        {
            var path = NotesPath(server);
            if (!File.Exists(path)) return true;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var all = JsonSerializer.Deserialize<List<HandoverNote>>(fs, Opt) ?? new();
            note = all.LastOrDefault(n => n.Key == key && !string.IsNullOrWhiteSpace(n.Text));
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Shift handover note read: " + ex.Message);
            return false;
        }
    }

    /// <summary>UNDERSTOOD ng PC na ito para sa shift na ito (null kung wala pa).</summary>
    public static HandoverAck? LocalAck(string app, string key)
    {
        try
        {
            var path = LocalAckPath(app);
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var all = JsonSerializer.Deserialize<List<HandoverAck>>(fs, Opt) ?? new();
            return all.LastOrDefault(a => a.Key == key);
        }
        catch { return null; }
    }

    /// <summary>
    /// Itala ang UNDERSTOOD: sa PC na ito (%APPDATA%) at, kung writeLog, sa log sa Server path (best effort, hindi hinihintay).
    /// Laging may ibabalik na ack, kahit pumalpak ang pagsulat ng file (hawak ito ng controller sa memory).
    /// </summary>
    public static HandoverAck Acknowledge(string app, string server, string key, bool writeLog)
    {
        var ack = new HandoverAck { Key = key, App = app, Pc = Environment.MachineName, User = Environment.UserName, At = DateTime.Now };
        try
        {
            var path = LocalAckPath(app);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var all = ReadList<HandoverAck>(path);
            all.RemoveAll(a => a.Key == key);
            all.Add(ack);
            if (all.Count > KeepLocal) all = all.OrderBy(a => a.At).Skip(all.Count - KeepLocal).ToList();
            WriteList(path, all);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Shift handover ack (local): " + ex.Message); }

        if (writeLog && !string.IsNullOrWhiteSpace(server))
            _ = Task.Run(() =>
            {
                try
                {
                    var path = AckLogPath(server);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var all = ReadList<HandoverAck>(path);
                    all.Add(ack);
                    if (all.Count > KeepLog) all = all.OrderBy(a => a.At).Skip(all.Count - KeepLog).ToList();
                    WriteList(path, all);
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Shift handover ack (server log): " + ex.Message); }
            });
        return ack;
    }

    private static List<T> ReadList<T>(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<List<T>>(fs, Opt) ?? new();
        }
        catch { return new(); }
    }

    private static void WriteList<T>(string path, List<T> list)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(list, Opt));
        File.Move(temp, path, true);
    }
}

/// <summary>
/// Auto recommendation para sa susunod na shift, mula sa mga card ng shift na natapos (EndorsementCard).
/// Parehong batayan ng ATTENTION banner ng Endorsement (status, Master, Calibration) kasama ang mga lot (ONGOING, tag, walang barcode).
/// Walang laman ang ibabalik na listahan = "No issue found".
/// </summary>
public static class ShiftRecommendation
{
    /// <summary>Mga tag ng lot na kailangang i-follow up (Incomplete ay awtomatikong tag ng BMWW).</summary>
    private static readonly string[] FollowUpTags = { "Incomplete", "Re-measure", "Rework", "On hold" };

    public static List<string> From(IEnumerable<EndorsementCard> cards)
    {
        var lines = new List<string>();
        foreach (var c in cards)
        {
            var state = (c.StatusText ?? "").Trim();
            bool noData = state.Equals("NO DATA", StringComparison.OrdinalIgnoreCase);
            if (noData) continue;

            if (state.Length > 0 && !state.Equals("OPERATIONAL", StringComparison.OrdinalIgnoreCase))
                lines.Add($"{c.Title}: status is {state}. Check the machine before measuring any lot.");

            var master = c.Kpis.FirstOrDefault(k => k.Label == "LAST MASTER");
            if (master != null)
            {
                if (master.Sub.StartsWith("No Master", StringComparison.OrdinalIgnoreCase)) lines.Add($"{c.Title}: no Master in the shift. Do the Master first.");
                else if (master.Value.Contains("FAIL", StringComparison.OrdinalIgnoreCase)) lines.Add($"{c.Title}: Master FAIL. Do the Master again first.");
            }
            var cal = c.Kpis.FirstOrDefault(k => k.Label == "LAST CALIBRATION");
            if (cal != null && cal.Value.Contains("FAIL", StringComparison.OrdinalIgnoreCase))
                lines.Add($"{c.Title}: Calibration FAIL. Redo the Calibration.");

            if (c.LotOngoing > 0) lines.Add($"{c.Title}: {c.LotOngoing} lot(s) still ONGOING. Continue or finish them.");

            var tagged = c.LotLines.Where(l => FollowUpTags.Any(t => string.Equals((l.Tag ?? "").Trim(), t, StringComparison.OrdinalIgnoreCase))).ToList();
            if (tagged.Count > 0)
                lines.Add($"{c.Title}: {tagged.Count} lot(s) tagged {string.Join(", ", tagged.Select(l => l.Tag.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))}. Follow up.");

            if (c.LotUnknown > 0) lines.Add($"{c.Title}: {c.LotUnknown} lot(s) with NO BARCODE. Fix the barcode.");
        }
        return lines;
    }
}

// ============================================================================================
// LOCKDOWN
// ============================================================================================

internal static class HandoverNative
{
    public const int WH_KEYBOARD_LL = 13;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;

    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct KbdLlHook
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? lpModuleName);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}

/// <summary>
/// Habang bukas ang handover dialog: hinaharang ang Windows key, Alt+Tab, Alt+Esc, Ctrl+Esc (kasama ang Ctrl+Shift+Esc), Alt+F4 at Alt+Space.
/// HINDI mahaharang ang Ctrl+Alt+Del (protektado ng Windows; safety exit din ito). Walang ginagawa kapag hindi naka-install.
/// </summary>
internal static class HandoverKeys
{
    private static readonly HandoverNative.LowLevelKeyboardProc Proc = Callback;     // nakahawak para hindi ma-garbage collect
    private static IntPtr _hook = IntPtr.Zero;
    private static int _users;

    public static void Install()
    {
        _users++;
        if (_hook != IntPtr.Zero) return;
        try { _hook = HandoverNative.SetWindowsHookEx(HandoverNative.WH_KEYBOARD_LL, Proc, HandoverNative.GetModuleHandle(null), 0); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Shift handover key hook: " + ex.Message); _hook = IntPtr.Zero; }
    }

    public static void Uninstall()
    {
        if (_users > 0) _users--;
        if (_users > 0 || _hook == IntPtr.Zero) return;
        try { HandoverNative.UnhookWindowsHookEx(_hook); } catch { /* wala nang magagawa */ }
        _hook = IntPtr.Zero;
    }

    private static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                var k = (HandoverNative.KbdLlHook)Marshal.PtrToStructure(lParam, typeof(HandoverNative.KbdLlHook))!;
                bool alt = (k.flags & 0x20) != 0;                                          // LLKHF_ALTDOWN
                bool ctrl = (HandoverNative.GetAsyncKeyState(0x11) & 0x8000) != 0;         // VK_CONTROL
                uint vk = k.vkCode;
                bool block =
                    vk == 0x5B || vk == 0x5C ||                                            // Windows key (kaliwa / kanan)
                    (alt && (vk == 0x09 || vk == 0x1B || vk == 0x73 || vk == 0x20)) ||     // Alt+Tab, Alt+Esc, Alt+F4, Alt+Space
                    (ctrl && vk == 0x1B);                                                  // Ctrl+Esc, Ctrl+Shift+Esc
                if (block) return (IntPtr)1;
            }
            catch { /* huwag harangin ang keyboard kapag may error */ }
        }
        return HandoverNative.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
}

/// <summary>
/// Full-screen dialog sa lahat ng monitor: topmost, laging may focus, walang minimize / X, naka-block ang Alt+F4 / Alt+Tab / Win key / Ctrl+Esc.
/// Isang button lang: UNDERSTOOD. Code lang (walang XAML) para magamit ng BMWW at ng Dashboard.
/// </summary>
public class ShiftLockWindow : Window
{
    /// <summary>Tinatawag kapag pinindot ang UNDERSTOOD (bago magsara).</summary>
    public event Action? Understood;

    private bool _allowClose;
    private readonly DispatcherTimer _keep = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly Button? _ok;

    /// <summary>Ang lockdown mismo (walang laman). Ginagamit din ng Auto lot tracking prompt (AutoLotTracking.cs).</summary>
    protected ShiftLockWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FitToScreens();
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C));

        // Ctrl+Alt+Del lang ang hindi mapipigilan; ang iba ay hinaharang dito at sa key hook
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            bool alt = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Alt) != 0;
            if ((alt && (key == System.Windows.Input.Key.F4 || key == System.Windows.Input.Key.Tab || key == System.Windows.Input.Key.Space)) ||
                key == System.Windows.Input.Key.Escape || key == System.Windows.Input.Key.LWin || key == System.Windows.Input.Key.RWin)
                e.Handled = true;
        };
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        Deactivated += (_, _) => KeepFocus();
        Loaded += (_, _) =>
        {
            HandoverKeys.Install();
            _keep.Tick += (_, _) => KeepFocus();
            _keep.Start();
            KeepFocus();
            FocusFirst();
        };
        Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };      // walang X / Alt+F4 / taskbar close
        Closed += (_, _) =>
        {
            _keep.Stop();
            HandoverKeys.Uninstall();
            if (Application.Current != null) Application.Current.SessionEnding -= OnSessionEnding;
        };
        if (Application.Current != null) Application.Current.SessionEnding += OnSessionEnding;
    }

    public ShiftLockWindow(string previousLabel, HandoverNote? note, List<string> recommendation) : this()
    {
        Title = "Shift handover";
        _ok = new Button
        {
            Content = "UNDERSTOOD", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Cursor = System.Windows.Input.Cursors.Hand,
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x8E, 0x4E)), BorderThickness = new Thickness(0),
            Padding = new Thickness(46, 13, 46, 13), Margin = new Thickness(0, 22, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
        };
        _ok.Click += (_, _) => Finish();
        Content = BuildContent(previousLabel, note, recommendation);
    }

    /// <summary>Saan mapupunta ang keyboard focus pagkabukas.</summary>
    protected virtual void FocusFirst() => _ok?.Focus();

    /// <summary>Bawiin ang focus kapag napunta sa ibang app.</summary>
    protected virtual void TakeFocus()
    {
        Activate();
        HandoverNative.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Alisin ang lockdown at isara.</summary>
    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e) => _allowClose = true;     // huwag harangin ang shutdown / log off

    private void Finish()
    {
        try { Understood?.Invoke(); }
        finally
        {
            _allowClose = true;
            Close();
        }
    }

    private void FitToScreens()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    private void KeepFocus()
    {
        if (_allowClose) return;
        try
        {
            if ((Math.Abs(Left - SystemParameters.VirtualScreenLeft) > 1 || Math.Abs(Width - SystemParameters.VirtualScreenWidth) > 1 ||
                                 Math.Abs(Top - SystemParameters.VirtualScreenTop) > 1 || Math.Abs(Height - SystemParameters.VirtualScreenHeight) > 1))
                FitToScreens();                                      // may monitor na isinaksak / inalis
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            HandoverNative.SetWindowPos(h, HandoverNative.HWND_TOPMOST, 0, 0, 0, 0,
                HandoverNative.SWP_NOMOVE | HandoverNative.SWP_NOSIZE | HandoverNative.SWP_NOACTIVATE);
            if (HandoverNative.GetForegroundWindow() != h) TakeFocus();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Shift handover focus: " + ex.Message); }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_SYSCOMMAND = 0x0112;
        if (msg == WM_SYSCOMMAND && !_allowClose)
        {
            int cmd = (int)(wParam.ToInt64() & 0xFFF0);
            // SC_MOVE, SC_MINIMIZE, SC_CLOSE, SC_KEYMENU
            if (cmd == 0xF010 || cmd == 0xF020 || cmd == 0xF060 || cmd == 0xF100) handled = true;
        }
        return IntPtr.Zero;
    }

    private UIElement BuildContent(string previousLabel, HandoverNote? note, List<string> reco)
    {
        var white = Brushes.White;
        var muted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xB8));
        var amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x57));
        var ok = new SolidColorBrush(Color.FromRgb(0x5F, 0xD0, 0x8A));

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "SHIFT HANDOVER", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = amber });
        panel.Children.Add(new TextBlock { Text = "From the " + previousLabel, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = white, Margin = new Thickness(0, 4, 0, 18), TextWrapping = TextWrapping.Wrap });

        panel.Children.Add(new TextBlock { Text = "NOTE", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = muted });
        if (note != null)
        {
            panel.Children.Add(new TextBlock { Text = note.Text, FontSize = 17, Foreground = white, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var by = string.IsNullOrWhiteSpace(note.By) ? "" : "By " + note.By + ", ";
            panel.Children.Add(new TextBlock { Text = by + note.At.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture), FontSize = 12, Foreground = muted, Margin = new Thickness(0, 6, 0, 0) });
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = "No note from the previous shift.", FontSize = 17, FontStyle = FontStyles.Italic, Foreground = muted, Margin = new Thickness(0, 4, 0, 0) });
        }

        panel.Children.Add(new TextBlock { Text = "RECOMMENDATION", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = muted, Margin = new Thickness(0, 20, 0, 0) });
        if (reco.Count == 0)
            panel.Children.Add(new TextBlock { Text = "No issue found.", FontSize = 16, Foreground = ok, Margin = new Thickness(0, 4, 0, 0) });
        else
            foreach (var line in reco)
                panel.Children.Add(new TextBlock { Text = "\u2022  " + line, FontSize = 16, Foreground = amber, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });

        panel.Children.Add(_ok);
        panel.Children.Add(new TextBlock
        {
            Text = "Read this before you start. This screen closes only when you click UNDERSTOOD.",
            FontSize = 12, Foreground = muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0),
        });

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel, MaxHeight = Math.Max(300, SystemParameters.PrimaryScreenHeight - 160) };
        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x18, 0x21, 0x2C)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2C, 0x3A, 0x4A)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(40, 32, 40, 26), MaxWidth = 820, MinWidth = 520,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = scroll,
        };
    }
}

// ============================================================================================
// REMINDER BANNER
// ============================================================================================

/// <summary>
/// Banner sa buong shift pagkatapos mag-UNDERSTOOD: ang note, ang recommendation at kung sino / kailan nag-acknowledge.
/// Code lang (kapareho ng CleanupBanner). Walang X: nandiyan hanggang matapos ang shift.
/// </summary>
public sealed class ShiftReminderBanner : Border
{
    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x32, 0x4F)) };

    public ShiftReminderBanner()
    {
        Visibility = Visibility.Collapsed;
        Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xEF, 0xFB));
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xC4));
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(28, 6, 16, 6);
        MaxHeight = 84;
        ClipToBounds = true;
        // scroll kapag mas mahaba ang note kaysa sa MaxHeight ng banner
        Child = new ScrollViewer { Content = _text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    public void HideReminder()
    {
        if (Visibility != Visibility.Collapsed) Visibility = Visibility.Collapsed;
    }

    public void ShowReminder(string previousLabel, HandoverNote? note, List<string> reco, HandoverAck ack)
    {
        _text.Inlines.Clear();
        _text.Inlines.Add(new System.Windows.Documents.Run("SHIFT HANDOVER  ") { FontWeight = FontWeights.Bold });
        _text.Inlines.Add(new System.Windows.Documents.Run("(" + previousLabel + ")  "));
        string noteText = note == null ? "No note from the previous shift." : Flat(note.Text);
        _text.Inlines.Add(new System.Windows.Documents.Run(noteText) { FontWeight = FontWeights.SemiBold });
        string recoText = reco.Count == 0 ? "No issue found." : string.Join("  \u2022  ", reco);
        _text.Inlines.Add(new System.Windows.Documents.LineBreak());
        _text.Inlines.Add(new System.Windows.Documents.Run("Recommendation: ") { FontWeight = FontWeights.Bold });
        _text.Inlines.Add(new System.Windows.Documents.Run(recoText));
        _text.Inlines.Add(new System.Windows.Documents.LineBreak());
        _text.Inlines.Add(new System.Windows.Documents.Run($"Acknowledged by {ack.User}, {ack.At.ToString("hh:mm tt", CultureInfo.InvariantCulture)}") { Foreground = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x45)) });

        ToolTip = (note == null ? "No note from the previous shift." : note.Text) + Environment.NewLine + Environment.NewLine +
                  "Recommendation: " + (reco.Count == 0 ? "No issue found." : Environment.NewLine + string.Join(Environment.NewLine, reco));
        Visibility = Visibility.Visible;
    }

    private static string Flat(string s) => (s ?? "").Replace("\r\n", "  /  ").Replace('\n', ' ').Replace('\r', ' ').Trim();
}

// ============================================================================================
// CONTROLLER
// ============================================================================================

/// <summary>
/// Nagpapasya kung kailan ilalabas ang lockdown dialog at ang reminder banner. Tumatakbo sa UI thread (DispatcherTimer, kada 4 segundo).
///   - Walang note ng nakaraang shift at walang problema (recommendation) = walang dialog.
///   - May note o may problema, at hindi pa nag-UNDERSTOOD ang PC na ito sa shift na ito = dialog (kapag canLock; BMWW: hindi habang may ongoing measurement).
///   - Nag-UNDERSTOOD na = reminder banner sa buong shift; hindi na babalik ang dialog sa PC na ito para sa shift na iyon.
/// </summary>
public sealed class ShiftHandoverController
{
    private readonly string _app;
    private readonly Func<string> _server;
    private readonly Func<string> _keyNow;
    private readonly Func<bool> _canLock;
    private readonly Func<bool> _canWriteLog;
    private readonly Func<string, Task<List<string>?>> _recommendationFor;
    private readonly ShiftReminderBanner _banner;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Dictionary<string, HandoverAck> _acked = new();
    private ShiftLockWindow? _window;
    private bool _busy;

    /// <summary>True habang bukas ang lockdown dialog.</summary>
    public bool IsLocked => _window != null;
    private string _recoKey = "";
    private List<string> _reco = new();

    /// <param name="app">"Dashboard" o "BMWW" (pangalan ng folder sa %APPDATA%).</param>
    /// <param name="keyNow">Key ng kasalukuyang shift; blangko kung hindi pa alam (walang gagawin).</param>
    /// <param name="canLock">False = ipagpaliban ang dialog (hal. may ongoing measurement sa BMWW).</param>
    /// <param name="recommendationFor">Recommendation mula sa shift na may key na ibinigay (nakaraang shift); null = hindi pa maibigay (susubukan ulit).</param>
    public ShiftHandoverController(string app, Func<string> server, Func<string> keyNow, Func<bool> canLock, Func<bool> canWriteLog,
        Func<string, Task<List<string>?>> recommendationFor, ShiftReminderBanner banner)
    {
        _app = app; _server = server; _keyNow = keyNow; _canLock = canLock; _canWriteLog = canWriteLog;
        _recommendationFor = recommendationFor; _banner = banner;
    }

    public void Start()
    {
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
        _ = TickAsync();
    }

    public async Task TickAsync()
    {
        if (_busy || _window != null) return;
        _busy = true;
        try { await RunAsync(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Shift handover: " + ex); }
        finally { _busy = false; }
    }

    private async Task RunAsync()
    {
        var server = (_server() ?? "").Trim();
        var key = _keyNow() ?? "";
        var prev = ShiftHandoverStore.PreviousKey(key);
        if (server.Length == 0 || key.Length == 0 || prev.Length == 0) { _banner.HideReminder(); return; }

        var read = await Task.Run(() =>
        {
            bool ok = ShiftHandoverStore.TryNoteOf(server, prev, out var n);
            return (Ok: ok, Note: n, Ack: ShiftHandoverStore.LocalAck(_app, key));
        });
        if (!read.Ok) return;                                    // hindi mabasa ang note file: huwag magpasya
        var note = read.Note;
        var ack = read.Ack ?? (_acked.TryGetValue(key, out var mem) ? mem : null);

        // recommendation ng nakaraang shift: isang beses kada shift (hanggang may maibigay)
        if (_recoKey != key)
        {
            var r = await _recommendationFor(prev);
            if (r != null) { _reco = r; _recoKey = key; }
            else if (note == null && ack == null) return;        // hindi pa alam kung may problema: subukan ulit
            else _reco = new();                                  // may note / ack na: ituloy kahit wala pang recommendation (susubukan ulit sa susunod)
        }

        var label = ShiftHandoverStore.Label(prev);
        if (ack != null) { _banner.ShowReminder(label, note, _reco, ack); return; }
        _banner.HideReminder();

        if (note == null && _reco.Count == 0) return;            // walang note at walang problema: walang dialog
        if (!_canLock()) return;                                 // may ongoing measurement: hintayin munang matapos

        var win = new ShiftLockWindow(label, note, _reco);
        _window = win;
        win.Understood += () => _acked[key] = ShiftHandoverStore.Acknowledge(_app, _server(), key, _canWriteLog());
        win.Closed += async (_, _) =>
        {
            _window = null;
            await TickAsync();                                   // ipakita agad ang reminder banner
        };
        win.Show();
    }
}
