// FILE     : LoggingConstants.cs
// PURPOSE  : Mga nakapirming halaga ng logging (pangalan ng file, format, retention).
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T00 initial
namespace SliderLapping.Infrastructure.Logging
{
    /// <summary>Lahat ng constant ng logging, para walang magic string o number sa logic.</summary>
    /// <remarks>
    /// Used by: FileAppLogger, LogDirectoryResolver, App.
    /// Uses: wala.
    /// </remarks>
    public static class LoggingConstants
    {
        // Simula ng pangalan ng log file. Para sa: pagkilala sa sariling log file. Ginagamit sa: FileAppLogger.BuildFileName, FileAppLogger.DeleteExpiredFiles
        public const string FileNamePrefix = "SliderLapping_";

        // Extension ng log file. Para sa: pagkilala sa log file. Ginagamit sa: FileAppLogger.BuildFileName, FileAppLogger.DeleteExpiredFiles
        public const string FileExtension = ".log";

        // Format ng petsa sa pangalan ng file. Para sa: isang file kada araw. Ginagamit sa: FileAppLogger.BuildFileName, FileAppLogger.TryReadFileDate
        public const string FileDateFormat = "yyyy-MM-dd";

        // Format ng oras sa loob ng bawat linya. Para sa: pare-parehong timestamp, hindi apektado ng regional settings. Ginagamit sa: FileAppLogger.FormatEntry
        public const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";

        // Pangalan ng folder ng logs. Para sa: logs\ sa tabi ng exe. Ginagamit sa: LogDirectoryResolver.Resolve
        public const string LogFolderName = "logs";

        // Simula ng pangalan ng pansamantalang test file. Para sa: pagsubok kung masusulatan ang folder. Ginagamit sa: LogDirectoryResolver.IsWritable
        public const string ProbeFilePrefix = ".write-test-";

        // Ilang araw itinatago ang lumang log. Para sa: pag-alis ng luma. Ginagamit sa: App.TryCreateLogger
        public const int DefaultRetentionDays = 30;
    }
}
