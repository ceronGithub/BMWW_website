using System.IO;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Shift ng oras ngayon bilang key ("yyyy-MM-dd|Morning" o "yyyy-MM-dd|Night"), base sa Shift times sa Settings.
/// Kapag labas sa dalawang shift (kung may gap sa Settings), ang huling natapos na shift ang gagamitin,
/// kaya hindi nabubura ang result sa gap; mabubura lang pagpasok ng bagong shift.
/// </summary>
public static class ShiftClock
{
    public static string KeyNow(ShiftTimes? shifts) => KeyAt(DateTime.Now, shifts);

    public static string KeyAt(DateTime now, ShiftTimes? shifts)
    {
        var t = shifts ?? new ShiftTimes();

        // eksaktong oras (hanggang segundo): Morning 07:30:02 - 19:30:01, Night 19:30:02 - 07:30:01
        var current = MasterAnalysis.GetShiftOf(now, t);
        if (current != null) return current.Value.DayKey + "|" + current.Value.Name;

        // labas sa dalawang shift (kapag may gap sa Settings): ang huling natapos na shift
        for (int back = 1; back <= 24 * 60; back++)
        {
            var s = MasterAnalysis.GetShiftOf(now.AddMinutes(-back), t);
            if (s != null) return s.Value.DayKey + "|" + s.Value.Name;
        }
        return "";
    }
}

/// <summary>Karaniwang laman ng state file: kung anong shift ito na-save.</summary>
public class ViewStateBase
{
    public string ShiftKey { get; set; } = "";
    public DateTime SavedAt { get; set; }
}

/// <summary>Ginagamit ng Master at Calibration: huling Correl, Compare at Repeatability.</summary>
public class CorrelRangeState : ViewStateBase
{
    public bool CorrelActive { get; set; }
    public DateTime? CorrelDate { get; set; }
    public int CorrelShiftIndex { get; set; }
    public string? CorrelFile { get; set; }
    public bool CompareActive { get; set; }

    public bool RangeActive { get; set; }
    public DateTime? RangeStart { get; set; }
    public DateTime? RangeEnd { get; set; }
    public bool RangeByShift { get; set; }
    public int RangeShiftIndex { get; set; }
}

/// <summary>Ginagamit ng Trend: huling Run Trend at napiling araw ng Records of the day.</summary>
public class TrendState : ViewStateBase
{
    public bool Active { get; set; }
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }
    public DateTime? DayDate { get; set; }
}

/// <summary>
/// Persistence ng result: [Saving path]\state\[Machine name]\[master|calibration|trend].json
/// Ang laman ay ang huling pinili ng user (petsa, shift, record). Pagbukas ng app, kapag nasa parehong shift pa,
/// binabasa ulit ng app mula sa Data source 1 gamit ang mga pinili na iyon, kaya bumabalik ang result.
/// Hindi ito kasama sa Sender_Sync (local lang sa PC).
/// </summary>
public static class ViewStateStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static string? FilePath(AppSettings s, string name)
    {
        var root = (s.SavingPath ?? "").Trim();
        if (root.Length == 0) return null;
        return Path.Combine(root, "state", SettingsRules.MachineFolderName, name + ".json");
    }

    /// <summary>Babasahin ang state. Null kung wala, sira, o galing sa ibang shift (ang luma ay binubura).</summary>
    public static T? LoadCurrent<T>(AppSettings s, string name) where T : ViewStateBase
    {
        try
        {
            var path = FilePath(s, name);
            if (path == null || !File.Exists(path)) return null;

            var state = JsonSerializer.Deserialize<T>(File.ReadAllText(path));
            if (state != null && state.ShiftKey == ShiftClock.KeyNow(s.Shifts)) return state;

            Delete(s, name);        // luma na (ibang shift) o walang laman
        }
        catch { /* sira ang file -> parang walang state */ }
        return null;
    }

    public static void Save<T>(AppSettings s, string name, T state) where T : ViewStateBase
    {
        try
        {
            var path = FilePath(s, name);
            if (path == null) return;

            state.ShiftKey = ShiftClock.KeyNow(s.Shifts);
            state.SavedAt = DateTime.Now;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(state, Opt));
        }
        catch { /* hindi kritikal: hindi lang maibabalik ang result sa susunod */ }
    }

    public static void Delete(AppSettings s, string name)
    {
        try
        {
            var path = FilePath(s, name);
            if (path != null && File.Exists(path)) File.Delete(path);
        }
        catch { /* ok lang */ }
    }
}
