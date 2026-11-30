// FILE     : FolderPathValidatorTests.cs
// PURPOSE  : Unit tests ng FolderPathValidator gamit ang totoong pansamantalang folder.
// DEPENDS  : FolderPathValidator, TemporaryDirectory
// VERSION  : v1 | 2026-12-01 | T01 initial
using System.IO;
using SliderLapping.Core.Settings;
using SliderLapping.Infrastructure.Settings;
using SliderLapping.Tests.Support;
using Xunit;

namespace SliderLapping.Tests.Settings
{
    /// <summary>Mga test ng FolderPathValidator. Ang NotReadable at NotWritable ay hindi masubok nang portable; tingnan ang STATUS NG PAGSUBOK.</summary>
    public sealed class FolderPathValidatorTests
    {
        private readonly FolderPathValidator _validator = new FolderPathValidator();

        /// <summary>Blangko o null ay Empty.</summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Check_WhenBlank_ReturnsEmpty(string path)
        {
            Assert.Equal(PathCheckStatus.Empty, _validator.Check(path, FolderAccess.Writable));
        }

        /// <summary>Relative na path ay InvalidFormat.</summary>
        [Theory]
        [InlineData("settings")]
        [InlineData("..\\settings")]
        [InlineData("C:folder")]
        public void Check_WhenNotAbsolute_ReturnsInvalidFormat(string path)
        {
            Assert.Equal(PathCheckStatus.InvalidFormat, _validator.Check(path, FolderAccess.ReadOnly));
        }

        /// <summary>May bawal na karakter ay InvalidFormat.</summary>
        [Fact]
        public void Check_WhenPathHasInvalidCharacter_ReturnsInvalidFormat()
        {
            using (var directory = new TemporaryDirectory())
            {
                string path = directory.FullPath + Path.DirectorySeparatorChar + "bad|name";

                Assert.Equal(PathCheckStatus.InvalidFormat, _validator.Check(path, FolderAccess.ReadOnly));
            }
        }

        /// <summary>Walang ganitong folder ay NotFound.</summary>
        [Fact]
        public void Check_WhenFolderDoesNotExist_ReturnsNotFound()
        {
            using (var directory = new TemporaryDirectory())
            {
                string path = Path.Combine(directory.FullPath, "wala");

                Assert.Equal(PathCheckStatus.NotFound, _validator.Check(path, FolderAccess.Writable));
            }
        }

        /// <summary>Kapag file ang itinuro (hindi folder), NotFound.</summary>
        [Fact]
        public void Check_WhenPathIsAFile_ReturnsNotFound()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "file.txt");
                File.WriteAllText(filePath, "x");

                Assert.Equal(PathCheckStatus.NotFound, _validator.Check(filePath, FolderAccess.ReadOnly));
            }
        }

        /// <summary>Umiiral na folder ay Valid sa dalawang uri ng access.</summary>
        [Theory]
        [InlineData(FolderAccess.ReadOnly)]
        [InlineData(FolderAccess.Writable)]
        public void Check_WhenFolderExists_ReturnsValid(FolderAccess access)
        {
            using (var directory = new TemporaryDirectory())
            {
                Assert.Equal(PathCheckStatus.Valid, _validator.Check(directory.FullPath, access));
            }
        }

        /// <summary>Walang maiwang file sa folder pagkatapos ng pagsusuri (basa lang ang data source).</summary>
        [Theory]
        [InlineData(FolderAccess.ReadOnly)]
        [InlineData(FolderAccess.Writable)]
        public void Check_LeavesNoFileBehind(FolderAccess access)
        {
            using (var directory = new TemporaryDirectory())
            {
                _validator.Check(directory.FullPath, access);

                Assert.Empty(Directory.GetFileSystemEntries(directory.FullPath));
            }
        }

        /// <summary>Puwedeng may space at may trailing separator ang path.</summary>
        [Fact]
        public void Check_WhenPathHasSpacesAndTrailingSeparator_ReturnsValid()
        {
            using (var directory = new TemporaryDirectory())
            {
                string spaced = Path.Combine(directory.FullPath, "folder na may space");
                Directory.CreateDirectory(spaced);

                Assert.Equal(PathCheckStatus.Valid, _validator.Check(spaced + Path.DirectorySeparatorChar, FolderAccess.Writable));
            }
        }
    }
}
