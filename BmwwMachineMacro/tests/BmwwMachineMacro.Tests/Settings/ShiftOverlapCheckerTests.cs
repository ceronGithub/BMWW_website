using System;
using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Settings
{
    public class ShiftOverlapCheckerTests
    {
        [Theory]
        [InlineData(6, 18, 18, 6, false)]
        [InlineData(7, 19, 19, 7, false)]
        [InlineData(6, 18, 17, 6, true)]
        [InlineData(6, 18, 19, 7, true)]
        [InlineData(6, 12, 13, 18, false)]
        [InlineData(6, 12, 11, 18, true)]
        [InlineData(22, 6, 23, 5, true)]
        [InlineData(22, 6, 6, 22, false)]
        [InlineData(22, 6, 1, 3, true)]
        [InlineData(22, 6, 7, 21, false)]
        public void Overlap_FollowsTheShiftRules(int firstStart, int firstEnd, int secondStart, int secondEnd, bool expected)
        {
            bool overlap = ShiftOverlapChecker.Overlap(
                TimeSpan.FromHours(firstStart),
                TimeSpan.FromHours(firstEnd),
                TimeSpan.FromHours(secondStart),
                TimeSpan.FromHours(secondEnd));

            Assert.Equal(expected, overlap);
        }

        [Fact]
        public void Overlap_GivesTheSameAnswerWhenTheShiftsAreSwapped()
        {
            TimeSpan sixAm = TimeSpan.FromHours(6);
            TimeSpan sixPm = TimeSpan.FromHours(18);
            TimeSpan fivePm = TimeSpan.FromHours(17);

            Assert.Equal(
                ShiftOverlapChecker.Overlap(sixAm, sixPm, fivePm, sixAm),
                ShiftOverlapChecker.Overlap(fivePm, sixAm, sixAm, sixPm));
        }
    }
}
