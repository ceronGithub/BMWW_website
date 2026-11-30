namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The text exactly as the user typed it in the Settings screen (spec A1, section 3).
    /// SettingsInputValidator turns it into MachineSettings, or into a list of issues.
    /// </summary>
    public sealed class SettingsInput
    {
        /// <summary>Gets or sets the server path text.</summary>
        public string ServerPath { get; set; } = string.Empty;

        /// <summary>Gets or sets the data source 1 text.</summary>
        public string DataSource1 { get; set; } = string.Empty;

        /// <summary>Gets or sets the data source 2 text.</summary>
        public string DataSource2 { get; set; } = string.Empty;

        /// <summary>Gets or sets the data source 3 text.</summary>
        public string DataSource3 { get; set; } = string.Empty;

        /// <summary>Gets or sets the saving path text.</summary>
        public string SavingPath { get; set; } = string.Empty;

        /// <summary>Gets or sets the machine name text.</summary>
        public string MachineName { get; set; } = string.Empty;

        /// <summary>Gets or sets the Morning shift start text (hh:mm:ss AM/PM).</summary>
        public string MorningStart { get; set; } = string.Empty;

        /// <summary>Gets or sets the Morning shift end text (hh:mm:ss AM/PM).</summary>
        public string MorningEnd { get; set; } = string.Empty;

        /// <summary>Gets or sets the Night shift start text (hh:mm:ss AM/PM).</summary>
        public string NightStart { get; set; } = string.Empty;

        /// <summary>Gets or sets the Night shift end text (hh:mm:ss AM/PM).</summary>
        public string NightEnd { get; set; } = string.Empty;

        /// <summary>Gets or sets the idle timeout text (minutes).</summary>
        public string IdleTimeout { get; set; } = string.Empty;

        /// <summary>Gets or sets the search delay text (seconds).</summary>
        public string SearchDelay { get; set; } = string.Empty;

        /// <summary>Gets or sets the sync interval text (seconds).</summary>
        public string SyncInterval { get; set; } = string.Empty;

        /// <summary>Gets or sets the search timeout text (seconds).</summary>
        public string SearchTimeout { get; set; } = string.Empty;

        /// <summary>Gets or sets the hold alert count text.</summary>
        public string HoldAlertCount { get; set; } = string.Empty;
    }
}
