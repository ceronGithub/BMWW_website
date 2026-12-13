using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dashboard;

/// <summary>
/// CLO1A tab (read-only): ang mga file na ipinasa ng clo1a_sync (CLO1A.exe) papunta sa &lt;Server path&gt;\CLO1A\&lt;kind&gt;.
/// Binabasa lang ang &lt;Server&gt;\CLO1A\_log\*.csv (isang file kada sender PC) at &lt;Server&gt;\CLO1A\_status\*.txt (heartbeat ng sender).
/// Bawat file na naipasa ay may MACHINE (hal. AP07, galing sa pangalan ng file o sa header ng .DAT) at SENT BY (ang PC na nagpasa).
/// Walang sinusulat dito. Nagre-refresh kasabay ng Dashboard at kapag binuksan ang tab.
/// </summary>
public static class Clo1aPage
{
    /// <summary>Isang naipasang file (isang linya ng _log\PC.csv).</summary>
    public sealed class Row
    {
        public string Time { get; set; } = "";
        public string SenderPc { get; set; } = "";
        public string Machine { get; set; } = "";
        public string Kind { get; set; } = "";
        public string FileName { get; set; } = "";
        public string RelPath { get; set; } = "";
        public string SizeKb { get; set; } = "";
        public string Source { get; set; } = "";

        public string MachineShow => string.IsNullOrWhiteSpace(Machine) ? "-" : Machine;
        public string SizeShow => SizeKb.Length == 0 ? "" : SizeKb + " KB";
    }

    private sealed class SenderInfo
    {
        public string Pc = "";
        public DateTime Beat;
        public int Interval = 30;
        public string Kinds = "";
        public string Machine = "";     // Machine=<name> ng _status\<PC>.txt (para sa machine card)
        // galing sa clo1a_status_detector (_status\<PC>.detect.txt): Running / Stopped ng clo1a_sync
        public string Sync = "";
        public string Exe = "";
        public DateTime Detected = DateTime.MinValue;
    }

    private sealed class Snapshot
    {
        public bool Configured;
        public bool Reachable;
        public bool HasRoot;
        public string Root = "";        // folder na binasa (lokal na kopya o <Server>\CLO1A); para sa MASTER correlation
        public string Server = "";
        public List<Row> Rows = new();
        public List<SenderInfo> Senders = new();
        public List<string> RootMachines = new();   // mga machine folder sa <Server>\CLO1A (hindi kasama ang _log / _status), para sa machine cards
        public Dictionary<string, LastR2Info> LastR2 = new(StringComparer.OrdinalIgnoreCase);   // SRV-04: huling R2 kada machine (galing sa _saving\[PC]\correlation sa Server)
    }

    /// <summary>SRV-04: huling resulta ng correlation ng isang machine (binasa mula sa Server, read only).</summary>
    private sealed class LastR2Info
    {
        public double R2;
        public string Day = "", Shift = "", Pc = "", Status = "";
        public DateTime WriteLocal;
    }

    private static readonly object R2Lock = new();
    private static DateTime _r2At = DateTime.MinValue;
    private static string _r2Server = "";
    private static Dictionary<string, LastR2Info> _r2Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, LastR2Info> _r2BySig = new();     // signature ng resulta -> nabasa na (hindi binabasa ulit ang JSON kapag walang nagbago)
    private const int R2RefreshSeconds = 30;

    /// <summary>
    /// SRV-04: ang huling R2 ng bawat machine mula sa [Server]\CLO1A\_saving\[PC]\correlation (kinokopya ng main PC, SRV-01).
    /// Read only; kada 30 segundo lang sinusuri ang Server, at JSON lang ng pinakabagong resulta kada machine ang binabasa. Hindi nagtatapon ng exception.
    /// </summary>
    private static Dictionary<string, LastR2Info> ReadLastR2(string server)
    {
        lock (R2Lock)
        {
            if (string.Equals(_r2Server, server, StringComparison.OrdinalIgnoreCase) && (DateTime.Now - _r2At).TotalSeconds < R2RefreshSeconds)
                return _r2Cache;
            var result = new Dictionary<string, LastR2Info>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // pinakabago muna; ang una kada machine ang huling resulta
                foreach (var e in Clo1aServerCorrel.ListRecent(server))
                {
                    if (e.Machine.Length == 0 || result.ContainsKey(e.Machine)) continue;
                    if (!_r2BySig.TryGetValue(e.Signature, out var item))
                    {
                        var d = Clo1aServerCorrel.Load(e);
                        if (d == null) continue;                       // hindi pa mabasa (kinokopya pa): susunod na refresh
                        item = new LastR2Info { R2 = d.R2, Day = e.Day, Shift = e.Shift, Pc = e.Pc, Status = d.Status ?? "", WriteLocal = e.WriteUtc.ToLocalTime() };
                        _r2BySig[e.Signature] = item;
                    }
                    result[e.Machine] = item;
                }
            }
            catch (Exception ex)
            {
                DashLog.Error("CLO1A last R2 (SRV-04)", ex);
                return _r2Cache;                                       // ipakita ang huling nakuha
            }
            _r2Cache = result;
            _r2Server = server;
            _r2At = DateTime.Now;
            return result;
        }
    }

    private const string NoMachine = "(no machine in name)";
    private const int MaxRowsPerPc = 400;
    private const int MaxRowsShown = 300;

    private static readonly Dictionary<string, (string Sig, List<Row> Rows)> Cache = new();

    private static DashSettings? _settings;
    private static Panel? _host;
    private static TextBlock _status = null!;
    private static WrapPanel _cards = null!;
    private static WrapPanel _chips = null!;
    private static StackPanel _senders = null!;
    private static DataGrid _grid = null!;
    private static bool _busy;

    private static Brush Res(string key, Brush fallback) => Application.Current.TryFindResource(key) as Brush ?? fallback;

    /// <summary>Buuin ang laman ng tab (isang beses). Tinatawag sa constructor ng MainWindow.</summary>
    public static void Init(Panel host, DashSettings settings, Panel? aboutHost = null, Panel? cardsHost = null)
    {
        _settings = settings;
        _host = host;
        host.Children.Clear();

        _status = new TextBlock { Margin = new Thickness(2, 0, 0, 10), TextWrapping = TextWrapping.Wrap };

        // machine cards: isang card kada machine, kapareho ng machine cards ng BMWW
        _cards = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        (cardsHost ?? host).Children.Add(_cards);       // nasa itaas ng lahat ng CLO1A page

        _chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        host.Children.Add(_chips);

        _senders = new StackPanel { Margin = new Thickness(2, 0, 0, 12) };
        host.Children.Add(_senders);

        _grid = BuildGrid();
        host.Children.Add(_grid);

        // MASTER correlation (Clo1aMaster.cs): nasa About machine/s page ng CLO1A
        Clo1aMaster.Init(aboutHost ?? host);          // improvement_3 #16: nasa ABOUT MACHINE/S ng CLO1A (aboutHost); kung wala, sa ilalim ng Dashboard gaya ng dati

        // kapag binuksan ang tab, mag-refresh agad (hindi na hihintayin ang susunod na refresh ng Dashboard)
        host.IsVisibleChanged += (_, e) => { if (e.NewValue is true) _ = UpdateAsync(); };
    }

    private static DataGrid BuildGrid()
    {
        var g = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            MaxHeight = 560,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        void Col(string header, string path, double minWidth, bool bold)
        {
            var c = new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(path),
                MinWidth = minWidth,
                Width = DataGridLength.Auto
            };
            if (bold)
            {
                var st = new Style(typeof(TextBlock));
                st.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                c.ElementStyle = st;
            }
            g.Columns.Add(c);
        }

        Col("SENT TIME", nameof(Row.Time), 150, false);
        Col("MACHINE", nameof(Row.MachineShow), 100, true);
        Col("SENT BY (PC)", nameof(Row.SenderPc), 130, false);
        Col("KIND", nameof(Row.Kind), 90, false);
        Col("FILE", nameof(Row.RelPath), 260, false);
        Col("SIZE", nameof(Row.SizeShow), 80, false);
        Col("SOURCE", nameof(Row.Source), 300, false);
        return g;
    }

    /// <summary>Basahin ang server (sa background) at i-update ang tab. Ligtas tawagin kada refresh: may guard kapag may tumatakbo pa.</summary>
    public static async Task UpdateAsync()
    {
        if (_settings == null || _host == null || _busy) return;
        _busy = true;
        try
        {
            var server = Clo1aReader.GetServerPath(_settings.ServerPath);       // CLO1A Settings > Server path; kung blangko, ang Dashboard Settings
            var snap = await Task.Run(() => ReadAll(server));
            Apply(snap);
        }
        catch (Exception ex)
        {
            if (_status != null) _status.Text = "CLO1A: " + ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    // ---------- read (background thread) ----------

    /// <summary>Sheet3 #6: para sa background watcher (walang window): ang CLO1A folder na binasa at ang mga naipasang file (send log).</summary>
    public static (string Root, List<Row> Rows) ReadForAuto(string server)
    {
        lock (Cache)
        {
            var s = ReadAll(server);
            return (s.HasRoot ? s.Root : "", s.Rows);
        }
    }

    private static Snapshot ReadAll(string server)
    {
        var s = new Snapshot();
        if (server.Length == 0) return s;
        s.Configured = true;
        try
        {
            // tumatakbo ang CLO1A_server_reader.bat (kada 2 segundo): lokal na kopya ang binabasa (walang network sa window); kung hindi, direkta sa server
            var reader = Clo1aReader.Check();
            string root;
            if (reader.UseCache)
            {
                s.Reachable = true;
                root = Clo1aReader.CacheDir;
            }
            else
            {
                if (!Directory.Exists(server)) return s;
                s.Reachable = true;
                root = Path.Combine(server, "CLO1A");
            }
            if (!Directory.Exists(root)) return s;
            s.HasRoot = true;
            s.Root = root;
            s.Server = server;

            // lahat ng machine folder (kahit wala pang file sa log), para may card ang bawat existing na machine
            try
            {
                foreach (var d in new DirectoryInfo(root).GetDirectories())
                    if (!d.Name.StartsWith("_", StringComparison.Ordinal)) s.RootMachines.Add(d.Name);
            }
            catch { /* hindi mabasa ngayon: sa susunod na refresh */ }

            s.LastR2 = ReadLastR2(server);                  // SRV-04: huling R2 kada machine

            var logDir = Path.Combine(root, "_log");
            if (Directory.Exists(logDir))
            {
                foreach (var f in new DirectoryInfo(logDir).GetFiles("*.csv"))
                {
                    try
                    {
                        // hindi na binabasa ulit ang file kapag walang nagbago (laki at oras)
                        var sig = f.Length + "|" + f.LastWriteTimeUtc.Ticks;
                        if (!Cache.TryGetValue(f.FullName, out var cached) || cached.Sig != sig)
                        {
                            cached = (sig, ReadTail(f.FullName, MaxRowsPerPc));
                            Cache[f.FullName] = cached;
                        }
                        s.Rows.AddRange(cached.Rows);
                    }
                    catch { /* file na sinusulatan pa: sa susunod na refresh */ }
                }
            }

            var statusDir = Path.Combine(root, "_status");
            if (Directory.Exists(statusDir))
            {
                foreach (var f in new DirectoryInfo(statusDir).GetFiles("*.txt"))
                {
                    if (f.Name.EndsWith(".detect.txt", StringComparison.OrdinalIgnoreCase)) continue;   // status detector: binabasa sa ibaba
                    try
                    {
                        var info = new SenderInfo { Pc = Path.GetFileNameWithoutExtension(f.Name), Beat = f.LastWriteTime };
                        foreach (var line in File.ReadAllLines(f.FullName))
                        {
                            if (line.StartsWith("Interval=", StringComparison.Ordinal) && int.TryParse(line.Substring(9), out var iv)) info.Interval = iv;
                            else if (line.StartsWith("Kinds=", StringComparison.Ordinal)) info.Kinds = line.Substring(6);
                            else if (line.StartsWith("Machine=", StringComparison.Ordinal)) info.Machine = line.Substring(8).Trim();
                        }
                        s.Senders.Add(info);
                    }
                    catch { /* ignore */ }
                }

                // clo1a_status_detector: Running / Stopped ng clo1a_sync ng bawat sender PC
                foreach (var f in new DirectoryInfo(statusDir).GetFiles("*.detect.txt"))
                {
                    try
                    {
                        var pc = f.Name.Substring(0, f.Name.Length - ".detect.txt".Length);
                        var info = s.Senders.FirstOrDefault(x => string.Equals(x.Pc, pc, StringComparison.OrdinalIgnoreCase));
                        if (info == null) { info = new SenderInfo { Pc = pc, Beat = DateTime.MinValue }; s.Senders.Add(info); }
                        info.Detected = f.LastWriteTime;
                        foreach (var line in File.ReadAllLines(f.FullName))
                        {
                            if (line.StartsWith("Sync=", StringComparison.Ordinal)) info.Sync = line.Substring(5).Trim();
                            else if (line.StartsWith("Exe=", StringComparison.Ordinal)) info.Exe = line.Substring(4).Trim();
                        }
                    }
                    catch { /* ignore */ }
                }
            }
        }
        catch
        {
            // hindi maabot ang server sa gitna ng pagbasa: ipakita ang nakuha na
        }
        return s;
    }

    /// <summary>Huling max na linya ng _log\PC.csv. Unang linya = header. Puwedeng sinusulatan pa ng sender kaya FileShare.ReadWrite.</summary>
    private static List<Row> ReadTail(string path, int max)
    {
        var lines = new List<string>();
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sr = new StreamReader(fs))
        {
            string? l;
            while ((l = sr.ReadLine()) != null) lines.Add(l);
        }

        var rows = new List<Row>();
        for (int i = Math.Max(1, lines.Count - max); i < lines.Count; i++)
        {
            var c = SplitCsv(lines[i]);
            if (c.Count < 8) continue;
            rows.Add(new Row
            {
                Time = c[0],
                SenderPc = c[1],
                Machine = c[2],
                Kind = c[3],
                FileName = c[4],
                RelPath = c[5],
                SizeKb = c[6],
                Source = c[7]
            });
        }
        return rows;
    }

    private static List<string> SplitCsv(string line)
    {
        var result = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = false;
                }
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        result.Add(sb.ToString());
        return result;
    }

    // ---------- show (UI thread) ----------

    private static void SetStatus(string text, Brush brush)
    {
        _status.Text = text;
        _status.Foreground = brush;
    }

    /// <summary>
    /// Isang card kada existing na machine (kapareho ng machine cards ng BMWW: kulay na guhit sa kaliwa, pangalan, status pill, detalye).
    /// Ang listahan ng machine = mga machine folder sa server + mga machine sa log + mga Machine= ng _status ng sender.
    /// Status: RUNNING (berde) = may sender na tumatakbo; STOPPED / OFFLINE (pula); NO SENDER (gray) = wala pang status ng sender.
    /// </summary>
    private static void BuildMachineCards(Snapshot s, List<Row> all)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in s.RootMachines) if (!string.IsNullOrWhiteSpace(n)) names.Add(n.Trim());
        foreach (var r in all) if (!string.IsNullOrWhiteSpace(r.Machine)) names.Add(r.Machine.Trim());
        foreach (var sd in s.Senders) if (!string.IsNullOrWhiteSpace(sd.Machine)) names.Add(sd.Machine.Trim());

        foreach (var name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            var rows = all.Where(r => string.Equals(r.Machine?.Trim(), name, StringComparison.OrdinalIgnoreCase)).ToList();   // pinakabago muna
            var senders = s.Senders.Where(x => string.Equals(x.Machine, name, StringComparison.OrdinalIgnoreCase))
                                   .OrderBy(x => x.Pc, StringComparer.OrdinalIgnoreCase).ToList();

            string pill; Brush brush;
            if (senders.Count == 0) { pill = "NO SENDER"; brush = Res("BarMutedBrush", Brushes.Gray); }
            else
            {
                // parehong rule ng listahan ng sender sa ibaba: sariwang ulat ng status detector ang sinusunod, kung wala ang heartbeat
                bool Alive(SenderInfo sd) => sd.Sync.Length > 0 && (DateTime.Now - sd.Detected).TotalSeconds < 60
                    ? string.Equals(sd.Sync, "Running", StringComparison.OrdinalIgnoreCase)
                    : (DateTime.Now - sd.Beat).TotalSeconds < Math.Max(90, sd.Interval * 3);
                bool anyFresh = senders.Any(sd => sd.Sync.Length > 0 && (DateTime.Now - sd.Detected).TotalSeconds < 60);
                if (senders.Any(Alive)) { pill = "RUNNING"; brush = Res("OkBrush", Brushes.SeaGreen); }
                else { pill = anyFresh ? "STOPPED" : "OFFLINE"; brush = Res("BadBrush", Brushes.Firebrick); }
            }

            string state = senders.Count == 0
                ? "No sender status yet"
                : "Sent by " + string.Join(", ", senders.Select(x => x.Pc));

            string details;
            if (rows.Count == 0) details = "No file sent yet.";
            else
            {
                var last = rows[0];
                var when = last.Time.Length >= 16 ? last.Time.Substring(5, 11) : last.Time;       // MM-dd HH:mm
                var kinds = rows.GroupBy(r => r.Kind, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                                .Select(g => g.Key + " " + g.Count().ToString(CultureInfo.InvariantCulture));
                details = "Last file " + last.RelPath + "\nSent " + when + "  |  " + rows.Count.ToString(CultureInfo.InvariantCulture) + " files\n" + string.Join("  |  ", kinds);
            }
            if (s.LastR2.TryGetValue(name, out var lr))
                details += "\nLast R2 " + lr.R2.ToString("0.0000", CultureInfo.InvariantCulture)
                           + (lr.Status.Length > 0 ? " (" + lr.Status + ")" : "")
                           + "  |  " + lr.Day + " " + lr.Shift + "  |  " + lr.WriteLocal.ToString("HH:mm", CultureInfo.InvariantCulture) + "  |  " + lr.Pc;
            else if (s.LastR2.Count > 0 || s.Senders.Count > 0)
                details += "\nLast R2: no correlation on the Server yet.";
            _cards.Children.Add(MachineCard(name, pill, state, details, brush));
        }
    }

    /// <summary>May card pa rin kahit wala pang machine, para laging kita ang lugar nito.</summary>
    private static void EmptyCard(string details) =>
        _cards.Children.Add(MachineCard("CLO1A machine", "NO SENDER", "No sender status yet", details, Res("BarMutedBrush", Brushes.Gray)));

    /// <summary>Isang card: kapareho ng MachineCards template sa MainWindow.xaml (BMWW), ginawa sa code.</summary>
    private static Border MachineCard(string name, string pill, string state, string details, Brush brush)
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = brush, VerticalAlignment = VerticalAlignment.Center });
        title.Children.Add(new TextBlock
        {
            Text = name, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        });
        header.Children.Add(title);

        var pillBox = new Border
        {
            Background = brush, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(8, 0, 0, 0),
            Child = new TextBlock { Text = pill, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 }
        };
        Grid.SetColumn(pillBox, 1);
        header.Children.Add(pillBox);

        var body = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        body.Children.Add(header);
        var label = new TextBlock { Text = state, Margin = new Thickness(18, 2, 0, 0) };
        if (Application.Current.TryFindResource("FieldLabel") is Style fl) label.Style = fl;
        body.Children.Add(label);
        body.Children.Add(new TextBlock
        {
            Text = details, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, FontSize = 12,
            Foreground = Res("MutedBrush", Brushes.Gray)
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new Border { Background = brush, CornerRadius = new CornerRadius(6, 0, 0, 6) });
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);

        var card = new Border { Width = 320, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(0), Child = grid };
        if (Application.Current.TryFindResource("Card") is Style cs) card.Style = cs;
        return card;
    }

    private static void Apply(Snapshot s)
    {
        var ok = Res("OkBrush", Brushes.SeaGreen);
        var bad = Res("BadBrush", Brushes.Firebrick);
        var warn = Res("WarnBrush", Brushes.DarkOrange);
        var muted = Res("MutedBrush", Brushes.Gray);
        var ink = Res("InkBrush", Brushes.Black);

        _cards.Children.Clear();
        _chips.Children.Clear();
        _senders.Children.Clear();

        if (!s.Configured) { _grid.ItemsSource = null; SetStatus("Set the Server path in Settings first.", warn); EmptyCard("Set the Server path in Settings first."); return; }
        if (!s.Reachable) { _grid.ItemsSource = null; SetStatus("Server path is not reachable.", bad); EmptyCard("Server path is not reachable."); return; }
        if (!s.HasRoot) { _grid.ItemsSource = null; SetStatus("No CLO1A data yet. Start clo1a_sync on a sender PC (CLO1A.exe > Open sync menu).", muted); EmptyCard("No CLO1A data yet. Start clo1a_sync on a sender PC (CLO1A.exe > Open sync menu)."); return; }

        var all = s.Rows.OrderByDescending(r => r.Time, StringComparer.Ordinal).ToList();
        _grid.ItemsSource = all.Take(MaxRowsShown).ToList();
        Clo1aMaster.Update(s.Root, s.Server, all);
        BuildMachineCards(s, all);
        if (_cards.Children.Count == 0) EmptyCard("No CLO1A machine yet.");

        if (all.Count == 0)
        {
            SetStatus("Sender is set up, but no file has been sent yet.", muted);
        }
        else
        {
            var last = all[0];
            SetStatus("Last file: " + last.RelPath + "  -  machine " + last.MachineShow + "  -  sent by " + last.SenderPc + "  -  " + last.Time
                      + "     (" + all.Count + " files in the log)", ink);
        }

        // isang chip kada machine: ilang file at kailan ang huli
        foreach (var grp in all.GroupBy(r => string.IsNullOrWhiteSpace(r.Machine) ? NoMachine : r.Machine)
                               .OrderBy(g => g.Key == NoMachine ? 1 : 0)
                               .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var lastTime = grp.Select(r => r.Time).OrderByDescending(t => t, StringComparer.Ordinal).First();
            var when = lastTime.Length >= 16 ? lastTime.Substring(5, 11) : lastTime;       // MM-dd HH:mm
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new TextBlock { Text = grp.Key, FontWeight = FontWeights.Bold, Foreground = ink, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(new TextBlock
            {
                Text = "   " + grp.Count().ToString(CultureInfo.InvariantCulture) + " files  -  last " + when,
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Center
            });
            _chips.Children.Add(new Border
            {
                Child = panel,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 8, 8),
                Background = Res("AccentSoftBrush", Brushes.LightGray)
            });
        }

        // mga sender PC: tumatakbo pa ba ang clo1a_sync
        foreach (var sd in s.Senders.OrderBy(x => x.Pc, StringComparer.OrdinalIgnoreCase))
        {
            // kapag may sariwang ulat ang status detector (wala pang 60 segundo), siya ang sinusunod: Running / Stopped. Kung wala, ang dating heartbeat ng sender.
            bool detFresh = sd.Sync.Length > 0 && (DateTime.Now - sd.Detected).TotalSeconds < 60;
            bool alive = detFresh
                ? string.Equals(sd.Sync, "Running", StringComparison.OrdinalIgnoreCase)
                : (DateTime.Now - sd.Beat).TotalSeconds < Math.Max(90, sd.Interval * 3);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            line.Children.Add(new TextBlock { Text = "\u25CF ", Foreground = alive ? ok : bad });
            line.Children.Add(new TextBlock
            {
                Text = sd.Pc + "  -  " + (alive ? "running" : (detFresh ? "stopped" : "offline"))
                       + "  -  last seen " + (sd.Beat == DateTime.MinValue ? "-" : sd.Beat.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                       + (sd.Kinds.Length > 0 ? "  -  reading: " + sd.Kinds : "  -  no source path set")
                       + (detFresh && sd.Exe.Length > 0 ? "  -  CLO1A.exe " + sd.Exe.ToLowerInvariant() : ""),
                Foreground = muted
            });
            _senders.Children.Add(line);
        }
    }
}
