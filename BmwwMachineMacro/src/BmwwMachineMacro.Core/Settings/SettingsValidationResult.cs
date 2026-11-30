using System;
using System.Collections.Generic;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The outcome of checking the Settings input: either valid settings,
    /// or a list of issues. Never both.
    /// </summary>
    public sealed class SettingsValidationResult
    {
        private SettingsValidationResult(MachineSettings settings, IReadOnlyList<SettingsIssue> issues)
        {
            Settings = settings;
            Issues = issues;
        }

        /// <summary>Gets a value indicating whether the input has no issues.</summary>
        public bool IsValid
        {
            get { return Issues.Count == 0; }
        }

        /// <summary>Gets the checked settings. It is null when the input has issues.</summary>
        public MachineSettings Settings { get; }

        /// <summary>Gets the issues found. It is empty when the input is valid.</summary>
        public IReadOnlyList<SettingsIssue> Issues { get; }

        /// <summary>Creates the result of valid input.</summary>
        /// <param name="settings">The checked settings.</param>
        /// <returns>A result with no issues.</returns>
        public static SettingsValidationResult Success(MachineSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            return new SettingsValidationResult(settings, new List<SettingsIssue>());
        }

        /// <summary>Creates the result of input that has issues.</summary>
        /// <param name="issues">The issues found (at least one).</param>
        /// <returns>A result with the issues and no settings.</returns>
        public static SettingsValidationResult Failure(IReadOnlyList<SettingsIssue> issues)
        {
            if (issues == null || issues.Count == 0)
            {
                throw new ArgumentException("At least one issue is required.", nameof(issues));
            }

            return new SettingsValidationResult(null, issues);
        }
    }
}
