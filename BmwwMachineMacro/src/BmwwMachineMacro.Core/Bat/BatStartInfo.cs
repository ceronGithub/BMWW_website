using System;
using System.IO;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// What is needed to start one BAT file. The BAT file is called as
    /// <c>script "settings.ini" "stop file"</c>. The BAT must read everything from the
    /// settings.ini (it never takes other input), and it must exit with code 0 soon after
    /// the stop file appears. If it does not, the app ends it by force.
    /// </summary>
    public sealed class BatStartInfo
    {
        private const string StopFileExtension = ".stop";
        private const string LockFileExtension = ".lock";

        /// <summary>Creates the start info.</summary>
        /// <param name="scriptPath">Full path of the BAT file.</param>
        /// <param name="settingsIniPath">Full path of the settings.ini that the app wrote for the BAT.</param>
        public BatStartInfo(string scriptPath, string settingsIniPath)
        {
            if (string.IsNullOrWhiteSpace(scriptPath))
            {
                throw new ArgumentException("Script path is required.", nameof(scriptPath));
            }

            if (string.IsNullOrWhiteSpace(settingsIniPath))
            {
                throw new ArgumentException("Settings.ini path is required.", nameof(settingsIniPath));
            }

            ScriptPath = scriptPath;
            SettingsIniPath = settingsIniPath;
        }

        /// <summary>Gets the full path of the BAT file.</summary>
        public string ScriptPath { get; }

        /// <summary>Gets the full path of the settings.ini given to the BAT.</summary>
        public string SettingsIniPath { get; }

        /// <summary>
        /// Gets the path of the stop file: next to the settings.ini, named after the BAT file
        /// (for example lot-tracking.stop). When it exists, the BAT must exit.
        /// </summary>
        public string StopFilePath
        {
            get { return BuildSiblingPath(StopFileExtension); }
        }

        /// <summary>
        /// Gets the path of the lock file: next to the settings.ini, named after the BAT file
        /// (for example lot-tracking.lock). Only one copy of the app can hold it.
        /// </summary>
        public string LockFilePath
        {
            get { return BuildSiblingPath(LockFileExtension); }
        }

        private string BuildSiblingPath(string extension)
        {
            string folder = Path.GetDirectoryName(SettingsIniPath) ?? string.Empty;
            string name = Path.GetFileNameWithoutExtension(ScriptPath) + extension;
            return Path.Combine(folder, name);
        }
    }
}
