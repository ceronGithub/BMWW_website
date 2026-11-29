namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The five paths typed in the Settings screen (spec A1, section 3A).
    /// A blank path means the user has not typed it yet.
    /// </summary>
    public sealed class PathSettings
    {
        /// <summary>Gets or sets the server path.</summary>
        public string ServerPath { get; set; } = string.Empty;

        /// <summary>Gets or sets data source 1 (Master and Calibration).</summary>
        public string DataSource1 { get; set; } = string.Empty;

        /// <summary>Gets or sets data source 2 (Lot Tracking and File Search).</summary>
        public string DataSource2 { get; set; } = string.Empty;

        /// <summary>Gets or sets data source 3 (Lot Tracking and File Search).</summary>
        public string DataSource3 { get; set; } = string.Empty;

        /// <summary>Gets or sets the saving path.</summary>
        public string SavingPath { get; set; } = string.Empty;
    }
}
