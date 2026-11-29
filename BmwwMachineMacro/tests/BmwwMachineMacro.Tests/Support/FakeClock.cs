using System;
using BmwwMachineMacro.Core.Time;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeClock : IClock
    {
        public FakeClock(DateTime now)
        {
            Now = now;
        }

        public DateTime Now { get; set; }
    }
}
