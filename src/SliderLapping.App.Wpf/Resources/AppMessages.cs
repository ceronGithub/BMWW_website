// FILE     : AppMessages.cs
// PURPOSE  : Lahat ng text na nakikita ng user (iisang lugar, handa sa ibang wika).
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T00 initial
namespace SliderLapping.App.Wpf.Resources
{
    /// <summary>Mga mensahe sa user; walang text na nakasulat sa logic o XAML.</summary>
    /// <remarks>
    /// Used by: App, GlobalExceptionHandler, MainWindow.xaml.
    /// Uses: wala.
    /// </remarks>
    public static class AppMessages
    {
        // Pamagat ng app at ng mga message box. Para sa: window title. Ginagamit sa: MainWindow.xaml, App, GlobalExceptionHandler
        public const string AppTitle = "Slider Lapping";

        // Mensahe kapag bukas na ang app. Para sa: single instance. Ginagamit sa: App.OnStartup
        public const string AlreadyRunningText = "Slider Lapping is already running.";

        // Mensahe sa hindi inaasahang error. Para sa: friendly na error na walang stack trace. Ginagamit sa: GlobalExceptionHandler.ShowFriendlyMessage
        public const string UnhandledErrorText = "Something unexpected went wrong. The details were saved to the log file. Please try again or contact support.";

        // Mensahe kapag walang masulatang folder ng log. Para sa: pagsisimula ng app. Ginagamit sa: App.TryCreateLogger
        public const string LogFolderUnavailableText = "The app cannot write its log files. Please check the folder permissions or contact support.";

        // Pansamantalang text ng unang window. Para sa: placeholder hanggang sa T03 at T05. Ginagamit sa: MainWindow.xaml
        public const string PlaceholderText = "Slider Lapping - setup screen coming soon.";
    }
}
