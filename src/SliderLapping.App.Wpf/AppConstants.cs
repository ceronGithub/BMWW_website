// FILE     : AppConstants.cs
// PURPOSE  : Mga nakapirming halaga ng WPF app (pangalan, mutex).
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T00 initial
namespace SliderLapping.App.Wpf
{
    /// <summary>Mga constant ng app; walang magic string sa logic.</summary>
    /// <remarks>
    /// Used by: App.
    /// Uses: wala.
    /// </remarks>
    public static class AppConstants
    {
        // Pangalan ng app (walang space). Para sa: pangalan ng fallback log folder. Ginagamit sa: App.TryCreateLogger
        public const string ApplicationName = "SliderLapping";

        // Pangalan ng mutex. Para sa: iisang instance lang kada Windows session. Ginagamit sa: App.OnStartup
        public const string SingleInstanceMutexName = @"Local\SliderLapping.SingleInstance";
    }
}
