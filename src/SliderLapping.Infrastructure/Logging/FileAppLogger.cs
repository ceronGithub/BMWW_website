// FILE     : FileAppLogger.cs
// PURPOSE  : Nagsusulat ng log sa file (isang file kada araw) at nag-aalis ng lumang log.
// DEPENDS  : IAppLogger, IClock, LogLevel, LoggingConstants
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.Globalization;
using System.IO;
using System.Text;
using SliderLapping.Core.Logging;
using SliderLapping.Core.Time;

namespace SliderLapping.Infrastructure.Logging
{
    /// <summary>Logger na sumusulat sa logs\SliderLapping_yyyy-MM-dd.log; hindi kailanman nagtatapon ng exception sa tumatawag.</summary>
    /// <remarks>
    /// Used by: App (composition sa OnStartup), FileAppLoggerTests.
    /// Uses: IClock, LoggingConstants, System.IO.
    /// </remarks>
    public sealed class FileAppLogger : IAppLogger
    {
        // UTF-8 na walang BOM. Para sa: malinis na text file. Ginagamit sa: FileAppLogger.Log
        private static readonly Encoding _utf8WithoutBom = new UTF8Encoding(false);

        // Folder ng mga log file. Para sa: lugar ng sinusulatan. Ginagamit sa: FileAppLogger.Log, FileAppLogger.DeleteExpiredFiles
        private readonly string _logDirectory;

        // Orasan. Para sa: timestamp at retention. Ginagamit sa: FileAppLogger.Log, FileAppLogger.DeleteExpiredFiles
        private readonly IClock _clock;

        // Lock. Para sa: iwas halo-halo ng sulat mula sa maraming thread. Ginagamit sa: FileAppLogger.Log
        private readonly object _writeLock = new object();

        /// <summary>
        /// Gumagawa ng logger at agad na nag-aalis ng log file na mas luma sa retention.
        /// </summary>
        /// <param name="logDirectory">Folder ng log; hindi blangko. Gagawin kung wala pa.</param>
        /// <param name="clock">Orasan; hindi null.</param>
        /// <param name="retentionDays">Ilang araw itatago ang log; hindi bababa sa 1.</param>
        /// <exception cref="ArgumentException">Blangko ang logDirectory.</exception>
        /// <exception cref="ArgumentNullException">Null ang clock.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Mas mababa sa 1 ang retentionDays.</exception>
        /// <remarks>Called by: App.TryCreateLogger, FileAppLoggerTests. Calls: DeleteExpiredFiles.</remarks>
        public FileAppLogger(string logDirectory, IClock clock, int retentionDays)
        {
            if (string.IsNullOrWhiteSpace(logDirectory))
            {
                throw new ArgumentException("Log directory is required.", nameof(logDirectory));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (retentionDays < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(retentionDays), "Retention must be at least 1 day.");
            }

            _logDirectory = logDirectory;
            _clock = clock;
            DeleteExpiredFiles(retentionDays);
        }

        // Pinakahuling error sa pagsulat ng log (null kung maayos). Para sa: malaman ng app na hindi makasulat ang logger nang hindi nagko-crash. Ginagamit sa: FileAppLoggerTests, (susunod na UI)
        public string LastWriteError { get; private set; }

        /// <summary>Nagsusulat ng isang entry; kapag pumalya ang file, itinatala sa LastWriteError at hindi nagtatapon.</summary>
        /// <param name="level">Bigat ng entry.</param>
        /// <param name="message">Paliwanag; hindi null.</param>
        /// <param name="exception">Opsyonal; buong detalye ang isinusulat.</param>
        /// <remarks>Called by: AppLoggerExtensions. Calls: BuildFileName, FormatEntry, RecordFailure.</remarks>
        public void Log(LogLevel level, string message, Exception exception = null)
        {
            DateTime now = _clock.Now;
            string filePath = Path.Combine(_logDirectory, BuildFileName(now));
            string entryText = FormatEntry(now, level, message, exception);

            lock (_writeLock)
            {
                try
                {
                    Directory.CreateDirectory(_logDirectory);
                    File.AppendAllText(filePath, entryText, _utf8WithoutBom);
                    LastWriteError = null;
                }
                catch (Exception writeException) when (writeException is IOException || writeException is UnauthorizedAccessException)
                {
                    RecordFailure(writeException);
                }
            }
        }

        /// <summary>Gumagawa ng pangalan ng log file para sa isang araw.</summary>
        /// <param name="date">Petsa ng entry.</param>
        /// <returns>Hal. "SliderLapping_2026-12-01.log".</returns>
        /// <remarks>Called by: Log. Calls: wala.</remarks>
        private static string BuildFileName(DateTime date)
        {
            return LoggingConstants.FileNamePrefix
                + date.ToString(LoggingConstants.FileDateFormat, CultureInfo.InvariantCulture)
                + LoggingConstants.FileExtension;
        }

        /// <summary>Binubuo ang text ng entry: timestamp, bigat, mensahe, at exception kung meron.</summary>
        /// <param name="timestamp">Oras ng entry.</param>
        /// <param name="level">Bigat ng entry.</param>
        /// <param name="message">Paliwanag.</param>
        /// <param name="exception">Opsyonal na exception.</param>
        /// <returns>Text na nagtatapos sa bagong linya.</returns>
        /// <remarks>Called by: Log. Calls: wala.</remarks>
        private static string FormatEntry(DateTime timestamp, LogLevel level, string message, Exception exception)
        {
            var builder = new StringBuilder();
            builder.Append(timestamp.ToString(LoggingConstants.TimestampFormat, CultureInfo.InvariantCulture));
            builder.Append(" [").Append(level.ToString().ToUpperInvariant()).Append("] ");
            builder.Append(message).Append(Environment.NewLine);

            if (exception != null)
            {
                builder.Append(exception).Append(Environment.NewLine);
            }

            return builder.ToString();
        }

        /// <summary>Binubura ang sariling log file na mas luma kaysa sa retention; hindi ginagalaw ang ibang file.</summary>
        /// <param name="retentionDays">Ilang araw ang itatago.</param>
        /// <remarks>Called by: constructor. Calls: TryReadFileDate, RecordFailure.</remarks>
        private void DeleteExpiredFiles(int retentionDays)
        {
            try
            {
                if (!Directory.Exists(_logDirectory))
                {
                    return;
                }

                DateTime oldestKeptDate = _clock.Now.Date.AddDays(-retentionDays);
                string searchPattern = LoggingConstants.FileNamePrefix + "*" + LoggingConstants.FileExtension;

                foreach (string filePath in Directory.EnumerateFiles(_logDirectory, searchPattern))
                {
                    if (TryReadFileDate(filePath, out DateTime fileDate) && fileDate < oldestKeptDate)
                    {
                        File.Delete(filePath);
                    }
                }
            }
            catch (Exception deleteException) when (deleteException is IOException || deleteException is UnauthorizedAccessException)
            {
                // Hindi dapat pigilan ng hindi mabura na lumang log ang pagbukas ng app.
                RecordFailure(deleteException);
            }
        }

        /// <summary>Binabasa ang petsa mula sa pangalan ng log file.</summary>
        /// <param name="filePath">Buong path ng file.</param>
        /// <param name="fileDate">Ang petsa kapag nabasa; kung hindi, default.</param>
        /// <returns>True kung tama ang pangalan (prefix + yyyy-MM-dd); false kung hindi.</returns>
        /// <remarks>Called by: DeleteExpiredFiles. Calls: wala.</remarks>
        private static bool TryReadFileDate(string filePath, out DateTime fileDate)
        {
            string fileName = Path.GetFileNameWithoutExtension(filePath);
            string datePart = fileName.Substring(LoggingConstants.FileNamePrefix.Length);

            return DateTime.TryParseExact(
                datePart,
                LoggingConstants.FileDateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out fileDate);
        }

        /// <summary>Itinatala ang dahilan ng pagkabigo sa pagsulat o pagbura.</summary>
        /// <param name="exception">Ang exception na nahuli.</param>
        /// <remarks>Called by: Log, DeleteExpiredFiles. Calls: wala.</remarks>
        private void RecordFailure(Exception exception)
        {
            LastWriteError = exception.Message;
        }
    }
}
