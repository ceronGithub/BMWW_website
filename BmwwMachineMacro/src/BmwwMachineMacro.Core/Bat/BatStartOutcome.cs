namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>The result of asking BatRunner to start the BAT process.</summary>
    public enum BatStartOutcome
    {
        /// <summary>The BAT process was started.</summary>
        Started = 0,

        /// <summary>It was already running, so nothing was started.</summary>
        AlreadyRunning = 1,

        /// <summary>Another copy of the app holds the lock file, so nothing was started.</summary>
        LockedByAnotherInstance = 2,

        /// <summary>Windows could not start the process.</summary>
        LaunchFailed = 3
    }
}
