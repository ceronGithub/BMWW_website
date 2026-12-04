using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Dashboard;

/// <summary>
/// Chess para sa dalawang player (White sa ibaba, Black sa itaas). May check, checkmate at stalemate.
/// Wala pang castling at en passant; ang pawn na umabot sa dulo ay nagiging queen.
/// </summary>
public sealed class ChessView : GameBase
{
    private const double Cell = 60;

    private static readonly (int R, int C)[] KnightMoves = { (-2, -1), (-2, 1), (-1, -2), (-1, 2), (1, -2), (1, 2), (2, -1), (2, 1) };
    private static readonly (int R, int C)[] KingMoves = { (-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1) };
    private static readonly (int R, int C)[] RookDirs = { (-1, 0), (1, 0), (0, -1), (0, 1) };
    private static readonly (int R, int C)[] BishopDirs = { (-1, -1), (-1, 1), (1, -1), (1, 1) };

    private readonly Canvas _canvas = new() { Width = 8 * Cell, Height = 8 * Cell, Background = Brushes.Transparent };
    private char[] _b = new char[64];             // malaking letra = White, maliit = Black, '\0' = walang piece
    private bool _white = true, _over;
    private int _sel = -1, _lastFrom = -1, _lastTo = -1;
    private List<int> _targets = new();

    public ChessView()
    {
        _canvas.MouseLeftButtonDown += Click;
        Build("Chess", _canvas,
            "White is at the bottom and moves first. Click a piece, then click a highlighted square to move it.\n\nCapture the other side by checkmate: the king is attacked and there is no legal move to save it. If the player to move is not in check but has no legal move, it is a draw (stalemate).\n\nA pawn that reaches the last row becomes a queen. Castling and en passant are not included.", NewGame);
        NewGame();
    }

    private void NewGame()
    {
        const string back = "rnbqkbnr";
        _b = new char[64];
        for (int c = 0; c < 8; c++)
        {
            _b[c] = back[c];
            _b[8 + c] = 'p';
            _b[48 + c] = 'P';
            _b[56 + c] = char.ToUpperInvariant(back[c]);
        }
        _white = true;
        _over = false;
        _sel = _lastFrom = _lastTo = -1;
        _targets = new List<int>();
        Refresh();
        Draw();
    }

    protected override void OnStart() => ShowTurn("WHITE MOVE");

    // ---------- galaw ----------

    private void Click(object sender, MouseButtonEventArgs e)
    {
        if (_over) return;
        var p = e.GetPosition(_canvas);
        int c = (int)(p.X / Cell), r = (int)(p.Y / Cell);
        if (c < 0 || c > 7 || r < 0 || r > 7) return;
        int sq = r * 8 + c;

        if (_sel >= 0 && _targets.Contains(sq))
        {
            Move(_sel, sq);
            return;
        }

        var piece = _b[sq];
        if (piece != '\0' && IsWhite(piece) == _white)
        {
            _sel = sq;
            _targets = Legal(_b, _white).Where(m => m.From == sq).Select(m => m.To).ToList();
        }
        else
        {
            _sel = -1;
            _targets = new List<int>();
        }
        Draw();
    }

    private void Move(int from, int to)
    {
        Apply(_b, from, to);
        _lastFrom = from;
        _lastTo = to;
        var mover = _white;
        _white = !_white;
        _sel = -1;
        _targets = new List<int>();

        bool check = InCheck(_b, _white);
        bool hasMove = Legal(_b, _white).Count > 0;
        if (!hasMove)
        {
            _over = true;
            Status.Text = check ? $"Checkmate! {(mover ? "White" : "Black")} wins." : "Stalemate. It is a draw.";
            Info.Text = "";
            Draw();
            EndGame(check ? "Checkmate!" : "Stalemate", check ? $"{(mover ? "White" : "Black")} wins." : "The player to move has no legal move: draw.", NewGame);
            return;
        }

        Refresh();
        Draw();
        ShowTurn(_white ? "WHITE MOVE" : "BLACK MOVE");
    }

    private void Refresh()
    {
        if (_over) return;
        Status.Text = (_white ? "White" : "Black") + "'s turn" + (InCheck(_b, _white) ? " - CHECK!" : "");
        Info.Text = "White is at the bottom. No castling or en passant.";
    }

    // ---------- batas ng chess ----------

    private static bool IsWhite(char piece) => char.IsUpper(piece);

    private static void Apply(char[] b, int from, int to)
    {
        var piece = b[from];
        b[to] = piece;
        b[from] = '\0';
        if (piece == 'P' && to / 8 == 0) b[to] = 'Q';        // promotion: queen
        if (piece == 'p' && to / 8 == 7) b[to] = 'q';
    }

    private static bool Inside(int r, int c) => r >= 0 && r < 8 && c >= 0 && c < 8;

    /// <summary>Lahat ng galaw ng isang panig (hindi pa sinusuri kung naiiwang may check ang king).</summary>
    private static List<(int From, int To)> Pseudo(char[] b, bool white)
    {
        var list = new List<(int From, int To)>();
        for (int s = 0; s < 64; s++)
        {
            var p = b[s];
            if (p == '\0' || IsWhite(p) != white) continue;
            int r = s / 8, c = s % 8;
            switch (char.ToLowerInvariant(p))
            {
                case 'p':
                {
                    int dir = white ? -1 : 1, start = white ? 6 : 1, r1 = r + dir;
                    if (!Inside(r1, c)) break;
                    if (b[r1 * 8 + c] == '\0')
                    {
                        list.Add((s, r1 * 8 + c));
                        int r2 = r + 2 * dir;
                        if (r == start && b[r2 * 8 + c] == '\0') list.Add((s, r2 * 8 + c));
                    }
                    foreach (var dc in new[] { -1, 1 })
                    {
                        int cc = c + dc;
                        if (!Inside(r1, cc)) continue;
                        var t = b[r1 * 8 + cc];
                        if (t != '\0' && IsWhite(t) != white) list.Add((s, r1 * 8 + cc));
                    }
                    break;
                }
                case 'n':
                    foreach (var (dr, dc) in KnightMoves) Step(b, white, list, s, r + dr, c + dc);
                    break;
                case 'k':
                    foreach (var (dr, dc) in KingMoves) Step(b, white, list, s, r + dr, c + dc);
                    break;
                case 'r':
                    foreach (var d in RookDirs) Slide(b, white, list, s, r, c, d);
                    break;
                case 'b':
                    foreach (var d in BishopDirs) Slide(b, white, list, s, r, c, d);
                    break;
                case 'q':
                    foreach (var d in RookDirs) Slide(b, white, list, s, r, c, d);
                    foreach (var d in BishopDirs) Slide(b, white, list, s, r, c, d);
                    break;
            }
        }
        return list;
    }

    private static void Step(char[] b, bool white, List<(int From, int To)> list, int s, int r, int c)
    {
        if (!Inside(r, c)) return;
        var t = b[r * 8 + c];
        if (t == '\0' || IsWhite(t) != white) list.Add((s, r * 8 + c));
    }

    private static void Slide(char[] b, bool white, List<(int From, int To)> list, int s, int r, int c, (int R, int C) d)
    {
        int rr = r + d.R, cc = c + d.C;
        while (Inside(rr, cc))
        {
            var t = b[rr * 8 + cc];
            if (t == '\0') list.Add((s, rr * 8 + cc));
            else
            {
                if (IsWhite(t) != white) list.Add((s, rr * 8 + cc));
                break;
            }
            rr += d.R;
            cc += d.C;
        }
    }

    /// <summary>Inaatake ba ng panig na byWhite ang square na ito?</summary>
    private static bool Attacked(char[] b, int sq, bool byWhite)
    {
        int r = sq / 8, c = sq % 8;

        int pr = byWhite ? r + 1 : r - 1;
        char pawn = byWhite ? 'P' : 'p';
        foreach (var dc in new[] { -1, 1 })
            if (Inside(pr, c + dc) && b[pr * 8 + c + dc] == pawn) return true;

        char knight = byWhite ? 'N' : 'n', king = byWhite ? 'K' : 'k';
        foreach (var (dr, dc) in KnightMoves)
            if (Inside(r + dr, c + dc) && b[(r + dr) * 8 + c + dc] == knight) return true;
        foreach (var (dr, dc) in KingMoves)
            if (Inside(r + dr, c + dc) && b[(r + dr) * 8 + c + dc] == king) return true;

        char rook = byWhite ? 'R' : 'r', bishop = byWhite ? 'B' : 'b', queen = byWhite ? 'Q' : 'q';
        foreach (var d in RookDirs)
            if (Ray(b, r, c, d, rook, queen)) return true;
        foreach (var d in BishopDirs)
            if (Ray(b, r, c, d, bishop, queen)) return true;
        return false;
    }

    private static bool Ray(char[] b, int r, int c, (int R, int C) d, char a, char q)
    {
        int rr = r + d.R, cc = c + d.C;
        while (Inside(rr, cc))
        {
            var t = b[rr * 8 + cc];
            if (t != '\0') return t == a || t == q;
            rr += d.R;
            cc += d.C;
        }
        return false;
    }

    private static int KingSquare(char[] b, bool white)
    {
        char k = white ? 'K' : 'k';
        for (int i = 0; i < 64; i++) if (b[i] == k) return i;
        return -1;
    }

    private static bool InCheck(char[] b, bool white)
    {
        int k = KingSquare(b, white);
        return k >= 0 && Attacked(b, k, !white);
    }

    /// <summary>Mga galaw na hindi iniiwang naka-check ang sariling king.</summary>
    private static List<(int From, int To)> Legal(char[] b, bool white)
    {
        var result = new List<(int From, int To)>();
        foreach (var m in Pseudo(b, white))
        {
            var copy = (char[])b.Clone();
            Apply(copy, m.From, m.To);
            if (!InCheck(copy, white)) result.Add(m);
        }
        return result;
    }

    // ---------- pinta ----------

    private static string Glyph(char piece) => char.ToLowerInvariant(piece) switch
    {
        'k' => "♚︎", 'q' => "♛︎", 'r' => "♜︎",
        'b' => "♝︎", 'n' => "♞︎", _ => "♟︎"
    };

    private void Draw()
    {
        _canvas.Children.Clear();
        int kingInCheck = !_over && InCheck(_b, _white) ? KingSquare(_b, _white) : -1;

        for (int r = 0; r < 8; r++)
        for (int c = 0; c < 8; c++)
        {
            int sq = r * 8 + c;
            string color = (r + c) % 2 == 0 ? "#EBD9B0" : "#B58863";
            if (sq == _lastFrom || sq == _lastTo) color = (r + c) % 2 == 0 ? "#F3E58F" : "#D9C45F";
            if (sq == _sel) color = "#8FC7F0";
            if (sq == kingInCheck) color = "#E8837B";

            var rect = new Rectangle { Width = Cell, Height = Cell, Fill = Hex(color), IsHitTestVisible = false };
            Canvas.SetLeft(rect, c * Cell);
            Canvas.SetTop(rect, r * Cell);
            _canvas.Children.Add(rect);

            var piece = _b[sq];
            if (piece != '\0')
            {
                bool w = IsWhite(piece);
                var tb = new TextBlock
                {
                    Text = Glyph(piece), FontSize = 40, FontFamily = new FontFamily("Segoe UI Symbol"),
                    Foreground = w ? Brushes.White : Hex("#14181D"),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
                if (w) tb.Effect = new DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 3, Opacity = 1 };
                var host = new Border { Width = Cell, Height = Cell, Child = tb, IsHitTestVisible = false };
                Canvas.SetLeft(host, c * Cell);
                Canvas.SetTop(host, r * Cell);
                _canvas.Children.Add(host);
            }

            if (_targets.Contains(sq))
            {
                bool capture = piece != '\0';
                double size = capture ? Cell - 8 : 18;
                var mark = new Ellipse
                {
                    Width = size, Height = size, IsHitTestVisible = false,
                    Fill = capture ? Brushes.Transparent : Hex("#3E8E5A"),
                    Stroke = capture ? Hex("#C0392B") : null, StrokeThickness = capture ? 4 : 0,
                    Opacity = 0.85
                };
                Canvas.SetLeft(mark, c * Cell + (Cell - size) / 2);
                Canvas.SetTop(mark, r * Cell + (Cell - size) / 2);
                _canvas.Children.Add(mark);
            }
        }
    }
}
