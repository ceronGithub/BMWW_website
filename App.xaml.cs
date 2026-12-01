using System.Windows;

namespace Slider_lapping;

public partial class App : Application
{
    private bool _showing;

    protected override void OnStartup(StartupEventArgs e)
    {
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
            MessageBox.Show(text, "TDK-TPC", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _showing = false; }
    }
}
