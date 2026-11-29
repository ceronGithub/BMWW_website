namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Timing and limit settings (spec A1, section 3D).
    /// A null value means the user has not typed it yet.
    /// </summary>
    public sealed class TimingSettings
    {
        /// <summary>Gets or sets minutes without a new file before a measurement is "done".</summary>
        public int? IdleTimeoutMinutes { get; set; }

        /// <summary>Gets or sets seconds a file must stay unchanged before it is read or sent.</summary>
        public int? SearchDelaySeconds { get; set; } = TimingDefaults.SearchDelaySeconds;

        /// <summary>Gets or sets how often (seconds) the server path is tried again.</summary>
        public int? SyncIntervalSeconds { get; set; }

        /// <summary>Gets or sets how long (seconds) a file search may run.</summary>
        public int? SearchTimeoutSeconds { get; set; } = TimingDefaults.SearchTimeoutSeconds;

        /// <summary>Gets or sets the measurement count at which an open lot is highlighted.</summary>
        public int? HoldAlertCount { get; set; } = TimingDefaults.HoldAlertCount;
    }
}
