using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Core
{
    public class MachineSettingsTests
    {
        [Fact]
        public void NewSettings_UseTheTimingDefaultsOfTheSpec()
        {
            var settings = new MachineSettings();

            Assert.Equal(60, settings.Timing.SearchDelaySeconds);
            Assert.Equal(120, settings.Timing.SearchTimeoutSeconds);
            Assert.Equal(3, settings.Timing.HoldAlertCount);
        }

        [Fact]
        public void NewSettings_LeaveIdleTimeoutAndSyncIntervalBlank()
        {
            var settings = new MachineSettings();

            Assert.Null(settings.Timing.IdleTimeoutMinutes);
            Assert.Null(settings.Timing.SyncIntervalSeconds);
        }

        [Fact]
        public void NewSettings_HaveBlankMachineNameAndPaths()
        {
            var settings = new MachineSettings();

            Assert.Equal(string.Empty, settings.MachineName);
            Assert.Equal(string.Empty, settings.Paths.ServerPath);
            Assert.Equal(string.Empty, settings.Paths.DataSource1);
            Assert.Equal(string.Empty, settings.Paths.DataSource2);
            Assert.Equal(string.Empty, settings.Paths.DataSource3);
            Assert.Equal(string.Empty, settings.Paths.SavingPath);
        }

        [Fact]
        public void NewSettings_HaveBlankShiftTimes()
        {
            var settings = new MachineSettings();

            Assert.Null(settings.Shifts.Morning.Start);
            Assert.Null(settings.Shifts.Morning.End);
            Assert.Null(settings.Shifts.Night.Start);
            Assert.Null(settings.Shifts.Night.End);
        }
    }
}
