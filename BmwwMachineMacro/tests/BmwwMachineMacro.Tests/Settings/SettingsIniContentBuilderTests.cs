using System;
using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Settings
{
    public class SettingsIniContentBuilderTests
    {
        private readonly SettingsIniContentBuilder _builder = new SettingsIniContentBuilder();

        [Fact]
        public void Build_WritesThe16KeysInTheOrderOfTheSpec()
        {
            string text = _builder.Build(CreateSettings(), "2026-11-26_night");

            string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            string[] expectedKeys =
            {
                "server_path", "data_source_1", "data_source_2", "data_source_3", "saving_path",
                "machine_name", "morning_start", "morning_end", "night_start", "night_end",
                "shift_folder", "idle_timeout", "search_delay", "sync_interval", "search_timeout",
                "hold_alert_count"
            };

            Assert.Equal(16, lines.Length);
            for (int index = 0; index < expectedKeys.Length; index++)
            {
                Assert.True(lines[index].StartsWith(expectedKeys[index] + "="));
            }
        }

        [Fact]
        public void Build_WritesTheValues()
        {
            string text = _builder.Build(CreateSettings(), "2026-11-26_night");

            Assert.Contains("server_path=\\\\server\\share\r\n", text);
            Assert.Contains("machine_name=MACHINE01\r\n", text);
            Assert.Contains("morning_start=07:00:00 AM\r\n", text);
            Assert.Contains("night_start=07:00:00 PM\r\n", text);
            Assert.Contains("shift_folder=2026-11-26_night\r\n", text);
            Assert.Contains("idle_timeout=15\r\n", text);
            Assert.Contains("hold_alert_count=3\r\n", text);
        }

        [Fact]
        public void Build_KeepsAnEqualsSignInsideAValue()
        {
            MachineSettings settings = CreateSettings();
            settings.Paths.DataSource1 = @"D:\a=b";

            string text = _builder.Build(settings, "2026-11-26_night");

            Assert.Contains("data_source_1=D:\\a=b\r\n", text);
        }

        [Fact]
        public void Build_BlankShiftFolder_Throws()
        {
            Assert.Throws<ArgumentException>(() => _builder.Build(CreateSettings(), " "));
        }

        [Fact]
        public void Build_MissingValue_ThrowsAndNamesTheKey()
        {
            MachineSettings settings = CreateSettings();
            settings.Timing.SyncIntervalSeconds = null;

            ArgumentException exception = Assert.Throws<ArgumentException>(() => _builder.Build(settings, "2026-11-26_night"));

            Assert.Contains("sync_interval", exception.Message);
        }

        [Fact]
        public void Build_BlankPath_Throws()
        {
            MachineSettings settings = CreateSettings();
            settings.Paths.ServerPath = string.Empty;

            Assert.Throws<ArgumentException>(() => _builder.Build(settings, "2026-11-26_night"));
        }

        [Fact]
        public void Build_ValueWithALineBreak_Throws()
        {
            MachineSettings settings = CreateSettings();
            settings.Paths.SavingPath = "D:\\saving\r\nmachine_name=FAKE";

            Assert.Throws<ArgumentException>(() => _builder.Build(settings, "2026-11-26_night"));
        }

        [Fact]
        public void Build_NullSettings_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => _builder.Build(null, "2026-11-26_night"));
        }

        private static MachineSettings CreateSettings()
        {
            var input = new SettingsInput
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

            return new SettingsInputValidator().Validate(input).Settings;
        }
    }
}
