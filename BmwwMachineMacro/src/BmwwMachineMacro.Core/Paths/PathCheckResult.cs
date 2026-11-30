using System;
using BmwwMachineMacro.Core.Settings;

namespace BmwwMachineMacro.Core.Paths
{
    /// <summary>
    /// The result of testing one path: Connected or Not connected, why, and when.
    /// </summary>
    public sealed class PathCheckResult
    {
        /// <summary>Creates a result.</summary>
        /// <param name="field">Which path was tested.</param>
        /// <param name="reason">Why the path is Connected or Not connected.</param>
        /// <param name="checkedAt">When the test finished (local time).</param>
        public PathCheckResult(SettingsField field, PathCheckReason reason, DateTime checkedAt)
        {
            Field = field;
            Reason = reason;
            CheckedAt = checkedAt;
        }

        /// <summary>Gets which path was tested.</summary>
        public SettingsField Field { get; }

        /// <summary>Gets why the path is Connected or Not connected.</summary>
        public PathCheckReason Reason { get; }

        /// <summary>Gets when the test finished (local time).</summary>
        public DateTime CheckedAt { get; }

        /// <summary>Gets a value indicating whether the path is Connected.</summary>
        public bool IsConnected
        {
            get { return Reason == PathCheckReason.Connected; }
        }
    }
}
