namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Default values of the timing settings, taken from spec A1, section 3D.
    /// Idle timeout and Sync interval have no default in the spec, so they are
    /// not listed here.
    /// </summary>
    public static class TimingDefaults
    {
        /// <summary>Default Search delay, in seconds.</summary>
        public const int SearchDelaySeconds = 60;

        /// <summary>Default Search timeout, in seconds.</summary>
        public const int SearchTimeoutSeconds = 120;

        /// <summary>Default Hold alert count.</summary>
        public const int HoldAlertCount = 3;
    }
}
