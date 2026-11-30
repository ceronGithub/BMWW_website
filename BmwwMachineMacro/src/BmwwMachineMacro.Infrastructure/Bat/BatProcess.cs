using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Infrastructure.Bat
{
    /// <summary>
    /// A running BAT process (cmd.exe running the BAT file). It is stopped in two steps: the
    /// stop file asks the BAT to exit, and if it is still running after the grace period,
    /// the whole process tree is ended (taskkill), so no child process is left behind.
    /// </summary>
    public sealed class BatProcess : IBatProcess
    {
        private const int KillWaitMilliseconds = 10000;

        private readonly Process _process;
        private readonly string _stopFilePath;
        private readonly IAppLogger _logger;

        /// <summary>Creates the wrapper around a started process.</summary>
        /// <param name="process">The started cmd.exe process, with its output being read.</param>
        /// <param name="stopFilePath">The stop file the BAT watches.</param>
        /// <param name="logger">Receives what happens while stopping.</param>
        public BatProcess(Process process, string stopFilePath, IAppLogger logger)
        {
            if (process == null)
            {
                throw new ArgumentNullException(nameof(process));
            }

            if (string.IsNullOrWhiteSpace(stopFilePath))
            {
                throw new ArgumentException("Stop file path is required.", nameof(stopFilePath));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _process = process;
            _stopFilePath = stopFilePath;
            _logger = logger;
        }

        /// <inheritdoc />
        public bool HasExited
        {
            get { return _process.HasExited; }
        }

        /// <inheritdoc />
        public int? ExitCode
        {
            get { return _process.HasExited ? (int?)_process.ExitCode : null; }
        }

        /// <inheritdoc />
        public void Stop(TimeSpan gracePeriod)
        {
            if (!_process.HasExited)
            {
                AskToExit();

                if (!_process.WaitForExit((int)gracePeriod.TotalMilliseconds))
                {
                    _logger.Warn("The BAT did not exit within " + gracePeriod.TotalSeconds + " seconds. Ending it by force.");
                    EndByForce();
                }
            }

            DeleteStopFile();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                _process.CancelOutputRead();
                _process.CancelErrorRead();
            }
            catch (InvalidOperationException)
            {
                // The output was not being read (anymore); nothing to cancel.
            }

            _process.Dispose();
        }

        private void AskToExit()
        {
            try
            {
                File.WriteAllText(_stopFilePath, string.Empty);
            }
            catch (IOException exception)
            {
                _logger.Warn("Stop file could not be written (" + _stopFilePath + "): " + exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.Warn("Stop file could not be written (" + _stopFilePath + "): " + exception.Message);
            }
        }

        private void DeleteStopFile()
        {
            try
            {
                File.Delete(_stopFilePath);
            }
            catch (IOException exception)
            {
                _logger.Warn("Stop file could not be deleted (" + _stopFilePath + "): " + exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.Warn("Stop file could not be deleted (" + _stopFilePath + "): " + exception.Message);
            }
        }

        private void EndByForce()
        {
            try
            {
                var taskKill = new ProcessStartInfo("taskkill", "/PID " + _process.Id + " /T /F")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using (Process killer = Process.Start(taskKill))
                {
                    killer.WaitForExit(KillWaitMilliseconds);
                }
            }
            catch (Win32Exception exception)
            {
                _logger.Warn("taskkill could not run: " + exception.Message);
            }

            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill();
                }

                _process.WaitForExit(KillWaitMilliseconds);
            }
            catch (InvalidOperationException exception)
            {
                _logger.Warn("The BAT process could not be ended: " + exception.Message);
            }
            catch (Win32Exception exception)
            {
                _logger.Warn("The BAT process could not be ended: " + exception.Message);
            }
        }
    }
}
