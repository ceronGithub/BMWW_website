// FILE     : GlobalExceptionHandler.cs
// PURPOSE  : Sumasalo sa lahat ng hindi nahuling exception, nagla-log, at nagpapakita ng friendly na mensahe.
// DEPENDS  : IAppLogger, AppMessages
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SliderLapping.App.Wpf.Resources;
using SliderLapping.Core.Logging;

namespace SliderLapping.App.Wpf.Startup
{
    /// <summary>Global na tagasalo ng error; walang stack trace na lumalabas sa screen.</summary>
    /// <remarks>
    /// Used by: App.OnStartup.
    /// Uses: IAppLogger, AppMessages.
    /// </remarks>
    public sealed class GlobalExceptionHandler
    {
        // Logger. Para sa: pagsulat ng buong detalye ng error. Ginagamit sa: lahat ng handler sa class na ito
        private readonly IAppLogger _logger;

        /// <summary>Gumagawa ng handler.</summary>
        /// <param name="logger">Ang logger; hindi null.</param>
        /// <exception cref="ArgumentNullException">Null ang logger.</exception>
        /// <remarks>Called by: App.OnStartup. Calls: wala.</remarks>
        public GlobalExceptionHandler(IAppLogger logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>Kinakabit ang tatlong global na handler.</summary>
        /// <param name="application">Ang WPF application; hindi null.</param>
        /// <remarks>Called by: App.OnStartup. Calls: wala (nagkakabit ng events).</remarks>
        public void Register(Application application)
        {
            application.DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        // Trigger: error sa UI thread na walang nakahuli. Ni-log, may friendly na mensahe, tuloy ang app.
        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _logger.Error("Unhandled exception on the UI thread.", e.Exception);
            ShowFriendlyMessage();
            e.Handled = true;
        }

        // Trigger: error sa ibang thread na walang nakahuli. Ni-log; malamang magsasara ang app (IsTerminating).
        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            _logger.Error("Unhandled exception outside the UI thread. Terminating: " + e.IsTerminating, e.ExceptionObject as Exception);
            ShowFriendlyMessage();
        }

        // Trigger: Task na may error at walang nag-await. Ni-log lang; walang mensahe sa user.
        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            _logger.Error("Unobserved task exception.", e.Exception);
            e.SetObserved();
        }

        /// <summary>Nagpapakita ng friendly na mensahe na walang technical na detalye.</summary>
        /// <remarks>Called by: OnDispatcherUnhandledException, OnDomainUnhandledException. Calls: MessageBox.Show.</remarks>
        private static void ShowFriendlyMessage()
        {
            MessageBox.Show(AppMessages.UnhandledErrorText, AppMessages.AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
