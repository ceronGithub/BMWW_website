using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// Takip sa ibabaw ng board ng laro. Habang nakikita ito, walang laro at walang galaw: kailangan munang i-click ang START.
/// Ginagamit ng lahat ng laro (GameBase at Dama) para walang laro na kusang tumatakbo.
/// </summary>
public sealed class StartOverlay : Border
{
    /// <summary>Na-click ang START (nakatago na ang overlay sa puntong ito).</summary>
    public event Action? StartClicked;

    public StartOverlay()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x1B, 0x22, 0x29));
        CornerRadius = new CornerRadius(8);
        Cursor = System.Windows.Input.Cursors.Arrow;

        var btn = new Button
        {
            Content = "START", MinWidth = 160, Height = 40, FontSize = 15, Focusable = false,
            Style = (Style)Application.Current.FindResource("PrimaryButton")
        };
        btn.Click += (_, _) => { Visibility = Visibility.Collapsed; StartClicked?.Invoke(); };

        Child = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = "Ready to play?", Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14)
                },
                btn
            }
        };
    }

    /// <summary>Ibalik ang overlay: kailangan ulit i-click ang START.</summary>
    public void Lock() => Visibility = Visibility.Visible;
}

/// <summary>
/// Password ng Games = Windows (SINET) password ng user (Unlock). Ang Create at Change ay hindi na ginagamit; naiwan lang. Dating tatlong mode: Unlock (may password na), Create (wala pa), Change (palitan; hinihingi ang kasalukuyan).
/// Ang password ay hindi sine-save mismo; hash lang (PBKDF2) sa dashboard_settings.json ng PC na ito.
/// </summary>
public sealed class GamesPasswordWindow : Window
{
    public enum Mode { Unlock, Create, Change }

    private const int MinLength = 4;

    private readonly DashSettings _s;
    private readonly Mode _mode;
    private readonly PasswordBox _cur = Box(), _new = Box(), _confirm = Box();
    private readonly TextBlock _err = new()
    {
        Foreground = (Brush)Application.Current.FindResource("BadBrush"), FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed
    };

    private static PasswordBox Box() => new() { Height = 32, FontSize = 14, Padding = new Thickness(6, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };

    public GamesPasswordWindow(DashSettings settings, Mode mode)
    {
        _s = settings;
        _mode = mode;

        Title = mode switch { Mode.Unlock => "Games", Mode.Create => "Create the Games password", _ => "Change the Games password" };
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        var panel = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

        if (mode == Mode.Create)
            panel.Children.Add(Note($"No Games password is set yet. Create one now ({MinLength} characters or more). It is asked every time Games is opened."));

        if (mode == Mode.Unlock)
        {
            panel.Children.Add(Note("Enter your Windows (SINET) password to open Games."));
            AddField(panel, "Windows password", _cur);
        }
        if (mode == Mode.Change) AddField(panel, "Current password", _cur);
        if (mode != Mode.Unlock)
        {
            AddField(panel, "New password", _new);
            AddField(panel, "Confirm new password", _confirm);
        }
        panel.Children.Add(_err);

        var ok = new Button { Content = mode == Mode.Unlock ? "OPEN" : "SAVE", Style = (Style)Application.Current.FindResource("PrimaryButton"), MinWidth = 100, IsDefault = true };
        ok.Click += Ok_Click;
        var cancel = new Button { Content = "Cancel", Style = (Style)Application.Current.FindResource("GhostButton"), MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0),
            Children = { ok, cancel }
        });

        Content = panel;
        Loaded += (_, _) => (mode == Mode.Create ? _new : _cur).Focus();
    }

    private static TextBlock Note(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        Foreground = (Brush)Application.Current.FindResource("MutedBrush")
    };

    private static void AddField(Panel panel, string label, PasswordBox box)
    {
        panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        panel.Children.Add(box);
    }

    private void Fail(string message)
    {
        _err.Text = message;
        _err.Visibility = Visibility.Visible;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == Mode.Unlock)
        {
            if (WindowsLogin.Check(_cur.Password)) { DialogResult = true; return; }
            Fail("Wrong password.");
            _cur.Clear();
            _cur.Focus();
            return;
        }

        if (_mode == Mode.Change && !_s.CheckGamesPassword(_cur.Password))
        {
            Fail("The current password is wrong.");
            _cur.Clear();
            _cur.Focus();
            return;
        }

        var pw = _new.Password;
        if (pw.Length < MinLength) { Fail($"The new password must have at least {MinLength} characters."); return; }
        if (pw != _confirm.Password) { Fail("The two passwords do not match."); return; }

        _s.SetGamesPassword(pw);
        DialogResult = true;
    }

    /// <summary>Hingin ang password bago buksan ang Games. Kung wala pang password, gagawa muna (at isi-save). True = puwede nang buksan.</summary>
    public static bool Unlock(Window owner, DashSettings settings)
    {
        // Ang password ng Games ay ang Windows (SINET) password ng user; walang sine-save (WindowsLogin).
        return new GamesPasswordWindow(settings, Mode.Unlock) { Owner = owner }.ShowDialog() == true;
    }
}
