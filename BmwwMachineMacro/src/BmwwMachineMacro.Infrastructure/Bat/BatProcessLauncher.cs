using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Infrastructure.Bat
{
    /// <summary>
    /// Starts a BAT file with cmd.exe: no window, output and errors redirected into the app
    /// log, and the BAT's own folder as the working folder. The BAT is called as
    /// <c>script "settings.ini" "stop file"</c>. The input is not redirected, because
    /// commands such as timeout do not work when it is.
    /// </summary>
    public sealed class BatProcessLauncher : IBatProcessLauncher
    {
        private const string DefaultShell = "cmd.exe";
        private const int MaxLoggedLineLength = 500;

        private readonly IAppLogger _logger;

        /// <summary>Creates the launcher.</summary>
        /// <param name="logger">Receives the output of the BAT.</param>
        public BatProcessLauncher(IAppLogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _logger = logger;
        }

        /// <inheritdoc />
        public IBatProcess Launch(BatStartInfo startInfo)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException(nameof(startInfo));
            }

            if (!File.Exists(startInfo.ScriptPath))
            {
                throw new BatLaunchException("BAT file not found: " + startInfo.ScriptPath, null);
            }

            DeleteOldStopFile(startInfo.StopFilePath);

            string scriptName = Path.GetFileName(startInfo.ScriptPath);
            Process process = null;

            try
            {
                process = new Process { StartInfo = CreateProcessStartInfo(startInfo) };
                process.OutputDataReceived += (sender, e) => LogLine(scriptName, e.Data, false);
                process.ErrorDataReceived += (sender, e) => LogLine(scriptName, e.Data, true);

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Win32Exception exception)
            {
                DisposeQuietly(process);
                throw new BatLaunchException("Windows could not start " + startInfo.ScriptPath + ": " + exception.Message, exception);
            }
            catch (InvalidOperationException exception)
            {
                DisposeQuietly(process);
                throw new BatLaunchException("Windows could not start " + startInfo.ScriptPath + ": " + exception.Message, exception);
            }

            return new BatProcess(process, startInfo.StopFilePath, _logger);
        }

        private static ProcessStartInfo CreateProcessStartInfo(BatStartInfo startInfo)
        {
            string shell = Environment.GetEnvironmentVariable("ComSpec");
            if (string.IsNullOrWhiteSpace(shell))
            {
                shell = DefaultShell;
            }

            // The extra outer quotes are needed by cmd /c when the command itself starts with a quote.
            string command = "\"\"" + startInfo.ScriptPath + "\" \"" + startInfo.SettingsIniPath + "\" \"" + startInfo.StopFilePath + "\"\"";

            return new ProcessStartInfo(shell, "/d /c " + command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(startInfo.ScriptPath) ?? string.Empty
            };
        }

        private void LogLine(string scriptName, string line, bool isError)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            string text = line.Length > MaxLoggedLineLength ? line.Substring(0, MaxLoggedLineLength) : line;
            string message = "[" + scriptName + "] " + text;

            if (isError)
            {
                _logger.Warn(message);
            }
            else
            {
                _logger.Info(message);
            }
        }

        private void DeleteOldStopFile(string stopFilePath)
        {
            try
            {
                File.Delete(stopFilePath);
            }
            catch (IOException exception)
            {
                _logger.Warn("Old stop file could not be deleted (" + stopFilePath + "): " + exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.Warn("Old stop file could not be deleted (" + stopFilePath + "): " + exception.Message);
            }
        }

        private static void DisposeQuietly(Process process)
        {
            if (process != null)
            {
                process.Dispose();
            }
        }
    }
}
