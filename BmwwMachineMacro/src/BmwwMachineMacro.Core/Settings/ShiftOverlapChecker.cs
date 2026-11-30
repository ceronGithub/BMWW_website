using System;
using System.Collections.Generic;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Tells whether two shifts overlap (spec A1, section 5).
    /// A shift whose end is not after its start crosses midnight, and that is valid.
    /// A shift that ends exactly when the other starts does not overlap it.
    /// </summary>
    public static class ShiftOverlapChecker
    {
        private static readonly TimeSpan EndOfDay = TimeSpan.FromHours(24);

        /// <summary>Checks two shifts against each other.</summary>
        /// <param name="firstStart">Start of the first shift.</param>
        /// <param name="firstEnd">End of the first shift.</param>
        /// <param name="secondStart">Start of the second shift.</param>
        /// <param name="secondEnd">End of the second shift.</param>
        /// <returns>True when the two shifts share any time of the day.</returns>
        public static bool Overlap(
            TimeSpan firstStart,
            TimeSpan firstEnd,
            TimeSpan secondStart,
            TimeSpan secondEnd)
        {
            foreach (TimeRange first in ToRanges(firstStart, firstEnd))
            {
                foreach (TimeRange second in ToRanges(secondStart, secondEnd))
                {
                    if (first.Start < second.End && second.Start < first.End)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // A shift that crosses midnight is split in two parts inside one day.
        // Equal start and end count as the whole day; callers reject that case before.
        private static IEnumerable<TimeRange> ToRanges(TimeSpan start, TimeSpan end)
        {
            if (end > start)
            {
                yield return new TimeRange(start, end);
                yield break;
            }

            yield return new TimeRange(start, EndOfDay);
            yield return new TimeRange(TimeSpan.Zero, end);
        }

        private struct TimeRange
        {
            public TimeRange(TimeSpan start, TimeSpan end)
            {
                Start = start;
                End = end;
            }

            public TimeSpan Start { get; }

            public TimeSpan End { get; }
        }
    }
}
