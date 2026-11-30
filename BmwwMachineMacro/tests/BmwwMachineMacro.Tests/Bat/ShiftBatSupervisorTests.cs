using System;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Core.Shifts;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Bat
{
    public class ShiftBatSupervisorTests
    {
        private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(30);

        private readonly FakeClock _clock = new FakeClock(new DateTime(2026, 11, 26, 7, 30, 0));
        private readonly FakeBatProcessLauncher _launcher = new FakeBatProcessLauncher();
        private readonly FakeInstanceLockFactory _locks = new FakeInstanceLockFactory();
        private readonly FakeBatStartPreparer _preparer = new FakeBatStartPreparer();
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        [Fact]
        public async Task TickAsync_ShiftIsRunning_StartsTheBatOnce()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());

            BatSupervisorStatus first = await supervisor.TickAsync();
            BatSupervisorStatus second = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, first.State);
            Assert.Equal(BatRunState.Running, second.State);
            Assert.Equal(ShiftKind.Morning, first.CurrentShift.Kind);
            Assert.Equal(1, _launcher.Launched.Count);
            Assert.Equal(1, _preparer.Calls.Count);
            Assert.Equal(ShiftKind.Morning, _preparer.Calls[0].Kind);
        }

        [Fact]
        public async Task TickAsync_BetweenShifts_DoesNotStartTheBat()
        {
            _clock.Now = new DateTime(2026, 11, 26, 16, 0, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithGap());

            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, status.State);
            Assert.Null(status.CurrentShift);
            Assert.Equal(0, _preparer.Calls.Count);
            Assert.Equal(0, _launcher.Launched.Count);
        }

        [Fact]
        public async Task TickAsync_ShiftEnds_StopsTheBat()
        {
            _clock.Now = new DateTime(2026, 11, 26, 10, 0, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithGap());
            await supervisor.TickAsync();
            FakeBatProcess process = _launcher.LastProcess;

            _clock.Now = new DateTime(2026, 11, 26, 14, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, status.State);
            Assert.Equal(1, process.StopCalls.Count);
            Assert.Equal(0, _locks.ActiveLockCount);
        }

        [Fact]
        public async Task TickAsync_OneShiftEndsWhereTheNextStarts_RestartsTheBatForTheNewShift()
        {
            _clock.Now = new DateTime(2026, 11, 26, 18, 59, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            FakeBatProcess morningProcess = _launcher.LastProcess;

            _clock.Now = new DateTime(2026, 11, 26, 19, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(ShiftKind.Night, status.CurrentShift.Kind);
            Assert.Equal(1, morningProcess.StopCalls.Count);
            Assert.Equal(2, _launcher.Launched.Count);
            Assert.Equal(ShiftKind.Night, _preparer.Calls[1].Kind);
        }

        [Fact]
        public async Task TickAsync_NightShiftCrossesMidnight_KeepsTheSameProcess()
        {
            _clock.Now = new DateTime(2026, 11, 26, 23, 30, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();

            _clock.Now = new DateTime(2026, 11, 27, 2, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(1, _launcher.Launched.Count);
            Assert.Equal(0, _launcher.LastProcess.StopCalls.Count);
        }

        [Fact]
        public async Task StopManuallyAsync_StaysStoppedForTheRestOfTheShift()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();

            BatSupervisorStatus stopped = await supervisor.StopManuallyAsync();
            _clock.Now = new DateTime(2026, 11, 26, 12, 0, 0);
            BatSupervisorStatus later = await supervisor.TickAsync();

            Assert.Equal(BatRunState.StoppedManually, stopped.State);
            Assert.Equal(BatRunState.StoppedManually, later.State);
            Assert.Equal(1, _launcher.Launched.Count);
            Assert.Equal(1, _launcher.Processes[0].StopCalls.Count);
        }

        [Fact]
        public async Task StopManuallyAsync_StartsAgainWhenTheNextShiftStarts()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            await supervisor.StopManuallyAsync();

            _clock.Now = new DateTime(2026, 11, 26, 19, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(ShiftKind.Night, status.CurrentShift.Kind);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public async Task StopManuallyAsync_BetweenShifts_StartsAgainWhenTheNextShiftStarts()
        {
            _clock.Now = new DateTime(2026, 11, 26, 16, 0, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithGap());
            await supervisor.StartManuallyAsync();
            BatSupervisorStatus stopped = await supervisor.StopManuallyAsync();

            _clock.Now = new DateTime(2026, 11, 26, 22, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.StoppedManually, stopped.State);
            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public async Task StartManuallyAsync_AfterAManualStop_StartsAtOnce()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            await supervisor.StopManuallyAsync();

            BatSupervisorStatus status = await supervisor.StartManuallyAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public async Task StartManuallyAsync_AlreadyRunning_DoesNotStartASecondProcess()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();

            BatSupervisorStatus status = await supervisor.StartManuallyAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(1, _launcher.Launched.Count);
        }

        [Fact]
        public async Task StartManuallyAsync_BetweenShifts_StartsWithNoShiftAndRestartsForTheNextShift()
        {
            _clock.Now = new DateTime(2026, 11, 26, 16, 0, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithGap());

            BatSupervisorStatus manual = await supervisor.StartManuallyAsync();
            BatSupervisorStatus stillBetween = await supervisor.TickAsync();
            int launchesBetweenShifts = _launcher.Launched.Count;

            _clock.Now = new DateTime(2026, 11, 26, 22, 0, 0);
            BatSupervisorStatus nightStarted = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, manual.State);
            Assert.Null(_preparer.Calls[0]);
            Assert.Equal(BatRunState.Running, stillBetween.State);
            Assert.Equal(1, launchesBetweenShifts);
            Assert.Equal(BatRunState.Running, nightStarted.State);
            Assert.Equal(2, _launcher.Launched.Count);
            Assert.Equal(ShiftKind.Night, _preparer.Calls[1].Kind);
        }

        [Fact]
        public async Task TickAsync_NotReady_ReportsTheReasonAndTriesAgainOnlyAfterTheDelay()
        {
            _preparer.Result = BatPreparationResult.NotReady("Data source 2 is not connected.");
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());

            BatSupervisorStatus first = await supervisor.TickAsync();
            _clock.Now = _clock.Now.AddSeconds(10);
            await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, first.State);
            Assert.Equal(BatProblem.NotReady, first.Problem);
            Assert.Equal("Data source 2 is not connected.", first.ProblemDetail);
            Assert.Equal(1, _preparer.Calls.Count);

            _clock.Now = _clock.Now.AddSeconds(25);
            _preparer.Result = BatPreparationResult.Ready(new BatStartInfo("lot-tracking.bat", "settings.ini"));
            BatSupervisorStatus retried = await supervisor.TickAsync();

            Assert.Equal(2, _preparer.Calls.Count);
            Assert.Equal(BatRunState.Running, retried.State);
            Assert.Equal(BatProblem.None, retried.Problem);
        }

        [Fact]
        public async Task TickAsync_ProcessExitsByItself_ReportsItAndStartsAgainAfterTheDelay()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            _launcher.LastProcess.HasExited = true;
            _launcher.LastProcess.ExitCode = 5;

            BatSupervisorStatus exited = await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, exited.State);
            Assert.Equal(BatProblem.ProcessExited, exited.Problem);
            Assert.Equal("Exit code 5", exited.ProblemDetail);
            Assert.Equal(1, _launcher.Launched.Count);

            _clock.Now = _clock.Now.Add(RestartDelay);
            BatSupervisorStatus restarted = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, restarted.State);
            Assert.Equal(BatProblem.None, restarted.Problem);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public async Task TickAsync_ProcessExitedJustAsTheShiftChanges_StartsTheNewShiftAtOnce()
        {
            _clock.Now = new DateTime(2026, 11, 26, 18, 59, 0);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            _launcher.LastProcess.HasExited = true;

            _clock.Now = new DateTime(2026, 11, 26, 19, 0, 0);
            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.Running, status.State);
            Assert.Equal(BatProblem.None, status.Problem);
            Assert.Equal(2, _launcher.Launched.Count);
        }

        [Fact]
        public async Task TickAsync_LockHeldByAnotherCopy_ReportsTheProblem()
        {
            _locks.HeldElsewhere.Add(new BatStartInfo("lot-tracking.bat", "settings.ini").LockFilePath);
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());

            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, status.State);
            Assert.Equal(BatProblem.LockedByAnotherInstance, status.Problem);
        }

        [Fact]
        public async Task TickAsync_LaunchFails_ReportsTheProblem()
        {
            _launcher.ShouldFail = true;
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());

            BatSupervisorStatus status = await supervisor.TickAsync();

            Assert.Equal(BatRunState.NotRunning, status.State);
            Assert.Equal(BatProblem.LaunchFailed, status.Problem);
        }

        [Fact]
        public async Task TickAsync_AnotherCallIsBusy_ReturnsAtOnceAndStartsOnlyOnce()
        {
            var gate = new TaskCompletionSource<bool>();
            _preparer.Gate = gate;
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());

            Task<BatSupervisorStatus> busyTick = supervisor.TickAsync();
            BatSupervisorStatus skipped = await supervisor.TickAsync();
            gate.SetResult(true);
            BatSupervisorStatus finished = await busyTick;

            Assert.Equal(BatRunState.NotRunning, skipped.State);
            Assert.Equal(BatRunState.Running, finished.State);
            Assert.Equal(1, _preparer.Calls.Count);
            Assert.Equal(1, _launcher.Launched.Count);
        }

        [Fact]
        public async Task ShutdownAsync_Running_StopsTheBatWithoutAManualStop()
        {
            ShiftBatSupervisor supervisor = CreateSupervisor(ShiftSettingsFactory.CreateWithoutGap());
            await supervisor.TickAsync();
            FakeBatProcess process = _launcher.LastProcess;

            await supervisor.ShutdownAsync();
            BatSupervisorStatus status = await supervisor.StartManuallyAsync();

            Assert.Equal(1, process.StopCalls.Count);
            Assert.True(process.IsDisposed);
            Assert.Equal(BatRunState.Running, status.State);
        }

        [Fact]
        public void Constructor_NullDependencies_Throw()
        {
            var engine = new ShiftEngine(ShiftSettingsFactory.CreateWithoutGap());
            var runner = new BatRunner(_launcher, _locks, _logger);

            Assert.Throws<ArgumentNullException>(() => new ShiftBatSupervisor(null, runner, _preparer, _clock, _logger));
            Assert.Throws<ArgumentNullException>(() => new ShiftBatSupervisor(engine, null, _preparer, _clock, _logger));
            Assert.Throws<ArgumentNullException>(() => new ShiftBatSupervisor(engine, runner, null, _clock, _logger));
            Assert.Throws<ArgumentNullException>(() => new ShiftBatSupervisor(engine, runner, _preparer, null, _logger));
            Assert.Throws<ArgumentNullException>(() => new ShiftBatSupervisor(engine, runner, _preparer, _clock, null));
        }

        [Fact]
        public void Constructor_NegativeRestartDelay_Throws()
        {
            var engine = new ShiftEngine(ShiftSettingsFactory.CreateWithoutGap());
            var runner = new BatRunner(_launcher, _locks, _logger);

            Assert.Throws<ArgumentOutOfRangeException>(
                () => new ShiftBatSupervisor(engine, runner, _preparer, _clock, _logger, TimeSpan.FromSeconds(-1)));
        }

        private ShiftBatSupervisor CreateSupervisor(ShiftSettings shifts)
        {
            var runner = new BatRunner(_launcher, _locks, _logger);
            return new ShiftBatSupervisor(new ShiftEngine(shifts), runner, _preparer, _clock, _logger, RestartDelay);
        }
    }
}
