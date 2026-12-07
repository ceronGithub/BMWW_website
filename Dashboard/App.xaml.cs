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

    protected override void OnStartup(StartupEventArgs e)
    {
        // "--restyle-excel" = walang window; ina-update ang mga umiiral nang group Excel sa Server path (dashboard_excel_restyle.bat). Lumalabas pagkatapos.
        // Log: %APPDATA%\Dashboard\excel_restyle\restyle.log
        if (e.Args.Any(a => string.Equals(a, "--restyle-excel", StringComparison.OrdinalIgnoreCase)))
        {
            _restyleMutex = new System.Threading.Mutex(true, @"Local\TDK-TPC-Dashboard.ExcelRestyle", out bool created);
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
                "TDK-TPC Dashboard", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            DashLog.Error("Background task", args.Exception);
        };
        DashTheme.Apply();
        DarkTitleBar.Register();     // madilim din ang title bar ng bawat window
        base.OnStartup(e);
    }
}
