// FILE     : FileAppLoggerTests.cs
// PURPOSE  : Unit tests ng FileAppLogger (pagsulat, exception, retention, hindi nagtatapon).
// DEPENDS  : FileAppLogger, FakeClock, TemporaryDirectory
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.IO;
using SliderLapping.Core.Logging;
using SliderLapping.Infrastructure.Logging;
using SliderLapping.Tests.Support;
using Xunit;

namespace SliderLapping.Tests.Logging
{
    /// <summary>Mga test ng FileAppLogger.</summary>
    /// <remarks>
    /// Used by: test runner.
    /// Uses: FileAppLogger, FakeClock, TemporaryDirectory.
    /// </remarks>
    public sealed class FileAppLoggerTests : IDisposable
    {
        // Nakapirming oras ng test. Para sa: tiyak na timestamp at retention. Ginagamit sa: lahat ng test dito
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 1, 14, 3, 22);

        // Pansamantalang folder. Para sa: lugar ng log sa test. Ginagamit sa: lahat ng test dito
        private readonly TemporaryDirectory _temporaryDirectory = new TemporaryDirectory();

        // Fake na orasan. Para sa: kontroladong oras. Ginagamit sa: lahat ng test dito
        private readonly FakeClock _clock = new FakeClock { Now = FixedNow };

        /// <summary>Binubura ang pansamantalang folder.</summary>
        /// <remarks>Called by: xUnit. Calls: TemporaryDirectory.Dispose.</remarks>
        public void Dispose()
        {
            _temporaryDirectory.Dispose();
        }

        /// <summary>Dapat nakasulat ang entry sa file na ipinangalan sa petsa.</summary>
        [Fact]
        public void Log_WritesEntryToFileNamedForToday()
        {
            var logger = new FileAppLogger(_temporaryDirectory.FullPath, _clock, 30);

            logger.Info("hello");

            string expectedPath = Path.Combine(_temporaryDirectory.FullPath, "SliderLapping_2026-12-01.log");
            Assert.True(File.Exists(expectedPath));
            Assert.Contains("2026-12-01 14:03:22 [INFO] hello", File.ReadAllText(expectedPath));
        }

        /// <summary>Dapat kasama sa file ang detalye ng exception.</summary>
        [Fact]
        public void Log_WithException_AppendsExceptionDetails()
        {
            var logger = new FileAppLogger(_temporaryDirectory.FullPath, _clock, 30);

            logger.Error("failed", new InvalidOperationException("boom"));

            string content = File.ReadAllText(Path.Combine(_temporaryDirectory.FullPath, "SliderLapping_2026-12-01.log"));
            Assert.Contains("[ERROR] failed", content);
            Assert.Contains("InvalidOperationException", content);
            Assert.Contains("boom", content);
        }

        /// <summary>Dapat mabura ang lumang log at manatili ang bago at ang hindi sa atin.</summary>
        [Fact]
        public void Constructor_DeletesOnlyLogFilesOlderThanRetention()
        {
            string oldFile = Path.Combine(_temporaryDirectory.FullPath, "SliderLapping_2026-10-01.log");
            string recentFile = Path.Combine(_temporaryDirectory.FullPath, "SliderLapping_2026-11-30.log");
            string unrelatedFile = Path.Combine(_temporaryDirectory.FullPath, "SliderLapping_notes.log");
            File.WriteAllText(oldFile, "old");
            File.WriteAllText(recentFile, "recent");
            File.WriteAllText(unrelatedFile, "other");

            _ = new FileAppLogger(_temporaryDirectory.FullPath, _clock, 30);

            Assert.False(File.Exists(oldFile));
            Assert.True(File.Exists(recentFile));
            Assert.True(File.Exists(unrelatedFile));
        }

        /// <summary>Hindi dapat magtapon ang logger kapag hindi magawa ang folder; itinatala ang dahilan.</summary>
        [Fact]
        public void Log_WhenDirectoryCannotBeCreated_DoesNotThrowAndRecordsError()
        {
            string blockedPath = Path.Combine(_temporaryDirectory.FullPath, "blocked");
            File.WriteAllText(blockedPath, "this is a file, not a folder");
            var logger = new FileAppLogger(blockedPath, _clock, 30);

            logger.Info("hello");

            Assert.False(string.IsNullOrEmpty(logger.LastWriteError));
        }

        /// <summary>Dapat tanggihan ang retention na mas mababa sa 1.</summary>
        [Fact]
        public void Constructor_WithRetentionBelowOne_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new FileAppLogger(_temporaryDirectory.FullPath, _clock, 0));
        }
    }
}
