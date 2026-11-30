// FILE     : AppSettings.cs
// PURPOSE  : Ang anim na folder path ng app (laman ng settings.ini).
// DEPENDS  : SettingField
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;

namespace SliderLapping.Core.Settings
{
    /// <summary>Hawak ang anim na path. Walang validation dito; ang SettingsValidator ang gumagawa nito.</summary>
    public sealed class AppSettings
    {
        /// <summary>Server folder.</summary>
        public string ServerPath { get; set; } = string.Empty;

        /// <summary>Saving folder.</summary>
        public string SavingPath { get; set; } = string.Empty;

        /// <summary>Send-to folder.</summary>
        public string SendToPath { get; set; } = string.Empty;

        /// <summary>Data source 1 (basa lang).</summary>
        public string DataSource1Path { get; set; } = string.Empty;

        /// <summary>Data source 2 (basa lang).</summary>
        public string DataSource2Path { get; set; } = string.Empty;

        /// <summary>Data source 3 (basa lang).</summary>
        public string DataSource3Path { get; set; } = string.Empty;

        /// <summary>Kinukuha ang path ng isang field.</summary>
        /// <param name="field">Aling path.</param>
        /// <returns>Ang path; blangko kung wala pang halaga.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Hindi kilalang field.</exception>
        public string GetPath(SettingField field)
        {
            switch (field)
            {
                case SettingField.ServerPath: return ServerPath;
                case SettingField.SavingPath: return SavingPath;
                case SettingField.SendToPath: return SendToPath;
                case SettingField.DataSource1Path: return DataSource1Path;
                case SettingField.DataSource2Path: return DataSource2Path;
                case SettingField.DataSource3Path: return DataSource3Path;
                default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
            }
        }

        /// <summary>Itinatakda ang path ng isang field.</summary>
        /// <param name="field">Aling path.</param>
        /// <param name="path">Bagong halaga; ang null ay nagiging blangko.</param>
        /// <exception cref="ArgumentOutOfRangeException">Hindi kilalang field.</exception>
        public void SetPath(SettingField field, string path)
        {
            string value = path ?? string.Empty;
            switch (field)
            {
                case SettingField.ServerPath: ServerPath = value; break;
                case SettingField.SavingPath: SavingPath = value; break;
                case SettingField.SendToPath: SendToPath = value; break;
                case SettingField.DataSource1Path: DataSource1Path = value; break;
                case SettingField.DataSource2Path: DataSource2Path = value; break;
                case SettingField.DataSource3Path: DataSource3Path = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
            }
        }
    }
}
