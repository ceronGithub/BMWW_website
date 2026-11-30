namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// One problem found in the Settings input.
    /// </summary>
    public sealed class SettingsIssue
    {
        /// <summary>Creates an issue.</summary>
        /// <param name="field">The field the problem is about.</param>
        /// <param name="code">The kind of problem.</param>
        /// <param name="relatedField">The second field, when two fields clash (for example two shifts).</param>
        public SettingsIssue(SettingsField field, SettingsIssueCode code, SettingsField? relatedField = null)
        {
            Field = field;
            Code = code;
            RelatedField = relatedField;
        }

        /// <summary>Gets the field the problem is about.</summary>
        public SettingsField Field { get; }

        /// <summary>Gets the kind of problem.</summary>
        public SettingsIssueCode Code { get; }

        /// <summary>Gets the second field when two fields clash; otherwise null.</summary>
        public SettingsField? RelatedField { get; }
    }
}
