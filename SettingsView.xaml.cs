using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Slider_lapping;

public class PathItem : INotifyPropertyChanged
{
    private string _value = "";
    public string Label { get; set; } = "";
    public string Value
    {
        get => _value;
        set { _value = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class SettingsView : UserControl
{
    private List<PathItem> _items = new();

    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public SettingsView()
    {
        InitializeComponent();
    }

    /// <summary>Ilagay ang kasalukuyang settings sa form (tinatawag tuwing bubuksan ang Settings page).</summary>
    public void Load(AppSettings s, double baseDelayMs = 0)
    {
        _items = new List<PathItem>
        {
            new() { Label = "Server path",   Value = s.ServerPath },
            new() { Label = "Saving path",   Value = s.SavingPath },
            new() { Label = "Send to path",  Value = s.SendToPath },
            new() { Label = "Data source 1", Value = s.DataSource1 },
            new() { Label = "Data source 2", Value = s.DataSource2 },
            new() { Label = "Data source 3", Value = s.DataSource3 },
        };

        Motion.FadeIn(IntroText, baseDelayMs);
        Motion.Reload(LocationList, _items.Take(3).ToList(), baseDelayMs);        // server, saving, send to
        Motion.Reload(SourceList, _items.Skip(3).ToList(), baseDelayMs + 3 * 55); // data source 1-3
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is not PathItem item) return;

        var dlg = new OpenFolderDialog { Title = $"Choose folder: {item.Label}" };
        if (Directory.Exists(item.Value)) dlg.InitialDirectory = item.Value;

        if (dlg.ShowDialog(Window.GetWindow(this)) == true)
            item.Value = dlg.FolderName;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke(this, EventArgs.Empty);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);

        // 1) lahat dapat may laman
        foreach (var it in _items)
        {
            if (string.IsNullOrWhiteSpace(it.Value))
            {
                MessageBox.Show(owner, $"Kulang: {it.Label}", "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            it.Value = it.Value.Trim();
        }

        // 2) kung wala pang folder, tanungin kung gagawin
        foreach (var it in _items)
        {
            if (Directory.Exists(it.Value)) continue;

            var r = MessageBox.Show(owner,
                $"Hindi existing ang folder ng {it.Label}:\n{it.Value}\n\nGawin ba?",
                "Settings", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;

            try { Directory.CreateDirectory(it.Value); }
            catch (Exception ex)
            {
                MessageBox.Show(owner, $"Hindi magawa ang folder:\n{ex.Message}", "Settings",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        var s = new AppSettings
        {
            ServerPath  = _items[0].Value,
            SavingPath  = _items[1].Value,
            SendToPath  = _items[2].Value,
            DataSource1 = _items[3].Value,
            DataSource2 = _items[4].Value,
            DataSource3 = _items[5].Value,
        };
        SettingsService.Save(s);
        Saved?.Invoke(this, EventArgs.Empty);
    }
}
