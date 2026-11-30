using System;
using System.IO;
using BmwwMachineMacro.Infrastructure.Paths;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class WindowsDirectoryProbeTests : IDisposable
    {
        private readonly string _folder;
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        public WindowsDirectoryProbeTests()
        {
            _folder = Path.Combine(Path.GetTempPath(), "bmww-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Fact]
        public void DirectoryExists_ExistingFolder_IsTrue()
        {
            var probe = new WindowsDirectoryProbe(_logger);

            Assert.True(probe.DirectoryExists(_folder));
        }

        [Fact]
        public void DirectoryExists_MissingFolder_IsFalse()
        {
            var probe = new WindowsDirectoryProbe(_logger);

            Assert.False(probe.DirectoryExists(Path.Combine(_folder, "missing")));
        }

        [Fact]
        public void CanWriteTo_WritableFolder_IsTrueAndLeavesNoTestFile()
        {
            var probe = new WindowsDirectoryProbe(_logger);

            bool canWrite = probe.CanWriteTo(_folder);

            Assert.True(canWrite);
            Assert.Empty(Directory.GetFileSystemEntries(_folder));
        }

        [Fact]
        public void CanWriteTo_MissingFolder_IsFalseAndLogsTheReason()
        {
            var probe = new WindowsDirectoryProbe(_logger);

            bool canWrite = probe.CanWriteTo(Path.Combine(_folder, "missing"));

            Assert.False(canWrite);
            Assert.Equal(1, _logger.Warnings.Count);
        }

        [Fact]
        public void CanWriteTo_PathWithInvalidCharacters_IsFalse()
        {
            var probe = new WindowsDirectoryProbe(_logger);

            Assert.False(probe.CanWriteTo(_folder + "\0bad"));
        }

        [Fact]
        public void Constructor_NullLogger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new WindowsDirectoryProbe(null));
        }
    }
}
