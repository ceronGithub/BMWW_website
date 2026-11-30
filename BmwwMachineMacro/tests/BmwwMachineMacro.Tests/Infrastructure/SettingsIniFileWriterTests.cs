using System;
using System.IO;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Infrastructure.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Infrastructure
{
    public class SettingsIniFileWriterTests : IDisposable
    {
        private readonly string _folder;
        private readonly string _iniPath;

        public SettingsIniFileWriterTests()
        {
            _folder = Path.Combine(Path.GetTempPath(), "bmww-tests-" + Guid.NewGuid().ToString("N"));
            _iniPath = Path.Combine(_folder, "config", "settings.ini");
        }

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Fact]
        public void Write_CreatesTheFolderAndTheFile()
        {
            SettingsIniFileWriter writer = CreateWriter();

            writer.Write(CreateSettings(), "2026-11-26_night");

            string text = File.ReadAllText(_iniPath);
            Assert.Contains("machine_name=MACHINE01\r\n", text);
            Assert.Contains("shift_folder=2026-11-26_night\r\n", text);
        }

        [Fact]
        public void Write_ReplacesTheOldFile()
        {
            SettingsIniFileWriter writer = CreateWriter();
            writer.Write(CreateSettings(), "2026-11-26_night");

            writer.Write(CreateSettings(), "2026-11-27_morning");

            string text = File.ReadAllText(_iniPath);
            Assert.Contains("shift_folder=2026-11-27_morning\r\n", text);
            Assert.False(text.Contains("2026-11-26_night"));
        }

        [Fact]
        public void Write_LeavesNoTemporaryFile()
        {
            SettingsIniFileWriter writer = CreateWriter();

            writer.Write(CreateSettings(), "2026-11-26_night");
            writer.Write(CreateSettings(), "2026-11-27_morning");

            Assert.False(File.Exists(_iniPath + ".tmp"));
        }

        [Fact]
        public void Write_DoesNotStartTheFileWithAByteOrderMark()
        {
            SettingsIniFileWriter writer = CreateWriter();

            writer.Write(CreateSettings(), "2026-11-26_night");

            byte[] bytes = File.ReadAllBytes(_iniPath);
            Assert.Equal((byte)'s', bytes[0]);
        }

        [Fact]
        public void Write_InvalidValue_ThrowsAndLeavesTheOldFileAlone()
        {
            SettingsIniFileWriter writer = CreateWriter();
            writer.Write(CreateSettings(), "2026-11-26_night");

            Assert.Throws<ArgumentException>(() => writer.Write(CreateSettings(), " "));

            Assert.Contains("shift_folder=2026-11-26_night\r\n", File.ReadAllText(_iniPath));
        }

        [Fact]
        public void Constructor_BlankPathOrNullBuilder_Throws()
        {
            Assert.Throws<ArgumentException>(() => new SettingsIniFileWriter(" ", new SettingsIniContentBuilder()));
            Assert.Throws<ArgumentNullException>(() => new SettingsIniFileWriter(_iniPath, null));
        }

        private SettingsIniFileWriter CreateWriter()
        {
            return new SettingsIniFileWriter(_iniPath, new SettingsIniContentBuilder());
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
