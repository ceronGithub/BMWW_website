using System;
using System.IO;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Infrastructure.Bat
{
    /// <summary>
    /// Takes the lock by opening the lock file with no sharing. A second copy of the app that
    /// tries the same file gets nothing back.
    /// </summary>
    public sealed class FileInstanceLockFactory : IInstanceLockFactory
    {
        private const int NoBufferSize = 1;

        private readonly IAppLogger _logger;

        /// <summary>Creates the factory.</summary>
        /// <param name="logger">Receives the reason when the lock cannot be taken.</param>
        public FileInstanceLockFactory(IAppLogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        /// <inheritdoc />
        public IInstanceLock TryAcquire(string lockFilePath)
        {
            if (string.IsNullOrWhiteSpace(lockFilePath))
            {
                throw new ArgumentException("Lock file path is required.", nameof(lockFilePath));
            }

            try
            {
                string folder = Path.GetDirectoryName(lockFilePath);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                var stream = new FileStream(
                    lockFilePath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    NoBufferSize,
                    FileOptions.DeleteOnClose);

                return new FileInstanceLock(stream);
            }
            catch (IOException exception)
            {
                _logger.Warn("Lock not taken (" + lockFilePath + "): " + exception.Message);
                return null;
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.Warn("Lock not taken (" + lockFilePath + "): " + exception.Message);
                return null;
            }
        }
    }
}
