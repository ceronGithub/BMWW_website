using System;
using System.Collections.Generic;
using System.Threading;
using BmwwMachineMacro.Core.Paths;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeDirectoryProbe : IDirectoryProbe
    {
        public HashSet<string> ExistingPaths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> WritablePaths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ManualResetEventSlim BlockUntil { get; set; }

        public bool DirectoryExists(string path)
        {
            if (BlockUntil != null)
            {
                BlockUntil.Wait();
            }

            return ExistingPaths.Contains(path);
        }

        public bool CanWriteTo(string path)
        {
            return WritablePaths.Contains(path);
        }

        public void AddConnectedPath(string path)
        {
            ExistingPaths.Add(path);
            WritablePaths.Add(path);
        }
    }
}
