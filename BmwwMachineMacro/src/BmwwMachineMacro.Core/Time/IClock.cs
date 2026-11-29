using System;

namespace BmwwMachineMacro.Core.Time
{
    /// <summary>
    /// Gives the current local date and time.
    /// Logic uses this instead of DateTime.Now so it can be tested.
    /// </summary>
    public interface IClock
    {
        /// <summary>Gets the current local date and time.</summary>
        DateTime Now { get; }
    }
}
