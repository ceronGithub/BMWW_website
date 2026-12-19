// FILE    : Dashboard/ShiftHandoverGuard.cs
// PURPOSE : SHIFT HANDOVER sa Dashboard. Sa simula ng bagong shift, kung may note ang nakaraang shift o may problema (recommendation),
//           lalabas ang full-screen lockdown dialog (UNDERSTOOD lang ang lalabasan). Pagkatapos, reminder banner sa buong shift.
// DEPENDS : ..\ShiftHandover.cs (naka-link), MainWindow (_handoverBanner, _handoverSnap, _shiftTimes), DashEndorsement.Build, ViewerMode
// VERSION : v1 | 2026-12-19 | bago
namespace Dashboard;

public partial class MainWindow
{
    private DashSnapshot? _handoverSnap;                    // huling nabasang server snapshot (ina-update ng RefreshAsync)
    private BMWW.ShiftHandoverController? _handover;

    /// <summary>
    /// Dashboard PC: walang sariling measurement dito, kaya diretso ang lockdown (canLock = laging true).
    /// Walang shift key hangga't wala pang unang refresh (hindi pa alam ang shift times mula sa Server path).
    /// </summary>
    private void StartShiftHandover()
    {
        _handover = new BMWW.ShiftHandoverController(
            "Dashboard",
            () => (_settings.ServerPath ?? "").Trim(),
            () => _handoverSnap == null ? "" : DashShift.KeyNow(_shiftTimes),
            () => true,
            () => !ViewerMode.BmwwViewer,                   // viewer PC (read only) ay hindi sumusulat sa Server path
            RecommendationFor,
            _handoverBanner);
        _handover.Start();
    }

    /// <summary>Recommendation mula sa mga card ng nakaraang shift. Null = hindi pa maibigay (walang maabot na server data).</summary>
    private Task<List<string>?> RecommendationFor(string previousKey)
    {
        try
        {
            var snap = _handoverSnap;
            if (snap == null || !snap.Reachable) return Task.FromResult<List<string>?>(null);
            var cards = snap.Machines.Select(m => DashEndorsement.Build(m, _shiftTimes, previousKey)).ToList();
            return Task.FromResult<List<string>?>(BMWW.ShiftRecommendation.From(cards));
        }
        catch (Exception ex)
        {
            DashLog.Error("Shift handover recommendation", ex);
            return Task.FromResult<List<string>?>(null);
        }
    }
}
