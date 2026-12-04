using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Mensahe kapag tapos na ang laro (may nanalo, draw, o natalo/namatay ang player).
/// Lalabas pagkatapos maipinta ang huling board; pagsara nito, kusang magsisimula ang bagong laro.
/// </summary>
public sealed class GameOverWindow : Window
{
    public GameOverWindow(string title, string detail)
    {
        Title = "Game over";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Style = (Style)Application.Current.FindResource("AppWindow");

        var btn = new Button
        {
            Content = "PLAY AGAIN", Style = (Style)Application.Current.FindResource("PrimaryButton"),
            MinWidth = 160, Height = 36, Margin = new Thickness(0, 22, 0, 0), IsDefault = true, IsCancel = true
        };
        btn.Click += (_, _) => Close();

        var panel = new StackPanel { Margin = new Thickness(36, 28, 36, 28), MinWidth = 320 };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 });
        if (detail.Length > 0)
            panel.Children.Add(new TextBlock { Text = detail, Margin = new Thickness(0, 8, 0, 0), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Foreground = (Brush)Application.Current.FindResource("MutedBrush") });
        panel.Children.Add(btn);
        Content = panel;
    }
}

public static class GameOver
{
    /// <summary>Ipakita ang mensahe, tapos (pagsara nito) patakbuhin ang newGame. Hinihintay muna ang repaint ng huling galaw.</summary>
    public static void Announce(FrameworkElement view, string title, string detail, Action newGame)
    {
        view.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try { new GameOverWindow(title, detail) { Owner = Window.GetWindow(view) }.ShowDialog(); }
            catch (Exception ex) { DashLog.Error("Game over message", ex); }
            newGame();
        }));
    }
}

/// <summary>Karaniwang itsura ng bawat laro: board sa kaliwa, panel (turn, score, NEW GAME, how to play) sa kanan, kapareho ng Dama.</summary>
public abstract class GameBase : UserControl
{
    protected static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    protected static T Res<T>(string key) where T : class => (T)Application.Current.FindResource(key);

    protected readonly TextBlock Status = new() { FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    protected readonly TextBlock Info = new() { Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };

    private readonly StartOverlay _start = new();
    private readonly TurnToast _toast = new();
    private Button? _newBtn;
    private UIElement? _board;

    /// <summary>True kapag na-click na ang START (o NEW GAME) at tumatakbo na ang laro.</summary>
    protected bool Started { get; private set; }

    /// <summary>Fading na dialog kung sino ang susunod na gagalaw (lumalabas lang habang naglalaro).</summary>
    protected void ShowTurn(string text)
    {
        if (Started) _toast.Show(text);
    }

    /// <summary>Tinatawag kapag na-click ang START. Dito sisimulan ang timer ng laro (halimbawa ang Snake).</summary>
    protected virtual void OnStart() { }

    private void BeginPlay()
    {
        _start.Visibility = Visibility.Collapsed;
        if (_board != null) _board.IsHitTestVisible = true;
        Started = true;
        if (_newBtn != null) _newBtn.Content = "NEW GAME";
        OnStart();
    }

    /// <summary>Ibalik sa START: walang galaw sa board hangga't hindi ini-click ang START.</summary>
    protected void LockToStart()
    {
        Started = false;
        _start.Lock();
        if (_board != null) _board.IsHitTestVisible = false;
        if (_newBtn != null) _newBtn.Content = "START";
    }

    /// <summary>Pagkatapos ng game over (PLAY AGAIN): bagong laro pero naka-lock ulit hanggang i-click ang START.</summary>
    protected void EndGame(string title, string detail, Action newGame) =>
        GameOver.Announce(this, title, detail, () => { LockToStart(); newGame(); });

    protected void Build(string title, UIElement board, string howTo, Action newGame)
    {
        Info.Style = Res<Style>("Caption");

        _board = board;
        board.IsHitTestVisible = false;                       // naka-lock hanggang i-click ang START
        _start.StartClicked += BeginPlay;
        var boardHost = new Grid { Children = { board, _start, _toast } };
        var boardCard = new Border { Style = Res<Style>("Card"), Padding = new Thickness(14), VerticalAlignment = VerticalAlignment.Top, Child = boardHost };

        var btn = new Button
        {
            Content = "START", Style = Res<Style>("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left,
            MinWidth = 140, Height = 34, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 16, 0, 0), Focusable = false
        };
        _newBtn = btn;
        // Ang button na ito ay deliberate na click din: START kapag naka-lock, NEW GAME kapag naglalaro na.
        btn.Click += (_, _) => { newGame(); if (Started) OnStart(); else BeginPlay(); };

        var head = new Border
        {
            Style = Res<Style>("Card"), Padding = new Thickness(20, 16, 20, 16),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = title.ToUpperInvariant(), Style = Res<Style>("FieldLabel") },
                    Status, Info, btn
                }
            }
        };
        var how = new Border
        {
            Style = Res<Style>("SubPanel"), Margin = new Thickness(0, 14, 0, 0),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "HOW TO PLAY", Style = Res<Style>("CardLabel") },
                    new TextBlock { Text = howTo, Style = Res<Style>("Caption"), LineHeight = 19, TextWrapping = TextWrapping.Wrap }
                }
            }
        };
        var side = new StackPanel { Margin = new Thickness(20, 0, 0, 0), Width = 330, VerticalAlignment = VerticalAlignment.Top, Children = { head, how } };

        var grid = new Grid { Margin = new Thickness(0, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(boardCard);
        Grid.SetColumn(side, 1);
        grid.Children.Add(side);

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = grid };
    }
}

// ============================ 1. Tic-Tac-Toe ============================

public sealed class TicTacToeView : GameBase
{
    private static readonly int[][] Lines =
    {
        new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 }, new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 }, new[] { 0, 4, 8 }, new[] { 2, 4, 6 }
    };

    private readonly Button[] _cells = new Button[9];
    private readonly char[] _b = new char[9];
    private char _turn = 'X';
    private char _starter = 'X';          // ang unang gagalaw sa susunod na laro: ang huling nanalo
    private char _streakWho;              // sino ang sunod-sunod na nananalo
    private int _streak;                  // ilang sunod-sunod na panalo niya
    private bool _over;
    private int _x, _o, _draw;

    public TicTacToeView()
    {
        var grid = new UniformGrid { Rows = 3, Columns = 3, Width = 354, Height = 354 };
        for (int i = 0; i < 9; i++)
        {
            int idx = i;
            var b = new Button
            {
                Margin = new Thickness(4), FontSize = 52, FontWeight = FontWeights.Bold, Focusable = false, Cursor = Cursors.Hand,
                Background = Hex("#EEF1F4"), BorderBrush = Hex("#B8C2CC")
            };
            b.Click += (_, _) => Play(idx);
            _cells[i] = b;
            grid.Children.Add(b);
        }
        Build("Tic-Tac-Toe", grid, "Player 1 is X, Player 2 is O. Click an empty square.\n\nGet three in a row (across, down or diagonal) to win. If all nine squares are full and nobody has three, it is a draw.\n\nThe last winner moves first. If the same player wins 5 games in a row, that player moves second in the next game.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        Array.Clear(_b);
        _turn = _starter;
        _over = false;
        foreach (var c in _cells) { c.Content = ""; c.Background = Hex("#EEF1F4"); }
        Refresh();
    }

    protected override void OnStart() => ShowTurn(_turn + " MOVE");

    private void Play(int i)
    {
        if (_over || _b[i] != '\0') return;
        _b[i] = _turn;
        _cells[i].Content = _turn.ToString();
        _cells[i].Foreground = _turn == 'X' ? Hex("#1E6FD9") : Hex("#B7791F");

        var win = Lines.FirstOrDefault(l => l.All(k => _b[k] == _turn));
        if (win != null)
        {
            _over = true;
            foreach (var k in win) _cells[k].Background = Hex("#CFEBDA");
            if (_turn == 'X') _x++; else _o++;
            Status.Text = (_turn == 'X' ? "Player 1 (X)" : "Player 2 (O)") + " wins!";

            if (_turn == _streakWho) _streak++; else { _streakWho = _turn; _streak = 1; }
            _starter = _turn;                                                   // ang nanalo ang unang gagalaw sa susunod
            string note = _starter + " moves first next game.";
            if (_streak >= 5)
            {
                note = $"{_turn} won {_streak} in a row, so {(_turn == 'X' ? 'O' : 'X')} moves first next game.";
                _starter = _turn == 'X' ? 'O' : 'X';                            // 5 sunod-sunod na panalo: ang winner ang pangalawang gagalaw
                _streak = 0;
                _streakWho = '\0';
            }
            Refresh();
            EndGame(Status.Text, $"Wins - X: {_x}   O: {_o}   Draws: {_draw}\n{note}", NewGame);
            return;
        }
        else if (_b.All(c => c != '\0'))
        {
            _over = true;
            _draw++;
            Status.Text = "Draw.";
            Refresh();
            EndGame("Draw.", "Nobody got three in a row.", NewGame);
            return;
        }
        else
        {
            _turn = _turn == 'X' ? 'O' : 'X';
            ShowTurn(_turn + " MOVE");
        }
        Refresh();
    }

    private void Refresh()
    {
        if (!_over) Status.Text = (_turn == 'X' ? "Player 1 (X)" : "Player 2 (O)") + "'s turn";
        Info.Text = $"Wins - X: {_x}   O: {_o}   Draws: {_draw}" + (_streak >= 2 ? $"\nWin streak: {_streakWho} x {_streak}" : "");
    }
}

// ============================ 2. Connect 4 ============================

public sealed class Connect4View : GameBase
{
    private const int Rows = 6, Cols = 7;
    private const double Cell = 68;

    private readonly int[,] _b = new int[Rows, Cols];
    private readonly Canvas _canvas = new() { Width = Cols * Cell, Height = Rows * Cell, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private int _turn = 1;
    private bool _over;
    private List<(int R, int C)> _win = new();
    private int _w1, _w2;

    public Connect4View()
    {
        _canvas.MouseLeftButtonDown += (_, e) =>
        {
            if (_over) return;
            Drop((int)(e.GetPosition(_canvas).X / Cell));
        };
        Build("Connect 4", _canvas, "Player 1 is red, Player 2 is yellow. Click a column to drop your disc.\n\nThe first player to line up four discs (across, down or diagonal) wins. If the board is full, it is a draw.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        Array.Clear(_b);
        _turn = 1;
        _over = false;
        _win = new();
        Draw();
    }

    private new void Drop(int c)
    {
        if (c < 0 || c >= Cols) return;
        int r = Enumerable.Range(0, Rows).Reverse().FirstOrDefault(x => _b[x, c] == 0, -1);
        if (r < 0) { Status.Text = "That column is full."; return; }
        _b[r, c] = _turn;

        _win = FindWin(r, c);
        if (_win.Count >= 4)
        {
            _over = true;
            if (_turn == 1) _w1++; else _w2++;
        }
        else if (Enumerable.Range(0, Cols).All(x => _b[0, x] != 0)) _over = true;
        else _turn = _turn == 1 ? 2 : 1;
        Draw();
    }

    private List<(int R, int C)> FindWin(int r, int c)
    {
        foreach (var (dr, dc) in new[] { (0, 1), (1, 0), (1, 1), (1, -1) })
        {
            var line = new List<(int R, int C)> { (r, c) };
            foreach (int s in new[] { 1, -1 })
                for (int k = 1; ; k++)
                {
                    int rr = r + dr * k * s, cc = c + dc * k * s;
                    if (rr < 0 || rr >= Rows || cc < 0 || cc >= Cols || _b[rr, cc] != _turn) break;
                    line.Add((rr, cc));
                }
            if (line.Count >= 4) return line;
        }
        return new();
    }

    private void Draw()
    {
        _canvas.Children.Clear();
        _canvas.Children.Add(new Rectangle { Width = Cols * Cell, Height = Rows * Cell, Fill = Hex("#1E4FA3"), RadiusX = 10, RadiusY = 10 });
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                bool hit = _win.Contains((r, c));
                var d = new Ellipse
                {
                    Width = Cell - 12, Height = Cell - 12,
                    Fill = _b[r, c] == 1 ? Hex("#D64545") : _b[r, c] == 2 ? Hex("#F2C230") : Hex("#EEF1F4"),
                    Stroke = hit ? Brushes.White : Brushes.Transparent, StrokeThickness = hit ? 4 : 0, IsHitTestVisible = false
                };
                Canvas.SetLeft(d, c * Cell + 6);
                Canvas.SetTop(d, r * Cell + 6);
                _canvas.Children.Add(d);
            }

        string name(int p) => p == 1 ? "Player 1 (red)" : "Player 2 (yellow)";
        Status.Text = _over ? (_win.Count >= 4 ? name(_turn) + " wins!" : "Draw.") : name(_turn) + "'s turn";
        Info.Text = $"Wins - Red: {_w1}   Yellow: {_w2}";
        if (_over) EndGame(Status.Text, Info.Text, NewGame);
    }
}

// ============================ 3. Memory Match ============================

public sealed class MemoryView : GameBase
{
    private const int Cols = 6, Rows = 6, Count = Cols * Rows;     // mas maraming hulaan: 18 pares
    private const int TurnSeconds = 30;                            // 30 segundo kada player

    private static readonly string[] Symbols =
    {
        "★", "♥", "♦", "♣", "♠", "●", "▲", "■", "☀", "☂", "☎", "✈", "♫", "⚓", "✿", "☕", "⚑", "✚"
    };

    private readonly Button[] _cards = new Button[Count];
    private readonly string[] _face = new string[Count];
    private readonly bool[] _matched = new bool[Count];
    private readonly int[] _score = new int[2];
    private readonly DispatcherTimer _flip = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _first = -1, _second = -1, _turn, _left = TurnSeconds;
    private bool _busy, _over;

    public MemoryView()
    {
        var grid = new UniformGrid { Rows = Rows, Columns = Cols, Width = 468, Height = 468 };
        for (int i = 0; i < Count; i++)
        {
            int idx = i;
            var b = new Button
            {
                Margin = new Thickness(3), FontSize = 28, FontFamily = new FontFamily("Segoe UI Symbol"), Focusable = false, Cursor = Cursors.Hand,
                BorderBrush = Hex("#B8C2CC")
            };
            b.Click += (_, _) => Flip(idx);
            _cards[i] = b;
            grid.Children.Add(b);
        }
        _flip.Tick += (_, _) => { _flip.Stop(); Unflip(); };
        _clock.Tick += (_, _) => Tick();
        Unloaded += (_, _) => { _flip.Stop(); _clock.Stop(); };
        // umalis sa tab o nakatago ang Games: huminto ang oras; pagbalik, tuloy
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) _clock.Stop();
            else if (Started && !_over) _clock.Start();
        };
        Build("Memory Match", grid, "Players take turns flipping two cards. Each player has 30 seconds per turn.\n\nIf they match, you keep the pair and play again with a new 30 seconds. If not, or if time runs out, it is the other player's turn.\n\nThe player with more pairs wins.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        _flip.Stop();
        _clock.Stop();
        var rnd = new Random();
        var deck = Symbols.Concat(Symbols).OrderBy(_ => rnd.Next()).ToArray();
        for (int i = 0; i < Count; i++)
        {
            _face[i] = deck[i];
            _matched[i] = false;
            Show(i, false);
        }
        _score[0] = _score[1] = 0;
        _first = _second = -1;
        _turn = 0;
        _left = TurnSeconds;
        _busy = _over = false;
        Refresh();
    }

    protected override void OnStart()
    {
        _left = TurnSeconds;
        _clock.Start();
        Refresh();
        ShowTurn($"PLAYER {_turn + 1} GUESS");
    }

    private void Show(int i, bool up)
    {
        var b = _cards[i];
        b.Content = up || _matched[i] ? _face[i] : "?";
        b.Background = _matched[i] ? Hex("#CFEBDA") : up ? Hex("#FFFFFF") : Hex("#5E7285");
        b.Foreground = up || _matched[i] ? (_face[i] is "♥" or "♦" ? Hex("#D64545") : Hex("#1B2229")) : Hex("#EEF1F4");
    }

    private void Flip(int i)
    {
        if (_busy || _over || _matched[i] || i == _first) return;
        Show(i, true);
        if (_first < 0) { _first = i; return; }

        _second = i;
        if (_face[_first] == _face[_second])
        {
            _matched[_first] = _matched[_second] = true;
            _score[_turn]++;
            Show(_first, true); Show(_second, true);
            _first = _second = -1;
            _left = TurnSeconds;                                  // tama: tuloy ang player, bagong 30 segundo
            _over = _matched.All(m => m);
            if (_over) _clock.Stop();
            Refresh();
            if (_over) EndGame(Status.Text, Info.Text, NewGame);
        }
        else
        {
            _busy = true;
            _flip.Start();
        }
    }

    private void Unflip()
    {
        Show(_first, false); Show(_second, false);
        _first = _second = -1;
        _busy = false;
        NextPlayer();
    }

    private void NextPlayer()
    {
        _turn = 1 - _turn;
        _left = TurnSeconds;
        Refresh();
        ShowTurn($"PLAYER {_turn + 1} GUESS");
    }

    /// <summary>Kada segundo: bumababa ang oras ng kasalukuyang player; pagdating ng 0, ang kabilang player na.</summary>
    private void Tick()
    {
        if (_over || _busy || !Started) return;
        _left--;
        if (_left <= 0)
        {
            if (_first >= 0) { Show(_first, false); _first = -1; }       // nakabukas na card: ibabalik
            NextPlayer();
            return;
        }
        Refresh();
    }

    private void Refresh()
    {
        if (_over)
            Status.Text = _score[0] == _score[1] ? "Draw." : (_score[0] > _score[1] ? "Player 1" : "Player 2") + " wins!";
        else
            Status.Text = $"Player {_turn + 1}'s turn";
        Info.Text = $"Pairs - Player 1: {_score[0]}   Player 2: {_score[1]}" + (_over || !Started ? "" : $"\nTime left: {_left} s");
    }
}

// ============================ 4. Minesweeper ============================

public sealed class MinesweeperView : GameBase
{
    private const int N = 9, Mines = 10;
    private const double CellPx = 38;

    private readonly Border[,] _ui = new Border[N, N];
    private readonly bool[,] _mine = new bool[N, N], _open = new bool[N, N], _flag = new bool[N, N];
    private readonly int[,] _adj = new int[N, N];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _placed, _over;
    private int _seconds;

    private static readonly string[] NumColors = { "", "#1E6FD9", "#2E7D4F", "#B83227", "#2B3947", "#7A2E1E", "#1B8A8A", "#1B2229", "#5E6A75" };

    public MinesweeperView()
    {
        var grid = new UniformGrid { Rows = N, Columns = N, Width = N * CellPx, Height = N * CellPx };
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                int rr = r, cc = c;
                var b = new Border
                {
                    Margin = new Thickness(1), CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand,
                    Child = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold, FontSize = 16, FontFamily = new FontFamily("Segoe UI Symbol") }
                };
                b.MouseLeftButtonUp += (_, _) => Reveal(rr, cc);
                b.MouseRightButtonUp += (_, _) => ToggleFlag(rr, cc);
                _ui[r, c] = b;
                grid.Children.Add(b);
            }
        _clock.Tick += (_, _) => { _seconds++; Refresh(); };
        Unloaded += (_, _) => _clock.Stop();
        Build("Minesweeper", grid, "Left-click a square to open it. Right-click to place or remove a flag.\n\nA number tells how many of the 8 squares around it hold a mine. Open every safe square to win; open a mine and you lose.\n\nYour first click is always safe.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        _clock.Stop();
        Array.Clear(_mine); Array.Clear(_open); Array.Clear(_flag); Array.Clear(_adj);
        _placed = _over = false;
        _seconds = 0;
        Paint();
        Refresh();
    }

    private static IEnumerable<(int R, int C)> Around(int r, int c)
    {
        for (int dr = -1; dr <= 1; dr++)
            for (int dc = -1; dc <= 1; dc++)
            {
                int rr = r + dr, cc = c + dc;
                if ((dr != 0 || dc != 0) && rr >= 0 && rr < N && cc >= 0 && cc < N) yield return (rr, cc);
            }
    }

    private void Place(int sr, int sc)
    {
        var rnd = new Random();
        int put = 0;
        while (put < Mines)
        {
            int r = rnd.Next(N), c = rnd.Next(N);
            if (_mine[r, c] || (Math.Abs(r - sr) <= 1 && Math.Abs(c - sc) <= 1)) continue;
            _mine[r, c] = true;
            put++;
        }
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
                _adj[r, c] = Around(r, c).Count(p => _mine[p.R, p.C]);
        _placed = true;
        _clock.Start();
    }

    private void Reveal(int r, int c)
    {
        if (_over || _flag[r, c] || _open[r, c]) return;
        if (!_placed) Place(r, c);

        if (_mine[r, c])
        {
            _over = true;
            _clock.Stop();
            _open[r, c] = true;
            Paint();
            Status.Text = "Boom! You hit a mine.";
            Refresh();
            EndGame("Game over", "You hit a mine.", NewGame);
            return;
        }

        var stack = new Stack<(int R, int C)>();
        stack.Push((r, c));
        while (stack.Count > 0)
        {
            var (cr, cc) = stack.Pop();
            if (_open[cr, cc] || _flag[cr, cc]) continue;
            _open[cr, cc] = true;
            if (_adj[cr, cc] == 0)
                foreach (var p in Around(cr, cc)) if (!_open[p.R, p.C]) stack.Push(p);
        }

        int safeLeft = 0;
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) if (!_mine[i, j] && !_open[i, j]) safeLeft++;
        if (safeLeft == 0)
        {
            _over = true;
            _clock.Stop();
            Paint();
            Status.Text = "You win!";
            Refresh();
            EndGame("You win!", $"All safe squares opened in {_seconds} s.", NewGame);
            return;
        }
        Paint();
        Refresh();
    }

    private void ToggleFlag(int r, int c)
    {
        if (_over || _open[r, c]) return;
        _flag[r, c] = !_flag[r, c];
        Paint();
        Refresh();
    }

    private void Paint()
    {
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                var b = _ui[r, c];
                var t = (TextBlock)b.Child;
                bool showMine = _over && _mine[r, c];
                if (_open[r, c] && _mine[r, c]) { b.Background = Hex("#E8B4AE"); t.Text = "✹"; t.Foreground = Hex("#B83227"); }
                else if (_open[r, c]) { b.Background = Hex("#EEF1F4"); t.Text = _adj[r, c] > 0 ? _adj[r, c].ToString() : ""; t.Foreground = Hex(NumColors[Math.Max(1, _adj[r, c])]); }
                else if (showMine && !_flag[r, c]) { b.Background = Hex("#CBD2D8"); t.Text = "✹"; t.Foreground = Hex("#1B2229"); }
                else if (_flag[r, c]) { b.Background = Hex("#5E7285"); t.Text = "⚑"; t.Foreground = Hex("#F2C230"); }
                else { b.Background = Hex("#5E7285"); t.Text = ""; }
            }
    }

    private void Refresh()
    {
        int flags = 0;
        foreach (var f in _flag) if (f) flags++;
        if (!_over) Status.Text = _placed ? "Find all the mines." : "Click any square to start.";
        Info.Text = $"Mines left: {Mines - flags}   |   Time: {_seconds} s";
    }
}

// ============================ 5. Snake ============================

public sealed class SnakeView : GameBase
{
    private const int N = 28;
    private const double Cell = 22;

    private readonly Canvas _canvas = new() { Width = N * Cell, Height = N * Cell, Background = Brushes.Transparent };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(130) };
    private readonly LinkedList<(int X, int Y)> _snake = new();
    private (int X, int Y) _food;
    private (int X, int Y) _dir = (1, 0), _next = (1, 0);
    private bool _running, _over;
    private int _score, _best;
    private readonly Random _rnd = new();

    public SnakeView()
    {
        Focusable = true;
        PreviewKeyDown += OnKey;
        _tick.Tick += (_, _) => Step();
        Unloaded += (_, _) => Pause();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Pause(); };
        Build("Snake", _canvas, "Click START, then steer with the arrow keys or W A S D.\n\nEat the red food to grow and score. The snake passes through the walls and comes out on the other side. You lose only if the head touches your own body. Space pauses and resumes.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        _tick.Stop();
        _snake.Clear();
        for (int i = 0; i < 3; i++) _snake.AddLast((N / 2 - i, N / 2));
        _dir = _next = (1, 0);
        _score = 0;
        _over = false;
        _running = false;                                     // hindi tatakbo hangga't walang START
        PlaceFood();
        Draw();
    }

    protected override void OnStart()
    {
        _running = true;
        _tick.Start();
        Focus();
        Draw();
    }

    private void Pause() { _tick.Stop(); _running = false; }

    /// <summary>Ihinto kung tumatakbo (halimbawa kapag umalis ang user sa window). Space para ituloy.</summary>
    public void PauseIfRunning()
    {
        if (!Started || _over || !_running) return;
        Pause();
        Draw();
    }

    private void PlaceFood()
    {
        var free = new List<(int X, int Y)>();
        for (int x = 0; x < N; x++) for (int y = 0; y < N; y++) if (!_snake.Contains((x, y))) free.Add((x, y));
        _food = free.Count == 0 ? (-1, -1) : free[_rnd.Next(free.Count)];
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        (int X, int Y)? d = e.Key switch
        {
            Key.Up or Key.W => (0, -1),
            Key.Down or Key.S => (0, 1),
            Key.Left or Key.A => (-1, 0),
            Key.Right or Key.D => (1, 0),
            _ => null
        };
        if (d.HasValue)
        {
            if (d.Value.X != -_dir.X || d.Value.Y != -_dir.Y) _next = d.Value;      // bawal umikot pabalik
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            if (!Started || _over) { }                       // START lang ang magsisimula ng laro
            else if (_running) { Pause(); Status.Text = "Paused. Press Space to continue."; }
            else { _running = true; _tick.Start(); Draw(); }
            e.Handled = true;
        }
    }

    private void Step()
    {
        _dir = _next;
        var head = _snake.First!.Value;
        var nh = (X: (head.X + _dir.X + N) % N, Y: (head.Y + _dir.Y + N) % N);      // tumatagos sa pader
        bool eat = nh == _food;

        // ang buntot ay aalis maliban kung kumain, kaya hindi ito banggaan; sariling katawan lang ang ikamamatay
        bool hit = _snake.Where((p, i) => eat || i < _snake.Count - 1).Contains(nh);
        if (hit)
        {
            _over = true;
            Pause();
            _best = Math.Max(_best, _score);
            Draw();
            EndGame("Game over", $"Score: {_score}   |   Best: {_best}", NewGame);
            return;
        }

        _snake.AddFirst(nh);
        if (eat) { _score++; PlaceFood(); } else _snake.RemoveLast();
        Draw();
    }

    private void Draw()
    {
        _canvas.Children.Clear();
        _canvas.Children.Add(new Rectangle { Width = N * Cell, Height = N * Cell, Fill = Hex("#1B2229"), RadiusX = 8, RadiusY = 8 });

        void cell(int x, int y, Brush fill, double pad, double radius)
        {
            var r = new Rectangle { Width = Cell - pad * 2, Height = Cell - pad * 2, Fill = fill, RadiusX = radius, RadiusY = radius, IsHitTestVisible = false };
            Canvas.SetLeft(r, x * Cell + pad);
            Canvas.SetTop(r, y * Cell + pad);
            _canvas.Children.Add(r);
        }

        if (_food.X >= 0) cell(_food.X, _food.Y, Hex("#D64545"), 4, 9);
        bool first = true;
        foreach (var (x, y) in _snake)
        {
            cell(x, y, first ? Hex("#7FE0A0") : Hex("#2E9E5F"), 1.5, 5);
            first = false;
        }

        Status.Text = _over ? "Game over!" : !Started ? "Click START to play." : _running ? "Playing" : "Paused. Press Space to continue.";
        Info.Text = $"Score: {_score}   |   Best: {_best}";
    }
}
