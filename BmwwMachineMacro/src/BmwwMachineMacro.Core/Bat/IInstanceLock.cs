using System;

namespace BmwwMachineMacro.Core.Bat
{
    /// <summary>
    /// Proof that this copy of the app owns a lock file. Dispose releases the lock.
    /// </summary>
    public interface IInstanceLock : IDisposable
    {
    }
}
