using System.Windows;

namespace Dashboard;

public partial class App : Application
{
    private System.Threading.Mutex? _restyleMutex;

    private static void RunRestyle()
    {
        try
        {
            var s = DashSettings.Load();
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(s.ServerPath)) roots.Add(System.IO.Path.Combine(s.ServerPath, "sender"));
            var log = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "excel_restyle", "restyle.log");
            XlRestyle.Run(roots, true, log);
        }
        catch (Exception ex) { DashLog.Error("Excel restyle", ex); }
        finally { Environment.Exit(0); }
    }

    /// <summary>
    /// Sheet3 #6: "--clo1a-autocorrel" = background watcher ng CLO1A (CLO1A_auto_correlate.bat). Walang window; tumatakbo kahit sarado ang Dashboard.
    /// Kada 15 segundo: binabasa ang CLO1A send log sa Server path (o ang lokal na kopya ng CLO1A_server_reader) at ang bawat BAGONG MASTER file
    /// ay kinokorelate at isinusulat sa correlation Excel (Clo1aMaster.RunAutoOnce; kapareho ng auto ng Dashboard window, iisang listahan at lock).
    /// Heartbeat: %APPDATA%\Dashboard\Clo1aAutoCorrel\heartbeat.txt. Log: dashboard.log ("CLO1A auto correlation").
    /// </summary>
    private static void RunClo1aAutoCorrel()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard", "Clo1aAutoCorrel");
        var beat = System.IO.Path.Combine(dir, "heartbeat.txt");
        DashLog.Info("CLO1A auto correlation", "Watcher started.");
        while (true)
        {
            try
            {
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(beat, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                var server = Clo1aReader.GetServerPath(DashSettings.Load().ServerPath);
                if (server.Length > 0 && Clo1aSaving.Load().Length > 0)      // SRV-03: viewer PC (walang CLO1A Saving path) ay hindi nagko-correlate
                {
                    var (root, rows) = Clo1aPage.ReadForAuto(server);
                    if (root.Length > 0) Clo1aMaster.RunAutoOnce(root, server, rows);
                    Clo1aServerSaving.Run(server);        // SRV-01: kopya ng master_standard at correlation papunta sa [Server]\CLO1A\_saving\[PC]
                }
            }
            catch (Exception ex) { DashLog.Error("CLO1A auto correlation (watcher)", ex); }
            System.Threading.Thread.Sleep(15000);
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Any(a => string.Equals(a, Clo1aAutoWatcher.Arg, StringComparison.OrdinalIgnoreCase)))
        {
            _restyleMutex = new System.Threading.Mutex(true, @"Local\BMWW-Dashboard.Clo1aAutoCorrelWatcher", out bool created);
            if (!created) { Environment.Exit(0); return; }     // may tumatakbo nang watcher
            StartupUri = null;                      // huwag buksan ang MainWindow
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            new System.Threading.Thread(RunClo1aAutoCorrel) { IsBackground = false, Name = "Clo1aAutoCorrel" }.Start();
            return;
        }

        // "--restyle-excel" = walang window; ina-update ang mga umiiral nang group Excel sa Server path (dashboard_excel_restyle.bat). Lumalabas pagkatapos.
        // Log: %APPDATA%\Dashboard\excel_restyle\restyle.log
        if (e.Args.Any(a => string.Equals(a, "--restyle-excel", StringComparison.OrdinalIgnoreCase)))
        {
            _restyleMutex = new System.Threading.Mutex(true, @"Local\BMWW-Dashboard.ExcelRestyle", out bool created);
            if (!created) { Environment.Exit(0); return; }
            StartupUri = null;                      // huwag buksan ang MainWindow
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            new System.Threading.Thread(RunRestyle) { IsBackground = false, Name = "ExcelRestyle" }.Start();
            return;
        }

        // safety net: kapag may error na hindi na-trap, mensahe ang lalabas (hindi biglang magsasara ang app)
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            DashLog.Error("UI", args.Exception);
            MessageBox.Show("Something went wrong: " + args.Exception.Message + "\n\nSee the log: " + DashLog.FilePath,
                "TPC-TDK DASHBOARD", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            DashLog.Error("Background task", args.Exception);
        };
        Clo1aAutoWatcher.EnsureRunning();     // Sheet3 #6: naka-install pero patay (hal. pagkatapos ng update) = simulan ulit
        DashTheme.Apply();
        DarkTitleBar.Register();     // madilim din ang title bar ng bawat window
        // Splash fix (2026-12-13): walang StartupUri na sa App.xaml (ang setter nito ay nagta-throw ng ArgumentNullException kapag null). Ang window ng StartupUri
        // ay ginagawa PAGKATAPOS ng OnStartup, kaya dati null pa ang MainWindow nang tawagin ang DashSplash.Begin at walang splash. Ngayon, ang MainWindow
        // ay ginagawa dito mismo, itinatago muna ang laman nito ng Begin, at saka Show.
        base.OnStartup(e);
        var main = new Dashboard.MainWindow();
        MainWindow = main;
        DashSplash.Begin(this);     // Sheet 4 #5: loading screen + fade-in (itinatago ang laman ng MainWindow hanggang Loaded)
        main.Show();
    }
}
