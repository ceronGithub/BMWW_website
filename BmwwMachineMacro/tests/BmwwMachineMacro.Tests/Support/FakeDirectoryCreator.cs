using System.Collections.Generic;
using BmwwMachineMacro.Core.Shifts;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeDirectoryCreator : IDirectoryCreator
    {
        public List<string> CreatedPaths { get; } = new List<string>();

        public HashSet<string> FailingPaths { get; } = new HashSet<string>();

        public bool TryCreateDirectory(string path)
        {
            if (FailingPaths.Contains(path))
            {
                return false;
            }

            CreatedPaths.Add(path);
            return true;
        }
    }
}
