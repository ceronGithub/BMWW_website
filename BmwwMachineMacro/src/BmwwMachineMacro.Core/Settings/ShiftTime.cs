using System;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Start and end time of one shift, as a time of day.
    /// A null value means the user has not typed it yet.
    /// </summary>
    public sealed class ShiftTime
    {
        /// <summary>Gets or sets the shift start (time of day).</summary>
        public TimeSpan? Start { get; set; }

        /// <summary>Gets or sets the shift end (time of day).</summary>
        public TimeSpan? End { get; set; }
    }
}
