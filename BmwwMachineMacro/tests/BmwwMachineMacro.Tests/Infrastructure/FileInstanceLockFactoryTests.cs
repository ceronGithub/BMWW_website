using System;
using System.IO;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Infrastructure.Bat;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class FileInstanceLockFactoryTests : IDisposable
    {
        private readonly string _folder;
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        public FileInstanceLockFactoryTests()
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
        public void TryAcquire_FreeLockFile_ReturnsTheLockAndMakesTheFolder()
        {
            var factory = new FileInstanceLockFactory(_logger);
            string lockPath = Path.Combine(_folder, "config", "lot-tracking.lock");

            using (IInstanceLock instanceLock = factory.TryAcquire(lockPath))
            {
                Assert.NotNull(instanceLock);
                Assert.True(File.Exists(lockPath));
            }
        }

        [Fact]
        public void TryAcquire_AlreadyHeld_ReturnsNullAndLogsAWarning()
        {
            var factory = new FileInstanceLockFactory(_logger);
            string lockPath = Path.Combine(_folder, "lot-tracking.lock");

            using (factory.TryAcquire(lockPath))
            {
                IInstanceLock second = factory.TryAcquire(lockPath);

                Assert.Null(second);
                Assert.Equal(1, _logger.Warnings.Count);
            }
        }

        [Fact]
        public void TryAcquire_AfterTheLockIsReleased_CanBeTakenAgainAndTheFileIsGone()
        {
            var factory = new FileInstanceLockFactory(_logger);
            string lockPath = Path.Combine(_folder, "lot-tracking.lock");
            factory.TryAcquire(lockPath).Dispose();

            Assert.False(File.Exists(lockPath));

            using (IInstanceLock again = factory.TryAcquire(lockPath))
            {
                Assert.NotNull(again);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void TryAcquire_BlankPath_Throws(string lockPath)
        {
            var factory = new FileInstanceLockFactory(_logger);

            Assert.Throws<ArgumentException>(() => factory.TryAcquire(lockPath));
        }

        [Fact]
        public void Constructor_NullLogger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new FileInstanceLockFactory(null));
        }
    }
}
