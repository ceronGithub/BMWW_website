using System;
using System.IO;
using BmwwMachineMacro.Core.Bat;

namespace BmwwMachineMacro.Infrastructure.Bat
{
    /// <summary>
    /// A lock held by keeping a lock file open with no sharing. Windows frees it when the
    /// app closes or crashes, and the file is deleted when it is released.
    /// </summary>
    public sealed class FileInstanceLock : IInstanceLock
    {
        private readonly FileStream _stream;

        /// <summary>Creates the lock around the open lock file.</summary>
        /// <param name="stream">The lock file, opened with no sharing.</param>
        public FileInstanceLock(FileStream stream)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            _stream = stream;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _stream.Dispose();
        }
    }
}
