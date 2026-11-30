using System;
using System.IO;
using BmwwMachineMacro.Core.Bat;
using Xunit;

namespace BmwwMachineMacro.Tests.Bat
{
    public class BatStartInfoTests
    {
        [Fact]
        public void StopFilePath_IsNextToTheSettingsIniAndNamedAfterTheScript()
        {
            string iniPath = Path.Combine("app", "config", "settings.ini");
            var info = new BatStartInfo(Path.Combine("bat", "lot-tracking.bat"), iniPath);

            Assert.Equal(Path.Combine("app", "config", "lot-tracking.stop"), info.StopFilePath);
        }

        [Fact]
        public void LockFilePath_IsNextToTheSettingsIniAndNamedAfterTheScript()
        {
            string iniPath = Path.Combine("app", "config", "settings.ini");
            var info = new BatStartInfo(Path.Combine("bat", "lot-tracking.bat"), iniPath);

            Assert.Equal(Path.Combine("app", "config", "lot-tracking.lock"), info.LockFilePath);
        }

        [Fact]
        public void Paths_SettingsIniWithoutFolder_StaysInTheCurrentFolder()
        {
            var info = new BatStartInfo("lot-tracking.bat", "settings.ini");

            Assert.Equal("lot-tracking.stop", info.StopFilePath);
            Assert.Equal("lot-tracking.lock", info.LockFilePath);
        }

        [Theory]
        [InlineData(null, "settings.ini")]
        [InlineData("", "settings.ini")]
        [InlineData("  ", "settings.ini")]
        [InlineData("lot-tracking.bat", null)]
        [InlineData("lot-tracking.bat", "")]
        [InlineData("lot-tracking.bat", " ")]
        public void Constructor_BlankPath_Throws(string scriptPath, string settingsIniPath)
        {
            Assert.Throws<ArgumentException>(() => new BatStartInfo(scriptPath, settingsIniPath));
        }
    }
}
