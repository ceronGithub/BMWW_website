// FILE     : App.xaml.cs
// PURPOSE  : Startup ng app: single instance, logger, global exception handler, pagbukas ng MainWindow.
// DEPENDS  : SingleInstanceGuard, GlobalExceptionHandler, FileAppLogger, LogDirectoryResolver, SystemClock, MainWindow, AppMessages, AppConstants
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.IO;
using System.Reflection;
using System.Windows;
using SliderLapping.App.Wpf.Resources;
using SliderLapping.App.Wpf.Startup;
using SliderLapping.App.Wpf.Views;
using SliderLapping.Core.Logging;
using SliderLapping.Infrastructure.Logging;
using SliderLapping.Infrastructure.Time;

namespace SliderLapping.App.Wpf
{
    /// <summary>Composition root: dito binubuo ang mga bahagi ng app at binubuksan ang unang window.</summary>
    /// <remarks>
    /// Used by: WPF runtime (App.xaml).
    /// Uses: SingleInstanceGuard, GlobalExceptionHandler, FileAppLogger, LogDirectoryResolver, SystemClock, MainWindow.
    /// </remarks>
    public partial class App : Application
    {
        // Bantay ng single instance. Para sa: iwas dalawang app na sabay. Ginagamit sa: OnStartup, OnExit
        private SingleInstanceGuard _singleInstanceGuard;

        /// <summary>Tumatakbo sa pagsisimula ng app.</summary>
        /// <param name="e">Startup arguments mula sa WPF.</param>
        /// <remarks>Called by: WPF runtime. Calls: SingleInstanceGuard, TryCreateLogger, GlobalExceptionHandler.Register, MainWindow.Show.</remarks>
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _singleInstanceGuard = new SingleInstanceGuard(AppConstants.SingleInstanceMutexName);
            if (!_singleInstanceGuard.IsFirstInstance)
            {
                MessageBox.Show(AppMessages.AlreadyRunningText, AppMessages.AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            if (!TryCreateLogger(out IAppLogger logger))
            {
                Shutdown();
                return;
            }

            new GlobalExceptionHandler(logger).Register(this);
            logger.Info("Application started. Version " + Assembly.GetExecutingAssembly().GetName().Version);

            new MainWindow().Show();
        }

        /// <summary>Tumatakbo sa pagsara ng app; binibitawan ang mutex.</summary>
        /// <param name="e">Exit arguments mula sa WPF.</param>
        /// <remarks>Called by: WPF runtime. Calls: SingleInstanceGuard.Dispose.</remarks>
        protected override void OnExit(ExitEventArgs e)
        {
            _singleInstanceGuard?.Dispose();
            base.OnExit(e);
        }

        /// <summary>Ginagawa ang logger; kapag walang masulatang folder, nagpapakita ng friendly na mensahe.</summary>
        /// <param name="logger">Ang logger kapag nagtagumpay; null kapag hindi.</param>
        /// <returns>True kung may logger na; false kung walang masulatang folder.</returns>
        /// <remarks>Called by: OnStartup. Calls: LogDirectoryResolver.Resolve, FileAppLogger.</remarks>
        private static bool TryCreateLogger(out IAppLogger logger)
        {
            try
            {
                string logDirectory = LogDirectoryResolver.Resolve(AppDomain.CurrentDomain.BaseDirectory, AppConstants.ApplicationName);
                logger = new FileAppLogger(logDirectory, new SystemClock(), LoggingConstants.DefaultRetentionDays);
                return true;
            }
            catch (Exception logException) when (logException is IOException || logException is UnauthorizedAccessException)
            {
                // Wala pang logger dito, kaya ang user lang ang masasabihan.
                logger = null;
                MessageBox.Show(AppMessages.LogFolderUnavailableText, AppMessages.AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }
    }
}
