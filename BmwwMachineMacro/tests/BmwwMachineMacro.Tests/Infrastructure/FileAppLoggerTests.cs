using System;
using System.IO;
using BmwwMachineMacro.Infrastructure.Logging;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class FileAppLoggerTests : IDisposable
    {
        private readonly string _folder;
        private readonly FakeClock _clock = new FakeClock(new DateTime(2026, 11, 30, 8, 15, 30));

        public FileAppLoggerTests()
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
        public void Info_WritesOneLineToTheFileOfTheDay()
        {
            var logger = new FileAppLogger(_folder, _clock);

            logger.Info("App started.");

            string text = File.ReadAllText(Path.Combine(_folder, "2026-11-30.log"));
            Assert.Contains("2026-11-30 08:15:30 [INFO] App started.", text);
        }

        [Fact]
        public void Error_WritesTheExceptionDetails()
        {
            var logger = new FileAppLogger(_folder, _clock);

            logger.Error("Save failed.", new InvalidOperationException("boom"));

            string text = File.ReadAllText(Path.Combine(_folder, "2026-11-30.log"));
            Assert.Contains("[ERROR] Save failed.", text);
            Assert.Contains("InvalidOperationException", text);
            Assert.Contains("boom", text);
        }

        [Fact]
        public void NewDay_StartsANewFile()
        {
            var logger = new FileAppLogger(_folder, _clock);

            logger.Info("Day one.");
            _clock.Now = new DateTime(2026, 12, 1, 0, 0, 5);
            logger.Warn("Day two.");

            Assert.True(File.Exists(Path.Combine(_folder, "2026-11-30.log")));
            Assert.True(File.Exists(Path.Combine(_folder, "2026-12-01.log")));
        }

        [Fact]
        public void Write_DoesNotThrow_WhenTheFolderCannotBeCreated()
        {
            Directory.CreateDirectory(_folder);
            string fileInsteadOfFolder = Path.Combine(_folder, "not-a-folder");
            File.WriteAllText(fileInsteadOfFolder, "x");
            var logger = new FileAppLogger(fileInsteadOfFolder, _clock);

            Exception thrown = Record.Exception(() => logger.Info("Still running."));

            Assert.Null(thrown);
        }

        [Fact]
        public void Constructor_Throws_WhenFolderIsBlank()
        {
            Assert.Throws<ArgumentException>(() => new FileAppLogger(" ", _clock));
        }
    }
}
