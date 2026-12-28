using System.Windows.Input;
using System.Windows.Threading;

namespace Dashboard;

// Inuulit ang tunog kada 5 segundo hanggang may click / pindot sa Dashboard (o hanggang 1 minuto).
public sealed class RepeatSound
{
    private const int EverySeconds = 5, MaxPlays = 12;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(EverySeconds) };
    private Action? _play;
    private int _count;

    public RepeatSound()
    {
        _timer.Tick += (_, _) =>
        {
            _play?.Invoke();
            if (++_count >= MaxPlays) Stop();
        };
        InputManager.Current.PreProcessInput += (_, e) =>
        {
            var input = e.StagingItem.Input;
            if (_timer.IsEnabled && (input is MouseButtonEventArgs { ButtonState: MouseButtonState.Pressed } || input is KeyEventArgs { IsDown: true })) Stop();
        };
    }

    public void Start(Action play)
    {
        _play = play;
        _count = 1;
        play();
        _timer.Stop();
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _play = null;
    }
}
