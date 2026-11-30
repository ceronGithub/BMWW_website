namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The 16 keys of settings.ini, in the order of spec A1, section 8.
    /// The BAT files read these exact names.
    /// </summary>
    public static class SettingsIniKeys
    {
        /// <summary>Key of the server path.</summary>
        public const string ServerPath = "server_path";

        /// <summary>Key of data source 1.</summary>
        public const string DataSource1 = "data_source_1";

        /// <summary>Key of data source 2.</summary>
        public const string DataSource2 = "data_source_2";

        /// <summary>Key of data source 3.</summary>
        public const string DataSource3 = "data_source_3";

        /// <summary>Key of the saving path.</summary>
        public const string SavingPath = "saving_path";

        /// <summary>Key of the machine name.</summary>
        public const string MachineName = "machine_name";

        /// <summary>Key of the Morning shift start.</summary>
        public const string MorningStart = "morning_start";

        /// <summary>Key of the Morning shift end.</summary>
        public const string MorningEnd = "morning_end";

        /// <summary>Key of the Night shift start.</summary>
        public const string NightStart = "night_start";

        /// <summary>Key of the Night shift end.</summary>
        public const string NightEnd = "night_end";

        /// <summary>Key of the current shift folder name.</summary>
        public const string ShiftFolder = "shift_folder";

        /// <summary>Key of the idle timeout (minutes).</summary>
        public const string IdleTimeout = "idle_timeout";

        /// <summary>Key of the search delay (seconds).</summary>
        public const string SearchDelay = "search_delay";

        /// <summary>Key of the sync interval (seconds).</summary>
        public const string SyncInterval = "sync_interval";

        /// <summary>Key of the search timeout (seconds).</summary>
        public const string SearchTimeout = "search_timeout";

        /// <summary>Key of the hold alert count.</summary>
        public const string HoldAlertCount = "hold_alert_count";
    }
}
