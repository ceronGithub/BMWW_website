using System.Windows;

namespace Dashboard;

/// <summary>Dialog ng Games (Dama, Tic-Tac-Toe, Connect 4, Memory Match, Minesweeper, Snake). Isara gamit ang Esc o ang X.</summary>
public partial class GamesWindow : Window
{
    public GamesWindow()
    {
        InitializeComponent();

        foreach (var (title, view) in new (string, UIElement)[]
        {
            ("Dama", new DamaView()),
            ("Tic-Tac-Toe", new TicTacToeView()),
            ("Connect 4", new Connect4View()),
            ("Memory Match", new MemoryView()),
            ("Minesweeper", new MinesweeperView()),
            ("Snake", new SnakeView()),
        })
            GameTabs.Items.Add(new System.Windows.Controls.TabItem { Header = title, Content = view });
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }
}
