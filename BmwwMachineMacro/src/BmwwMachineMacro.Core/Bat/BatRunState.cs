namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// What the BAT process is doing, as the user sees it (spec A1, section 6).
    /// </summary>
    public enum BatRunState
    {
        /// <summary>Not running: not started yet, the shift ended, or the process exited.</summary>
        NotRunning = 0,

        /// <summary>The BAT process is running.</summary>
        Running = 1,

        /// <summary>Stopped by the user. It stays so until the next shift starts or the user starts it again.</summary>
        StoppedManually = 2
    }
}
