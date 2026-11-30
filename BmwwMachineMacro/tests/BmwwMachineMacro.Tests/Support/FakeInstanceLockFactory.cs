using System.Collections.Generic;
using BmwwMachineMacro.Core.Bat;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeInstanceLockFactory : IInstanceLockFactory
    {
        public HashSet<string> HeldElsewhere { get; } = new HashSet<string>();

        public List<FakeInstanceLock> Acquired { get; } = new List<FakeInstanceLock>();

        public int ActiveLockCount
        {
            get { return Acquired.FindAll(heldLock => !heldLock.IsReleased).Count; }
        }

        public IInstanceLock TryAcquire(string lockFilePath)
        {
            if (HeldElsewhere.Contains(lockFilePath))
            {
                return null;
            }

            var instanceLock = new FakeInstanceLock();
            Acquired.Add(instanceLock);
            return instanceLock;
        }
    }

    internal sealed class FakeInstanceLock : IInstanceLock
    {
        public bool IsReleased { get; private set; }

        public void Dispose()
        {
            IsReleased = true;
        }
    }
}
