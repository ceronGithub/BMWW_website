using System;
using BmwwMachineMacro.Core.Settings;
using BmwwMachineMacro.Core.Shifts;
using BmwwMachineMacro.Tests.Support;
using Xunit;

namespace BmwwMachineMacro.Tests.Shifts
{
    public class ShiftEngineTests
    {
        private readonly ShiftEngine _noGap = new ShiftEngine(ShiftSettingsFactory.CreateWithoutGap());
        private readonly ShiftEngine _withGap = new ShiftEngine(ShiftSettingsFactory.CreateWithGap());

        [Fact]
        public void GetCurrent_DuringTheMorning_ReturnsTheMorningOfThatDay()
        {
            ShiftPeriod period = _noGap.GetCurrent(new DateTime(2026, 11, 26, 10, 0, 0));

            AssertPeriod(period, ShiftKind.Morning, new DateTime(2026, 11, 26, 7, 0, 0), new DateTime(2026, 11, 26, 19, 0, 0));
        }

        [Fact]
        public void GetCurrent_NightBeforeMidnight_ReturnsTheNightThatStartedToday()
        {
            ShiftPeriod period = _noGap.GetCurrent(new DateTime(2026, 11, 26, 23, 30, 0));

            AssertPeriod(period, ShiftKind.Night, new DateTime(2026, 11, 26, 19, 0, 0), new DateTime(2026, 11, 27, 7, 0, 0));
        }

        [Fact]
        public void GetCurrent_NightAfterMidnight_ReturnsTheNightThatStartedYesterday()
        {
            ShiftPeriod period = _noGap.GetCurrent(new DateTime(2026, 11, 27, 2, 0, 0));

            AssertPeriod(period, ShiftKind.Night, new DateTime(2026, 11, 26, 19, 0, 0), new DateTime(2026, 11, 27, 7, 0, 0));
            Assert.Equal("2026-11-26_night", ShiftFolderName.Build(period));
        }

        [Fact]
        public void GetCurrent_NightAfterMidnightOnJanuaryFirst_BelongsToTheLastDayOfTheYear()
        {
            ShiftPeriod period = _noGap.GetCurrent(new DateTime(2027, 1, 1, 1, 0, 0));

            Assert.Equal("2026-12-31_night", ShiftFolderName.Build(period));
        }

        [Fact]
        public void GetCurrent_AtTheExactStart_IsInTheNewShift()
        {
            Assert.Equal(ShiftKind.Morning, _noGap.GetCurrent(new DateTime(2026, 11, 26, 7, 0, 0)).Kind);
            Assert.Equal(ShiftKind.Night, _noGap.GetCurrent(new DateTime(2026, 11, 26, 19, 0, 0)).Kind);
        }

        [Fact]
        public void GetCurrent_OneSecondBeforeTheEnd_IsStillInTheShift()
        {
            Assert.Equal(ShiftKind.Night, _noGap.GetCurrent(new DateTime(2026, 11, 27, 6, 59, 59)).Kind);
        }

        [Fact]
        public void GetCurrent_BetweenTwoShifts_ReturnsNull()
        {
            Assert.Null(_withGap.GetCurrent(new DateTime(2026, 11, 26, 15, 0, 0)));
            Assert.Null(_withGap.GetCurrent(new DateTime(2026, 11, 26, 14, 0, 0)));
        }

        [Fact]
        public void GetNext_DuringTheMorning_ReturnsTheNightOfTheSameDay()
        {
            ShiftPeriod period = _noGap.GetNext(new DateTime(2026, 11, 26, 10, 0, 0));

            AssertPeriod(period, ShiftKind.Night, new DateTime(2026, 11, 26, 19, 0, 0), new DateTime(2026, 11, 27, 7, 0, 0));
        }

        [Fact]
        public void GetNext_DuringTheNight_ReturnsTheMorningOfTheNextDay()
        {
            ShiftPeriod period = _noGap.GetNext(new DateTime(2026, 11, 26, 23, 30, 0));

            AssertPeriod(period, ShiftKind.Morning, new DateTime(2026, 11, 27, 7, 0, 0), new DateTime(2026, 11, 27, 19, 0, 0));
        }

        [Fact]
        public void GetNext_NightAfterMidnight_ReturnsTheMorningOfTheSameDay()
        {
            ShiftPeriod period = _noGap.GetNext(new DateTime(2026, 11, 27, 2, 0, 0));

            Assert.Equal(new DateTime(2026, 11, 27, 7, 0, 0), period.Start);
        }

        [Fact]
        public void GetNext_AtTheExactStart_SkipsToTheFollowingShift()
        {
            ShiftPeriod period = _noGap.GetNext(new DateTime(2026, 11, 26, 7, 0, 0));

            Assert.Equal(ShiftKind.Night, period.Kind);
        }

        [Fact]
        public void GetNext_InTheGap_ReturnsTheShiftThatStartsAfterIt()
        {
            ShiftPeriod period = _withGap.GetNext(new DateTime(2026, 11, 26, 15, 0, 0));

            AssertPeriod(period, ShiftKind.Night, new DateTime(2026, 11, 26, 22, 0, 0), new DateTime(2026, 11, 27, 6, 0, 0));
        }

        [Fact]
        public void GetPrevious_DuringTheMorning_ReturnsTheNightThatEndedThisMorning()
        {
            ShiftPeriod period = _noGap.GetPrevious(new DateTime(2026, 11, 26, 10, 0, 0));

            AssertPeriod(period, ShiftKind.Night, new DateTime(2026, 11, 25, 19, 0, 0), new DateTime(2026, 11, 26, 7, 0, 0));
        }

        [Fact]
        public void GetPrevious_NightAfterMidnight_ReturnsTheMorningOfYesterday()
        {
            ShiftPeriod period = _noGap.GetPrevious(new DateTime(2026, 11, 27, 2, 0, 0));

            AssertPeriod(period, ShiftKind.Morning, new DateTime(2026, 11, 26, 7, 0, 0), new DateTime(2026, 11, 26, 19, 0, 0));
        }

        [Fact]
        public void GetPrevious_InTheGap_ReturnsTheShiftThatJustEnded()
        {
            ShiftPeriod period = _withGap.GetPrevious(new DateTime(2026, 11, 26, 15, 0, 0));

            AssertPeriod(period, ShiftKind.Morning, new DateTime(2026, 11, 26, 6, 0, 0), new DateTime(2026, 11, 26, 14, 0, 0));
        }

        [Fact]
        public void GetPrevious_AtTheExactEnd_ReturnsTheShiftThatJustEnded()
        {
            ShiftPeriod period = _withGap.GetPrevious(new DateTime(2026, 11, 26, 14, 0, 0));

            Assert.Equal(ShiftKind.Morning, period.Kind);
        }

        [Fact]
        public void Constructor_NullShifts_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new ShiftEngine(null));
        }

        [Fact]
        public void Constructor_MissingTime_Throws()
        {
            ShiftSettings shifts = ShiftSettingsFactory.CreateWithoutGap();
            shifts.Night.End = null;

            Assert.Throws<ArgumentException>(() => new ShiftEngine(shifts));
        }

        [Fact]
        public void Constructor_ShiftWithSameStartAndEnd_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShiftEngine(ShiftSettingsFactory.Create(7, 7, 19, 6)));
        }

        [Fact]
        public void Constructor_OverlappingShifts_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ShiftEngine(ShiftSettingsFactory.Create(7, 19, 17, 7)));
        }

        private static void AssertPeriod(ShiftPeriod period, ShiftKind kind, DateTime start, DateTime end)
        {
            Assert.NotNull(period);
            Assert.Equal(kind, period.Kind);
            Assert.Equal(start, period.Start);
            Assert.Equal(end, period.End);
        }
    }
}
