using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Paths;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Paths
{
    public class PathCheckerTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 30, 8, 15, 30);

        private readonly FakeDirectoryProbe _probe = new FakeDirectoryProbe();
        private readonly FakeClock _clock = new FakeClock(Now);

        [Fact]
        public async Task CheckAsync_ExistingWritableFolder_IsConnected()
        {
            _probe.AddConnectedPath(@"D:\saving");
            PathChecker checker = CreateChecker();

            PathCheckResult result = await checker.CheckAsync(SettingsField.SavingPath, @"D:\saving");

            Assert.True(result.IsConnected);
            Assert.Equal(PathCheckReason.Connected, result.Reason);
            Assert.Equal(SettingsField.SavingPath, result.Field);
            Assert.Equal(Now, result.CheckedAt);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public async Task CheckAsync_BlankPath_IsNotConnected(string path)
        {
            PathChecker checker = CreateChecker();

            PathCheckResult result = await checker.CheckAsync(SettingsField.ServerPath, path);

            Assert.False(result.IsConnected);
            Assert.Equal(PathCheckReason.Blank, result.Reason);
        }

        [Fact]
        public async Task CheckAsync_MissingFolder_IsNotConnected()
        {
            PathChecker checker = CreateChecker();

            PathCheckResult result = await checker.CheckAsync(SettingsField.DataSource1, @"D:\missing");

            Assert.False(result.IsConnected);
            Assert.Equal(PathCheckReason.NotFound, result.Reason);
        }

        [Fact]
        public async Task CheckAsync_FolderThatCannotBeWritten_IsNotConnected()
        {
            _probe.ExistingPaths.Add(@"D:\readonly");
            PathChecker checker = CreateChecker();

            PathCheckResult result = await checker.CheckAsync(SettingsField.DataSource2, @"D:\readonly");

            Assert.False(result.IsConnected);
            Assert.Equal(PathCheckReason.NotWritable, result.Reason);
        }

        [Fact]
        public async Task CheckAsync_FolderThatDoesNotAnswer_TimesOutAndDoesNotBlock()
        {
            _probe.AddConnectedPath(@"\\server\share");
            _probe.BlockUntil = new ManualResetEventSlim(false);
            PathChecker checker = CreateChecker(TimeSpan.FromMilliseconds(100));

            try
            {
                PathCheckResult result = await checker.CheckAsync(SettingsField.ServerPath, @"\\server\share");

                Assert.False(result.IsConnected);
                Assert.Equal(PathCheckReason.TimedOut, result.Reason);
            }
            finally
            {
                _probe.BlockUntil.Set();
            }
        }

        [Fact]
        public async Task CheckAllAsync_ReturnsFiveResultsInTheOrderOfTheScreen()
        {
            _probe.AddConnectedPath(@"\\server\share");
            _probe.AddConnectedPath(@"D:\saving");
            var paths = new PathSettings
            {
                ServerPath = @"\\server\share",
                DataSource1 = @"D:\missing",
                DataSource2 = string.Empty,
                DataSource3 = @"D:\missing",
                SavingPath = @"D:\saving"
            };
            PathChecker checker = CreateChecker();

            IReadOnlyList<PathCheckResult> results = await checker.CheckAllAsync(paths);

            Assert.Equal(5, results.Count);
            Assert.Equal(SettingsField.ServerPath, results[0].Field);
            Assert.Equal(SettingsField.DataSource1, results[1].Field);
            Assert.Equal(SettingsField.DataSource2, results[2].Field);
            Assert.Equal(SettingsField.DataSource3, results[3].Field);
            Assert.Equal(SettingsField.SavingPath, results[4].Field);
            Assert.True(results[0].IsConnected);
            Assert.Equal(PathCheckReason.NotFound, results[1].Reason);
            Assert.Equal(PathCheckReason.Blank, results[2].Reason);
            Assert.True(results[4].IsConnected);
        }

        [Fact]
        public void Constructor_NonPositiveTimeout_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateChecker(TimeSpan.Zero));
        }

        [Fact]
        public void Constructor_NullDependencies_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new PathChecker(null, _clock));
            Assert.Throws<ArgumentNullException>(() => new PathChecker(_probe, null));
        }

        private PathChecker CreateChecker(TimeSpan? timeout = null)
        {
            return new PathChecker(_probe, _clock, timeout);
        }
    }
}
