using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Infrastructure.Bat;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class BatProcessLauncherTests : IDisposable
    {
        private const int WaitMilliseconds = 10000;

        private readonly string _folder;
        private readonly RecordingAppLogger _logger = new RecordingAppLogger();

        public BatProcessLauncherTests()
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
        public void Launch_MissingScript_ThrowsBatLaunchException()
        {
            var launcher = new BatProcessLauncher(_logger);
            var info = new BatStartInfo(Path.Combine(_folder, "missing.bat"), Path.Combine(_folder, "settings.ini"));

            Assert.Throws<BatLaunchException>(() => launcher.Launch(info));
        }

        [Fact]
        public void Constructor_NullLogger_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new BatProcessLauncher(null));
        }

        [WindowsOnlyFact]
        public void Launch_BatThatExitsOnItsOwn_WritesItsOutputToTheLogAndReportsTheExitCode()
        {
            BatStartInfo info = CreateScript("@echo off\r\necho hello from the bat\r\nexit /b 7\r\n");
            var launcher = new BatProcessLauncher(_logger);

            using (IBatProcess process = launcher.Launch(info))
            {
                WaitUntil(() => process.HasExited && HasLoggedHello());

                Assert.True(process.HasExited);
                Assert.Equal(7, process.ExitCode);
                Assert.True(HasLoggedHello());
            }
        }

        [WindowsOnlyFact]
        public void Stop_BatThatWatchesTheStopFile_ExitsByItselfWithCodeZero()
        {
            BatStartInfo info = CreateScript(
                "@echo off\r\n:loop\r\nif exist \"%~2\" exit /b 0\r\nping -n 2 127.0.0.1 >nul\r\ngoto loop\r\n");
            var launcher = new BatProcessLauncher(_logger);

            using (IBatProcess process = launcher.Launch(info))
            {
                Assert.False(process.HasExited);

                process.Stop(TimeSpan.FromSeconds(10));

                Assert.True(process.HasExited);
                Assert.Equal(0, process.ExitCode);
            }

            Assert.False(File.Exists(info.StopFilePath));
        }

        [WindowsOnlyFact]
        public void Stop_BatThatIgnoresTheStopFile_IsEndedByForceAfterTheGracePeriod()
        {
            BatStartInfo info = CreateScript("@echo off\r\n:loop\r\nping -n 2 127.0.0.1 >nul\r\ngoto loop\r\n");
            var launcher = new BatProcessLauncher(_logger);

            using (IBatProcess process = launcher.Launch(info))
            {
                process.Stop(TimeSpan.FromSeconds(1));

                Assert.True(process.HasExited);
            }

            Assert.True(_logger.Messages.Any(message => message.StartsWith("WARN") && message.Contains("by force")));
        }

        [WindowsOnlyFact]
        public void Launch_OldStopFileLeftBehind_IsDeletedSoTheNewBatKeepsRunning()
        {
            BatStartInfo info = CreateScript(
                "@echo off\r\n:loop\r\nif exist \"%~2\" exit /b 0\r\nping -n 2 127.0.0.1 >nul\r\ngoto loop\r\n");
            File.WriteAllText(info.StopFilePath, string.Empty);
            var launcher = new BatProcessLauncher(_logger);

            using (IBatProcess process = launcher.Launch(info))
            {
                System.Threading.Thread.Sleep(1500);

                Assert.False(process.HasExited);

                process.Stop(TimeSpan.FromSeconds(10));
            }
        }

        private bool HasLoggedHello()
        {
            return _logger.Messages.Any(message => message.Contains("hello from the bat"));
        }

        private BatStartInfo CreateScript(string content)
        {
            string scriptPath = Path.Combine(_folder, "test script.bat");
            File.WriteAllText(scriptPath, content);
            return new BatStartInfo(scriptPath, Path.Combine(_folder, "settings.ini"));
        }

        private static void WaitUntil(Func<bool> condition)
        {
            var timer = Stopwatch.StartNew();
            while (!condition() && timer.ElapsedMilliseconds < WaitMilliseconds)
            {
                System.Threading.Thread.Sleep(100);
            }
        }
    }
}
