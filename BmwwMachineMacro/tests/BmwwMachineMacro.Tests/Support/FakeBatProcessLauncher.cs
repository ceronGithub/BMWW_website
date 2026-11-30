using System.Collections.Generic;
using BmwwMachineMacro.Core.Bat;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeBatProcessLauncher : IBatProcessLauncher
    {
        public bool ShouldFail { get; set; }

        public List<BatStartInfo> Launched { get; } = new List<BatStartInfo>();

        public List<FakeBatProcess> Processes { get; } = new List<FakeBatProcess>();

        public FakeBatProcess LastProcess
        {
            get { return Processes[Processes.Count - 1]; }
        }

        public IBatProcess Launch(BatStartInfo startInfo)
        {
            if (ShouldFail)
            {
                throw new BatLaunchException("Fake launch failure.", null);
            }

            var process = new FakeBatProcess();
            Launched.Add(startInfo);
            Processes.Add(process);
            return process;
        }
    }
}
