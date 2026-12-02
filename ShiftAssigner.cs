namespace Slider_lapping;

/// <summary>Anong shift ang itinalaga sa isang oras (Sec 8). Outside = true kung wala sa anumang shift window.</summary>
public record ShiftAssignment(string Name, string DayKey, bool Outside)
{
    /// <summary>Kapareho ng ShiftClock key: "yyyy-MM-dd|Morning" o "yyyy-MM-dd|Night".</summary>
    public string Key => DayKey + "|" + Name;
}

/// <summary>
/// Sec 8 - Outside shift: ang measurement na labas sa shift window (kapag may gap sa shift times ng Settings)
/// ay itinatalaga sa PINAKAMALAPIT na shift: kung mas malapit sa katatapos na shift, doon; kung mas malapit
/// sa susunod, doon. Kung pantay ang layo, sa katatapos na shift. Naka-flag ang record bilang "outside shift".
/// Hindi ito nagti-trigger ng auto-clear ng result view (ang ShiftClock ang nagpapasya noon).
/// </summary>
public static class ShiftAssigner
{
    private const int MaxSearchSeconds = 24 * 60 * 60;

    public static ShiftAssignment Assign(DateTime time, ShiftTimes? shifts)
    {
        var t = shifts ?? new ShiftTimes();

        var inside = MasterAnalysis.GetShiftOf(time, t);
        if (inside != null) return new ShiftAssignment(inside.Value.Name, inside.Value.DayKey, false);

        // labas sa shift: hanapin ang pinakamalapit sa magkabilang direksyon (paatras = katatapos, pasulong = susunod)
        (string Name, string DayKey)? before = null, after = null;
        int backSeconds = 0, forwardSeconds = 0;

        for (int s = 1; s <= MaxSearchSeconds && before == null; s++)
        {
            before = MasterAnalysis.GetShiftOf(time.AddSeconds(-s), t);
            backSeconds = s;
        }
        for (int s = 1; s <= MaxSearchSeconds && after == null; s++)
        {
            after = MasterAnalysis.GetShiftOf(time.AddSeconds(s), t);
            forwardSeconds = s;
        }

        // pantay ang layo = katatapos na shift
        var pick = before != null && (after == null || backSeconds <= forwardSeconds) ? before : after;
        if (pick == null) return new ShiftAssignment("Morning", time.ToString("yyyy-MM-dd"), true);   // walang shift na naitakda (hindi dapat mangyari)
        return new ShiftAssignment(pick.Value.Name, pick.Value.DayKey, true);
    }

    /// <summary>Pangalan ng shift para sa filename ng export (dating "Outside"; ngayon ay pinakamalapit na shift).</summary>
    public static string NameFor(DateTime time, ShiftTimes? shifts) => Assign(time, shifts).Name;
}
