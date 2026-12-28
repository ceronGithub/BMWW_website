// FILE: Dashboard/AlertCenter.cs
// PURPOSE: S5 - banner / pop-up ng mga babala (out-of-limit, machine na tumigil o UNDER-MAINT, TAG conflict) sa kanang-itaas ng Dashboard.
//          May tunog (SystemSounds) at kumikislap ang taskbar button kapag hindi aktibo ang window.
// DEPENDS: DashModels.cs (Palette), Theme.xaml
// VERSION: v1 | 2026-12-07 | bago (code lang; ang AlertsHost ay nasa MainWindow.xaml)
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Dashboard;

public enum AlertLevel { Warn, Bad }

public sealed class AlertCenter
{
    private sealed class Item
    {
        public string Key = "";
        public string Title = "";
        public string Detail = "";
        public AlertLevel Level;
        public bool Sticky;
        public DateTime At = DateTime.Now;
        public TimeSpan? ReappearAfter;      // BARCODE-05 (#11): kapag isinara, lalabas ulit pagkaraan nito hangga't hindi pa nawawala ang kondisyon
        public string? ActionText;           // BARCODE-05 (#3): button sa card (hal. "Fix")
        public Action? Action;
    }

    private const int MaxShown = 5;
    private const int MaxKept = 40;

    private readonly Border _host;
    private readonly Window _owner;
    private readonly DashSettings _settings;
    private readonly List<Item> _items = new();
    private readonly HashSet<string> _dismissed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _dismissedAt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Window na may-ari ng mga babala (para sa dialog ng action button).</summary>
    public Window Owner => _owner;

    public AlertCenter(Border host, Window owner, DashSettings settings)
    {
        _host = host;
        _owner = owner;
        _settings = settings;
    }

    public bool Has(string key) => _items.Any(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Ipakita ang babala. sticky = nananatili hangga't hindi pa Clear() ang kondisyon (hal. UNDER-MAINT); kapag isinara ng user, hindi na babalik hangga't hindi pa nawawala ang kondisyon.
    /// Kapag pareho ang key at pareho ang laman, walang gagawin (walang tunog / kislap na paulit-ulit).
    /// </summary>
    public void Show(string key, string title, string detail, AlertLevel level, bool sticky,
                     TimeSpan? reappearAfter = null, string? actionText = null, Action? action = null)
    {
        if (!_settings.AlertsEnabled) return;
        if (sticky && _dismissed.Contains(key))
        {
            // BARCODE-05 (#11): may reappearAfter = lalabas ulit kapag lumipas na ang oras mula nang isara, hangga't hindi pa naaayos
            if (reappearAfter.HasValue && _dismissedAt.TryGetValue(key, out var at) && DateTime.Now - at >= reappearAfter.Value)
            {
                _dismissed.Remove(key);
                _dismissedAt.Remove(key);
            }
            else return;
        }

        var existing = _items.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            if (existing.Title == title && existing.Detail == detail) return;
            existing.Title = title; existing.Detail = detail; existing.Level = level; existing.Sticky = sticky;
            existing.ReappearAfter = reappearAfter; existing.ActionText = actionText; existing.Action = action;
            Render();
            return;
        }

        _items.Add(new Item { Key = key, Title = title, Detail = detail, Level = level, Sticky = sticky, ReappearAfter = reappearAfter, ActionText = actionText, Action = action });
        if (_items.Count > MaxKept) _items.RemoveAt(0);
        Render();
        Notify(level);
    }

    /// <summary>Wala na ang kondisyon: alisin ang babala (at payagan ulit itong lumabas sa susunod).</summary>
    public void Clear(string key)
    {
        _dismissed.Remove(key);
        _dismissedAt.Remove(key);
        if (_items.RemoveAll(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) > 0) Render();
    }

    private void Dismiss(Item it)
    {
        _items.Remove(it);
        if (it.Sticky) { _dismissed.Add(it.Key); _dismissedAt[it.Key] = DateTime.Now; }
        Render();
    }

    private void DismissAll()
    {
        foreach (var it in _items.Where(i => i.Sticky)) { _dismissed.Add(it.Key); _dismissedAt[it.Key] = DateTime.Now; }
        _items.Clear();
        Render();
    }

    // ---------- tunog at taskbar ----------

    private readonly RepeatSound _repeat = new();

    private void Notify(AlertLevel level)
    {
        try
        {
            if (_settings.AlertSound)
            {
                var sound = level == AlertLevel.Bad ? SystemSounds.Hand : SystemSounds.Exclamation;
                _repeat.Start(sound.Play);
            }
            if (!_owner.IsActive) Flash();
        }
        catch (Exception ex) { DashLog.Error("Alert notify", ex); }
    }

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

    /// <summary>Kumikislap ang taskbar button hanggang ibalik ng user ang window sa harap (FLASHW_ALL | FLASHW_TIMERNOFG).</summary>
    private void Flash()
    {
        var hwnd = new WindowInteropHelper(_owner).Handle;
        if (hwnd == IntPtr.Zero) return;
        var fi = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = hwnd, dwFlags = 3 | 12, uCount = uint.MaxValue, dwTimeout = 0 };
        FlashWindowEx(ref fi);
    }

    // ---------- banner ----------

    private void Render()
    {
        if (_items.Count == 0)
        {
            _host.Child = null;
            _host.Visibility = Visibility.Collapsed;
            return;
        }

        var panel = new StackPanel { Width = 390 };
        var shown = _items.AsEnumerable().Reverse().Take(MaxShown).ToList();     // pinakabago sa taas
        foreach (var it in shown) panel.Children.Add(Card(it));

        if (_items.Count > shown.Count || _items.Count > 1)
        {
            var foot = new DockPanel { Margin = new Thickness(2, 0, 2, 0), LastChildFill = false };
            if (_items.Count > shown.Count)
                foot.Children.Add(new TextBlock
                {
                    Text = "+" + (_items.Count - shown.Count) + " more", Foreground = Palette.Get("MutedBrush"), VerticalAlignment = VerticalAlignment.Center,
                });
            var all = new Button { Content = "Dismiss all", Style = (Style)Application.Current.FindResource("GhostButton"), Height = 26, Padding = new Thickness(10, 0, 10, 0) };
            all.Click += (_, _) => DismissAll();
            DockPanel.SetDock(all, Dock.Right);
            foot.Children.Add(all);
            panel.Children.Add(foot);
        }

        _host.Child = panel;
        _host.Visibility = Visibility.Visible;
    }

    private UIElement Card(Item it)
    {
        var bg = Palette.Get(it.Level == AlertLevel.Bad ? "BadBrush" : "WarnBrush");
        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = (it.Level == AlertLevel.Bad ? "\u26A0  " : "\u25CF  ") + it.Title + "   " + it.At.ToString("hh:mm tt", System.Globalization.CultureInfo.InvariantCulture),
            FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
        });
        text.Children.Add(new TextBlock { Text = it.Detail, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        if (it.Action != null)          // BARCODE-05 (#3): button ng alert (hal. Fix)
        {
            var act = it.Action;
            var fix = new Button
            {
                Content = it.ActionText ?? "Fix", Style = (Style)Application.Current.FindResource("GhostButton"),
                Height = 26, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
            };
            fix.Click += (_, _) =>
            {
                try { act(); }
                catch (Exception ex) { DashLog.Error("Alert action", ex); }
            };
            text.Children.Add(fix);
        }

        var close = new Button
        {
            Content = "\u2715", Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Width = 26, Height = 26, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Dismiss",
        };
        close.Click += (_, _) => Dismiss(it);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);

        return new Border
        {
            Background = bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 8, 12), Margin = new Thickness(0, 0, 0, 8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.28 },
            Child = grid,
        };
    }
}
