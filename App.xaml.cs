using System.Diagnostics;
using System.Windows;

namespace BMWW;

public partial class App : Application
{
    /// <summary>Gaano katagal maghihintay (ms) sa normal na paglabas bago patayin ang process.</summary>
    private const int ForceKillAfterMs = 3000;

    private bool _showing;
    private Mutex? _monitorMutex;
    private Mutex? _updaterMutex;
    private Mutex? _restyleMutex;
    private Mutex? _rescanMutex;

    private static void RunRestyle()
    {
        try
        {
            var s = SettingsService.Load();
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(s.SavingPath)) roots.Add(s.SavingPath);
            if (!string.IsNullOrWhiteSpace(s.ServerPath)) roots.Add(System.IO.Path.Combine(s.ServerPath, "sender"));
            var log = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "excel_restyle", "restyle.log");
            XlRestyle.Run(roots, false, log);
        }
        catch (Exception ex) { ErrorTrap.Log("Excel restyle", ex); }
        finally { Environment.Exit(0); }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // "--restyle-excel" = walang window; ina-update ang mga umiiral nang Excel sa Saving path at Server path para pareho ng bagong style
        // (excel_restyle.bat). Lumalabas pagkatapos. Log: %APPDATA%\BMWW\excel_restyle\restyle.log
        if (e.Args.Any(a => string.Equals(a, "--restyle-excel", StringComparison.OrdinalIgnoreCase)))
        {
            _restyleMutex = new Mutex(true, @"Local\BMWW.ExcelRestyle", out bool createdRestyle);
            if (!createdRestyle) { Environment.Exit(0); return; }
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            new Thread(RunRestyle) { IsBackground = false, Name = "ExcelRestyle" }.Start();
            return;
        }

        // "--rescan" = walang window; RESCAN ALL ng Lot tracking + UPDATE MASTER_TREND ayon sa recipe (rescan_all.bat). Lumalabas pagkatapos.
        // Hindi ito tatakbo kapag bukas ang BMWW (para hindi magbanggaan ang sulat sa lot_tracking.json). Log: %APPDATA%\BMWW\rescan\rescan.log
        if (e.Args.Any(a => string.Equals(a, "--rescan", StringComparison.OrdinalIgnoreCase)))
        {
            _rescanMutex = new Mutex(true, @"Local\BMWW.Rescan", out bool createdRescan);
            if (!createdRescan) { RescanJob.Log("Rescan is already running."); Environment.Exit(2); return; }
            if (!SingleInstance.TryAcquire()) { RescanJob.Log("Rescan not started: BMWW is open. Close BMWW first, then run rescan_all.bat again."); Environment.Exit(3); return; }
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                int code = 1;
                try { code = await RescanJob.RunAsync(); }
                catch (Exception ex) { ErrorTrap.Log("Rescan", ex); RescanJob.Log("FAILED: " + ex.Message); }
                finally { Environment.Exit(code); }
            });
            return;
        }

        // Sec 12: "--monitor" = project monitoring window (hiwalay sa main app; sariling single instance; read-only)
        bool monitor = e.Args.Any(a => string.Equals(a, "--monitor", StringComparison.OrdinalIgnoreCase));
        if (monitor)
        {
            _monitorMutex = new Mutex(true, @"Local\BMWW.Monitor", out bool created);
            if (!created) { Environment.Exit(0); return; }
        }

        // "--endorsement-updater" = walang window; binabantayan ang mga data source at ina-update ang Endorsement xlsx (endorsement_updater.bat)
        bool updater = e.Args.Any(a => string.Equals(a, "--endorsement-updater", StringComparison.OrdinalIgnoreCase));
        if (updater)
        {
            _updaterMutex = new Mutex(true, @"Local\BMWW.EndorsementUpdater", out bool createdUpdater);
            if (!createdUpdater) { Environment.Exit(0); return; }
        }

        // isang instance lang: kung may tumatakbo na, ilabas iyon sa harap at lumabas dito
        if (!monitor && !updater && !SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            Environment.Exit(0);
            return;
        }
        // (--auto: binuksan ng machine_status_detector.bat; ang detector sa loob ng app ang makakakita ng bagong file)

        // kapag isinara ang main window, titigil ang buong app (kahit may ibang bukas na window / dialog)
        ShutdownMode = updater ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose;

        // safety net: kapag may error na hindi na-trap, mensahe ang lalabas (hindi biglang magsasara ang app)
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ErrorTrap.Log("UI", args.Exception);
            ShowError(args.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            ErrorTrap.Log("Background task", args.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            ErrorTrap.Log("Unhandled", args.ExceptionObject as Exception);

        base.OnStartup(e);

        if (monitor)
        {
            MainWindow = new MonitorWindow();
            MainWindow.Show();
        }
        if (updater) EndorsementUpdater.Start();
        else if (!monitor)
        {
            // Splash (2026-12-13): walang StartupUri na sa App.xaml. Ang window ng StartupUri ay ginagawa PAGKATAPOS ng OnStartup, kaya walang MainWindow
            // na maitatago ang splash. Ginagawa dito mismo ang MainWindow; itinatago muna ng Begin ang laman nito, saka Show.
            var main = new MainWindow();
            MainWindow = main;
            BmwwSplash.Begin(this);
            main.Show();
        }
    }

    /// <summary>
    /// Pagsara ng app: siguraduhing tuluyang mawawala ang BMWW.exe sa Task Manager.
    /// Ang mga background task (pagbabasa ng CSV / network path) ay hindi dapat makapigil sa paglabas.
    /// Ang mga program na binuksan ng app (halimbawa Excel) ay hindi isinasara.
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        base.OnExit(e);

        // bantay: kung hindi pa tapos ang normal na paglabas pagkatapos ng ilang segundo, patayin ang process
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(ForceKillAfterMs);
            Process.GetCurrentProcess().Kill();
        }) { IsBackground = true };
        watchdog.Start();

        Environment.Exit(e.ApplicationExitCode);
    }

    private void ShowError(Exception ex)
    {
        if (_showing) return;                       // iwas paulit-ulit na popup
        _showing = true;
        try
        {
            string text = ex is MasterError or CalibrationError
                ? ex.Message
                : $"Something unexpected happened: {ex.Message}\n\nDetails were saved in:\n{ErrorTrap.LogFile}";
            MessageBox.Show(text, "BMWW", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _showing = false; }
    }
}
