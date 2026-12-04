using System.IO;
using System.Text.Json;

namespace Slider_lapping;

/// <summary>
/// Sec 4 - Status ng machine. Laman ng [folder]\machine_status.json sa saving at server (binabasa ng Endorsement tab).
/// Ang mga petsa at counter dito ay ginagamit din ng detector para malaman kung ano ang BAGO (kaya tumatagal kahit isara ang app).
/// </summary>
public class MachineStatusData
{
    public string Machine { get; set; } = "";
    public string Sender { get; set; } = "";
    /// <summary>"OPERATIONAL" o "UNDER-MAINT".</summary>
    public string State { get; set; } = MachineStatusRules.Operational;
    public string Reason { get; set; } = "";
    public bool Manual { get; set; }

    /// <summary>Shift kung saan binibilang ang FailCount ("yyyy-MM-dd|Morning").</summary>
    public string ShiftKey { get; set; } = "";
    /// <summary>Magkasunod na FAIL ng Master. 2 = under-maint.</summary>
    public int FailCount { get; set; }
    public string LastMasterStatus { get; set; } = "";
    public DateTime? LastMasterDate { get; set; }
    public bool LastMasterOutsideShift { get; set; }

    public DateTime? LastCalibrationDate { get; set; }
    public bool LastCalibrationPass { get; set; }
    /// <summary>Ang pinakabagong BUONG Calibration (After, hindi Daily Check) ay PASS: ito ang kondisyon 5.2 ng Master unit.</summary>
    public bool LastFullCalibrationPass { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>Mga rule ng status (4.1). Purong logic, walang file o UI.</summary>
public static class MachineStatusRules
{
    public const string Operational = "OPERATIONAL";
    public const string UnderMaint = "UNDER-MAINT";
    public const int FailsForUnderMaint = 2;

    /// <summary>
    /// Isang bagong Master result (PASS / WARNING / FAIL). FAIL = dagdag sa bilang; PASS (o WARNING) = balik sa 0.
    /// Bagong shift = bilang ay nagsisimula ulit sa 0, MALIBAN kung under-maint na dahil sa 2 fail (hanggang may pumasa).
    /// </summary>
    public static void ApplyMaster(MachineStatusData d, DateTime masterDate, string masterStatus, ShiftAssignment shift)
    {
        if (d.ShiftKey != shift.Key)
        {
            d.ShiftKey = shift.Key;
            if (d.FailCount < FailsForUnderMaint) d.FailCount = 0;
        }

        d.FailCount = masterStatus == "FAIL" ? d.FailCount + 1 : 0;
        d.LastMasterStatus = masterStatus;
        d.LastMasterDate = masterDate;
        d.LastMasterOutsideShift = shift.Outside;
    }

    /// <summary>Itakda ang State at Reason mula sa bilang ng fail at sa manual under-maint ng Settings.</summary>
    public static void Resolve(MachineStatusData d, bool manualUnderMaint)
    {
        d.Manual = manualUnderMaint;
        if (manualUnderMaint)
        {
            d.State = UnderMaint;
            d.Reason = "Manual under-maint (Settings)";
        }
        else if (d.FailCount >= FailsForUnderMaint)
        {
            d.State = UnderMaint;
            d.Reason = $"Master failed {d.FailCount} times in a row";
        }
        else
        {
            d.State = Operational;
            d.Reason = d.FailCount == 1 ? "Master failed once (still operational)"
                : d.LastMasterStatus == "" ? "No Master result yet"
                : "Master " + d.LastMasterStatus;
        }
    }
}

public static class MachineStatusStore
{
    public const string Folder = "machine_status";
    public const string File_ = "machine_status.json";
    public const string LogFile = "machine_status_log.csv";

    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static MachineStatusData Load(AppSettings s)
    {
        try
        {
            var dir = Mirror.SavingDir(s, Folder);
            var p = dir == null ? null : Path.Combine(dir, File_);
            if (p != null && System.IO.File.Exists(p))
                return JsonSerializer.Deserialize<MachineStatusData>(System.IO.File.ReadAllText(p)) ?? new();
        }
        catch { /* sira ang file -> parang bago */ }
        return new MachineStatusData();
    }

    public static bool Exists(AppSettings s)
    {
        var dir = Mirror.SavingDir(s, Folder);
        return dir != null && System.IO.File.Exists(Path.Combine(dir, File_));
    }

    public static MirrorResult Save(AppSettings s, MachineStatusData d)
    {
        d.Machine = SettingsRules.MachineFolderName;
        d.Sender = s.SenderName ?? "";
        d.UpdatedAt = DateTime.Now;
        return Mirror.Write(s, Folder, File_, JsonSerializer.Serialize(d, Opt));
    }

    /// <summary>Isang linya sa log kada pagbabago ng status: oras, machine, status, dahilan.</summary>
    public static void Log(AppSettings s, MachineStatusData d)
    {
        var dir = Mirror.SavingDir(s, Folder);
        bool needHeader = dir == null || !System.IO.File.Exists(Path.Combine(dir, LogFile));
        if (needHeader) Mirror.AppendLine(s, Folder, LogFile, "Time,Machine,Status,Reason");
        var reason = "\"" + d.Reason.Replace("\"", "\"\"") + "\"";
        Mirror.AppendLine(s, Folder, LogFile,
            $"{DateTime.Now:yyyy-MM-dd hh:mm:ss tt},{d.Machine},{d.State},{reason}");
    }
}
