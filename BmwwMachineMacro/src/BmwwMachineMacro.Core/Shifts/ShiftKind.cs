namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// The two shifts of the Settings screen (spec A1, section 3B).
    /// </summary>
    public enum ShiftKind
    {
        /// <summary>The Morning shift.</summary>
        Morning,

        /// <summary>The Night shift. It may cross midnight.</summary>
        Night
    }
}
