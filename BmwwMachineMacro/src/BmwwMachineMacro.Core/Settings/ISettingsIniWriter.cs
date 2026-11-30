namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Writes settings.ini for the BAT files (spec A1, section 8).
    /// The app calls it on every Start, manual or automatic.
    /// </summary>
    public interface ISettingsIniWriter
    {
        /// <summary>Writes settings.ini, replacing the old one.</summary>
        /// <param name="settings">Valid settings with connected paths.</param>
        /// <param name="shiftFolder">Name of the current shift folder, for example 2026-11-26_night.</param>
        void Write(MachineSettings settings, string shiftFolder);
    }
}
