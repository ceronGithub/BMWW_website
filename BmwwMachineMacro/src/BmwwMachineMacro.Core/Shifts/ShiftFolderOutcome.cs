namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// What happened to one shift folder (spec A1, section 7).
    /// </summary>
    public enum ShiftFolderOutcome
    {
        /// <summary>The folder exists.</summary>
        Ready,

        /// <summary>The folder was not made because the path is Not connected; server-sync.bat makes it later.</summary>
        SkippedNotConnected,

        /// <summary>The folder could not be made.</summary>
        Failed
    }
}
