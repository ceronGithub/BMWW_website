// FILE     : SettingsLocation.cs
// PURPOSE  : Nagsasabi kung nasaan ang settings.ini ng bawat user.
// DEPENDS  : SettingsConstants
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.IO;

namespace SliderLapping.Infrastructure.Settings
{
    /// <summary>Lugar ng settings file: %LocalAppData%\&lt;app&gt;\settings.ini, kada user.</summary>
    public static class SettingsLocation
    {
        /// <summary>Buong path ng settings.ini ng kasalukuyang user.</summary>
        /// <param name="applicationName">Pangalan ng app (pangalan ng folder).</param>
        /// <returns>Buong path; hindi pa tiyak na umiiral.</returns>
        public static string GetFilePath(string applicationName)
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                applicationName,
                SettingsConstants.FileName);
        }
    }
}
