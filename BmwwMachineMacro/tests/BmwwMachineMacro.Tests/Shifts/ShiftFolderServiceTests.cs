using System;
using System.IO;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Core.Shifts;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Shifts
{
    public class ShiftFolderServiceTests
    {
        private static readonly ShiftPeriod NightShift = new ShiftPeriod(
            ShiftKind.Night,
            new DateTime(2026, 11, 26, 19, 0, 0),
            new DateTime(2026, 11, 27, 7, 0, 0));

        private readonly FakeDirectoryCreator _creator = new FakeDirectoryCreator();
        private readonly FakeAppLogger _logger = new FakeAppLogger();

        [Fact]
        public void Prepare_ServerConnected_MakesTheFolderInBothPaths()
        {
            ShiftFolderService service = CreateService();

            ShiftFolderResult result = service.Prepare(NightShift, CreatePaths(), true);

            Assert.Equal("2026-11-26_night", result.FolderName);
            Assert.Equal(ShiftFolderOutcome.Ready, result.SavingOutcome);
            Assert.Equal(ShiftFolderOutcome.Ready, result.ServerOutcome);
            Assert.Equal(Path.Combine("saving", "2026-11-26_night"), result.SavingFolderPath);
            Assert.Equal(Path.Combine("server", "2026-11-26_night"), result.ServerFolderPath);
            Assert.Equal(2, _creator.CreatedPaths.Count);
        }

        [Fact]
        public void Prepare_ServerNotConnected_MakesOnlyTheSavingFolder()
        {
            ShiftFolderService service = CreateService();

            ShiftFolderResult result = service.Prepare(NightShift, CreatePaths(), false);

            Assert.Equal(ShiftFolderOutcome.Ready, result.SavingOutcome);
            Assert.Equal(ShiftFolderOutcome.SkippedNotConnected, result.ServerOutcome);
            Assert.Equal(1, _creator.CreatedPaths.Count);
            Assert.Equal(Path.Combine("saving", "2026-11-26_night"), _creator.CreatedPaths[0]);
            Assert.Equal(1, _logger.Warnings.Count);
        }

        [Fact]
        public void Prepare_SavingFolderFails_ReportsFailedAndStillTriesTheServer()
        {
            _creator.FailingPaths.Add(Path.Combine("saving", "2026-11-26_night"));
            ShiftFolderService service = CreateService();

            ShiftFolderResult result = service.Prepare(NightShift, CreatePaths(), true);

            Assert.Equal(ShiftFolderOutcome.Failed, result.SavingOutcome);
            Assert.Equal(ShiftFolderOutcome.Ready, result.ServerOutcome);
        }

        [Fact]
        public void Prepare_ServerFolderFails_ReportsFailedForTheServerOnly()
        {
            _creator.FailingPaths.Add(Path.Combine("server", "2026-11-26_night"));
            ShiftFolderService service = CreateService();

            ShiftFolderResult result = service.Prepare(NightShift, CreatePaths(), true);

            Assert.Equal(ShiftFolderOutcome.Ready, result.SavingOutcome);
            Assert.Equal(ShiftFolderOutcome.Failed, result.ServerOutcome);
        }

        [Fact]
        public void Prepare_BlankSavingPath_IsFailedAndMakesNothingThere()
        {
            ShiftFolderService service = CreateService();
            PathSettings paths = CreatePaths();
            paths.SavingPath = " ";

            ShiftFolderResult result = service.Prepare(NightShift, paths, true);

            Assert.Equal(ShiftFolderOutcome.Failed, result.SavingOutcome);
            Assert.Equal(string.Empty, result.SavingFolderPath);
            Assert.Equal(1, _creator.CreatedPaths.Count);
        }

        [Fact]
        public void Prepare_NullArguments_Throw()
        {
            ShiftFolderService service = CreateService();

            Assert.Throws<ArgumentNullException>(() => service.Prepare(null, CreatePaths(), true));
            Assert.Throws<ArgumentNullException>(() => service.Prepare(NightShift, null, true));
        }

        [Fact]
        public void Constructor_NullDependencies_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new ShiftFolderService(null, _logger));
            Assert.Throws<ArgumentNullException>(() => new ShiftFolderService(_creator, null));
        }

        private ShiftFolderService CreateService()
        {
            return new ShiftFolderService(_creator, _logger);
        }

        private static PathSettings CreatePaths()
        {
            return new PathSettings { SavingPath = "saving", ServerPath = "server" };
        }
    }
}
