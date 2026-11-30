// FILE     : SettingsValidatorTests.cs
// PURPOSE  : Unit tests ng SettingsValidator (anong access ang hinihingi kada path, at resulta).
// DEPENDS  : SettingsValidator, FakePathValidator
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using SliderLapping.Core.Settings;
using SliderLapping.Tests.Support;
using Xunit;

namespace SliderLapping.Tests.Settings
{
    /// <summary>Mga test ng SettingsValidator.</summary>
    public sealed class SettingsValidatorTests
    {
        // Settings na may natatanging halaga kada path, para makilala sa fake.
        private static AppSettings CreateSettings()
        {
            return new AppSettings
            {
                ServerPath = "server",
                SavingPath = "saving",
                SendToPath = "sendto",
                DataSource1Path = "source1",
                DataSource2Path = "source2",
                DataSource3Path = "source3"
            };
        }

        /// <summary>Kapag valid ang lahat, dapat IsAllValid.</summary>
        [Fact]
        public void Validate_WhenAllPathsAreValid_IsAllValid()
        {
            var validator = new SettingsValidator(new FakePathValidator());

            SettingsValidationResult result = validator.Validate(CreateSettings());

            Assert.True(result.IsAllValid);
        }

        /// <summary>Kapag may isang invalid, dapat hindi IsAllValid at tama ang field na may mali.</summary>
        [Fact]
        public void Validate_WhenOnePathIsInvalid_ReportsThatFieldOnly()
        {
            var fake = new FakePathValidator();
            fake.SetResult("saving", PathCheckStatus.NotWritable);
            var validator = new SettingsValidator(fake);

            SettingsValidationResult result = validator.Validate(CreateSettings());

            Assert.False(result.IsAllValid);
            Assert.Equal(PathCheckStatus.NotWritable, result.GetStatus(SettingField.SavingPath));
            Assert.Equal(PathCheckStatus.Valid, result.GetStatus(SettingField.ServerPath));
            Assert.Equal(PathCheckStatus.Valid, result.GetStatus(SettingField.DataSource1Path));
        }

        /// <summary>Data sources ay ReadOnly; server, saving, at send-to ay Writable.</summary>
        [Fact]
        public void Validate_RequestsReadOnlyForDataSourcesAndWritableForTheRest()
        {
            var fake = new FakePathValidator();
            var validator = new SettingsValidator(fake);

            validator.Validate(CreateSettings());

            Assert.Equal(6, fake.Calls.Count);
            foreach (var call in fake.Calls)
            {
                FolderAccess expected = call.Key.StartsWith("source", StringComparison.Ordinal)
                    ? FolderAccess.ReadOnly
                    : FolderAccess.Writable;
                Assert.Equal(expected, call.Value);
            }
        }

        /// <summary>Kapag blangko ang settings, dapat hindi valid (hindi gagana ang app).</summary>
        [Fact]
        public void Validate_WhenSettingsAreBlank_IsNotAllValid()
        {
            var fake = new FakePathValidator();
            fake.SetResult(string.Empty, PathCheckStatus.Empty);
            var validator = new SettingsValidator(fake);

            SettingsValidationResult result = validator.Validate(new AppSettings());

            Assert.False(result.IsAllValid);
            Assert.Equal(PathCheckStatus.Empty, result.GetStatus(SettingField.ServerPath));
        }

        /// <summary>Null na validator o settings ay dapat ArgumentNullException.</summary>
        [Fact]
        public void NullArguments_ThrowArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new SettingsValidator(null));
            Assert.Throws<ArgumentNullException>(() => new SettingsValidator(new FakePathValidator()).Validate(null));
        }
    }
}
