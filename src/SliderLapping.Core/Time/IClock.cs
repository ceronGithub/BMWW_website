// FILE     : IClock.cs
// PURPOSE  : Kontrata para sa kasalukuyang oras, para masubok ang logic na nakadepende sa oras.
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T00 initial
using System;

namespace SliderLapping.Core.Time
{
    /// <summary>Nagbibigay ng kasalukuyang local time; pinapalitan ng fake sa tests.</summary>
    /// <remarks>
    /// Used by: FileAppLogger.
    /// Uses: wala.
    /// </remarks>
    public interface IClock
    {
        // Kasalukuyang local time. Para sa: timestamp ng log at pagkuwenta ng retention. Ginagamit sa: FileAppLogger.Log, FileAppLogger.DeleteExpiredFiles
        DateTime Now { get; }
    }
}
