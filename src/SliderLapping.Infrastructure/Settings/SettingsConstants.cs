// FILE     : SettingsConstants.cs
// PURPOSE  : Mga nakapirming halaga ng settings.ini (pangalan ng file, mga key, format).
// DEPENDS  : SettingField
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.Text;
using SliderLapping.Core.Settings;

namespace SliderLapping.Infrastructure.Settings
{
    /// <summary>Lahat ng constant ng settings, para walang magic string sa logic. Ang mga key ang binabasa ng BAT.</summary>
    public static class SettingsConstants
    {
        // Pangalan ng settings file. Para sa: settings.ini sa %LocalAppData%\<app>\. Ginagamit sa: SettingsLocation.GetFilePath
        public const string FileName = "settings.ini";

        // Bersyon ng format ng file. Para sa: pagbabago ng format sa hinaharap. Ginagamit sa: IniSettingsStore.BuildContent
        public const int SchemaVersion = 1;

        // Key ng bersyon ng format. Ginagamit sa: IniSettingsStore.BuildContent
        public const string SchemaVersionKey = "schema_version";

        // Hiwalay ng key at halaga. Ginagamit sa: IniSettingsStore.BuildContent, TryParseLine
        public const char KeyValueSeparator = '=';

        // Simula ng comment line. Ginagamit sa: IniSettingsStore.BuildContent, TryParseLine
        public const string CommentPrefix = ";";

        // Unang linya ng file. Ginagamit sa: IniSettingsStore.BuildContent
        public const string HeaderComment = "; SliderLapping settings. Ginagawa ng app; huwag i-edit.";

        // Dulo ng linya. Para sa: madaling basahin ng BAT. Ginagamit sa: IniSettingsStore.BuildContent
        public const string LineEnding = "\r\n";

        // Dulo ng pangalan ng pansamantalang file. Para sa: atomic na pagsulat. Ginagamit sa: IniSettingsStore.Save
        public const string TempFileSuffix = ".tmp";

        // Simula ng pangalan ng test file. Para sa: pagsubok kung masusulatan ang folder. Ginagamit sa: FolderPathValidator.CanWrite
        public const string ProbeFilePrefix = ".write-test-";

        // UTF-8 na walang BOM. Para sa: hindi masira ang unang key kapag binasa ng BAT. Ginagamit sa: IniSettingsStore
        public static readonly Encoding FileEncoding = new UTF8Encoding(false);

        /// <summary>Key sa settings.ini ng isang field.</summary>
        /// <param name="field">Aling path.</param>
        /// <returns>Key, hal. "server_path".</returns>
        /// <exception cref="ArgumentOutOfRangeException">Hindi kilalang field.</exception>
        public static string GetKey(SettingField field)
        {
            switch (field)
            {
                case SettingField.ServerPath: return "server_path";
                case SettingField.SavingPath: return "saving_path";
                case SettingField.SendToPath: return "send_to_path";
                case SettingField.DataSource1Path: return "data_source_1_path";
                case SettingField.DataSource2Path: return "data_source_2_path";
                case SettingField.DataSource3Path: return "data_source_3_path";
                default: throw new ArgumentOutOfRangeException(nameof(field), field, null);
            }
        }
    }
}
