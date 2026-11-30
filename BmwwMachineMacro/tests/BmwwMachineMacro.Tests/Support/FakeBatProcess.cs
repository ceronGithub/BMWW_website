using System;
using System.Collections.Generic;
using BmwwMachineMacro.Core.Bat;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeBatProcess : IBatProcess
    {
        public bool HasExited { get; set; }

        public int? ExitCode { get; set; }

        public bool IsDisposed { get; private set; }

        public List<TimeSpan> StopCalls { get; } = new List<TimeSpan>();

        public void Stop(TimeSpan gracePeriod)
        {
            StopCalls.Add(gracePeriod);
            HasExited = true;
            ExitCode = 0;
        }

        public void Dispose()
        {
            IsDisposed = true;
        }
    }
}
