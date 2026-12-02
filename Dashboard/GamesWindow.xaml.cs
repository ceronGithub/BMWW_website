using System.Windows;

namespace Dashboard;

/// <summary>Dialog ng Games (Dama). Isara gamit ang Esc o ang X.</summary>
public partial class GamesWindow : Window
{
    public GamesWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }
}
