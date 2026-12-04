using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Bomber Man: malaking mapa (25 x 17), 5 kalaban. Maglagay ng bomba (Space) para sirain ang brown na block at ang mga kalaban.
/// Mamamatay ka kapag nadikit ka sa kalaban o nasagi ng apoy (pati ng sarili mong bomba).
/// </summary>
public sealed class BomberManView : GameBase
{
    private const int Cols = 25, Rows = 17, Enemies = 5, FireRange = 3, MaxBombs = 2;
    private const double Cell = 28;
    private const int FuseTicks = 20, FlameTicks = 4, EnemyEvery = 4;       // 1 tick = 100 ms

    private sealed class Bomb { public int X, Y, T; }
    private sealed class Flame { public int X, Y, T; }

    private readonly Canvas _canvas = new() { Width = Cols * Cell, Height = Rows * Cell, Background = Brushes.Transparent };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Random _rnd = new();
    private readonly int[,] _g = new int[Rows, Cols];                       // 0 = bakante, 1 = pader, 2 = block na puwedeng sirain
    private readonly List<Bomb> _bombs = new();
    private readonly List<Flame> _flames = new();
    private readonly List<(int X, int Y)> _enemies = new();
    private int _px, _py, _ticks;
    private bool _over;

    public BomberManView()
    {
        Focusable = true;
        PreviewKeyDown += OnKey;
        _tick.Tick += (_, _) => Step();
        Unloaded += (_, _) => _tick.Stop();
        // umalis sa tab o nakatago ang Games: huminto; pagbalik, tuloy
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) _tick.Stop();
            else if (Started && !_over) _tick.Start();
        };
        Build("Bomber Man", _canvas,
            "Click START, then move with the arrow keys or W A S D. Press Space to drop a bomb (up to 2 at a time).\n\nA bomb explodes after 2 seconds and sends fire up, down, left and right. Fire breaks brown blocks and kills enemies, but also you. Do not stand near your own bomb.\n\nKill all 5 enemies to win. You lose if an enemy touches you or fire reaches you.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        _tick.Stop();
        _over = false;
        _ticks = 0;
        _bombs.Clear();
        _flames.Clear();
        _enemies.Clear();

        for (int r = 0; r < Rows; r++)
        for (int c = 0; c < Cols; c++)
        {
            if (r == 0 || c == 0 || r == Rows - 1 || c == Cols - 1 || (r % 2 == 0 && c % 2 == 0)) _g[r, c] = 1;
            else if (r <= 2 && c <= 2) _g[r, c] = 0;                         // malinis na simula ng player
            else _g[r, c] = _rnd.NextDouble() < 0.42 ? 2 : 0;
        }
        _px = _py = 1;

        var free = new List<(int X, int Y)>();
        for (int r = 1; r < Rows - 1; r++)
        for (int c = 1; c < Cols - 1; c++)
            if (_g[r, c] == 0 && Math.Abs(c - _px) + Math.Abs(r - _py) >= 10) free.Add((c, r));
        for (int i = 0; i < Enemies && free.Count > 0; i++)
        {
            int k = _rnd.Next(free.Count);
            _enemies.Add(free[k]);
            free.RemoveAt(k);
        }
        Refresh();
        Draw();
    }

    protected override void OnStart()
    {
        _tick.Start();
        Focus();
        Refresh();
        Draw();
    }

    // ---------- kontrol ----------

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
            e.Handled = true;
            if (Started && !_over && _tick.IsEnabled) MovePlayer(d.Value.X, d.Value.Y);
        }
        else if (e.Key == Key.Space)
        {
            e.Handled = true;
            if (Started && !_over && _tick.IsEnabled && _bombs.Count < MaxBombs && !_bombs.Any(b => b.X == _px && b.Y == _py))
            {
                _bombs.Add(new Bomb { X = _px, Y = _py, T = FuseTicks });
                Draw();
            }
        }
    }

    private bool Blocked(int x, int y) =>
        x < 0 || y < 0 || x >= Cols || y >= Rows || _g[y, x] != 0 || _bombs.Any(b => b.X == x && b.Y == y);

    private void MovePlayer(int dx, int dy)
    {
        int nx = _px + dx, ny = _py + dy;
        if (Blocked(nx, ny)) return;
        _px = nx;
        _py = ny;
        CheckDeath();
        Draw();
    }

    // ---------- takbo ng laro ----------

    private void Step()
    {
        if (_over) return;
        _ticks++;

        foreach (var f in _flames) f.T--;
        _flames.RemoveAll(f => f.T <= 0);

        foreach (var b in _bombs) b.T--;
        // may sumasabog: ang mga bombang nasagi ng apoy ay sasabog din (chain)
        while (true)
        {
            var due = _bombs.FirstOrDefault(b => b.T <= 0);
            if (due == null) break;
            Explode(due);
        }

        if (_ticks % EnemyEvery == 0) MoveEnemies();

        _enemies.RemoveAll(en => _flames.Any(f => f.X == en.X && f.Y == en.Y));
        Refresh();
        CheckDeath();
        if (_over) return;
        if (_enemies.Count == 0)
        {
            Finish(true);
            return;
        }
        Draw();
    }

    private void Explode(Bomb bomb)
    {
        _bombs.Remove(bomb);
        _flames.Add(new Flame { X = bomb.X, Y = bomb.Y, T = FlameTicks });
        foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
        {
            for (int i = 1; i <= FireRange; i++)
            {
                int x = bomb.X + dx * i, y = bomb.Y + dy * i;
                if (x < 0 || y < 0 || x >= Cols || y >= Rows || _g[y, x] == 1) break;
                _flames.Add(new Flame { X = x, Y = y, T = FlameTicks });
                if (_g[y, x] == 2) { _g[y, x] = 0; break; }                 // nasira ang block, hanggang dito lang ang apoy
                foreach (var other in _bombs.Where(o => o.X == x && o.Y == y)) other.T = 0;
            }
        }
    }

    private void MoveEnemies()
    {
        var dirs = new[] { (0, -1), (0, 1), (-1, 0), (1, 0) };
        for (int i = 0; i < _enemies.Count; i++)
        {
            var (x, y) = _enemies[i];
            var options = dirs.Where(d => !Blocked(x + d.Item1, y + d.Item2) && !_enemies.Any(o => o.X == x + d.Item1 && o.Y == y + d.Item2)).ToList();
            if (options.Count == 0) continue;
            var pick = options[_rnd.Next(options.Count)];
            _enemies[i] = (x + pick.Item1, y + pick.Item2);
        }
    }

    private void CheckDeath()
    {
        if (_over) return;
        bool hit = _flames.Any(f => f.X == _px && f.Y == _py) || _enemies.Any(en => en.X == _px && en.Y == _py);
        if (hit)
        {
            Draw();
            Finish(false);
        }
    }

    private void Finish(bool win)
    {
        _over = true;
        _tick.Stop();
        Draw();
        Status.Text = win ? "You win!" : "Game over";
        EndGame(win ? "You win!" : "Game over", win ? "All enemies are gone." : "You were caught by an enemy or by fire.", NewGame);
    }

    private void Refresh()
    {
        if (!_over) Status.Text = Started ? "Clear all enemies" : "Ready";
        Info.Text = $"Enemies left: {_enemies.Count}   Bombs: {MaxBombs - _bombs.Count} / {MaxBombs}";
    }

    // ---------- pinta ----------

    private void Draw()
    {
        _canvas.Children.Clear();
        _canvas.Children.Add(new Rectangle { Width = Cols * Cell, Height = Rows * Cell, Fill = Hex("#1B2229"), RadiusX = 8, RadiusY = 8, IsHitTestVisible = false });

        void shape(Shape s, int x, int y, double pad)
        {
            s.Width = Cell - pad * 2;
            s.Height = Cell - pad * 2;
            s.IsHitTestVisible = false;
            Canvas.SetLeft(s, x * Cell + pad);
            Canvas.SetTop(s, y * Cell + pad);
            _canvas.Children.Add(s);
        }

        for (int r = 0; r < Rows; r++)
        for (int c = 0; c < Cols; c++)
        {
            if (_g[r, c] == 1) shape(new Rectangle { Fill = Hex("#4A5764") }, c, r, 0);
            else if (_g[r, c] == 2) shape(new Rectangle { Fill = Hex("#9A7446"), RadiusX = 3, RadiusY = 3 }, c, r, 1.5);
        }

        foreach (var f in _flames) shape(new Rectangle { Fill = Hex("#F5A524"), RadiusX = 4, RadiusY = 4 }, f.X, f.Y, 2);
        foreach (var b in _bombs) shape(new Ellipse { Fill = Hex("#0E1114"), Stroke = Hex("#D64545"), StrokeThickness = 2 }, b.X, b.Y, 4);
        foreach (var (x, y) in _enemies) shape(new Ellipse { Fill = Hex("#D64545") }, x, y, 4);
        if (!_over || !_flames.Any(f => f.X == _px && f.Y == _py))
            shape(new Rectangle { Fill = Hex("#7FE0A0"), RadiusX = 6, RadiusY = 6 }, _px, _py, 4);
    }
}
