using System.Globalization;
using System.IO;

namespace Dashboard;

/// <summary>Isang lot ng CLO1A, galing sa lot .DAT at sa katambal nitong _RV.DAT. Walang UI dito.</summary>
public sealed class Clo1aLot
{
    public string Wafer = "", Row = "", Jig = "", Machine = "", Mode = "", Target = "", File = "", Folder = "";
    public int SensorCount;
    public DateTime Start, End, LastWrite;
    public double? Height, AveRemoval;
    public List<(string Mode, string Target, DateTime? At)> Steps = new();
    public double[] Res = Array.Empty<double>(), Hgt = Array.Empty<double>(), Rem = Array.Empty<double>();
    public string Status = "";

    // posisyon ng mga column (0-based), na-verify sa sample na H3ABCB-R-01
    private const int ResCol = 24, HgtCol = 174, RvCol = 5;

    public static bool IsBadSensor(double ohm) => ohm is 0 or 650 or 2400;

    /// <summary>Mga kumpletong linya lang (ang huling linya na sinusulat pa ay hindi kasama); hanggang sa mga attachment.</summary>
    private static IEnumerable<string> Lines(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var text = new StreamReader(fs).ReadToEnd();
        int cut = text.IndexOf("--Boundary--", StringComparison.Ordinal);
        text = cut >= 0 ? text[..cut] : text[..(text.LastIndexOf('\n') + 1)];
        return text.Split('\n').Select(l => l.TrimEnd('\r'));
    }

    private static bool Time(string[] p, out DateTime t)
    {
        t = default;
        return p.Length > 2 && DateTime.TryParseExact(p[1] + " " + p[2], "MM/dd/yy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
    }

    private static double[] Values(string[] p, int from, int n) =>
        Enumerable.Range(from, n).Select(i => double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray();

    /// <summary>null kapag hindi lot DAT o wala pang header.</summary>
    public static Clo1aLot? Read(string datPath)
    {
        var lot = new Clo1aLot { File = datPath, LastWrite = System.IO.File.GetLastWriteTime(datPath) };
        string[]? last = null;
        bool header = false;
        foreach (var line in Lines(datPath))
        {
            if (line.StartsWith("Start Wafer#:"))
            {
                var h = line[6..].Split(',').Select(x => x.Split(':', 2)).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);
                lot.Wafer = h.GetValueOrDefault("Wafer#", ""); lot.Row = h.GetValueOrDefault("Row#", "");
                lot.Jig = h.GetValueOrDefault("Jig#", ""); lot.Machine = h.GetValueOrDefault("Machine#", "");
                int.TryParse(h.GetValueOrDefault("SensorCount#"), out lot.SensorCount);
                header = true;
            }
            else if (line.StartsWith("Mode:"))
            {
                var m = line[5..].Split('/');
                lot.Mode = m[0]; lot.Target = m[^1];
                lot.Steps.Add((lot.Mode, lot.Target, null));
            }
            else
            {
                var p = line.Split(',');
                if (p.Length < HgtCol + lot.SensorCount || !Time(p, out var t)) continue;
                if (lot.Start == default) lot.Start = t;
                lot.End = t; last = p;
                if (lot.Steps.Count > 0 && lot.Steps[^1].At == null) lot.Steps[^1] = (lot.Mode, lot.Target, t);
            }
        }
        if (!header) return null;
        if (lot.Start == default) lot.Start = lot.End = lot.LastWrite;
        if (last != null)
        {
            int n = Math.Clamp(lot.SensorCount, 0, HgtCol - ResCol);
            lot.Res = Values(last, ResCol, n);
            lot.Hgt = Values(last, HgtCol, n);
            var good = lot.Hgt.Where((v, i) => !IsBadSensor(lot.Res[i])).OrderBy(v => v).ToArray();
            if (good.Length > 0) lot.Height = (good[(good.Length - 1) / 2] + good[good.Length / 2]) / 2;
        }
        var rv = datPath[..^4] + "_RV.DAT";
        if (System.IO.File.Exists(rv))
        {
            string[]? r = null;
            foreach (var line in Lines(rv))
            {
                var p = line.Split(',');
                if (p.Length >= RvCol + lot.SensorCount && Time(p, out _)) r = p;
            }
            if (r != null)
            {
                lot.AveRemoval = Values(r, 3, 1)[0];
                lot.Rem = Values(r, RvCol, lot.SensorCount);
            }
        }
        return lot;
    }

    /// <summary>ONGOING = bago pa ang sulat at wala pang mas bagong lot sa machine. Tumigil nang hindi umabot sa AllPush = NEEDS ATTENTION.</summary>
    public static void SetStatus(List<Clo1aLot> lots, DateTime now)
    {
        foreach (var l in lots)
        {
            bool stopped = now - l.LastWrite > TimeSpan.FromMinutes(5) || lots.Any(o => o.Machine == l.Machine && o.Start > l.Start);
            l.Status = !stopped ? "ONGOING" : l.Mode.Equals("AllPush", StringComparison.OrdinalIgnoreCase) ? "DONE" : "NEEDS ATTENTION";
        }
    }
}
