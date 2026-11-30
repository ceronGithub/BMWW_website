// FILE     : IAppLogger.cs
// PURPOSE  : Kontrata ng logger; ang buong app ay dito lang umaasa, hindi sa file.
// DEPENDS  : LogLevel
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;

namespace SliderLapping.Core.Logging
{
    /// <summary>Nagsusulat ng mga pangyayari sa log; walang alam sa file o screen.</summary>
    /// <remarks>
    /// Used by: AppLoggerExtensions, GlobalExceptionHandler, App.
    /// Uses: LogLevel.
    /// </remarks>
    public interface IAppLogger
    {
        /// <summary>Nagsusulat ng isang entry sa log.</summary>
        /// <param name="level">Bigat ng entry: Info, Warning, o Error.</param>
        /// <param name="message">Maikling paliwanag; hindi dapat null.</param>
        /// <param name="exception">Opsyonal. Kapag meron, isinasama ang buong detalye sa log lang, hindi sa screen.</param>
        /// <remarks>Called by: AppLoggerExtensions.Info, Warning, Error. Calls: wala (implementasyon ang bahala).</remarks>
        void Log(LogLevel level, string message, Exception exception = null);
    }
}
