using System.Collections.Concurrent;
using System.IO;

namespace BMWW;

/// <summary>Isang Master Unit run sa Data source 4 na may value.</summary>
public record MasterUnitReading(string Barcode, DateTime Time, double Value);

/// <summary>
/// PASS / FAIL ng Master Unit sa bawat rowbar (Lot tracking).
/// Kapares ng lote = unang Data source 4 run na may value pagkalabas ng file sa Data source 2 / 3 at bago ang susunod na lote.
/// CL = standard reading ng BMWW (master_unit.json) ng master slider na iyon. UCL = CL + 2, LCL = CL - 2.
/// Kung wala pang standard reading ang master slider: NO STD (susubukan ulit kapag nagkaroon na).
/// </summary>
public static class MasterUnitMark
{
    public const double Tolerance = 2.0;

    private static readonly ConcurrentDictionary<string, (DateTime Written, double? Value)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lahat ng kumpletong run na may value (L18-L20). Naka-cache kada file. Sa background thread tawagin.</summary>
    public static List<MasterUnitReading> Load(string folder)
    {
        var list = new List<MasterUnitReading>();
        try
        {
            foreach (var run in MasterUnitProcessor.Scan(folder).Where(r => r.Complete))
            {
                var written = File.GetLastWriteTimeUtc(run.DataPath);
                if (!Cache.TryGetValue(run.DataPath, out var c) || c.Written != written)
                {
                    var v = MasterUnitProcessor.ReadValues(run.DataPath);
                    if (v == null) continue;            // ginagamit pa: susubukan ulit
                    c = (written, v.Count == 0 ? null : MasterUnitProcessor.TrimmedAverage(v) ?? v.Average());
                    Cache[run.DataPath] = c;
                }
                if (c.Value.HasValue) list.Add(new MasterUnitReading(run.Barcode, run.Time, c.Value.Value));
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Master unit mark", ex); }
        return list;
    }

    /// <summary>Lagyan ng marka ang mga row na wala pa. Ang may PASS / FAIL na ay hindi na binabago; ang NO STD ay susubukan ulit. True kung may nagbago.</summary>
    public static bool Apply(IEnumerable<LotRow> rows, IReadOnlyList<MasterUnitReading> readings, MasterUnitData standard)
    {
        bool changed = false;
        var ordered = rows.OrderBy(r => r.Start).ThenBy(r => r.Id).ToList();
        var byTime = readings.OrderBy(r => r.Time).ToList();

        for (int i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            if (row.MuResult.Length > 0) continue;       // may PASS / FAIL na
            var next = ordered.Skip(i + 1).FirstOrDefault(r => r.Start > row.Start)?.Start ?? DateTime.MaxValue;
            var unit = byTime.FirstOrDefault(r => r.Time >= row.Start && r.Time < next);
            if (unit == null) continue;                 // NO MU

            // CL = standard reading ng master slider na ito (kung iisa lang ang master slider, kapareho ito ng standard reading ng BMWW)
            double? cl = standard.Items.FirstOrDefault(it => string.Equals(it.Barcode, unit.Barcode, StringComparison.OrdinalIgnoreCase))?.Average;
            bool hadValue = row.MuValue == unit.Value;
            if (!hadValue) row.MuValue = unit.Value;
            if (!cl.HasValue)
            {
                if (!hadValue) changed = true;          // NO STD: susubukan ulit kapag may standard reading na
                continue;
            }
            row.MuCl = cl;
            row.MuUcl = cl + Tolerance;
            row.MuLcl = cl - Tolerance;
            row.MuResult = Math.Abs(unit.Value - cl.Value) <= Tolerance + 1e-9 ? "PASS" : "FAIL";
            changed = true;
        }
        return changed;
    }
}
