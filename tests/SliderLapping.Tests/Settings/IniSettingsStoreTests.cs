// FILE     : IniSettingsStoreTests.cs
// PURPOSE  : Unit tests ng IniSettingsStore (basa, sulat, format ng settings.ini).
// DEPENDS  : IniSettingsStore, AppSettings, TemporaryDirectory
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.IO;
using SliderLapping.Core.Settings;
using SliderLapping.Infrastructure.Settings;
using SliderLapping.Tests.Support;
using Xunit;

namespace SliderLapping.Tests.Settings
{
    /// <summary>Mga test ng IniSettingsStore.</summary>
    public sealed class IniSettingsStoreTests
    {
        private static AppSettings CreateSettings()
        {
            return new AppSettings
            {
                ServerPath = Path.Combine("root", "server folder"),
                SavingPath = Path.Combine("root", "saving"),
                SendToPath = Path.Combine("root", "send to"),
                DataSource1Path = Path.Combine("root", "source 1"),
                DataSource2Path = Path.Combine("root", "source 2"),
                DataSource3Path = Path.Combine("root", "source 3")
            };
        }

        /// <summary>Kapag walang settings file, blangko ang lahat ng path.</summary>
        [Fact]
        public void Load_WhenFileIsMissing_ReturnsBlankSettings()
        {
            using (var directory = new TemporaryDirectory())
            {
                var store = new IniSettingsStore(Path.Combine(directory.FullPath, "settings.ini"));

                AppSettings settings = store.Load();

                foreach (SettingField field in Enum.GetValues(typeof(SettingField)))
                {
                    Assert.Equal(string.Empty, settings.GetPath(field));
                }
            }
        }

        /// <summary>Ang na-save ay dapat pareho sa nabasa, kahit may space ang path.</summary>
        [Fact]
        public void SaveThenLoad_RoundTripsAllSixPaths()
        {
            using (var directory = new TemporaryDirectory())
            {
                var store = new IniSettingsStore(Path.Combine(directory.FullPath, "settings.ini"));
                AppSettings original = CreateSettings();

                store.Save(original);
                AppSettings loaded = store.Load();

                foreach (SettingField field in Enum.GetValues(typeof(SettingField)))
                {
                    Assert.Equal(original.GetPath(field), loaded.GetPath(field));
                }
            }
        }

        /// <summary>Dapat magawa ang folder ng settings kung wala pa.</summary>
        [Fact]
        public void Save_WhenFolderIsMissing_CreatesIt()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "bago", "settings.ini");

                new IniSettingsStore(filePath).Save(CreateSettings());

                Assert.True(File.Exists(filePath));
            }
        }

        /// <summary>Walang pansamantalang file na maiiwan; settings.ini lang.</summary>
        [Fact]
        public void Save_LeavesOnlyTheSettingsFile()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "settings.ini");
                var store = new IniSettingsStore(filePath);

                store.Save(CreateSettings());
                store.Save(CreateSettings());

                string[] entries = Directory.GetFileSystemEntries(directory.FullPath);
                Assert.Equal(1, entries.Length);
                Assert.Equal(filePath, entries[0]);
            }
        }

        /// <summary>Ang pangalawang save ang dapat manalo.</summary>
        [Fact]
        public void Save_WhenFileExists_ReplacesIt()
        {
            using (var directory = new TemporaryDirectory())
            {
                var store = new IniSettingsStore(Path.Combine(directory.FullPath, "settings.ini"));
                store.Save(CreateSettings());
                AppSettings changed = CreateSettings();
                changed.ServerPath = Path.Combine("root", "bagong server");

                store.Save(changed);

                Assert.Equal(changed.ServerPath, store.Load().ServerPath);
            }
        }

        /// <summary>Dapat UTF-8 na walang BOM, may schema_version, at tamang mga key (para sa BAT).</summary>
        [Fact]
        public void Save_WritesUtf8WithoutBomAndExpectedKeys()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "settings.ini");

                new IniSettingsStore(filePath).Save(CreateSettings());

                byte[] bytes = File.ReadAllBytes(filePath);
                Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
                string text = File.ReadAllText(filePath);
                Assert.Contains("schema_version=1", text);
                Assert.Contains("server_path=", text);
                Assert.Contains("data_source_3_path=", text);
            }
        }

        /// <summary>Nilalaktawan ang comment, blangkong linya, hindi kilalang key, at maling linya; hindi case-sensitive ang key.</summary>
        [Fact]
        public void Load_IgnoresCommentsBlankLinesAndUnknownKeys()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "settings.ini");
                File.WriteAllText(filePath, "; comment\r\n\r\nserver_path=A\r\nunknown_key=1\r\nwalang separator\r\nSAVING_PATH = B \r\n");

                AppSettings settings = new IniSettingsStore(filePath).Load();

                Assert.Equal("A", settings.ServerPath);
                Assert.Equal("B", settings.SavingPath);
                Assert.Equal(string.Empty, settings.SendToPath);
            }
        }

        /// <summary>Ang unang "=" lang ang hiwalay; ang "=" sa loob ng halaga ay nananatili.</summary>
        [Fact]
        public void Load_KeepsEqualsSignInsideValue()
        {
            using (var directory = new TemporaryDirectory())
            {
                string filePath = Path.Combine(directory.FullPath, "settings.ini");
                File.WriteAllText(filePath, "server_path=C:\\a=b\r\n");

                Assert.Equal("C:\\a=b", new IniSettingsStore(filePath).Load().ServerPath);
            }
        }

        /// <summary>Path na may line break ay dapat tanggihan at hindi dapat masira ang lumang file.</summary>
        [Fact]
        public void Save_WhenPathHasLineBreak_ThrowsAndKeepsOldFile()
        {
            using (var directory = new TemporaryDirectory())
            {
                var store = new IniSettingsStore(Path.Combine(directory.FullPath, "settings.ini"));
                AppSettings good = CreateSettings();
                store.Save(good);
                AppSettings bad = CreateSettings();
                bad.SavingPath = "a\r\nb";

                Assert.Throws<ArgumentException>(() => store.Save(bad));

                Assert.Equal(good.SavingPath, store.Load().SavingPath);
            }
        }

        /// <summary>Blangko o relative na path ng file ay ArgumentException.</summary>
        [Theory]
        [InlineData("")]
        [InlineData("settings.ini")]
        public void Constructor_WhenPathIsNotAbsolute_Throws(string path)
        {
            Assert.Throws<ArgumentException>(() => new IniSettingsStore(path));
        }

        /// <summary>Ang lugar ng file ay %LocalAppData%\app\settings.ini.</summary>
        [Fact]
        public void SettingsLocation_PointsToLocalAppDataUnderApplicationFolder()
        {
            string expected = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TestApp",
                "settings.ini");

            Assert.Equal(expected, SettingsLocation.GetFilePath("TestApp"));
        }
    }
}
