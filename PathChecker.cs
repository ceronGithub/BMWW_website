using System.ComponentModel;
using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Media;

namespace Slider_lapping;

/// <summary>Resulta ng pag-check ng isang folder path.</summary>
public enum PathState
{
    /// <summary>Wala pang nilagay na path.</summary>
    NotSet,
    /// <summary>Tinitingnan pa (network path ay puwedeng matagalan).</summary>
    Checking,
    /// <summary>Existing ang folder at nababasa.</summary>
    Found,
    /// <summary>Konektado ang server/drive pero walang ganitong folder.</summary>
    NotFound,
    /// <summary>Hindi maabot ang server o drive (offline, maling server name, naka-disconnect na mapped drive).</summary>
    CannotConnect,
    /// <summary>Existing ang folder pero walang pahintulot ang user na buksan ito (access denied).</summary>
    Protected
}

/// <summary>
/// Checker ng mga path sa Settings. Basa lang: walang ginagawa o binabago sa disk.
/// Tumatakbo sa background (Task.Run) para hindi mag-freeze ang window kapag mabagal ang network.
/// </summary>
public static class PathChecker
{
    private const int NetworkTimeoutMs = 2500;
    private const int SmbPort = 445;

    public static async Task<PathState> CheckAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return PathState.NotSet;
        var p = path.Trim();

        // may timeout para hindi maghintay nang matagal kung "nakabitin" ang network drive
        var work = Task.Run(() => Check(p));
        var done = await Task.WhenAny(work, Task.Delay(NetworkTimeoutMs * 2));
        return done == work ? await work : PathState.CannotConnect;
    }

    private static PathState Check(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                // existing; subukang buksan para malaman kung protected
                using var e = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
                e.MoveNext();
                return PathState.Found;
            }

            // hindi existing: wala lang ba talaga, o hindi maabot ang server/drive?
            if (!IsReachable(path)) return PathState.CannotConnect;
            return IsParentProtected(path) ? PathState.Protected : PathState.NotFound;
        }
        catch (UnauthorizedAccessException)
        {
            return PathState.Protected;
        }
        catch (DirectoryNotFoundException)
        {
            return IsReachable(path) ? PathState.NotFound : PathState.CannotConnect;
        }
        catch (PathTooLongException)
        {
            return PathState.NotFound;
        }
        catch (ArgumentException)
        {
            return PathState.NotFound;   // may bawal na character sa path
        }
        catch (NotSupportedException)
        {
            return PathState.NotFound;
        }
        catch (IOException)
        {
            // hal. "The network path was not found", "The network name is no longer available"
            return PathState.CannotConnect;
        }
        catch
        {
            return PathState.CannotConnect;
        }
    }

    /// <summary>Hindi nakikita ang folder dahil ipinagbabawal ang pagbukas ng folder na nasa itaas nito (access denied)?</summary>
    private static bool IsParentProtected(string path)
    {
        try
        {
            var parent = Path.GetDirectoryName(path.TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return false;
            using var e = Directory.EnumerateFileSystemEntries(parent).GetEnumerator();
            e.MoveNext();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Maabot ba ang server (UNC) o ang drive (letra) ng path? Hindi chine-check kung existing ang folder mismo.</summary>
    private static bool IsReachable(string path)
    {
        try
        {
            // \\server\share\...  -> subukang kumonekta sa server
            if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            {
                var host = path.TrimStart('\\', '/').Split('\\', '/')[0];
                if (host.Length == 0) return false;
                if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
                return CanConnect(host);
            }

            // C:\...  -> existing ba ang drive mismo at handa ba ito
            var root = Path.GetPathRoot(path);
            if (!string.IsNullOrEmpty(root))
            {
                if (!Directory.Exists(root)) return false;   // naka-disconnect na mapped drive o walang ganitong drive
                var drive = new DriveInfo(root);
                return drive.IsReady;
            }

            return true;    // relative path: ang drive ng app, na obviously maabot
        }
        catch
        {
            return false;
        }
    }

    private static bool CanConnect(string host)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(host, SmbPort);
            return connect.Wait(NetworkTimeoutMs) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    public static string Text(PathState s) => s switch
    {
        PathState.Found => "Found",
        PathState.NotFound => "Not found",
        PathState.CannotConnect => "Cannot connect",
        PathState.Protected => "Protected",
        PathState.Checking => "Checking...",
        _ => "Not set"
    };

    /// <summary>Key ng brush sa Theme.xaml para sa state.</summary>
    public static string BrushKey(PathState s) => s switch
    {
        PathState.Found => "OkBrush",
        PathState.NotFound => "BadBrush",
        PathState.CannotConnect => "BadBrush",
        PathState.Protected => "WarnBrush",
        _ => "MutedBrush"
    };

    public static bool IsProblem(PathState s) =>
        s is PathState.NotFound or PathState.CannotConnect or PathState.Protected;
}

/// <summary>
/// Isang path na may live na status (Found / Not found / Cannot connect / Protected).
/// Ginagamit ng Settings page, ng Settings form at ng Search Files.
/// </summary>
public class CheckedPathVm : INotifyPropertyChanged
{
    private string _value = "";
    private PathState _state = PathState.NotSet;
    private int _version;     // para ang pinakabagong check lang ang mapapansin

    public string Label { get; set; } = "";
    public bool ShowStatus { get; set; } = true;

    /// <summary>Kung naka-set, ito ang chine-check (para sa read-only na row na may "—" ang Value). Kung wala, ang Value.</summary>
    public string? CheckPath { get; set; }

    public string Value
    {
        get => _value;
        set { _value = value; Raise(nameof(Value)); }
    }

    public PathState State
    {
        get => _state;
        private set
        {
            _state = value;
            Raise(nameof(State));
            Raise(nameof(StatusText));
            Raise(nameof(StatusBrush));
            Raise(nameof(StatusVisibility));
        }
    }

    public string StatusText => ShowStatus ? PathChecker.Text(_state) : "";
    public Visibility StatusVisibility => ShowStatus ? Visibility.Visible : Visibility.Collapsed;

    public Brush StatusBrush =>
        (Brush)Application.Current.FindResource(PathChecker.BrushKey(_state));

    /// <summary>I-check ang kasalukuyang Value sa background. Ang lumang check na hindi pa tapos ay hindi na papansinin.</summary>
    public async Task RecheckAsync()
    {
        var my = ++_version;
        var path = CheckPath ?? Value;

        if (string.IsNullOrWhiteSpace(path)) { State = PathState.NotSet; return; }

        State = PathState.Checking;
        var result = await PathChecker.CheckAsync(path);
        if (my == _version) State = result;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected void OnPropertyChanged(string name) => Raise(name);
}
