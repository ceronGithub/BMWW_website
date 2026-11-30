// FILE     : SettingField.cs
// PURPOSE  : Listahan ng anim na folder path na itinatakda ng user sa Settings.
// DEPENDS  : Wala.
// VERSION  : v1 | 2026-12-01 | T01 initial
namespace SliderLapping.Core.Settings
{
    /// <summary>Ang anim na folder path na kailangan ng app.</summary>
    public enum SettingField
    {
        /// <summary>Server folder; kailangang masusulatan.</summary>
        ServerPath,

        /// <summary>Saving folder; kailangang masusulatan.</summary>
        SavingPath,

        /// <summary>Send-to folder; kailangang masusulatan.</summary>
        SendToPath,

        /// <summary>Data source 1; basa lang.</summary>
        DataSource1Path,

        /// <summary>Data source 2; basa lang.</summary>
        DataSource2Path,

        /// <summary>Data source 3; basa lang.</summary>
        DataSource3Path
    }
}
