using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using BmwwMachineMacro.Core.Logging;
using BmwwMachineMacro.Core.Time;

namespace BmwwMachineMacro.Infrastructure.Logging
{
    /// <summary>
    /// Writes the app log to a text file, one file per day (yyyy-MM-dd.log).
    /// Line format: yyyy-MM-dd HH:mm:ss [LEVEL] message.
    /// If the log cannot be written, the app keeps running.
    /// </summary>
    public sealed class FileAppLogger : IAppLogger
    {
        private const string FileNameFormat = "yyyy-MM-dd";
        private const string FileExtension = ".log";
        private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";
        private const string InfoLevel = "INFO";
        private const string WarnLevel = "WARN";
        private const string ErrorLevel = "ERROR";

        private static readonly Encoding FileEncoding = new UTF8Encoding(false);

        private readonly string _logsFolder;
        private readonly IClock _clock;
        private readonly object _writeLock = new object();

        /// <summary>Creates the logger.</summary>
        /// <param name="logsFolder">Folder where the daily log files are written.</param>
        /// <param name="clock">Clock used for the timestamp and the file name.</param>
        public FileAppLogger(string logsFolder, IClock clock)
        {
            if (string.IsNullOrWhiteSpace(logsFolder))
            {
                throw new ArgumentException("Logs folder is required.", nameof(logsFolder));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _logsFolder = logsFolder;
            _clock = clock;
        }

        /// <inheritdoc />
        public void Info(string message)
        {
            Write(InfoLevel, message, null);
        }

        /// <inheritdoc />
        public void Warn(string message)
        {
            Write(WarnLevel, message, null);
        }

        /// <inheritdoc />
        public void Error(string message, Exception exception = null)
        {
            Write(ErrorLevel, message, exception);
        }

        private void Write(string level, string message, Exception exception)
        {
            DateTime now = _clock.Now;
            string text = BuildText(now, level, message, exception);

            try
            {
                lock (_writeLock)
                {
                    Directory.CreateDirectory(_logsFolder);
                    string fileName = now.ToString(FileNameFormat, CultureInfo.InvariantCulture) + FileExtension;
                    File.AppendAllText(Path.Combine(_logsFolder, fileName), text, FileEncoding);
                }
            }
            catch (IOException ioException)
            {
                ReportWriteFailure(ioException);
            }
            catch (UnauthorizedAccessException accessException)
            {
                ReportWriteFailure(accessException);
            }
        }

        private static string BuildText(DateTime now, string level, string message, Exception exception)
        {
            var builder = new StringBuilder();
            builder.Append(now.ToString(TimestampFormat, CultureInfo.InvariantCulture));
            builder.Append(" [").Append(level).Append("] ");
            builder.AppendLine(message ?? string.Empty);

            if (exception != null)
            {
                builder.AppendLine(exception.ToString());
            }

            return builder.ToString();
        }

        // The log itself failed, so there is nowhere else to log. Trace is the last resort.
        private static void ReportWriteFailure(Exception exception)
        {
            Trace.TraceWarning("Could not write the log file: " + exception.Message);
        }
    }
}
