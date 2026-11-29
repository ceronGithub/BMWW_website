using System;

namespace BmwwMachineMacro.Core.Logging
{
    /// <summary>
    /// Writes messages to the app log. Implementations must never throw.
    /// </summary>
    public interface IAppLogger
    {
        /// <summary>Logs a normal event.</summary>
        /// <param name="message">What happened.</param>
        void Info(string message);

        /// <summary>Logs something unexpected that the app can recover from.</summary>
        /// <param name="message">What happened.</param>
        void Warn(string message);

        /// <summary>Logs a failure with its full details.</summary>
        /// <param name="message">What failed.</param>
        /// <param name="exception">The exception, if there is one.</param>
        void Error(string message, Exception exception = null);
    }
}
