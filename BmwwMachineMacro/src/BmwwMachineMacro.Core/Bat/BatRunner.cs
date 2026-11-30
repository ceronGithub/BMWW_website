using System;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Starts and stops one BAT file. Only one process runs at a time, and a lock file keeps
    /// other copies of the app from running the same BAT. The process is never left behind:
    /// when it is stopped, or when it exits by itself, the lock is released.
    /// Not thread-safe: ShiftBatSupervisor calls it one call at a time.
    /// </summary>
    public sealed class BatRunner
    {
        private readonly IBatProcessLauncher _launcher;
        private readonly IInstanceLockFactory _lockFactory;
        private readonly IAppLogger _logger;
        private readonly TimeSpan _stopGracePeriod;

        private IBatProcess _process;
        private IInstanceLock _instanceLock;
        private string _scriptPath = string.Empty;

        /// <summary>Creates the runner.</summary>
        /// <param name="launcher">Starts the BAT process.</param>
        /// <param name="lockFactory">Takes the lock file.</param>
        /// <param name="logger">Receives what happens to the process.</param>
        /// <param name="stopGracePeriod">How long the BAT may take to exit by itself; the default is BatRunnerDefaults.StopGraceSeconds.</param>
        public BatRunner(
            IBatProcessLauncher launcher,
            IInstanceLockFactory lockFactory,
            IAppLogger logger,
            TimeSpan? stopGracePeriod = null)
        {
            if (launcher == null)
            {
                throw new ArgumentNullException(nameof(launcher));
            }

            if (lockFactory == null)
            {
                throw new ArgumentNullException(nameof(lockFactory));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            TimeSpan gracePeriod = stopGracePeriod ?? TimeSpan.FromSeconds(BatRunnerDefaults.StopGraceSeconds);
            if (gracePeriod <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(stopGracePeriod), "Grace period must be greater than zero.");
            }

            _launcher = launcher;
            _lockFactory = lockFactory;
            _logger = logger;
            _stopGracePeriod = gracePeriod;
        }

        /// <summary>Gets a value indicating whether a BAT process was started and has not been stopped or noticed as exited.</summary>
        public bool IsRunning
        {
            get { return _process != null; }
        }

        /// <summary>Starts the BAT file.</summary>
        /// <param name="startInfo">Which BAT file, and its settings.ini.</param>
        /// <returns>What happened. It does not throw when the process cannot be started.</returns>
        public BatStartOutcome Start(BatStartInfo startInfo)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException(nameof(startInfo));
            }

            if (_process != null)
            {
                return BatStartOutcome.AlreadyRunning;
            }

            IInstanceLock instanceLock = _lockFactory.TryAcquire(startInfo.LockFilePath);
            if (instanceLock == null)
            {
                _logger.Warn("BAT not started: another copy of the app holds the lock " + startInfo.LockFilePath);
                return BatStartOutcome.LockedByAnotherInstance;
            }

            IBatProcess process;
            try
            {
                process = _launcher.Launch(startInfo);
            }
            catch (BatLaunchException exception)
            {
                instanceLock.Dispose();
                _logger.Error("BAT could not be started: " + startInfo.ScriptPath, exception);
                return BatStartOutcome.LaunchFailed;
            }

            _process = process;
            _instanceLock = instanceLock;
            _scriptPath = startInfo.ScriptPath;
            _logger.Info("BAT started: " + _scriptPath);
            return BatStartOutcome.Started;
        }

        /// <summary>
        /// Checks whether the process ended by itself. If it did, the lock is released and the
        /// runner is ready to start again.
        /// </summary>
        /// <param name="exitCode">The exit code of the process when it ended by itself.</param>
        /// <returns>True when the process had ended by itself; false when it still runs or nothing was started.</returns>
        public bool DetectUnexpectedExit(out int? exitCode)
        {
            exitCode = null;

            if (_process == null || !_process.HasExited)
            {
                return false;
            }

            exitCode = _process.ExitCode;
            _logger.Warn("BAT exited by itself with exit code " + (exitCode.HasValue ? exitCode.Value.ToString() : "unknown") + ": " + _scriptPath);
            Release();
            return true;
        }

        /// <summary>Stops the BAT process and releases the lock. Does nothing when nothing runs.</summary>
        /// <returns>A task that ends when the process is gone. It does not block the caller meanwhile.</returns>
        public async Task StopAsync()
        {
            IBatProcess process = _process;
            IInstanceLock instanceLock = _instanceLock;

            if (process == null)
            {
                return;
            }

            _process = null;
            _instanceLock = null;

            try
            {
                await Task.Run(() => process.Stop(_stopGracePeriod)).ConfigureAwait(false);
                _logger.Info("BAT stopped: " + _scriptPath);
            }
            finally
            {
                process.Dispose();
                instanceLock.Dispose();
            }
        }

        private void Release()
        {
            IBatProcess process = _process;
            IInstanceLock instanceLock = _instanceLock;

            _process = null;
            _instanceLock = null;

            process.Dispose();
            instanceLock.Dispose();
        }
    }
}
