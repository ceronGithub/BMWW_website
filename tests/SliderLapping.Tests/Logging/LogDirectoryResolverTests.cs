// FILE     : LogDirectoryResolverTests.cs
// PURPOSE  : Unit tests ng LogDirectoryResolver (masusulatang folder sa tabi ng exe).
// DEPENDS  : LogDirectoryResolver, TemporaryDirectory
// VERSION  : v1 | 2026-12-01 | T00 initial
using System.IO;
using SliderLapping.Infrastructure.Logging;
using SliderLapping.Tests.Support;
using Xunit;

namespace SliderLapping.Tests.Logging
{
    /// <summary>Mga test ng LogDirectoryResolver.</summary>
    /// <remarks>
    /// Used by: test runner.
    /// Uses: LogDirectoryResolver, TemporaryDirectory.
    /// </remarks>
    public sealed class LogDirectoryResolverTests
    {
        /// <summary>Kapag masusulatan ang base folder, dapat logs\ sa loob nito ang ibalik at magawa.</summary>
        [Fact]
        public void Resolve_WhenBaseDirectoryIsWritable_ReturnsLogsFolderUnderIt()
        {
            using (var baseDirectory = new TemporaryDirectory())
            {
                string result = LogDirectoryResolver.Resolve(baseDirectory.FullPath, "TestApp");

                Assert.Equal(Path.Combine(baseDirectory.FullPath, "logs"), result);
                Assert.True(Directory.Exists(result));
            }
        }

        /// <summary>Dapat walang maiwang pansamantalang test file sa folder.</summary>
        [Fact]
        public void Resolve_LeavesNoProbeFileBehind()
        {
            using (var baseDirectory = new TemporaryDirectory())
            {
                string result = LogDirectoryResolver.Resolve(baseDirectory.FullPath, "TestApp");

                Assert.Empty(Directory.GetFileSystemEntries(result));
            }
        }
    }
}
