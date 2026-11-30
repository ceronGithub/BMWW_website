// FILE     : TemporaryDirectory.cs
// PURPOSE  : Pansamantalang folder para sa test; binubura pagkatapos.
// DEPENDS  : System.IO
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using System.IO;

namespace SliderLapping.Tests.Support
{
    /// <summary>Gumagawa ng natatanging folder sa temp at binubura ito sa Dispose.</summary>
    /// <remarks>
    /// Used by: FileAppLoggerTests, LogDirectoryResolverTests.
    /// Uses: System.IO.
    /// </remarks>
    public sealed class TemporaryDirectory : IDisposable
    {
        /// <summary>Gumagawa ng bagong folder.</summary>
        /// <remarks>Called by: mga test class. Calls: Directory.CreateDirectory.</remarks>
        public TemporaryDirectory()
        {
            FullPath = Path.Combine(Path.GetTempPath(), "SliderLappingTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(FullPath);
        }

        // Buong path ng folder. Para sa: lugar ng mga test file. Ginagamit sa: lahat ng test na gumagamit nito
        public string FullPath { get; }

        /// <summary>Binubura ang folder at laman nito.</summary>
        /// <remarks>Called by: mga test class. Calls: Directory.Delete.</remarks>
        public void Dispose()
        {
            if (Directory.Exists(FullPath))
            {
                Directory.Delete(FullPath, true);
            }
        }
    }
}
