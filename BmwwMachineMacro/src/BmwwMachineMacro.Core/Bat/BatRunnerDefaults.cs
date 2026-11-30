namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Default values of the BAT runner and the supervisor. The spec gives no numbers for
    /// these, so they are assumptions of the code.
    /// </summary>
    public static class BatRunnerDefaults
    {
        /// <summary>Seconds the BAT gets to exit by itself after the stop file appears.</summary>
        public const int StopGraceSeconds = 10;

        /// <summary>Seconds to wait before the supervisor tries to start the BAT again after a failure.</summary>
        public const int RestartDelaySeconds = 30;
    }
}
