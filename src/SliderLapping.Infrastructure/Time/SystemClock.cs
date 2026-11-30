// FILE     : SystemClock.cs
// PURPOSE  : Totoong orasan ng Windows; implementasyon ng IClock.
// DEPENDS  : IClock
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using SliderLapping.Core.Time;

namespace SliderLapping.Infrastructure.Time
{
    /// <summary>Nagbibigay ng totoong kasalukuyang oras ng PC.</summary>
    /// <remarks>
    /// Used by: App (composition sa OnStartup).
    /// Uses: System.DateTime.
    /// </remarks>
    public sealed class SystemClock : IClock
    {
        // Kasalukuyang local time ng PC. Para sa: tunay na oras sa production. Ginagamit sa: FileAppLogger
        public DateTime Now => DateTime.Now;
    }
}
