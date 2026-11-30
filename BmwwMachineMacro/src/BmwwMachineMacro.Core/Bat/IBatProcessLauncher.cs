namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Starts a BAT file as a hidden process whose output goes to the app log.
    /// </summary>
    public interface IBatProcessLauncher
    {
        /// <summary>Starts the BAT file.</summary>
        /// <param name="startInfo">Which BAT file, and its settings.ini.</param>
        /// <returns>The running process.</returns>
        /// <exception cref="BatLaunchException">The process could not be started.</exception>
        IBatProcess Launch(BatStartInfo startInfo);
    }
}
