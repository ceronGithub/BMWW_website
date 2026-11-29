using System;
using System.Windows.Forms;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Time;
using BmwwMachineMacro.Infrastructure.Logging;
using BmwwMachineMacro.Infrastructure.Time;
using BmwwMachineMacro.Presentation;

namespace BmwwMachineMacro.App.WinForms
{
    /// <summary>
    /// Entry point. Builds the objects and opens the main window.
    /// It holds no screen logic.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            IClock clock = new SystemClock();
            IAppLogger logger = new FileAppLogger(AppLocations.GetLogsFolder(), clock);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) => ShowUnexpectedError(logger, e.Exception);
            AppDomain.CurrentDomain.UnhandledException +=
                (sender, e) => logger.Error("Unhandled exception.", e.ExceptionObject as Exception);

            logger.Info("App started.");
            var mainViewModel = new MainViewModel(UiText.AppTitle, UiText.StatusStopped);
            Application.Run(new MainForm(mainViewModel));
            logger.Info("App closed.");
        }

        // Log the full details, then tell the user in plain words. No stack trace on screen.
        private static void ShowUnexpectedError(IAppLogger logger, Exception exception)
        {
            logger.Error("Unexpected error.", exception);
            MessageBox.Show(
                UiText.UnexpectedErrorMessage,
                UiText.UnexpectedErrorTitle,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
