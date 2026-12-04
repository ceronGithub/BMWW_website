using System.Windows;

namespace Dashboard;

/// <summary>Window ng Games (Dama, Tic-Tac-Toe, Connect 4, Memory Match, Minesweeper, Snake, Chess, Bomber Man). Esc o X = isara; Ctrl + I = itago (dalawang beses na Ctrl sa Dashboard = ibalik).</summary>
public partial class GamesWindow : Window
{
    public GamesWindow()
    {
        InitializeComponent();

        var snake = new SnakeView();
        foreach (var (title, view) in new (string, UIElement)[]
        {
            ("Dama", new DamaView()),
            ("Tic-Tac-Toe", new TicTacToeView()),
            ("Connect 4", new Connect4View()),
            ("Memory Match", new MemoryView()),
            ("Minesweeper", new MinesweeperView()),
            ("Snake", snake),
            ("Chess", new ChessView()),
            ("Bomber Man", new BomberManView()),
        })
            GameTabs.Items.Add(new System.Windows.Controls.TabItem { Header = title, Content = view });
        Deactivated += (_, _) => snake.PauseIfRunning();       // umalis ang user: ihinto ang Snake
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };

        // Ctrl + I: itago agad ang Games (boss key). Hindi isinasara: babalik ito sa dalawang beses na Ctrl sa Dashboard.
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.I && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                e.Handled = true;
                Hide();
                Owner?.Activate();
            }
        };
    }
}
