using System;
using System.IO;
using System.Security;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Paths;

namespace BmwwMachineMacro.Infrastructure.Paths
{
    /// <summary>
    /// Looks at real folders. "Can write" is proven by creating a small test file in the
    /// folder and deleting it, because folder permissions alone do not show whether a
    /// network share accepts writes.
    /// </summary>
    public sealed class WindowsDirectoryProbe : IDirectoryProbe
    {
        private const string TestFilePrefix = ".bmww_write_test_";
        private const string TestFileExtension = ".tmp";

        private readonly IAppLogger _logger;

        /// <summary>Creates the probe.</summary>
        /// <param name="logger">Receives the reason when a folder cannot be written to.</param>
        public WindowsDirectoryProbe(IAppLogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        /// <inheritdoc />
        public bool DirectoryExists(string path)
        {
            return Directory.Exists(path);
        }

        /// <inheritdoc />
        public bool CanWriteTo(string path)
        {
            string testFilePath;

            try
            {
                testFilePath = Path.Combine(path, TestFilePrefix + Guid.NewGuid().ToString("N") + TestFileExtension);
                using (File.Create(testFilePath))
                {
                }
            }
            catch (IOException exception)
            {
                return LogNotWritable(path, exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                return LogNotWritable(path, exception);
            }
            catch (SecurityException exception)
            {
                return LogNotWritable(path, exception);
            }
            catch (ArgumentException exception)
            {
                return LogNotWritable(path, exception);
            }
            catch (NotSupportedException exception)
            {
                return LogNotWritable(path, exception);
            }

            DeleteTestFile(testFilePath);
            return true;
        }

        // The write worked, so the folder is writable. A test file that cannot be
        // deleted is only logged; it must not turn Connected into Not connected.
        private void DeleteTestFile(string testFilePath)
        {
            try
            {
                File.Delete(testFilePath);
            }
            catch (IOException exception)
            {
                _logger.Warn("Could not delete the write test file '" + testFilePath + "': " + exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.Warn("Could not delete the write test file '" + testFilePath + "': " + exception.Message);
            }
        }

        private bool LogNotWritable(string path, Exception exception)
        {
            _logger.Warn("Cannot write to '" + path + "': " + exception.Message);
            return false;
        }
    }
}
