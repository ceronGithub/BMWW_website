using System;
using System.Collections.Generic;
using BmwwMachineMacro.Core.Settings;

namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// Finds the current, the previous and the next shift for a given moment
    /// (spec A1, sections 5 and 7). The Night shift may cross midnight and then
    /// belongs to the date it started. The time between two shifts, if any,
    /// belongs to no shift.
    /// </summary>
    public sealed class ShiftEngine
    {
        private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

        // Every shift repeats daily and lasts less than a day, so these days cover
        // the current, the previous and the next run of both shifts.
        private const int FirstDayOffset = -2;
        private const int LastDayOffset = 1;

        private readonly TimeSpan _morningStart;
        private readonly TimeSpan _morningEnd;
        private readonly TimeSpan _nightStart;
        private readonly TimeSpan _nightEnd;

        /// <summary>Creates the engine.</summary>
        /// <param name="shifts">Valid shift times: all four filled, no shift with equal start and end, no overlap.</param>
        /// <exception cref="ArgumentException">The shift times are not valid.</exception>
        public ShiftEngine(ShiftSettings shifts)
        {
            if (shifts == null)
            {
                throw new ArgumentNullException(nameof(shifts));
            }

            _morningStart = RequireTime(shifts.Morning.Start, "Morning start");
            _morningEnd = RequireTime(shifts.Morning.End, "Morning end");
            _nightStart = RequireTime(shifts.Night.Start, "Night start");
            _nightEnd = RequireTime(shifts.Night.End, "Night end");

            if (_morningStart == _morningEnd || _nightStart == _nightEnd)
            {
                throw new ArgumentException("A shift cannot have the same start and end.", nameof(shifts));
            }

            if (ShiftOverlapChecker.Overlap(_morningStart, _morningEnd, _nightStart, _nightEnd))
            {
                throw new ArgumentException("The Morning and Night shifts overlap.", nameof(shifts));
            }
        }

        /// <summary>Finds the shift that is running at a moment.</summary>
        /// <param name="now">The moment (local time).</param>
        /// <returns>The shift, or null when the moment is between two shifts.</returns>
        public ShiftPeriod GetCurrent(DateTime now)
        {
            foreach (ShiftPeriod period in PeriodsAround(now))
            {
                if (period.Contains(now))
                {
                    return period;
                }
            }

            return null;
        }

        /// <summary>Finds the shift that ended last, that is, the shift before the current one.</summary>
        /// <param name="now">The moment (local time).</param>
        /// <returns>The latest shift that ended at or before the moment.</returns>
        public ShiftPeriod GetPrevious(DateTime now)
        {
            ShiftPeriod previous = null;

            foreach (ShiftPeriod period in PeriodsAround(now))
            {
                bool isLater = previous == null || period.End > previous.End;
                if (period.End <= now && isLater)
                {
                    previous = period;
                }
            }

            return previous;
        }

        /// <summary>Finds the shift that starts next.</summary>
        /// <param name="now">The moment (local time).</param>
        /// <returns>The earliest shift that starts after the moment.</returns>
        public ShiftPeriod GetNext(DateTime now)
        {
            ShiftPeriod next = null;

            foreach (ShiftPeriod period in PeriodsAround(now))
            {
                bool isEarlier = next == null || period.Start < next.Start;
                if (period.Start > now && isEarlier)
                {
                    next = period;
                }
            }

            return next;
        }

        private IEnumerable<ShiftPeriod> PeriodsAround(DateTime now)
        {
            for (int dayOffset = FirstDayOffset; dayOffset <= LastDayOffset; dayOffset++)
            {
                DateTime day = now.Date.AddDays(dayOffset);
                yield return CreatePeriod(ShiftKind.Morning, day, _morningStart, _morningEnd);
                yield return CreatePeriod(ShiftKind.Night, day, _nightStart, _nightEnd);
            }
        }

        private static ShiftPeriod CreatePeriod(ShiftKind kind, DateTime day, TimeSpan start, TimeSpan end)
        {
            TimeSpan duration = end > start ? end - start : end + OneDay - start;
            DateTime periodStart = day + start;
            return new ShiftPeriod(kind, periodStart, periodStart + duration);
        }

        private static TimeSpan RequireTime(TimeSpan? value, string name)
        {
            if (!value.HasValue)
            {
                throw new ArgumentException(name + " time is missing.");
            }

            return value.Value;
        }
    }
}
