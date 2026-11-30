using System;
using System.IO;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Settings;

namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// Makes the shift folder in the Saving path and in the Server path at the start of a
    /// shift (spec A1, section 7). When the Server path is Not connected, only the Saving
    /// path folder is made; server-sync.bat makes the server folder when the connection returns.
    /// </summary>
    public sealed class ShiftFolderService
    {
        private readonly IDirectoryCreator _directoryCreator;
        private readonly IAppLogger _logger;

        /// <summary>Creates the service.</summary>
        /// <param name="directoryCreator">Makes the folders.</param>
        /// <param name="logger">Receives the result of each folder.</param>
        public ShiftFolderService(IDirectoryCreator directoryCreator, IAppLogger logger)
        {
            if (directoryCreator == null)
            {
                throw new ArgumentNullException(nameof(directoryCreator));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _directoryCreator = directoryCreator;
            _logger = logger;
        }

        /// <summary>Makes the shift folder in both paths.</summary>
        /// <param name="period">The shift that is starting.</param>
        /// <param name="paths">The Saving path and the Server path.</param>
        /// <param name="isServerConnected">Whether the Server path passed its last check.</param>
        /// <returns>What happened in each path. It does not throw when a folder cannot be made.</returns>
        public ShiftFolderResult Prepare(ShiftPeriod period, PathSettings paths, bool isServerConnected)
        {
            if (period == null)
            {
                throw new ArgumentNullException(nameof(period));
            }

            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            string folderName = ShiftFolderName.Build(period);
            string savingFolderPath = Combine(paths.SavingPath, folderName);
            string serverFolderPath = Combine(paths.ServerPath, folderName);

            ShiftFolderOutcome savingOutcome = MakeFolder("Saving path", savingFolderPath);

            ShiftFolderOutcome serverOutcome = isServerConnected
                ? MakeFolder("Server path", serverFolderPath)
                : SkipFolder(serverFolderPath);

            return new ShiftFolderResult(folderName, savingFolderPath, savingOutcome, serverFolderPath, serverOutcome);
        }

        private ShiftFolderOutcome MakeFolder(string label, string folderPath)
        {
            if (folderPath.Length == 0)
            {
                _logger.Warn("Shift folder not made: the " + label + " is blank.");
                return ShiftFolderOutcome.Failed;
            }

            if (!_directoryCreator.TryCreateDirectory(folderPath))
            {
                _logger.Warn("Shift folder could not be made in the " + label + ": " + folderPath);
                return ShiftFolderOutcome.Failed;
            }

            _logger.Info("Shift folder ready in the " + label + ": " + folderPath);
            return ShiftFolderOutcome.Ready;
        }

        private ShiftFolderOutcome SkipFolder(string folderPath)
        {
            _logger.Warn("Server path is not connected. Shift folder left for server-sync: " + folderPath);
            return ShiftFolderOutcome.SkippedNotConnected;
        }

        private static string Combine(string parentPath, string folderName)
        {
            return string.IsNullOrWhiteSpace(parentPath) ? string.Empty : Path.Combine(parentPath, folderName);
        }
    }
}
