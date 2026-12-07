using System.Windows;

namespace Dashboard;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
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
