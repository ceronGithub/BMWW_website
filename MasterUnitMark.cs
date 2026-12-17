using System.Collections.Concurrent;
using System.IO;

namespace BMWW;

/// <summary>Isang Master Unit run sa Data source 4 na may value.</summary>
public record MasterUnitReading(string Barcode, DateTime Time, double Value);

/// <summary>
/// PASS / FAIL ng Master Unit sa bawat rowbar (Lot tracking).
/// Kapares ng lote = unang Data source 4 run na may value pagkalabas ng file sa Data source 2 / 3 at bago ang susunod na lote.
/// PASS kapag ang average ay nasa LCL 55 hanggang UCL 70.
/// </summary>
public static class MasterUnitMark
{
    public const double Tolerance = 2.0;    // chart ng Master Unit tab lang
    public const double Ucl = 70.0;         // Lot tracking PASS / FAIL
    public const double Lcl = 55.0;

    private static readonly ConcurrentDictionary<string, (DateTime Written, double? Value)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lahat ng kumpletong run na may value ([Summary] average). Naka-cache kada file. Sa background thread tawagin.</summary>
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
                    // [Summary] > Average > Mww: lumalabas lang kapag tapos na ang run (hindi kalahating file)
                    c = (written, LotScanner.ReadAverage(run.DataPath));
                    Cache[run.DataPath] = c;
                }
                if (c.Value.HasValue) list.Add(new MasterUnitReading(run.Barcode, run.Time, c.Value.Value));
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Master unit mark", ex); }
        return list;
    }

    /// <summary>Lagyan o itama ang marka ng bawat row ayon sa UCL / LCL. True kung may nagbago.</summary>
    public static bool Apply(IEnumerable<LotRow> rows, IReadOnlyList<MasterUnitReading> readings, MasterUnitData standard)
    {
        bool changed = false;
        var ordered = rows.OrderBy(r => r.Start).ThenBy(r => r.Id).ToList();
        var byTime = readings.OrderBy(r => r.Time).ToList();

        for (int i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            var next = ordered.Skip(i + 1).FirstOrDefault(r => r.Start > row.Start)?.Start ?? DateTime.MaxValue;
            var unit = byTime.FirstOrDefault(r => r.Time >= row.Start && r.Time < next);
            double? value = unit?.Value ?? row.MuValue;  // wala na ang file: ang naka-save na value
            if (!value.HasValue) continue;               // NO MU

            // Fixed na limit (UCL 70 / LCL 55). Ang CL (standard reading) ay pang-impormasyon lang.
            var result = value.Value >= Lcl && value.Value <= Ucl ? "PASS" : "FAIL";
            if (row.MuResult == result && row.MuValue == value && row.MuUcl == Ucl && row.MuLcl == Lcl) continue;

            row.MuValue = value;
            row.MuCl = standard.StandardReading;
            row.MuUcl = Ucl;
            row.MuLcl = Lcl;
            row.MuResult = result;
            changed = true;
        }
        return changed;
    }
}
