using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Dashboard;

// BSL bookmark: upload, per shift na table, at settings.
public sealed class BslPage
{
    private sealed class Config
    {
        public string Saving { get; set; } = "";
        public string Server { get; set; } = "";
        public string Oven { get; set; } = @"C:\OVEN\TraceData";
        public string Layers { get; set; } = "1=P1";
    }

    private static readonly string ConfigFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "bsl_settings.json");

    private readonly Func<string?> _dashServer;
    private Config _config = new();
    private List<BslRow> _rows = new();
    private bool _editing, _busy;

    private readonly DatePicker _date = new() { SelectedDate = DateTime.Today, Width = 140, Margin = new Thickness(0, 0, 10, 0) };
    private readonly ComboBox _shift = new() { Width = 120, Margin = new Thickness(0, 0, 10, 0) };
    private readonly Button _upload = new() { Content = "UPLOAD CSV FILE" };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly StackPanel _tables = new();

    public DockPanel View { get; } = new() { Margin = new Thickness(40, 10, 18, 16) };

    // Saving path = main PC. Kapag wala, viewer: babasa lang mula sa Server.
    private string Saving => _config.Saving.Length > 0 ? _config.Saving : DashSaving.Load().Saving;
    private string Server => _config.Server.Length > 0 ? _config.Server : (_dashServer() ?? "").Trim();
    private bool Viewer => Saving.Length == 0;

    public BslPage(Func<string?> dashServer)
    {
        _dashServer = dashServer;
        try { if (File.Exists(ConfigFile)) _config = JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile)) ?? new(); }
        catch (Exception ex) { DashLog.Error("BSL settings", ex); }

        foreach (var s in new[] { "All shifts", "DS", "NS" }) _shift.Items.Add(s);
        _shift.SelectedIndex = 0;
        _date.SelectedDateChanged += (_, _) => Render();
        _shift.SelectionChanged += (_, _) => Render();
        _upload.Click += async (_, _) => await Upload();

        var bar = new WrapPanel();
        bar.Children.Add(_date); bar.Children.Add(_shift); bar.Children.Add(_upload);

        var settings = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        TextBox Box(string label, string value)
        {
            settings.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 4, 0, 2) });
            var box = new TextBox { Text = value, Width = 520, HorizontalAlignment = HorizontalAlignment.Left };
            settings.Children.Add(box);
            return box;
        }
        var saving = Box("Saving path (blangko = Saving path ng Dashboard)", _config.Saving);
        var server = Box("Server path (blangko = Server path ng Dashboard)", _config.Server);
        var oven = Box("Oven TraceData path", _config.Oven);
        var layers = Box("Layer codes, alphanumeric (hal. 1=P1, AC=PRE TEST)", _config.Layers);
        var save = new Button { Content = "SAVE SETTINGS", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        save.Click += async (_, _) =>
        {
            _config = new Config { Saving = saving.Text.Trim(), Server = server.Text.Trim(), Oven = oven.Text.Trim(), Layers = layers.Text.Trim() };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!);
                File.WriteAllText(ConfigFile, JsonSerializer.Serialize(_config));
                await Refresh();
            }
            catch (Exception ex) { Fail("Hindi na-save ang settings", ex); }
        };
        settings.Children.Add(save);

        var top = new StackPanel();
        top.Children.Add(bar);
        top.Children.Add(new Expander { Header = "Settings", Content = settings, Margin = new Thickness(0, 8, 0, 0) });
        top.Children.Add(_status);
        var credits = new TextBlock
        {
            Text = "SOFTWARE DEVELOPER: CALSEÑA, CERON MATTHEW P.  ~  CO-CREATORS LEADER: JUDY LEAN MALALUAN / ALBERT  |  MEMBERS: MELIZA TIBERIO",
            FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
        };
        credits.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(credits, Dock.Bottom);
        View.Children.Add(top);
        View.Children.Add(credits);
        View.Children.Add(new ScrollViewer { Content = _tables, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += async (_, _) => await Refresh();
        timer.Start();
        View.Loaded += async (_, _) => await Refresh();
    }

    private void Fail(string message, Exception ex) { _status.Text = message + ": " + ex.Message; DashLog.Error("BSL " + message, ex); }

    private async Task Refresh()
    {
        if (_busy || _editing) return;
        _busy = true;
        try
        {
            var root = Viewer ? Server : Saving;
            _upload.IsEnabled = !Viewer;
            if (root.Length == 0) { _status.Text = "I-set ang Saving path (main PC) o Server path sa Settings."; return; }
            var rows = await Task.Run(() => BslData.Load(root));
            if (_editing) return;
            var changed = new HashSet<string>();
            var pending = rows.Where(r => r.Unload == null).ToList();
            if (!Viewer && pending.Count > 0)
            {
                var from = pending.Min(r => r.InTime).Date;
                var path = _config.Oven;
                var oven = await Task.Run(() => BslData.ReadOven(path, from));
                if (_editing) return;
                BslData.ApplyOven(rows, oven, changed);
            }
            _rows = rows;
            _status.Text = Viewer ? "VIEWER PC (read only): galing sa Server path." : "";
            Render();
            if (!Viewer) await Save(changed);
        }
        catch (Exception ex) { Fail("Hindi mabasa ang BSL data", ex); }
        finally { _busy = false; }
    }

    private async Task Save(IEnumerable<string> folders)
    {
        try
        {
            string saving = Saving, server = Server;
            BslData.Save(saving, _rows, folders);
            if (server.Length > 0 && Directory.Exists(server)) await Task.Run(() => BslData.Mirror(saving, server));
            else if (server.Length > 0) _status.Text = "Na-save sa Saving path. Hindi maabot ang Server, susubukan ulit.";
        }
        catch (Exception ex) { Fail("Hindi na-save (baka bukas ang Excel)", ex); }
    }

    private async Task Upload()
    {
        var dialog = new OpenFileDialog { Filter = "CSV file|*.csv", Multiselect = false };     // 1 file kada upload
        if (Viewer || _busy || dialog.ShowDialog() != true) return;
        _busy = true;
        try
        {
            var layers = _config.Layers.Split(',').Select(x => x.Split('=')).Where(x => x.Length == 2)
                .GroupBy(x => x[0].Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last()[1].Trim(), StringComparer.OrdinalIgnoreCase);
            var rows = BslData.Load(Saving);
            var changed = new HashSet<string>();
            var shifts = DashShift.Load(Server, out _);
            if (rows.Any(r => r.Unload == null))
                BslData.ApplyOven(rows, BslData.ReadOven(_config.Oven, rows.Where(r => r.Unload == null).Min(r => r.InTime).Date), changed);
            var result = BslData.Import(dialog.FileName, rows, layers, shifts, changed);
            _rows = rows;
            _date.SelectedDate = DateTime.Today;
            _status.Text = $"Bago: {result.Added} row, na-update: {result.Updated}, hindi nabasa: {result.Skipped}. Hindi dinoble ang dati nang na-upload.";
            await Save(changed);
            Render();
        }
        catch (Exception ex) { Fail("Hindi na-upload", ex); }
        finally { _busy = false; }
    }

    // Isang table kada shift, kapareho ng per shift sa BMWW.
    private void Render()
    {
        _tables.Children.Clear();
        var day = (_date.SelectedDate ?? DateTime.Today).ToString("yyyy-MM-dd");
        foreach (var shift in new[] { "DS", "NS" })
        {
            if (_shift.SelectedIndex > 0 && (string)_shift.SelectedItem != shift) continue;
            var rows = _rows.Where(r => r.Folder == day + "|" + shift).OrderBy(r => r.InTime).ToList();
            _tables.Children.Add(new TextBlock { Text = $"{(shift == "DS" ? "Day" : "Night")} shift  ({rows.Count})", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) });
            if (rows.Count == 0) continue;
            var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, IsReadOnly = Viewer, ItemsSource = rows };
            foreach (var (head, prop, edit) in BslData.Columns)
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = head, IsReadOnly = !edit,
                    Binding = new Binding(prop) { Mode = edit ? BindingMode.TwoWay : BindingMode.OneWay },
                });
            grid.BeginningEdit += (_, e) =>
            {
                // BHG-BOX: puwede lang kapag FOR ABB (o COMPLETE na, para maitama)
                if ((string)e.Column.Header == "BHG-BOX" && ((BslRow)e.Row.Item).Unload == null) e.Cancel = true;
                else _editing = true;
            };
            grid.CellEditEnding += (_, e) =>
            {
                var folder = ((BslRow)e.Row.Item).Folder;
                Dispatcher.CurrentDispatcher.BeginInvoke(async () =>     // pagkatapos ma-commit ng binding
                {
                    grid.CommitEdit(DataGridEditingUnit.Row, true);
                    _editing = false;
                    await Save(new[] { folder });
                    grid.Items.Refresh();
                }, DispatcherPriority.Background);
            };
            _tables.Children.Add(grid);
        }
    }
}
