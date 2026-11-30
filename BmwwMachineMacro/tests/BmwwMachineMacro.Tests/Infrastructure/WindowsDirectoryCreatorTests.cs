using System;
using System.IO;
using BmwwMachineMacro.Infrastructure.Shifts;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class WindowsDirectoryCreatorTests : IDisposable
    {
        private readonly string _folder;
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        public WindowsDirectoryCreatorTests()
        {
            _folder = Path.Combine(Path.GetTempPath(), "bmww-tests-" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Fact]
        public void TryCreateDirectory_NewFolderWithParents_IsCreated()
        {
            var creator = new WindowsDirectoryCreator(_logger);
            string path = Path.Combine(_folder, "saving", "2026-11-26_night");

            bool created = creator.TryCreateDirectory(path);

            Assert.True(created);
            Assert.True(Directory.Exists(path));
        }

        [Fact]
        public void TryCreateDirectory_ExistingFolder_IsStillTrue()
        {
            var creator = new WindowsDirectoryCreator(_logger);
            string path = Path.Combine(_folder, "saving");
            creator.TryCreateDirectory(path);

            Assert.True(creator.TryCreateDirectory(path));
        }

        [Fact]
        public void TryCreateDirectory_PathInsideAFile_IsFalseAndLogsTheReason()
        {
            var creator = new WindowsDirectoryCreator(_logger);
            Directory.CreateDirectory(_folder);
            string filePath = Path.Combine(_folder, "afile.txt");
            File.WriteAllText(filePath, "x");

            bool created = creator.TryCreateDirectory(Path.Combine(filePath, "sub"));

            Assert.False(created);
            Assert.Equal(1, _logger.Warnings.Count);
        }

        [Fact]
        public void TryCreateDirectory_PathWithInvalidCharacters_IsFalse()
        {
            var creator = new WindowsDirectoryCreator(_logger);

            Assert.False(creator.TryCreateDirectory(_folder + "\0bad"));
        }

        [Fact]
        public void Constructor_NullLogger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new WindowsDirectoryCreator(null));
        }
    }
}
