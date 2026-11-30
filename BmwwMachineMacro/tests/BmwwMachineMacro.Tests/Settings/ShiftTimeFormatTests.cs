using System;
using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Settings
{
    public class ShiftTimeFormatTests
    {
        [Theory]
        [InlineData("07:30:00 AM", 7, 30)]
        [InlineData("07:30:00 PM", 19, 30)]
        [InlineData("12:00:00 AM", 0, 0)]
        [InlineData("12:00:00 PM", 12, 0)]
        [InlineData("  06:00:00 PM  ", 18, 0)]
        public void TryParse_ReadsTheLockedFormat(string text, int hours, int minutes)
        {
            TimeSpan value;

            bool isValid = ShiftTimeFormat.TryParse(text, out value);

            Assert.True(isValid);
            Assert.Equal(new TimeSpan(hours, minutes, 0), value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("abc")]
        [InlineData("07:30 AM")]
        [InlineData("19:30:00")]
        [InlineData("25:00:00 AM")]
        [InlineData("07:61:00 AM")]
        [InlineData("07:30:00")]
        public void TryParse_RejectsAnythingElse(string text)
        {
            TimeSpan value;

            bool isValid = ShiftTimeFormat.TryParse(text, out value);

            Assert.False(isValid);
        }

        [Fact]
        public void Format_WritesTheLockedFormat()
        {
            Assert.Equal("07:30:00 PM", ShiftTimeFormat.Format(new TimeSpan(19, 30, 0)));
            Assert.Equal("12:00:00 AM", ShiftTimeFormat.Format(TimeSpan.Zero));
        }

        [Fact]
        public void Format_ThenTryParse_GivesTheSameTime()
        {
            TimeSpan original = new TimeSpan(18, 45, 15);
            TimeSpan value;

            bool isValid = ShiftTimeFormat.TryParse(ShiftTimeFormat.Format(original), out value);

            Assert.True(isValid);
            Assert.Equal(original, value);
        }
    }
}
