namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The kind of problem found in the Settings input (spec A1, section 9).
    /// The screen turns each code into a friendly message.
    /// </summary>
    public enum SettingsIssueCode
    {
        /// <summary>The field is blank but a value is needed.</summary>
        Required,

        /// <summary>The time is not in the format hh:mm:ss AM/PM.</summary>
        InvalidTimeFormat,

        /// <summary>The value is not a whole number greater than 0.</summary>
        InvalidNumber,

        /// <summary>The machine name has characters that are not allowed.</summary>
        InvalidMachineName,

        /// <summary>A shift has the same start and end time.</summary>
        ShiftStartEqualsEnd,

        /// <summary>The Morning and Night shifts overlap.</summary>
        ShiftOverlap
    }
}
