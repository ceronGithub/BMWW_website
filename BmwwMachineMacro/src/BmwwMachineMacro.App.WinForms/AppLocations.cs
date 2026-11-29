using System;
using System.IO;

namespace BmwwMachineMacro.App.WinForms
{
    /// <summary>Where the app keeps its own files, next to the .exe.</summary>
    internal static class AppLocations
    {
        private const string LogsFolderName = "logs";

        /// <summary>Gets the folder of the daily log files.</summary>
        public static string GetLogsFolder()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, LogsFolderName);
        }
    }
}
