using System;
using System.IO;
using System.Security;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Shifts;

namespace BmwwMachineMacro.Infrastructure.Shifts
{
    /// <summary>
    /// Creates real folders. A folder that cannot be made is logged with the reason
    /// and reported as false; it never throws.
    /// </summary>
    public sealed class WindowsDirectoryCreator : IDirectoryCreator
    {
        private readonly IAppLogger _logger;

        /// <summary>Creates the folder maker.</summary>
        /// <param name="logger">Receives the reason when a folder cannot be made.</param>
        public WindowsDirectoryCreator(IAppLogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        /// <inheritdoc />
        public bool TryCreateDirectory(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                return Directory.Exists(path);
            }
            catch (IOException exception)
            {
                return LogFailure(path, exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                return LogFailure(path, exception);
            }
            catch (SecurityException exception)
            {
                return LogFailure(path, exception);
            }
            catch (ArgumentException exception)
            {
                return LogFailure(path, exception);
            }
            catch (NotSupportedException exception)
            {
                return LogFailure(path, exception);
            }
        }

        private bool LogFailure(string path, Exception exception)
        {
            _logger.Warn("Cannot create the folder '" + path + "': " + exception.Message);
            return false;
        }
    }
}
