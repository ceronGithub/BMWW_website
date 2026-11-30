using System;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// One BAT process that was started. Dispose releases the handle; it does not stop the process.
    /// </summary>
    public interface IBatProcess : IDisposable
    {
        /// <summary>Gets a value indicating whether the process has ended.</summary>
        bool HasExited { get; }

        /// <summary>Gets the exit code, or null while the process is still running.</summary>
        int? ExitCode { get; }

        /// <summary>
        /// Stops the process: first politely (the stop file), and by force when it is still
        /// running after the grace period. It blocks until the process is gone, so call it
        /// from a background task. It must not throw.
        /// </summary>
        /// <param name="gracePeriod">How long to wait for the process to exit by itself.</param>
        void Stop(TimeSpan gracePeriod);
    }
}
