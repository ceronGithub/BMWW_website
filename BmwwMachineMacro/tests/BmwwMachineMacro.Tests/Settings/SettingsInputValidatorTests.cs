using System;
using System.Linq;
using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Settings
{
    public class SettingsInputValidatorTests
    {
        private readonly SettingsInputValidator _validator = new SettingsInputValidator();

        [Fact]
        public void Validate_ValidInput_ReturnsTheSettings()
        {
            SettingsValidationResult result = _validator.Validate(CreateValidInput());

            Assert.True(result.IsValid);
            Assert.Empty(result.Issues);
            Assert.Equal("MACHINE01", result.Settings.MachineName);
            Assert.Equal(@"\\server\share", result.Settings.Paths.ServerPath);
            Assert.Equal(@"D:\saving", result.Settings.Paths.SavingPath);
            Assert.Equal(new TimeSpan(7, 0, 0), result.Settings.Shifts.Morning.Start);
            Assert.Equal(new TimeSpan(19, 0, 0), result.Settings.Shifts.Morning.End);
            Assert.Equal(new TimeSpan(19, 0, 0), result.Settings.Shifts.Night.Start);
            Assert.Equal(new TimeSpan(7, 0, 0), result.Settings.Shifts.Night.End);
            Assert.Equal(15, result.Settings.Timing.IdleTimeoutMinutes);
            Assert.Equal(60, result.Settings.Timing.SearchDelaySeconds);
            Assert.Equal(30, result.Settings.Timing.SyncIntervalSeconds);
            Assert.Equal(120, result.Settings.Timing.SearchTimeoutSeconds);
            Assert.Equal(3, result.Settings.Timing.HoldAlertCount);
        }

        [Fact]
        public void Validate_InvalidInput_HasNoSettings()
        {
            SettingsInput input = CreateValidInput();
            input.MachineName = string.Empty;

            SettingsValidationResult result = _validator.Validate(input);

            Assert.False(result.IsValid);
            Assert.Null(result.Settings);
        }

        [Fact]
        public void Validate_TrimsSpacesAroundTheValues()
        {
            SettingsInput input = CreateValidInput();
            input.MachineName = "  MACHINE01  ";
            input.ServerPath = @"  \\server\share  ";
            input.IdleTimeout = " 15 ";

            SettingsValidationResult result = _validator.Validate(input);

            Assert.True(result.IsValid);
            Assert.Equal("MACHINE01", result.Settings.MachineName);
            Assert.Equal(@"\\server\share", result.Settings.Paths.ServerPath);
            Assert.Equal(15, result.Settings.Timing.IdleTimeoutMinutes);
        }

        [Fact]
        public void Validate_BlankMachineName_IsRequired()
        {
            SettingsInput input = CreateValidInput();
            input.MachineName = "   ";

            AssertSingleIssue(input, SettingsField.MachineName, SettingsIssueCode.Required);
        }

        [Fact]
        public void Validate_MachineNameWithSymbols_IsInvalid()
        {
            SettingsInput input = CreateValidInput();
            input.MachineName = "Machine 1";

            AssertSingleIssue(input, SettingsField.MachineName, SettingsIssueCode.InvalidMachineName);
        }

        [Theory]
        [InlineData("MorningStart", SettingsField.MorningStart)]
        [InlineData("MorningEnd", SettingsField.MorningEnd)]
        [InlineData("NightStart", SettingsField.NightStart)]
        [InlineData("NightEnd", SettingsField.NightEnd)]
        public void Validate_WrongTimeFormat_NamesTheField(string propertyName, SettingsField expectedField)
        {
            SettingsInput input = CreateValidInput();
            SetText(input, propertyName, "19:00:00");

            AssertSingleIssue(input, expectedField, SettingsIssueCode.InvalidTimeFormat);
        }

        [Fact]
        public void Validate_BlankTime_IsRequired()
        {
            SettingsInput input = CreateValidInput();
            input.NightEnd = string.Empty;

            AssertSingleIssue(input, SettingsField.NightEnd, SettingsIssueCode.Required);
        }

        [Fact]
        public void Validate_NightShiftCrossingMidnight_IsValid()
        {
            SettingsInput input = CreateValidInput();
            input.NightStart = "11:00:00 PM";
            input.NightEnd = "02:00:00 AM";
            input.MorningStart = "06:00:00 AM";
            input.MorningEnd = "06:00:00 PM";

            SettingsValidationResult result = _validator.Validate(input);

            Assert.True(result.IsValid);
        }

        [Fact]
        public void Validate_OverlappingShifts_NamesBothShifts()
        {
            SettingsInput input = CreateValidInput();
            input.MorningEnd = "08:00:00 PM";

            SettingsValidationResult result = _validator.Validate(input);

            SettingsIssue issue = result.Issues.Single();
            Assert.Equal(SettingsField.MorningShift, issue.Field);
            Assert.Equal(SettingsIssueCode.ShiftOverlap, issue.Code);
            Assert.Equal(SettingsField.NightShift, issue.RelatedField);
        }

        [Fact]
        public void Validate_ShiftWithSameStartAndEnd_IsReportedWithoutAnOverlapIssue()
        {
            SettingsInput input = CreateValidInput();
            input.MorningStart = "07:00:00 AM";
            input.MorningEnd = "07:00:00 AM";

            AssertSingleIssue(input, SettingsField.MorningShift, SettingsIssueCode.ShiftStartEqualsEnd);
        }

        [Fact]
        public void Validate_UnreadableShiftTime_DoesNotAlsoReportAnOverlap()
        {
            SettingsInput input = CreateValidInput();
            input.MorningEnd = "abc";

            AssertSingleIssue(input, SettingsField.MorningEnd, SettingsIssueCode.InvalidTimeFormat);
        }

        [Theory]
        [InlineData("IdleTimeout", SettingsField.IdleTimeout)]
        [InlineData("SearchDelay", SettingsField.SearchDelay)]
        [InlineData("SyncInterval", SettingsField.SyncInterval)]
        [InlineData("SearchTimeout", SettingsField.SearchTimeout)]
        [InlineData("HoldAlertCount", SettingsField.HoldAlertCount)]
        public void Validate_BlankNumber_IsRequired(string propertyName, SettingsField expectedField)
        {
            SettingsInput input = CreateValidInput();
            SetText(input, propertyName, string.Empty);

            AssertSingleIssue(input, expectedField, SettingsIssueCode.Required);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("+5")]
        [InlineData("1.5")]
        [InlineData("1,000")]
        [InlineData("abc")]
        [InlineData("99999999999")]
        public void Validate_NumberThatIsNotAWholeNumberAboveZero_IsInvalid(string text)
        {
            SettingsInput input = CreateValidInput();
            input.SearchDelay = text;

            AssertSingleIssue(input, SettingsField.SearchDelay, SettingsIssueCode.InvalidNumber);
        }

        [Fact]
        public void Validate_SeveralProblems_ReportsAllOfThem()
        {
            SettingsInput input = CreateValidInput();
            input.MachineName = string.Empty;
            input.MorningStart = "bad";
            input.SyncInterval = "0";

            SettingsValidationResult result = _validator.Validate(input);

            Assert.Equal(3, result.Issues.Count);
            Assert.True(result.Issues.Any(issue => issue.Field == SettingsField.MachineName));
            Assert.True(result.Issues.Any(issue => issue.Field == SettingsField.MorningStart));
            Assert.True(result.Issues.Any(issue => issue.Field == SettingsField.SyncInterval));
        }

        [Fact]
        public void Validate_NullInput_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => _validator.Validate(null));
        }

        private void AssertSingleIssue(SettingsInput input, SettingsField expectedField, SettingsIssueCode expectedCode)
        {
            SettingsValidationResult result = _validator.Validate(input);

            Assert.False(result.IsValid);
            SettingsIssue issue = result.Issues.Single();
            Assert.Equal(expectedField, issue.Field);
            Assert.Equal(expectedCode, issue.Code);
        }

        private static void SetText(SettingsInput input, string propertyName, string text)
        {
            typeof(SettingsInput).GetProperty(propertyName).SetValue(input, text, null);
        }

        private static SettingsInput CreateValidInput()
        {
            return new SettingsInput
            {
                ServerPath = @"\\server\share",
                DataSource1 = @"D:\ds1",
                DataSource2 = @"D:\ds2",
                DataSource3 = @"D:\ds3",
                SavingPath = @"D:\saving",
                MachineName = "MACHINE01",
                MorningStart = "07:00:00 AM",
                MorningEnd = "07:00:00 PM",
                NightStart = "07:00:00 PM",
                NightEnd = "07:00:00 AM",
                IdleTimeout = "15",
                SearchDelay = "60",
                SyncInterval = "30",
                SearchTimeout = "120",
                HoldAlertCount = "3"
            };
        }
    }
}
