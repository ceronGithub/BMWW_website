using System;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// The answer of IBatStartPreparer: everything is ready to start the BAT, or it is not and why.
    /// </summary>
    public sealed class BatPreparationResult
    {
        private BatPreparationResult(BatStartInfo startInfo, string failureReason)
        {
            StartInfo = startInfo;
            FailureReason = failureReason;
        }

        /// <summary>Gets a value indicating whether the BAT can be started.</summary>
        public bool IsReady
        {
            get { return StartInfo != null; }
        }

        /// <summary>Gets what to start; null when it is not ready.</summary>
        public BatStartInfo StartInfo { get; }

        /// <summary>Gets why it is not ready, for example which path failed; blank when it is ready.</summary>
        public string FailureReason { get; }

        /// <summary>Creates a ready result.</summary>
        /// <param name="startInfo">What to start.</param>
        /// <returns>The result.</returns>
        public static BatPreparationResult Ready(BatStartInfo startInfo)
        {
            if (startInfo == null)
            {
                throw new ArgumentNullException(nameof(startInfo));
            }

            return new BatPreparationResult(startInfo, string.Empty);
        }

        /// <summary>Creates a not-ready result.</summary>
        /// <param name="failureReason">Why it is not ready (required).</param>
        /// <returns>The result.</returns>
        public static BatPreparationResult NotReady(string failureReason)
        {
            if (string.IsNullOrWhiteSpace(failureReason))
            {
                throw new ArgumentException("A reason is required.", nameof(failureReason));
            }

            return new BatPreparationResult(null, failureReason);
        }
    }
}
