// FILE     : LogLevel.cs
// PURPOSE  : Bigat ng isang log entry.
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T00 initial
namespace SliderLapping.Core.Logging
{
    /// <summary>Bigat ng log entry.</summary>
    /// <remarks>
    /// Used by: IAppLogger, AppLoggerExtensions, FileAppLogger.
    /// Uses: wala.
    /// </remarks>
    public enum LogLevel
    {
        // Normal na pangyayari. Para sa: daloy ng app. Ginagamit sa: AppLoggerExtensions.Info
        Info,

        // May kakaiba pero tuloy pa rin. Para sa: laktaw na path, retry. Ginagamit sa: AppLoggerExtensions.Warning
        Warning,

        // May pumalya. Para sa: exception at hindi natapos na trabaho. Ginagamit sa: AppLoggerExtensions.Error
        Error
    }
}
