using System;
using System.Threading;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Shifts;
using BmwwMachineMacro.Core.Time;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Decides when the BAT runs (spec A1, section 6). It starts the BAT at the start of a
    /// shift and stops it at the end; it starts again for the next shift, because each
    /// shift has its own settings.ini and shift folder. A manual Stop lasts until the next
    /// shift starts. A manual Start works at any time. When the BAT cannot start or exits by
    /// itself, it tries again after a delay, not on every tick.
    /// Call <see cref="TickAsync"/> from a timer. All methods are async, one at a time, so
    /// they never block the screen. Create a new supervisor when the shift times change.
    /// </summary>
    public sealed class ShiftBatSupervisor
    {
        private const string NoShiftKey = "none";

        private readonly ShiftEngine _shiftEngine;
        private readonly BatRunner _runner;
        private readonly IBatStartPreparer _preparer;
        private readonly IClock _clock;
        private readonly IAppLogger _logger;
        private readonly TimeSpan _restartDelay;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        private string _lastSeenShiftKey;
        private string _runningShiftKey;
        private string _manualStopShiftKey;
        private DateTime _nextAutoStartAt = DateTime.MinValue;
        private BatProblem _problem = BatProblem.None;
        private string _problemDetail = string.Empty;

        /// <summary>Creates the supervisor.</summary>
        /// <param name="shiftEngine">Tells which shift is running.</param>
        /// <param name="runner">Starts and stops the BAT.</param>
        /// <param name="preparer">Gets everything ready before each start.</param>
        /// <param name="clock">Gives the current time.</param>
        /// <param name="logger">Receives what the supervisor decides.</param>
        /// <param name="restartDelay">Wait before trying again after a failure; the default is BatRunnerDefaults.RestartDelaySeconds.</param>
        public ShiftBatSupervisor(
            ShiftEngine shiftEngine,
            BatRunner runner,
            IBatStartPreparer preparer,
            IClock clock,
            IAppLogger logger,
            TimeSpan? restartDelay = null)
        {
            if (shiftEngine == null)
            {
                throw new ArgumentNullException(nameof(shiftEngine));
            }

            if (runner == null)
            {
                throw new ArgumentNullException(nameof(runner));
            }

            if (preparer == null)
            {
                throw new ArgumentNullException(nameof(preparer));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            TimeSpan delay = restartDelay ?? TimeSpan.FromSeconds(BatRunnerDefaults.RestartDelaySeconds);
            if (delay < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(restartDelay), "Restart delay cannot be negative.");
            }

            _shiftEngine = shiftEngine;
            _runner = runner;
            _preparer = preparer;
            _clock = clock;
            _logger = logger;
            _restartDelay = delay;
        }

        /// <summary>
        /// Looks at the time and does what is needed: starts the BAT for a new shift, stops it
        /// when the shift ended, and notices a BAT that exited. If another call is still busy,
        /// it returns the current status without doing anything.
        /// </summary>
        /// <returns>The status after the tick.</returns>
        public async Task<BatSupervisorStatus> TickAsync()
        {
            if (!await _gate.WaitAsync(0).ConfigureAwait(false))
            {
                return BuildStatus(_shiftEngine.GetCurrent(_clock.Now));
            }

            try
            {
                return await RunTickAsync().ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// Starts the BAT now, at any time, and ends a manual stop. Does nothing when it already runs.
        /// </summary>
        /// <returns>The status after the start; the Problem tells why it could not start.</returns>
        public async Task<BatSupervisorStatus> StartManuallyAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                ShiftPeriod current = _shiftEngine.GetCurrent(_clock.Now);
                NoteShift(KeyOf(current));
                _manualStopShiftKey = null;

                if (!_runner.IsRunning)
                {
                    _logger.Info("Manual start requested.");
                    await TryStartAsync(current).ConfigureAwait(false);
                }

                return BuildStatus(current);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// Stops the BAT by the user's choice. It stays stopped until the next shift starts or
        /// the user starts it again. The time is written to the log.
        /// </summary>
        /// <returns>The status after the stop.</returns>
        public async Task<BatSupervisorStatus> StopManuallyAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                DateTime now = _clock.Now;
                ShiftPeriod current = _shiftEngine.GetCurrent(now);
                string currentKey = KeyOf(current);
                NoteShift(currentKey);

                await StopRunnerAsync().ConfigureAwait(false);
                _manualStopShiftKey = currentKey;
                _problem = BatProblem.None;
                _problemDetail = string.Empty;
                _logger.Info("Stopped manually at " + now.ToString("yyyy-MM-dd HH:mm:ss") + ".");

                return BuildStatus(current);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// Stops the BAT because the app is closing. This is not a manual stop and it is not
        /// remembered. The BAT does not keep running after the app closes.
        /// </summary>
        /// <returns>A task that ends when the BAT is gone.</returns>
        public async Task ShutdownAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                await StopRunnerAsync().ConfigureAwait(false);
                _logger.Info("BAT supervisor shut down.");
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<BatSupervisorStatus> RunTickAsync()
        {
            DateTime now = _clock.Now;
            ShiftPeriod current = _shiftEngine.GetCurrent(now);
            string currentKey = KeyOf(current);

            NoteShift(currentKey);

            string exitedShiftKey = _runningShiftKey;
            int? exitCode;
            if (_runner.DetectUnexpectedExit(out exitCode))
            {
                _runningShiftKey = null;

                // A BAT that ended in an older shift is not a failure of this shift: the new one starts at once.
                if (exitedShiftKey == currentKey)
                {
                    _nextAutoStartAt = now + _restartDelay;
                    _problem = BatProblem.ProcessExited;
                    _problemDetail = exitCode.HasValue ? "Exit code " + exitCode.Value : string.Empty;
                }
            }

            if (_runner.IsRunning && _runningShiftKey != currentKey)
            {
                _logger.Info("The shift changed or ended. Stopping the BAT.");
                await StopRunnerAsync().ConfigureAwait(false);
            }

            if (_manualStopShiftKey != null && _manualStopShiftKey != currentKey)
            {
                _logger.Info("A new shift started. The manual stop is over.");
                _manualStopShiftKey = null;
            }

            bool shouldStart = current != null
                && !_runner.IsRunning
                && _manualStopShiftKey == null
                && now >= _nextAutoStartAt;

            if (shouldStart)
            {
                await TryStartAsync(current).ConfigureAwait(false);
            }

            return BuildStatus(current);
        }

        private async Task TryStartAsync(ShiftPeriod shift)
        {
            BatPreparationResult preparation = await _preparer.PrepareAsync(shift).ConfigureAwait(false);

            if (!preparation.IsReady)
            {
                _logger.Warn("BAT not started, not ready: " + preparation.FailureReason);
                RememberFailure(BatProblem.NotReady, preparation.FailureReason);
                return;
            }

            BatStartOutcome outcome = _runner.Start(preparation.StartInfo);

            switch (outcome)
            {
                case BatStartOutcome.Started:
                    _runningShiftKey = KeyOf(shift);
                    _problem = BatProblem.None;
                    _problemDetail = string.Empty;
                    break;

                case BatStartOutcome.LockedByAnotherInstance:
                    RememberFailure(BatProblem.LockedByAnotherInstance, string.Empty);
                    break;

                case BatStartOutcome.LaunchFailed:
                    RememberFailure(BatProblem.LaunchFailed, string.Empty);
                    break;
            }
        }

        private async Task StopRunnerAsync()
        {
            await _runner.StopAsync().ConfigureAwait(false);
            _runningShiftKey = null;
        }

        private void RememberFailure(BatProblem problem, string detail)
        {
            _problem = problem;
            _problemDetail = detail;
            _nextAutoStartAt = _clock.Now + _restartDelay;
        }

        private void NoteShift(string shiftKey)
        {
            if (shiftKey == _lastSeenShiftKey)
            {
                return;
            }

            _lastSeenShiftKey = shiftKey;
            _nextAutoStartAt = DateTime.MinValue;
            _problem = BatProblem.None;
            _problemDetail = string.Empty;
        }

        private BatSupervisorStatus BuildStatus(ShiftPeriod current)
        {
            BatRunState state = _runner.IsRunning
                ? BatRunState.Running
                : (_manualStopShiftKey != null ? BatRunState.StoppedManually : BatRunState.NotRunning);

            return new BatSupervisorStatus(state, current, _problem, _problemDetail);
        }

        private static string KeyOf(ShiftPeriod shift)
        {
            return shift == null ? NoShiftKey : shift.Kind + "|" + shift.Start.ToString("yyyy-MM-dd HH:mm:ss");
        }
    }
}
