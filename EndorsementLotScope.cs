// FILE: EndorsementLotScope.cs
// PURPOSE: Nagdedesisyon kung ang isang lot ay galing sa Morning (DS) ng parehong araw para isama sa Night (NS) endorsement.
// DEPENDS: ShiftClock (ViewState.cs), ShiftTimes
// VERSION: v1 | 2026-12-10 | bago (NS endorsement = NS lots + DS lots ng parehong araw)

namespace BMWW;

/// <summary>
/// NS endorsement: kasama ang mga lot na nagsimula sa DS ng parehong araw (DayKey).
/// DS endorsement: walang idinadagdag, DS lot lang.
/// </summary>
public static class EndorsementLotScope
{
    private const string NightSuffix = "|Night";
    private const string MorningSuffix = "|Morning";

    /// <summary>"2026-12-10|Night" -> "2026-12-10|Morning". Blangko kung hindi Night ang shiftKey.</summary>
    public static string DayShiftKeyOf(string shiftKey)
    {
        if (string.IsNullOrEmpty(shiftKey) || !shiftKey.EndsWith(NightSuffix, StringComparison.Ordinal)) return "";
        return shiftKey.Substring(0, shiftKey.Length - NightSuffix.Length) + MorningSuffix;
    }

    /// <summary>True kung Night ang shiftKey at ang start ng lot ay nasa DS ng parehong araw.</summary>
    public static bool IsCombinedDayLot(DateTime? lotStart, ShiftTimes? shifts, string shiftKey)
    {
        var dayKey = DayShiftKeyOf(shiftKey);
        if (dayKey.Length == 0 || !lotStart.HasValue || lotStart.Value.Year <= 1) return false;
        return ShiftClock.KeyAt(lotStart.Value, shifts) == dayKey;
    }
}
