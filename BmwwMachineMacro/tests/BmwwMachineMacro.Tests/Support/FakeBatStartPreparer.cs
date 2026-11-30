using System.Collections.Generic;
using System.Threading.Tasks;
using BmwwMachineMacro.Core.Bat;
using BmwwMachineMacro.Core.Shifts;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeBatStartPreparer : IBatStartPreparer
    {
        public BatPreparationResult Result { get; set; } =
            BatPreparationResult.Ready(new BatStartInfo("lot-tracking.bat", "settings.ini"));

        public TaskCompletionSource<bool> Gate { get; set; }

        public List<ShiftPeriod> Calls { get; } = new List<ShiftPeriod>();

        public async Task<BatPreparationResult> PrepareAsync(ShiftPeriod shift)
        {
            Calls.Add(shift);

            if (Gate != null)
            {
                await Gate.Task.ConfigureAwait(false);
            }

            return Result;
        }
    }
}
