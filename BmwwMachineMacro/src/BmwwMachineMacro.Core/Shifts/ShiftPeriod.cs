using System;

namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// One real run of a shift, with the exact date and time it starts and ends.
    /// A Night shift that crosses midnight has an End on the next calendar day.
    /// </summary>
    public sealed class ShiftPeriod
    {
        /// <summary>Creates a shift period.</summary>
        /// <param name="kind">Which shift it is.</param>
        /// <param name="start">When it starts (local time).</param>
        /// <param name="end">When it ends (local time); must be after the start.</param>
        public ShiftPeriod(ShiftKind kind, DateTime start, DateTime end)
        {
            if (end <= start)
            {
                throw new ArgumentException("A shift must end after it starts.", nameof(end));
            }

            Kind = kind;
            Start = start;
            End = end;
        }

        /// <summary>Gets which shift it is.</summary>
        public ShiftKind Kind { get; }

        /// <summary>Gets when the shift starts (local time).</summary>
        public DateTime Start { get; }

        /// <summary>Gets when the shift ends (local time).</summary>
        public DateTime End { get; }

        /// <summary>Tells whether a moment is inside the shift. The start counts, the end does not.</summary>
        /// <param name="moment">The moment to check.</param>
        /// <returns>True when the shift is running at that moment.</returns>
        public bool Contains(DateTime moment)
        {
            return moment >= Start && moment < End;
        }
    }
}
