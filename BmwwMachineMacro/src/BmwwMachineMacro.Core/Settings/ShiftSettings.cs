namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The Morning and Night shift times (spec A1, section 3B).
    /// The Night shift may cross midnight.
    /// </summary>
    public sealed class ShiftSettings
    {
        /// <summary>Gets or sets the Morning shift.</summary>
        public ShiftTime Morning { get; set; } = new ShiftTime();

        /// <summary>Gets or sets the Night shift.</summary>
        public ShiftTime Night { get; set; } = new ShiftTime();
    }
}
