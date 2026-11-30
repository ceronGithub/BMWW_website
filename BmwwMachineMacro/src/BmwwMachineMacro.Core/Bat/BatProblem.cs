namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Why the BAT process is not running when it should be. The screen turns each value
    /// into a friendly message; this layer holds no screen text.
    /// </summary>
    public enum BatProblem
    {
        /// <summary>No problem.</summary>
        None = 0,

        /// <summary>The settings, the paths or the shift folder were not ready, so it could not start.</summary>
        NotReady = 1,

        /// <summary>The BAT process exited by itself.</summary>
        ProcessExited = 2,

        /// <summary>Another copy of the app already runs this BAT file.</summary>
        LockedByAnotherInstance = 3,

        /// <summary>Windows could not start the BAT process.</summary>
        LaunchFailed = 4
    }
}
