namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Names every input of the Settings screen (spec A1, section 3).
    /// Issues and path check results use it to say which field they are about.
    /// </summary>
    public enum SettingsField
    {
        /// <summary>The server path.</summary>
        ServerPath,

        /// <summary>Data source 1.</summary>
        DataSource1,

        /// <summary>Data source 2.</summary>
        DataSource2,

        /// <summary>Data source 3.</summary>
        DataSource3,

        /// <summary>The saving path.</summary>
        SavingPath,

        /// <summary>The Morning shift as a whole (start and end together).</summary>
        MorningShift,

        /// <summary>The Morning shift start time.</summary>
        MorningStart,

        /// <summary>The Morning shift end time.</summary>
        MorningEnd,

        /// <summary>The Night shift as a whole (start and end together).</summary>
        NightShift,

        /// <summary>The Night shift start time.</summary>
        NightStart,

        /// <summary>The Night shift end time.</summary>
        NightEnd,

        /// <summary>The machine name.</summary>
        MachineName,

        /// <summary>The idle timeout, in minutes.</summary>
        IdleTimeout,

        /// <summary>The search delay, in seconds.</summary>
        SearchDelay,

        /// <summary>The sync interval, in seconds.</summary>
        SyncInterval,

        /// <summary>The search timeout, in seconds.</summary>
        SearchTimeout,

        /// <summary>The hold alert count.</summary>
        HoldAlertCount
    }
}
