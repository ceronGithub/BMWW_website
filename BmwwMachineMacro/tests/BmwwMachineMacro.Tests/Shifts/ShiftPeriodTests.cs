using System;
using BmwwMachineMacro.Core.Shifts;
using Xunit;

namespace BmwwMachineMacro.Tests.Shifts
{
    public class ShiftPeriodTests
    {
        private static readonly DateTime Start = new DateTime(2026, 11, 26, 19, 0, 0);
        private static readonly DateTime End = new DateTime(2026, 11, 27, 7, 0, 0);

        [Fact]
        public void Contains_IncludesTheStartAndExcludesTheEnd()
        {
            var period = new ShiftPeriod(ShiftKind.Night, Start, End);

            Assert.True(period.Contains(Start));
            Assert.True(period.Contains(End.AddSeconds(-1)));
            Assert.False(period.Contains(End));
            Assert.False(period.Contains(Start.AddSeconds(-1)));
        }

        [Fact]
        public void Constructor_EndNotAfterStart_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShiftPeriod(ShiftKind.Night, Start, Start));
            Assert.Throws<ArgumentException>(() => new ShiftPeriod(ShiftKind.Night, End, Start));
        }
    }
}
