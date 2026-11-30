namespace BmwwMachineMacro.Core.Paths
{
    /// <summary>
    /// Why a path is Connected or Not connected (spec A1, section 4).
    /// </summary>
    public enum PathCheckReason
    {
        /// <summary>The folder exists and can be written to.</summary>
        Connected,

        /// <summary>The user has not typed the path.</summary>
        Blank,

        /// <summary>The folder does not exist or cannot be reached.</summary>
        NotFound,

        /// <summary>The folder exists but cannot be written to.</summary>
        NotWritable,

        /// <summary>The folder did not answer in time (for example a network drive that is down).</summary>
        TimedOut
    }
}
