// FILE     : IniSettingsStore.cs
// PURPOSE  : Nagbabasa at nagsusulat ng settings.ini (key=value; ito rin ang binabasa ng BAT).
// DEPENDS  : ISettingsStore, AppSettings, SettingField, SettingsConstants
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.IO;
using System.Text;
using SliderLapping.Core.Settings;

namespace SliderLapping.Infrastructure.Settings
{
    /// <summary>Settings sa ini file. Isinusulat sa pansamantalang file muna, saka pinapalitan ang tunay (atomic).</summary>
    public sealed class IniSettingsStore : ISettingsStore
    {
        // Buong path ng settings.ini. Para sa: lugar ng file.
        private readonly string _settingsFilePath;

        /// <summary>Gumagawa ng store.</summary>
        /// <param name="settingsFilePath">Buong path ng settings.ini; hindi blangko at hindi relative.</param>
        /// <exception cref="ArgumentException">Blangko o relative ang path.</exception>
        public IniSettingsStore(string settingsFilePath)
        {
            if (string.IsNullOrWhiteSpace(settingsFilePath) || !Path.IsPathRooted(settingsFilePath))
            {
                throw new ArgumentException("Kailangan ng buong path ng settings file.", nameof(settingsFilePath));
            }

            _settingsFilePath = settingsFilePath;
        }

        /// <summary>Binabasa ang settings.ini.</summary>
        /// <returns>Settings; blangko ang lahat ng path kung wala pang file. Hindi kilalang key at maling linya ay nilalaktawan.</returns>
        /// <exception cref="IOException">Hindi mabasa ang file.</exception>
        /// <exception cref="UnauthorizedAccessException">Walang pahintulot.</exception>
        public AppSettings Load()
        {
            var settings = new AppSettings();
            if (!File.Exists(_settingsFilePath))
            {
                return settings;
            }

            foreach (string line in File.ReadAllLines(_settingsFilePath, SettingsConstants.FileEncoding))
            {
                string key;
                string value;
                if (!TryParseLine(line, out key, out value))
                {
                    continue;
                }

                foreach (SettingField field in Enum.GetValues(typeof(SettingField)))
                {
                    if (string.Equals(key, SettingsConstants.GetKey(field), StringComparison.OrdinalIgnoreCase))
                    {
                        settings.SetPath(field, value);
                    }
                }
            }

            return settings;
        }

        /// <summary>Sine-save ang settings; ginagawa ang folder kung wala pa.</summary>
        /// <param name="settings">Hindi null; walang line break ang mga path.</param>
        /// <exception cref="ArgumentNullException">Null ang settings.</exception>
        /// <exception cref="ArgumentException">May line break ang isang path.</exception>
        /// <exception cref="IOException">Hindi masulatan ang file.</exception>
        /// <exception cref="UnauthorizedAccessException">Walang pahintulot.</exception>
        public void Save(AppSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // Buuin muna ang laman para walang maiwang kalahating file kapag may mali.
            string content = BuildContent(settings);
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsFilePath));

            string temporaryPath = _settingsFilePath + SettingsConstants.TempFileSuffix;
            try
            {
                File.WriteAllText(temporaryPath, content, SettingsConstants.FileEncoding);
                if (File.Exists(_settingsFilePath))
                {
                    File.Replace(temporaryPath, _settingsFilePath, null);
                }
                else
                {
                    File.Move(temporaryPath, _settingsFilePath);
                }
            }
            finally
            {
                // Walang maiiwang pansamantalang file kahit pumalya ang pagpapalit.
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        // Binubuo ang buong laman ng file. Tinatanggihan ang path na may line break dahil sisira ito sa format.
        private static string BuildContent(AppSettings settings)
        {
            var builder = new StringBuilder();
            builder.Append(SettingsConstants.HeaderComment).Append(SettingsConstants.LineEnding);
            builder.Append(SettingsConstants.SchemaVersionKey)
                .Append(SettingsConstants.KeyValueSeparator)
                .Append(SettingsConstants.SchemaVersion)
                .Append(SettingsConstants.LineEnding);

            foreach (SettingField field in Enum.GetValues(typeof(SettingField)))
            {
                string value = settings.GetPath(field);
                if (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
                {
                    throw new ArgumentException("May line break ang path ng " + field + ".", nameof(settings));
                }

                builder.Append(SettingsConstants.GetKey(field))
                    .Append(SettingsConstants.KeyValueSeparator)
                    .Append(value)
                    .Append(SettingsConstants.LineEnding);
            }

            return builder.ToString();
        }

        // Hinihiwalay ang linya sa key at halaga. Ang unang "=" lang ang hiwalay, kaya puwedeng may "=" sa halaga.
        private static bool TryParseLine(string line, out string key, out string value)
        {
            key = null;
            value = null;
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith(SettingsConstants.CommentPrefix, StringComparison.Ordinal))
            {
                return false;
            }

            int separatorIndex = trimmed.IndexOf(SettingsConstants.KeyValueSeparator);
            if (separatorIndex <= 0)
            {
                return false;
            }

            key = trimmed.Substring(0, separatorIndex).Trim();
            value = trimmed.Substring(separatorIndex + 1).Trim();
            return true;
        }
    }
}
