using System.IO;
using System.Text;

namespace Slider_lapping;

/// <summary>Resulta ng ErrorTrap.Run: may Value kung ok, o may Error (friendly na mensahe) kung pumalya.</summary>
public sealed class TrapResult<T>
{
    public T? Value { get; init; }

    /// <summary>Friendly na mensahe para sa screen (null = walang error).</summary>
    public string? Error { get; init; }

    /// <summary>Ang mismong exception (para ma-check ang Code, hal. noPreviousRecord).</summary>
    public Exception? Exception { get; init; }

    public bool Ok => Error == null;

    /// <summary>Code ng inaasahang error (MasterError / CalibrationError), kung meron.</summary>
    public string? Code => Exception switch
    {
        MasterError m => m.Code,
        CalibrationError c => c.Code,
        _ => null,
    };
}

/// <summary>
/// Error trapping ng Master at Calibration.
/// Ang pagbasa ng CSV ay tumatakbo sa Task.Run; kapag nag-throw doon, nakikita ng Visual Studio ang exception
/// bilang "User-Unhandled" at humihinto ang debugger (hal. "No Master record for the selected date yet.").
/// Kaya sa loob mismo ng worker thread tinatrap ang error at ibinabalik bilang resulta (TrapResult), may mensahe.
/// Inaasahang error (walang record, walang file, atbp.) = mensahe lang. Hindi inaasahan = mensahe + log sa error.log.
/// </summary>
public static class ErrorTrap
{
    private static readonly string LogDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Slider_lapping");

    /// <summary>Full path ng error log (%AppData%\Slider_lapping\error.log).</summary>
    public static string LogFile { get; } = Path.Combine(LogDir, "error.log");

    private static readonly object LogLock = new();

    /// <summary>Patakbuhin ang work; walang exception na lalabas. area = pangalan ng bahagi (hal. "Master Correl").</summary>
    public static TrapResult<T> Run<T>(string area, Func<T> work)
    {
        try
        {
            return new TrapResult<T> { Value = work() };
        }
        catch (Exception ex)
        {
            return new TrapResult<T> { Error = Describe(area, ex), Exception = ex };
        }
    }

    /// <summary>Friendly na mensahe ng exception; nila-log kapag hindi ito inaasahang error.</summary>
    public static string Describe(string area, Exception ex)
    {
        // inaasahang error: kumpleto na ang mensahe nila
        if (ex is MasterError or CalibrationError) return ex.Message;

        string message = ex switch
        {
            UnauthorizedAccessException =>
                "No permission to read the Data source 1 folder or one of its files. Check the path in Settings and your access rights.",
            DirectoryNotFoundException or DriveNotFoundException =>
                "The Data source 1 folder cannot be found. The network drive may be disconnected. Check Settings.",
            FileNotFoundException =>
                "A CSV file was removed while it was being read. Please try again.",
            PathTooLongException =>
                "A file path in the Data source 1 folder is too long to read.",
            IOException =>
                "A file could not be read (it may be locked or the network is not reachable). Please try again. Detail: " + ex.Message,
            OutOfMemoryException =>
                "Not enough memory to read the files. Choose a smaller date range and try again.",
            OperationCanceledException =>
                "The reading was cancelled.",
            FormatException or IndexOutOfRangeException or ArgumentException or InvalidCastException or NullReferenceException =>
                $"Unexpected data in a CSV file ({ex.Message}). Check the file, then try again.",
            _ =>
                $"Something went wrong during {area}: {ex.Message}",
        };

        Log(area, ex);
        return message + " (Details are in " + LogFile + ")";
    }

    /// <summary>Isulat ang error sa error.log. Hindi kailanman nag-ta-throw.</summary>
    public static void Log(string area, Exception? ex)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(LogDir);
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  [").Append(area).AppendLine("]");
                sb.AppendLine(ex?.ToString() ?? "(no exception details)");
                sb.AppendLine();
                File.AppendAllText(LogFile, sb.ToString());
            }
        }
        catch
        {
            // kung hindi ma-log, huwag nang dagdagan ang problema
        }
    }
}
