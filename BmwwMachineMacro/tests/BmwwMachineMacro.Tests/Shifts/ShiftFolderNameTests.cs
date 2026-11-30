using System;
using BmwwMachineMacro.Core.Shifts;
using Xunit;

namespace BmwwMachineMacro.Tests.Shifts
{
    public class ShiftFolderNameTests
    {
        [Fact]
        public void Build_MorningShift_UsesTheDateAndMorning()
        {
            var period = new ShiftPeriod(ShiftKind.Morning, new DateTime(2026, 11, 26, 7, 0, 0), new DateTime(2026, 11, 26, 19, 0, 0));

            Assert.Equal("2026-11-26_morning", ShiftFolderName.Build(period));
        }

        [Fact]
        public void Build_NightShiftCrossingMidnight_UsesTheDateOfTheStart()
        {
            var period = new ShiftPeriod(ShiftKind.Night, new DateTime(2026, 11, 26, 19, 0, 0), new DateTime(2026, 11, 27, 7, 0, 0));

            Assert.Equal("2026-11-26_night", ShiftFolderName.Build(period));
        }

        [Fact]
        public void Build_NullPeriod_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => ShiftFolderName.Build(null));
        }
    }
}
