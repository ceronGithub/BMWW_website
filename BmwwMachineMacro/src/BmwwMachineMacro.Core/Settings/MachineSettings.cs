namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Everything the user types in the Settings screen (spec A1).
    /// This class only holds the values. Checking them is done elsewhere.
    /// </summary>
    public sealed class MachineSettings
    {
        /// <summary>Gets or sets the machine name (required before Start).</summary>
        public string MachineName { get; set; } = string.Empty;

        /// <summary>Gets or sets the five paths.</summary>
        public PathSettings Paths { get; set; } = new PathSettings();

        /// <summary>Gets or sets the shift times.</summary>
        public ShiftSettings Shifts { get; set; } = new ShiftSettings();

        /// <summary>Gets or sets the timing and limit settings.</summary>
        public TimingSettings Timing { get; set; } = new TimingSettings();
    }
}
