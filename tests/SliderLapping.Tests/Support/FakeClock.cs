// FILE     : FakeClock.cs
// PURPOSE  : Orasan na kontrolado ng test.
// DEPENDS  : IClock
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;
using SliderLapping.Core.Time;

namespace SliderLapping.Tests.Support
{
    /// <summary>Fake na IClock; ang test ang nagtatakda ng oras.</summary>
    /// <remarks>
    /// Used by: FileAppLoggerTests.
    /// Uses: IClock.
    /// </remarks>
    public sealed class FakeClock : IClock
    {
        // Oras na ibabalik. Para sa: tiyak na timestamp sa test. Ginagamit sa: FileAppLogger (sa loob ng tests)
        public DateTime Now { get; set; }
    }
}
