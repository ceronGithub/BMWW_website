using System;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Thrown by IBatProcessLauncher when the BAT process cannot be started
    /// (file missing, access denied, Windows refused to start it).
    /// </summary>
    public sealed class BatLaunchException : Exception
    {
        /// <summary>Creates the exception.</summary>
        /// <param name="message">Why the process could not be started.</param>
        /// <param name="innerException">The error that caused it, if there is one.</param>
        public BatLaunchException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
