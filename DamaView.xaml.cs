using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Dashboard;

/// <summary>
/// Dama (Filipino checkers), 2 players. Mga rule: 8x8, madilim na square lang, 12 piyesa bawat isa.
/// Hindi sapilitan ang kain (pasulong at paatras para sa ordinaryong piyesa), pero kapag nagsimula ka nang kumain, dapat tapusin ang sunod-sunod na kain.
/// Ang piyesang nagtapos ang galaw sa huling row ay nagiging Dama: kahit gaano kalayo ang galaw at kain nito (diagonal).
/// Walang "pinakamaraming kain" na kailangan, at walang score na sine-save.
/// </summary>
public partial class DamaView : UserControl
{
    private const int N = 8;
    private const double Cell = 64;

    private sealed class Piece { public int Owner; public bool King; }

    private sealed class Seq
    {
        public int FromR, FromC;
        public List<(int R, int C)> Path = new();      // mga square na dadaanan (landing)
        public List<(int R, int C)> Caps = new();      // mga piyesang makakain (kapareho ang index ng Path)
    }

    private static readonly (int Dr, int Dc)[] Dirs = { (-1, -1), (-1, 1), (1, -1), (1, 1) };

    private readonly Piece?[,] _b = new Piece?[N, N];
    private int _turn = 1;                              // 1 = White (nasa baba, pataas), 2 = Black (nasa taas, pababa)
    private List<Seq> _legal = new();
    private int _selR = -1, _selC = -1;
    private readonly List<(int R, int C)> _path = new();
    private bool _over;
    private string _overText = "";
    private string _msg = "";

    private static readonly Brush LightSq = Hex("#EEF1F4");
    private static readonly Brush DarkSq = Hex("#5E7285");
    private static readonly Brush WhitePiece = Hex("#FFFFFF");
    private static readonly Brush WhiteEdge = Hex("#B8C2CC");
    private static readonly Brush BlackPiece = Hex("#1B2229");
    private static readonly Brush BlackEdge = Hex("#0B0F13");
    private static readonly Brush Accent = Hex("#1E6FD9");
    private static readonly Brush Ok = Hex("#2E7D4F");
    private static readonly Brush Gold = Hex("#E0A526");

    private static Brush Hex(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    public DamaView()
    {
        InitializeComponent();
        BoardCanvas.MouseLeftButtonDown += Board_Click;
        Gate.StartClicked += BeginPlay;
        BoardCanvas.IsHitTestVisible = false;               // naka-lock hanggang i-click ang START
        NewGame();
    }

    private bool _started;

    private void BeginPlay()
    {
        Gate.Visibility = Visibility.Collapsed;
        BoardCanvas.IsHitTestVisible = true;
        _started = true;
        NewGameBtn.Content = "NEW GAME";
    }

    /// <summary>Ibalik sa START (pagkatapos ng game over): kailangan ulit i-click ang START.</summary>
    private void LockToStart()
    {
        _started = false;
        Gate.Lock();
        BoardCanvas.IsHitTestVisible = false;
        NewGameBtn.Content = "START";
    }

    // Deliberate na click din ito: START kapag naka-lock, NEW GAME kapag naglalaro na.
    private void NewGame_Click(object sender, RoutedEventArgs e)
    {
        NewGame();
        if (!_started) BeginPlay();
    }

    private void NewGame()
    {
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                _b[r, c] = null;
                if ((r + c) % 2 != 1) continue;
                if (r <= 2) _b[r, c] = new Piece { Owner = 2 };
                else if (r >= 5) _b[r, c] = new Piece { Owner = 1 };
            }
        _turn = 1;
        _over = false;
        _overText = "";
        _msg = "";
        ClearSelection();
        ComputeLegal();
        Draw();
    }

    private static bool In(int r, int c) => r >= 0 && r < N && c >= 0 && c < N;

    private static string Name(int owner) => owner == 1 ? "Player 1 (White)" : "Player 2 (Black)";

    // ---------- mga legal na galaw ----------

    private void ComputeLegal()
    {
        var caps = new List<Seq>();
        var moves = new List<Seq>();
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                var p = _b[r, c];
                if (p == null || p.Owner != _turn) continue;
                GenCaptures(r, c, p, caps);
                GenMoves(r, c, p, moves);
            }
        _legal = caps.Concat(moves).ToList();       // hindi sapilitan ang kain: puwedeng kumain o gumalaw lang
    }

    private bool CanCapture => _legal.Any(s => s.Caps.Count > 0);

    private void GenMoves(int r0, int c0, Piece p, List<Seq> list)
    {
        if (!p.King)
        {
            int dr = p.Owner == 1 ? -1 : 1;
            foreach (int dc in new[] { -1, 1 })
            {
                int r = r0 + dr, c = c0 + dc;
                if (In(r, c) && _b[r, c] == null)
                    list.Add(new Seq { FromR = r0, FromC = c0, Path = { (r, c) } });
            }
            return;
        }
        foreach (var (dr, dc) in Dirs)
        {
            int r = r0 + dr, c = c0 + dc;
            while (In(r, c) && _b[r, c] == null)
            {
                list.Add(new Seq { FromR = r0, FromC = c0, Path = { (r, c) } });
                r += dr; c += dc;
            }
        }
    }

    private void GenCaptures(int r0, int c0, Piece p, List<Seq> list)
    {
        _b[r0, c0] = null;                              // wala na ang piyesa sa pinanggalingan habang kinukuwenta
        try { Jump(p, r0, c0, r0, c0, new bool[N, N], new List<(int, int)>(), new List<(int, int)>(), list); }
        finally { _b[r0, c0] = p; }
    }

    private void Jump(Piece p, int fr, int fc, int r, int c, bool[,] taken,
                      List<(int R, int C)> path, List<(int R, int C)> caps, List<Seq> list)
    {
        bool any = false;
        foreach (var (dr, dc) in Dirs)
        {
            if (!p.King)
            {
                int mr = r + dr, mc = c + dc, lr = r + 2 * dr, lc = c + 2 * dc;
                if (!In(lr, lc)) continue;
                var mid = _b[mr, mc];
                if (mid == null || mid.Owner == p.Owner || taken[mr, mc] || _b[lr, lc] != null) continue;
                any = true;
                Step(p, fr, fc, mr, mc, lr, lc, taken, path, caps, list);
            }
            else
            {
                int mr = r + dr, mc = c + dc;
                while (In(mr, mc) && _b[mr, mc] == null) { mr += dr; mc += dc; }
                if (!In(mr, mc)) continue;
                var mid = _b[mr, mc]!;
                if (mid.Owner == p.Owner || taken[mr, mc]) continue;
                int lr = mr + dr, lc = mc + dc;
                while (In(lr, lc) && _b[lr, lc] == null)
                {
                    any = true;
                    Step(p, fr, fc, mr, mc, lr, lc, taken, path, caps, list);
                    lr += dr; lc += dc;
                }
            }
        }
        if (!any && path.Count > 0)
            list.Add(new Seq { FromR = fr, FromC = fc, Path = new List<(int R, int C)>(path), Caps = new List<(int R, int C)>(caps) });
    }

    private void Step(Piece p, int fr, int fc, int mr, int mc, int lr, int lc, bool[,] taken,
                      List<(int R, int C)> path, List<(int R, int C)> caps, List<Seq> list)
    {
        taken[mr, mc] = true;
        path.Add((lr, lc));
        caps.Add((mr, mc));
        Jump(p, fr, fc, lr, lc, taken, path, caps, list);
        caps.RemoveAt(caps.Count - 1);
        path.RemoveAt(path.Count - 1);
        taken[mr, mc] = false;
    }

    private void Apply(Seq s)
    {
        var p = _b[s.FromR, s.FromC]!;
        _b[s.FromR, s.FromC] = null;
        foreach (var (r, c) in s.Caps) _b[r, c] = null;
        var end = s.Path[^1];
        _b[end.R, end.C] = p;
        if (!p.King && end.R == (p.Owner == 1 ? 0 : N - 1)) p.King = true;     // nagiging Dama

        int mover = _turn;
        _turn = _turn == 1 ? 2 : 1;
        _msg = "";
        ClearSelection();
        ComputeLegal();
        if (_legal.Count == 0)
        {
            _over = true;
            _overText = $"{Name(mover)} wins!";
        }
        Draw();
        if (_over) GameOver.Announce(this, _overText, "The other player has no piece or no move left.", () => { NewGame(); LockToStart(); });
    }

    // ---------- click ----------

    private void ClearSelection()
    {
        _selR = _selC = -1;
        _path.Clear();
    }

    private IEnumerable<Seq> Candidates() =>
        _legal.Where(s => s.FromR == _selR && s.FromC == _selC && s.Path.Count >= _path.Count &&
                          Enumerable.Range(0, _path.Count).All(i => s.Path[i] == _path[i]));

    private void Board_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_started || _over) return;
        var pos = e.GetPosition(BoardCanvas);
        int c = (int)(pos.X / Cell), r = (int)(pos.Y / Cell);
        if (!In(r, c)) return;

        if (_selR >= 0)
        {
            var next = Candidates().Where(s => s.Path.Count > _path.Count).Select(s => s.Path[_path.Count]).Distinct().ToList();
            if (next.Contains((r, c)))
            {
                _path.Add((r, c));
                var done = Candidates().FirstOrDefault(s => s.Path.Count == _path.Count);
                if (done != null) Apply(done);
                else Draw();
                return;
            }
            if (r == _selR && c == _selC)               // pindutin ulit ang piyesa = kanselahin
            {
                ClearSelection();
                _msg = "";
                Draw();
                return;
            }
            if (_path.Count > 0) return;                // nasa gitna ng sunod-sunod na kain: dapat tapusin
        }

        var p = _b[r, c];
        if (p != null && p.Owner == _turn)
        {
            if (_legal.Any(s => s.FromR == r && s.FromC == c))
            {
                _selR = r; _selC = c;
                _path.Clear();
                _msg = "";
            }
            else
            {
                _msg = "This piece cannot move.";
            }
            Draw();
        }
    }

    // ---------- drawing ----------

    private void Draw()
    {
        BoardCanvas.Children.Clear();

        // mga square
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
                Place(new Rectangle { Width = Cell, Height = Cell, Fill = (r + c) % 2 == 1 ? DarkSq : LightSq }, r, c);

        var cands = _selR >= 0 ? Candidates().ToList() : new List<Seq>();
        var capturedSoFar = new HashSet<(int, int)>();
        if (_path.Count > 0 && cands.Count > 0)
            for (int i = 0; i < _path.Count; i++) capturedSoFar.Add(cands[0].Caps[i]);

        // landing squares ng nakaraang bahagi ng kain
        foreach (var (pr, pc) in _path)
            Place(new Rectangle { Width = Cell - 8, Height = Cell - 8, Stroke = Accent, StrokeThickness = 3, RadiusX = 6, RadiusY = 6 }, pr, pc, 4);

        // mga piyesa
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                var p = _b[r, c];
                if (p == null) continue;
                int dr = r, dc = c;
                if (r == _selR && c == _selC && _path.Count > 0) { dr = _path[^1].R; dc = _path[^1].C; }   // sumusunod ang piyesa sa landing
                bool movable = _selR < 0 && !_over && p.Owner == _turn && _legal.Any(s => s.FromR == r && s.FromC == c);
                DrawPiece(p, dr, dc, capturedSoFar.Contains((r, c)) ? 0.3 : 1.0, r == _selR && c == _selC, movable && _legal.Any(s => s.FromR == r && s.FromC == c && s.Caps.Count > 0));
            }

        // mga puwedeng pagpunuan
        if (_selR >= 0)
        {
            foreach (var (nr, nc) in cands.Where(s => s.Path.Count > _path.Count).Select(s => s.Path[_path.Count]).Distinct())
                Place(new Ellipse { Width = 22, Height = 22, Fill = Ok, Opacity = 0.9 }, nr, nc, 21);
        }

        UpdatePanel();
    }

    private void DrawPiece(Piece p, int r, int c, double opacity, bool selected, bool ringed)
    {
        double d = Cell * 0.76, off = (Cell - d) / 2;
        var body = new Ellipse
        {
            Width = d, Height = d, Opacity = opacity,
            Fill = p.Owner == 1 ? WhitePiece : BlackPiece,
            Stroke = selected ? Accent : ringed ? Accent : p.Owner == 1 ? WhiteEdge : BlackEdge,
            StrokeThickness = selected ? 4 : ringed ? 3 : 2
        };
        Place(body, r, c, off);

        var inner = new Ellipse
        {
            Width = d * 0.62, Height = d * 0.62, Opacity = opacity * 0.9, Fill = Brushes.Transparent,
            Stroke = p.King ? Gold : (p.Owner == 1 ? WhiteEdge : Hex("#3A4651")), StrokeThickness = p.King ? 2.5 : 1.5
        };
        Place(inner, r, c, (Cell - d * 0.62) / 2);

        if (p.King)
        {
            var crown = new TextBlock
            {
                Text = "♛", FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 26, Foreground = Gold,
                Width = Cell, Height = Cell, TextAlignment = TextAlignment.Center, Opacity = opacity,
                Padding = new Thickness(0, 12, 0, 0), IsHitTestVisible = false
            };
            Place(crown, r, c, 0);
        }
    }

    private void Place(UIElement el, int r, int c, double offset = 0)
    {
        if (offset == 0 && el is FrameworkElement fe && fe.Width < Cell) offset = (Cell - fe.Width) / 2;
        Canvas.SetLeft(el, c * Cell + offset);
        Canvas.SetTop(el, r * Cell + offset);
        BoardCanvas.Children.Add(el);
    }

    private void UpdatePanel()
    {
        int white = 0, black = 0;
        foreach (var p in _b)
        {
            if (p == null) continue;
            if (p.Owner == 1) white++; else black++;
        }
        CountsText.Text = $"White: {white} pieces   |   Black: {black} pieces";

        if (_over)
        {
            TurnDot.Fill = _turn == 1 ? BlackPiece : WhitePiece;      // ang nanalo ang huling gumalaw
            TurnText.Text = _overText;
            HintText.Text = "Press NEW GAME to play again.";
            HintText.Foreground = Ok;
            return;
        }

        TurnDot.Fill = _turn == 1 ? WhitePiece : BlackPiece;
        TurnText.Text = Name(_turn) + "'s turn";
        HintText.Foreground = (Brush)FindResource("WarnBrush");
        if (_msg.Length > 0) HintText.Text = _msg;
        else if (_path.Count > 0) HintText.Text = "Keep capturing: click the next green dot.";
        else if (CanCapture) HintText.Text = "A piece with a ring can capture (optional).";
        else HintText.Text = "";
    }
}
