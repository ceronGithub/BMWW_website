namespace BmwwMachineMacro.Core.Paths
{
    /// <summary>
    /// Default values of PathChecker. The spec gives no timeout for the path test,
    /// so this value is an assumption of the code.
    /// </summary>
    public static class PathCheckerDefaults
    {
        /// <summary>Seconds to wait for one path before it counts as Not connected.</summary>
        public const int TimeoutSeconds = 5;
    }
}
