using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace Dashboard;

/// <summary>Batayan: LOTS text (galing sa Lot tracking; hindi sine-save) na nag-uupdate sa table nang hindi nire-refresh ang buong grid.</summary>
public class LotsLinked : INotifyPropertyChanged
{
    private string _lots = "";
    public event PropertyChangedEventHandler? PropertyChanged;
    [JsonIgnore]
    public string LotsText
    {
        get => _lots;
        set { if (_lots == value) return; _lots = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LotsText))); }
    }
}

/// <summary>Targeting parameter record (DHDC key parameter update). Ang Wafer No ang kumokonekta sa Lot tracking (Group = wafer).</summary>
public class TargetRecord : LotsLinked
{
    public string Wk { get; set; } = "";
    public string Date { get; set; } = "";
    public string Document { get; set; } = "";
    public string FlowNo { get; set; } = "";
    public string RequestBy { get; set; } = "";
    public string ParamType { get; set; } = "";
    public string Project { get; set; } = "";
    public string WaferNo { get; set; } = "";
    public string LayerNo { get; set; } = "";
    public string Description { get; set; } = "";
    public string Was { get; set; } = "";
    public string Is { get; set; } = "";
    public string Operator { get; set; } = "";
    public string Checker { get; set; } = "";
    public string Remark { get; set; } = "";
    public Dictionary<string, string> Extra { get; set; } = new();
}

/// <summary>Abnormal handle record (hal. angle lock ratio out of spec, relax spec, atbp.).</summary>
public class AbnormalRecord : LotsLinked
{
    public string Wk { get; set; } = "";
    public string Date { get; set; } = "";
    public string Description { get; set; } = "";
    public string AbnormalType { get; set; } = "";
    public string Project { get; set; } = "";
    public string WaferNo { get; set; } = "";
    public string BlockNo { get; set; } = "";
    public string Countermeasure { get; set; } = "";
    public string LayerNo { get; set; } = "";
    public string Operator { get; set; } = "";
    public string Restored { get; set; } = "";
    public string Checker { get; set; } = "";
    public string Remark { get; set; } = "";
    public Dictionary<string, string> Extra { get; set; } = new();
}

public class TargetingData
{
    public List<TargetRecord> Records { get; set; } = new();
    public List<AbnormalRecord> Abnormal { get; set; } = new();
}

public class KpRow
{
    public string Process { get; set; } = "";
    public string Sub { get; set; } = "";
    public string Kpiv { get; set; } = "";
    public string Kpov { get; set; } = "";
    public string Explain { get; set; } = "";
    public string Impact { get; set; } = "";
}

public class ColRow
{
    public string Column { get; set; } = "";
    public string Description { get; set; } = "";
}

public class DeltaHRow : LotsLinked
{
    public string Wafer { get; set; } = "";
    public string Machine { get; set; } = "";
    public string Row { get; set; } = "";
    public string Control { get; set; } = "";
    public string Param { get; set; } = "";
    public string Ok { get; set; } = "";
    public string Values { get; set; } = "";
}

/// <summary>Reference mula sa Excel (KPIV/KPOV, CLO1A ELG_R Master preparation, Delta_H). Read-only; galing sa Targeting\reference.json (naka-embed).</summary>
public class TargetingReference
{
    public List<KpRow> Sseb { get; set; } = new();
    public List<KpRow> Amp { get; set; } = new();
    public List<ColRow> Columns { get; set; } = new();
    public List<string> StepsNew { get; set; } = new();
    public List<string> StepsOld { get; set; } = new();
    public string StepNote { get; set; } = "";
    public List<DeltaHRow> PpcsDeltaH { get; set; } = new();
    public List<DeltaHRow> Clo1aDeltaH { get; set; } = new();
}

/// <summary>
/// Targeting records: [Server path]\targeting\targeting.json (shared sa lahat ng Dashboard). Kung walang Server path: %APPDATA%\Dashboard\targeting.json.
/// Kapag wala pang file, ang laman ng Excel (Targeting\seed.json) ang unang ilalagay.
/// </summary>
public static class TargetingStore
{
    private static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string PathOf(DashSettings s)
    {
        var dir = string.IsNullOrWhiteSpace(s.ServerPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dashboard")
            : Path.Combine(s.ServerPath, "targeting");
        return Path.Combine(dir, "targeting.json");
    }

    private static T? Embedded<T>(string name)
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("/Targeting/" + name, UriKind.Relative));
            if (info == null) return default;
            using var st = info.Stream;
            return JsonSerializer.Deserialize<T>(st, Opt);
        }
        catch (Exception ex) { DashLog.Error("Targeting resource " + name, ex); return default; }
    }

    public static TargetingReference LoadReference() => Embedded<TargetingReference>("reference.json") ?? new TargetingReference();

    public static TargetingData Load(DashSettings s)
    {
        try
        {
            var p = PathOf(s);
            if (File.Exists(p)) return JsonSerializer.Deserialize<TargetingData>(File.ReadAllText(p), Opt) ?? new TargetingData();
        }
        catch (Exception ex) { DashLog.Error("Targeting load", ex); }
        return Embedded<TargetingData>("seed.json") ?? new TargetingData();
    }

    /// <summary>True kung na-save; ang error ay nasa log.</summary>
    public static bool Save(DashSettings s, TargetingData d)
    {
        if (ViewerMode.BmwwViewer) return false;            // VW-03: viewer PC = walang sinusulat sa Server
        try
        {
            var p = PathOf(s);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(d, Opt));
            File.Move(tmp, p, true);
            DashSaving.Copy(p);
            return true;
        }
        catch (Exception ex) { DashLog.Error("Targeting save", ex); return false; }
    }
}
