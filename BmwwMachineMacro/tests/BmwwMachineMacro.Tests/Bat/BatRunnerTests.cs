using System;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Bat
{
    public class BatRunnerTests
    {
        private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(7);

        private readonly FakeBatProcessLauncher _launcher = new FakeBatProcessLauncher();
        private readonly FakeInstanceLockFactory _locks = new FakeInstanceLockFactory();
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        [Fact]
        public void Start_FirstTime_LaunchesTheBatAndHoldsTheLock()
        {
            BatRunner runner = CreateRunner();

            BatStartOutcome outcome = runner.Start(CreateStartInfo());

            Assert.Equal(BatStartOutcome.Started, outcome);
            Assert.True(runner.IsRunning);
            Assert.Equal(1, _launcher.Launched.Count);
            Assert.Equal(1, _locks.ActiveLockCount);
        }

        [Fact]
        public void Start_AlreadyRunning_DoesNotLaunchASecondProcess()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());

            BatStartOutcome outcome = runner.Start(CreateStartInfo());

            Assert.Equal(BatStartOutcome.AlreadyRunning, outcome);
            Assert.Equal(1, _launcher.Launched.Count);
            Assert.Equal(1, _locks.ActiveLockCount);
        }

        [Fact]
        public void Start_LockHeldByAnotherCopy_DoesNotLaunchAndLogsAWarning()
        {
            BatStartInfo info = CreateStartInfo();
            _locks.HeldElsewhere.Add(info.LockFilePath);
            BatRunner runner = CreateRunner();

            BatStartOutcome outcome = runner.Start(info);

            Assert.Equal(BatStartOutcome.LockedByAnotherInstance, outcome);
            Assert.False(runner.IsRunning);
            Assert.Equal(0, _launcher.Launched.Count);
            Assert.Equal(1, _logger.Warnings.Count);
        }

        [Fact]
        public void Start_LaunchFails_ReleasesTheLockAndIsNotRunning()
        {
            _launcher.ShouldFail = true;
            BatRunner runner = CreateRunner();

            BatStartOutcome outcome = runner.Start(CreateStartInfo());

            Assert.Equal(BatStartOutcome.LaunchFailed, outcome);
            Assert.False(runner.IsRunning);
            Assert.Equal(0, _locks.ActiveLockCount);
        }

        [Fact]
        public async Task StopAsync_Running_StopsWithTheGracePeriodAndReleasesEverything()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());
            FakeBatProcess process = _launcher.LastProcess;

            await runner.StopAsync();

            Assert.False(runner.IsRunning);
            Assert.Equal(1, process.StopCalls.Count);
            Assert.Equal(GracePeriod, process.StopCalls[0]);
            Assert.True(process.IsDisposed);
            Assert.Equal(0, _locks.ActiveLockCount);
        }

        [Fact]
        public async Task StopAsync_NothingRunning_DoesNothing()
        {
            BatRunner runner = CreateRunner();

            await runner.StopAsync();

            Assert.False(runner.IsRunning);
            Assert.Equal(0, _launcher.Launched.Count);
        }

        [Fact]
        public async Task Start_AfterStop_CanStartAgain()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());
            await runner.StopAsync();

            BatStartOutcome outcome = runner.Start(CreateStartInfo());

            Assert.Equal(BatStartOutcome.Started, outcome);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public void DetectUnexpectedExit_ProcessEnded_ReturnsTheExitCodeAndReleasesEverything()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());
            FakeBatProcess process = _launcher.LastProcess;
            process.HasExited = true;
            process.ExitCode = 3;

            int? exitCode;
            bool exited = runner.DetectUnexpectedExit(out exitCode);

            Assert.True(exited);
            Assert.Equal(3, exitCode);
            Assert.False(runner.IsRunning);
            Assert.True(process.IsDisposed);
            Assert.Equal(0, _locks.ActiveLockCount);
            Assert.Equal(1, _logger.Warnings.Count);
        }

        [Fact]
        public void DetectUnexpectedExit_StillRunning_IsFalse()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());

            int? exitCode;
            bool exited = runner.DetectUnexpectedExit(out exitCode);

            Assert.False(exited);
            Assert.Null(exitCode);
            Assert.True(runner.IsRunning);
        }

        [Fact]
        public void DetectUnexpectedExit_NothingStarted_IsFalse()
        {
            BatRunner runner = CreateRunner();

            int? exitCode;

            Assert.False(runner.DetectUnexpectedExit(out exitCode));
        }

        [Fact]
        public void Start_AfterTheProcessExitedByItself_CanStartAgain()
        {
            BatRunner runner = CreateRunner();
            runner.Start(CreateStartInfo());
            _launcher.LastProcess.HasExited = true;
            int? exitCode;
            runner.DetectUnexpectedExit(out exitCode);

            BatStartOutcome outcome = runner.Start(CreateStartInfo());

            Assert.Equal(BatStartOutcome.Started, outcome);
        }

        [Fact]
        public void Start_NullStartInfo_Throws()
        {
            BatRunner runner = CreateRunner();

            Assert.Throws<ArgumentNullException>(() => runner.Start(null));
        }

        [Fact]
        public void Constructor_NullDependencies_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new BatRunner(null, _locks, _logger));
            Assert.Throws<ArgumentNullException>(() => new BatRunner(_launcher, null, _logger));
            Assert.Throws<ArgumentNullException>(() => new BatRunner(_launcher, _locks, null));
        }

        [Fact]
        public void Constructor_GracePeriodNotGreaterThanZero_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BatRunner(_launcher, _locks, _logger, TimeSpan.Zero));
        }

        private BatRunner CreateRunner()
        {
            return new BatRunner(_launcher, _locks, _logger, GracePeriod);
        }

        private static BatStartInfo CreateStartInfo()
        {
            return new BatStartInfo("lot-tracking.bat", "settings.ini");
        }
    }
}
