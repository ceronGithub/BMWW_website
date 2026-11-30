// FILE     : LogDirectoryResolver.cs
// PURPOSE  : Pumipili ng folder ng logs: logs\ sa tabi ng exe, o %LocalAppData% kung hindi masusulatan.
// DEPENDS  : LoggingConstants
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.IO;

namespace SliderLapping.Infrastructure.Logging
{
    /// <summary>Nagpapasya kung saan isusulat ang mga log file.</summary>
    /// <remarks>
    /// Used by: App.TryCreateLogger, LogDirectoryResolverTests.
    /// Uses: LoggingConstants, System.IO.
    /// </remarks>
    public static class LogDirectoryResolver
    {
        /// <summary>Hinahanap ang folder ng logs na masusulatan.</summary>
        /// <param name="baseDirectory">Folder ng exe; hindi blangko.</param>
        /// <param name="applicationName">Pangalan ng app, para sa fallback folder sa %LocalAppData%.</param>
        /// <returns>Buong path ng folder ng logs; umiiral na at masusulatan.</returns>
        /// <exception cref="IOException">Hindi magawa ang kahit anong folder.</exception>
        /// <exception cref="UnauthorizedAccessException">Walang pahintulot sa kahit anong folder.</exception>
        /// <remarks>Called by: App.TryCreateLogger. Calls: IsWritable.</remarks>
        public static string Resolve(string baseDirectory, string applicationName)
        {
            string preferredDirectory = Path.Combine(baseDirectory, LoggingConstants.LogFolderName);
            if (IsWritable(preferredDirectory))
            {
                return preferredDirectory;
            }

            // Read-only ang folder ng exe (hal. Program Files); lumipat sa user-level na folder.
            string fallbackDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                applicationName,
                LoggingConstants.LogFolderName);

            Directory.CreateDirectory(fallbackDirectory);
            return fallbackDirectory;
        }

        /// <summary>Sinusubukan kung masusulatan ang folder sa pamamagitan ng pansamantalang file.</summary>
        /// <param name="directory">Folder na susubukan; gagawin kung wala pa.</param>
        /// <returns>True kung nakasulat at nabura ang test file; false kung hindi.</returns>
        /// <remarks>Called by: Resolve. Calls: wala.</remarks>
        private static bool IsWritable(string directory)
        {
            try
            {
                Directory.CreateDirectory(directory);
                string probePath = Path.Combine(directory, LoggingConstants.ProbeFilePrefix + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probePath, string.Empty);
                File.Delete(probePath);
                return true;
            }
            catch (Exception probeException) when (probeException is IOException || probeException is UnauthorizedAccessException)
            {
                // Inaasahang kaso sa read-only na folder; ang tumatawag ang pipili ng fallback.
                return false;
            }
        }
    }
}
