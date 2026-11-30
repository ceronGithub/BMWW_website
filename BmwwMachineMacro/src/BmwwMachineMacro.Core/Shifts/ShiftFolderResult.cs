namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// The result of preparing the shift folder in the Saving path and the Server path.
    /// </summary>
    public sealed class ShiftFolderResult
    {
        /// <summary>Creates the result.</summary>
        /// <param name="folderName">The shift folder name, for example 2026-11-26_night.</param>
        /// <param name="savingFolderPath">Full path in the Saving path.</param>
        /// <param name="savingOutcome">What happened in the Saving path.</param>
        /// <param name="serverFolderPath">Full path in the Server path; blank when the server path is blank.</param>
        /// <param name="serverOutcome">What happened in the Server path.</param>
        public ShiftFolderResult(
            string folderName,
            string savingFolderPath,
            ShiftFolderOutcome savingOutcome,
            string serverFolderPath,
            ShiftFolderOutcome serverOutcome)
        {
            FolderName = folderName;
            SavingFolderPath = savingFolderPath;
            SavingOutcome = savingOutcome;
            ServerFolderPath = serverFolderPath;
            ServerOutcome = serverOutcome;
        }

        /// <summary>Gets the shift folder name.</summary>
        public string FolderName { get; }

        /// <summary>Gets the full path of the folder in the Saving path.</summary>
        public string SavingFolderPath { get; }

        /// <summary>Gets what happened in the Saving path.</summary>
        public ShiftFolderOutcome SavingOutcome { get; }

        /// <summary>Gets the full path of the folder in the Server path.</summary>
        public string ServerFolderPath { get; }

        /// <summary>Gets what happened in the Server path.</summary>
        public ShiftFolderOutcome ServerOutcome { get; }
    }
}
