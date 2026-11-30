namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Takes a lock so that only one copy of the app runs a BAT file at a time.
    /// </summary>
    public interface IInstanceLockFactory
    {
        /// <summary>Tries to take the lock.</summary>
        /// <param name="lockFilePath">Full path of the lock file.</param>
        /// <returns>The lock, or null when another copy of the app already holds it.</returns>
        IInstanceLock TryAcquire(string lockFilePath);
    }
}
