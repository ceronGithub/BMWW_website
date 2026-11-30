// FILE     : AppLoggerExtensions.cs
// PURPOSE  : Maiikling tawag (Info, Warning, Error) sa ibabaw ng IAppLogger.Log.
// DEPENDS  : IAppLogger, LogLevel
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;

namespace SliderLapping.Core.Logging
{
    /// <summary>Mga extension method para mas maikli ang pag-log.</summary>
    /// <remarks>
    /// Used by: App, GlobalExceptionHandler, mga tests.
    /// Uses: IAppLogger, LogLevel.
    /// </remarks>
    public static class AppLoggerExtensions
    {
        /// <summary>Nagla-log ng normal na pangyayari.</summary>
        /// <param name="logger">Ang logger; hindi dapat null.</param>
        /// <param name="message">Paliwanag ng pangyayari.</param>
        /// <remarks>Called by: App.OnStartup. Calls: IAppLogger.Log.</remarks>
        public static void Info(this IAppLogger logger, string message)
        {
            logger.Log(LogLevel.Info, message);
        }

        /// <summary>Nagla-log ng babala (tuloy pa rin ang trabaho).</summary>
        /// <param name="logger">Ang logger; hindi dapat null.</param>
        /// <param name="message">Paliwanag ng babala.</param>
        /// <remarks>Called by: (gagamitin sa susunod na tasks). Calls: IAppLogger.Log.</remarks>
        public static void Warning(this IAppLogger logger, string message)
        {
            logger.Log(LogLevel.Warning, message);
        }

        /// <summary>Nagla-log ng pagkabigo, kasama ang exception kung meron.</summary>
        /// <param name="logger">Ang logger; hindi dapat null.</param>
        /// <param name="message">Paliwanag ng pagkabigo.</param>
        /// <param name="exception">Opsyonal na exception; buong detalye ang isusulat.</param>
        /// <remarks>Called by: GlobalExceptionHandler. Calls: IAppLogger.Log.</remarks>
        public static void Error(this IAppLogger logger, string message, Exception exception = null)
        {
            logger.Log(LogLevel.Error, message, exception);
        }
    }
}
