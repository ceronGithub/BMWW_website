using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>Resulta ng auto Master / Calibration Repeatability ng isang shift (para sa progress bar, babala kapag FAIL at log).</summary>
public class AutoRepeatOutcome
{
    public string Kind { get; set; } = "";          // "Master" o "Calibration"
    public bool Done { get; set; }                  // tumakbo at na-export
    public string Status { get; set; } = "";        // PASS / WARNING / FAIL
    public double Score { get; set; }
    public string WorstBarcode { get; set; } = "";
    public string Error { get; set; } = "";         // blangko = walang error
    public bool IsFail => Done && string.Equals(Status, "FAIL", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// S4-06a: AUTOMATIC ang Master Repeatability at Calibration Repeatability kapag LUNES (Morning at Night shift).
/// Tatakbo lang kapag nakapag-measure na ng Master AT Calibration ang shift na iyon (maghihintay ang isa hanggang pareho na).
/// Isang beses lang kada Lunes kada shift kada machine: ang state ay nasa [Saving]\machine_status\auto_repeatability.json
/// (at kopya sa Server path), kaya hindi umuulit kapag nag-restart ang app.
/// Ang compute at export ay ang dati sa Master / Calibration page (AutoRepeatAsync sa bawat view); walang PASS / FAIL na kondisyon bago tumakbo.
/// </summary>
public static class AutoRepeatability
{
    public const string File_ = "auto_repeatability.json";
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public class State
    {
        /// <summary>Mga shift key (yyyy-MM-dd|Morning) na natapos na.</summary>
        public List<string> Done { get; set; } = new();
    }

    /// <summary>Ang \"yyyy-MM-dd\" at pangalan ng shift mula sa shift key. False kung hindi mabasa.</summary>
    public static bool TryParseKey(string key, out DateTime day, out string shiftName)
    {
        day = default; shiftName = "";
        var parts = (key ?? "").Split('|');
        if (parts.Length != 2) return false;
        if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return false;
        shiftName = parts[1];
        return shiftName == MasterAnalysis.ShiftMorning || shiftName == MasterAnalysis.ShiftNight;
    }

    public static bool IsMonday(string key) => TryParseKey(key, out var day, out _) && day.DayOfWeek == DayOfWeek.Monday;

    public static State Load(AppSettings s)
    {
        try
        {
            var dir = Mirror.SavingDir(s, MachineStatusStore.Folder);
            var p = dir == null ? null : Path.Combine(dir, File_);
            if (p != null && System.IO.File.Exists(p))
                return JsonSerializer.Deserialize<State>(System.IO.File.ReadAllText(p)) ?? new();
        }
        catch { /* sira ang file -> parang bago */ }
        return new State();
    }

    public static bool IsDone(AppSettings s, string key) => Load(s).Done.Contains(key);

    /// <summary>Markahan na tapos na ang shift na ito (hindi na uulit). Mga huling 60 key lang ang itinatabi.</summary>
    public static void MarkDone(AppSettings s, string key)
    {
        try
        {
            var st = Load(s);
            if (!st.Done.Contains(key)) st.Done.Add(key);
            if (st.Done.Count > 60) st.Done = st.Done.Skip(st.Done.Count - 60).ToList();
            Mirror.Write(s, MachineStatusStore.Folder, File_, JsonSerializer.Serialize(st, Opt));
        }
        catch (Exception ex) { ErrorTrap.Log("Auto repeatability state", ex); }
    }

    /// <summary>
    /// Ang shift key (kung ngayon ay Lunes ang shift, hindi pa tapos ang repeatability, at may Master AT Calibration na sa shift na iyon)
    /// o null. Tinatawag ng detector sa background thread; nagbabasa lang ng listahan ng record.
    /// </summary>
    public static string? Due(AppSettings s, ShiftTimes shifts, string ds1)
    {
        try
        {
            var key = ShiftClock.KeyNow(shifts);
            if (key.Length == 0 || !IsMonday(key) || IsDone(s, key)) return null;

            var today = DateTime.Today;
            bool hasMaster = false, hasCalibration = false;
            try
            {
                var m = MasterAnalysis.ListRecords(ds1, today.AddDays(-1), today, MasterAnalysis.ShiftAll, shifts, null);
                hasMaster = m.Options.Any(o => ShiftAssigner.Assign(o.Date, shifts).Key == key);
            }
            catch (MasterError) { }

            try
            {
                var c = CalibrationAnalysis.ListRecords(ds1, today.AddDays(-1), today, MasterAnalysis.ShiftAll, shifts, null);
                // BUONG Calibration (After) lang; ang Daily Check (Before lang) ay hindi kumpletong calibration
                hasCalibration = c.Options.Any(o => o.Source == ActualSource.After && ShiftAssigner.Assign(o.Date, shifts).Key == key);
            }
            catch (CalibrationError) { }

            return hasMaster && hasCalibration ? key : null;     // maghihintay hanggang pareho na
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Auto repeatability due", ex);
            return null;
        }
    }
}
