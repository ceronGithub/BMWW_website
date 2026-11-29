using System;
using BmwwMachineMacro.Core.Time;

namespace BmwwMachineMacro.Infrastructure.Time
{
    /// <summary>The real clock of the PC.</summary>
    public sealed class SystemClock : IClock
    {
        /// <inheritdoc />
        public DateTime Now
        {
            get { return DateTime.Now; }
        }
    }
}
