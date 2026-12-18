// FILE: Dashboard/AlertWatch.cs
// PURPOSE: S5 - ang mga patakaran ng babala:
//   (1) bagong AVERAGE na labas sa UCL / LCL ng wafer (kasama ang wafer at machine)
//   (2) machine na matagal nang walang bagong data, o nag-UNDER-MAINT
//   (3) TAG ng lot na pinalitan ng ibang Dashboard pagkatapos mong itakda
//   Ang lot na matagal nang ONGOING ay hiwalay: LotTiming (highlight sa table).
// DEPENDS: AlertCenter.cs, DashModels.cs, WaferLimits.cs, RowEdits.cs
// VERSION: v1 | 2026-12-07 | bago
using System.Globalization;

namespace Dashboard;

public sealed class AlertWatch
{
    private const int FloodLimit = 8;          // higit dito sa isang refresh = isang buod na babala lang

    private readonly AlertCenter _center;
    private readonly DashSettings _settings;
    private readonly HashSet<string> _seenAverages = new(StringComparer.OrdinalIgnoreCase);
    private bool _baselined;                   // ang unang basa ay baseline: hindi nagbababala sa mga dati nang average

    // TAG na itinakda ng Dashboard na ito: "[SenderDir]|[row Id]" -> (version, tag, oras)
    private static readonly Dictionary<string, (int Version, string Tag, DateTime At)> MyTags = new(StringComparer.OrdinalIgnoreCase);

    public AlertWatch(AlertCenter center, DashSettings settings)
    {
        _center = center;
        _settings = settings;
        LotTiming.Factor = settings.OverdueFactor;
    }

    /// <summary>Tinatawag pagkatapos itakda ng user ang TAG (para malaman kung may ibang Dashboard na papalit nito).</summary>
    public static void NoteMyTag(LotRowVm r, int version, string tag) => MyTags[r.Key] = (version, tag, DateTime.Now);

    // ---------- lot: out-of-limit at TAG ----------

    public void CheckLots(IReadOnlyList<LotRowVm> lots, bool reachable)
    {
        if (!reachable) return;
        try
        {
            CheckAverages(lots);
            CheckTagOverwritten(lots);
            CheckNoBarcode(lots);
        }
        catch (Exception ex) { DashLog.Error("Alert lots", ex); }
    }

    // BARCODE-01: ONGOING na lot na walang barcode at walang override = pulang babala (tunog + kislap ng taskbar) hanggang maayos sa BMWW
    private readonly HashSet<string> _noBarcodeKeys = new(StringComparer.OrdinalIgnoreCase);

    // BARCODE-05 (#11): kapag isinara ang pulang alert, lalabas ulit kada oras hangga't NO BARCODE pa ang lot
    private static readonly TimeSpan NoBarcodeReappear = TimeSpan.FromHours(1);
    // BARCODE-05 (#1): ang DONE na lot na kalalabas lang (huling 24 oras) ay may alert din; kapareho ng LotTracker.RecentDone ng BMWW
    private static readonly TimeSpan RecentDone = TimeSpan.FromHours(24);

    private void CheckNoBarcode(IReadOnlyList<LotRowVm> lots)
    {
        BarcodeFixWindow.KnownLots = lots;          // para sa babala ng barcode na ginagamit na (Fix)
        var now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in lots.Where(x => x.NeedsBarcode && (x.Status == "ONGOING" || (x.Status == "DONE" && DateTime.Now - (x.EndTime ?? x.StartTime) <= RecentDone))))
        {
            var key = "nobarcode|" + r.Key;
            now.Add(key);
            _noBarcodeKeys.Add(key);
            var row = r;
            bool ongoing = r.Status == "ONGOING";
            _center.Show(key, ongoing ? "NO BARCODE" : "NO BARCODE (finished)",
                ongoing
                    ? r.Machine + "  \u00B7  ongoing lot " + r.RawBarcode + " has no barcode.\nPress Fix to enter the barcode (or an override reason), or do it in BMWW on that machine."
                    : r.Machine + "  \u00B7  finished lot " + r.RawBarcode + " has no barcode.\nIt is NOT in the group Excel or Endorsement until you press Fix.",
                AlertLevel.Bad, sticky: true, reappearAfter: NoBarcodeReappear,
                actionText: "Fix", action: () => BarcodeFixWindow.Open(_center.Owner, row));
        }
        foreach (var key in _noBarcodeKeys.Where(k => !now.Contains(k)).ToList())      // naayos na (barcode o override) o wala na ang lot
        {
            _center.Clear(key);
            _noBarcodeKeys.Remove(key);
        }
    }

    private void CheckAverages(IReadOnlyList<LotRowVm> lots)
    {
        WaferLimitUi.MarkPerWafer(lots);       // AverageOut ayon sa UCL / LCL ng sariling wafer ng row
        var fresh = new List<LotRowVm>();
        foreach (var r in lots)
        {
            if (!r.AverageValue.HasValue) continue;
            // bagong average = bagong row, o nagbago ang average ng row (hal. natapos ang pagsukat)
            var key = r.Key + "|" + r.AverageValue.Value.ToString("R", CultureInfo.InvariantCulture);
            if (_seenAverages.Add(key) && _baselined && r.AverageOut) fresh.Add(r);
        }
        _baselined = true;

        if (fresh.Count == 0) return;
        if (fresh.Count > FloodLimit)
        {
            _center.Show("avg|many|" + DateTime.Now.Ticks, "AVERAGE OUT OF LIMIT  -  " + fresh.Count + " new",
                string.Join("\n", fresh.Take(3).Select(Describe)) + "\n... and " + (fresh.Count - 3) + " more (see the red AVERAGE cells in Lot tracking).",
                AlertLevel.Bad, sticky: false);
            return;
        }
        foreach (var r in fresh)
            _center.Show("avg|" + r.Key + "|" + r.AverageValue, "AVERAGE OUT OF LIMIT", Describe(r), AlertLevel.Bad, sticky: false);
    }

    private static string Describe(LotRowVm r)
    {
        var lim = WaferLimitStore.Read(r.SenderDir, r.Wafer);
        var v = r.AverageValue!.Value;
        string side = lim.Ucl.HasValue && v > lim.Ucl.Value ? "above UCL " + Num(lim.Ucl)
                    : lim.Lcl.HasValue && v < lim.Lcl.Value ? "below LCL " + Num(lim.Lcl) : "outside the limits";
        var unit = r.LotUnit.Length > 0 ? r.LotUnit : r.RawBarcode;
        return "Wafer " + (r.Wafer.Length > 0 ? r.Wafer : "-") + "  \u00B7  " + r.Machine + "\nAVERAGE " + Num(v) + " is " + side + "  (" + unit + ")";
    }

    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.####", CultureInfo.InvariantCulture) : "";

    /// <summary>Itinakda mo ang TAG ng lot, tapos may ibang Dashboard na nagpalit nito pagkatapos: magkasalungat ang laman.</summary>
    private void CheckTagOverwritten(IReadOnlyList<LotRowVm> lots)
    {
        if (MyTags.Count == 0) return;
        foreach (var r in lots)
        {
            if (!MyTags.TryGetValue(r.Key, out var mine)) continue;
            if (DateTime.Now - mine.At > TimeSpan.FromHours(12)) { MyTags.Remove(r.Key); continue; }
            if (r.TagVersion <= mine.Version || r.TagInstance == RowEditStore.InstanceId) continue;
            MyTags.Remove(r.Key);
            _center.Show("tag|" + r.Key + "|" + r.TagVersion, "TAG CONFLICT",
                r.Machine + "  \u00B7  " + (r.LotUnit.Length > 0 ? r.LotUnit : r.RawBarcode) + "\nYou set \"" + mine.Tag + "\", but " +
                (r.TagBy.Length > 0 ? r.TagBy : "another Dashboard") + " changed it to \"" + r.Tag + "\".",
                AlertLevel.Warn, sticky: false);
        }
    }

    // ---------- machine: tumigil / UNDER-MAINT ----------

    /// <summary>Tinatawag kada refresh (kahit walang bagong file), dahil nakabase sa oras ang "walang bagong data".</summary>
    public void CheckMachines(DashSnapshot snap)
    {
        if (!snap.Reachable) return;       // hindi maabot ang server: iba ang indication nito, hindi ibig sabihin tumigil ang machine
        try
        {
            var staleAfter = TimeSpan.FromMinutes(_settings.StaleMinutes);
            var live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            LotTiming.SetUnderMaint(snap.Machines.Where(x => string.Equals(x.Status?.State?.Trim(), "UNDER-MAINT", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name));
            foreach (var m in snap.Machines)
            {
                live.Add(m.Name);
                var maintKey = "maint|" + m.Name;
                var staleKey = "stale|" + m.Name;

                bool maint = string.Equals(m.Status?.State?.Trim(), "UNDER-MAINT", StringComparison.OrdinalIgnoreCase);
                if (maint)
                {
                    var why = (m.Status?.Reason ?? "").Trim();
                    _center.Show(maintKey, "UNDER MAINTENANCE", m.Name + (why.Length > 0 ? "\nReason: " + why : ""), AlertLevel.Bad, sticky: true);
                    _center.Clear(staleKey);
                    continue;
                }
                _center.Clear(maintKey);

                var last = m.LastDataAt;
                if (last.HasValue && m.OngoingKind.Length == 0 && DateTime.Now - last.Value >= staleAfter)
                    _center.Show(staleKey, "MACHINE STOPPED?",
                        m.Name + "\nNo new data since " + last.Value.ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture) + " (limit: " + _settings.StaleMinutes + " min).",
                        AlertLevel.Warn, sticky: true);
                else _center.Clear(staleKey);
            }
            // machine na wala na sa Server path: alisin ang mga lumang babala nito
            foreach (var name in _knownMachines.Where(n => !live.Contains(n)).ToList())
            {
                _center.Clear("maint|" + name);
                _center.Clear("stale|" + name);
            }
            _knownMachines.Clear();
            foreach (var n in live) _knownMachines.Add(n);
        }
        catch (Exception ex) { DashLog.Error("Alert machines", ex); }
    }

    private readonly HashSet<string> _knownMachines = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Lot na matagal nang ONGOING: ang karaniwang oras ng pagsukat ng machine = median ng oras (Start hanggang End) ng huling DONE na lot nito.
/// Lampas sa (karaniwan x Factor) = "OVER TIME" (highlight sa table). Walang sapat na DONE na lot (mas kaunti sa 3) = walang highlight.
/// </summary>
public static class LotTiming
{
    // Sheet4 #10: habang UNDER-MAINT ang machine, walang OVER TIME na highlight (hindi naman ito tumatakbo).
    private static HashSet<string> _underMaint = new(StringComparer.OrdinalIgnoreCase);
    public static void SetUnderMaint(IEnumerable<string> machines) => _underMaint = new HashSet<string>(machines, StringComparer.OrdinalIgnoreCase);
    public static bool IsUnderMaint(string? machine) => !string.IsNullOrEmpty(machine) && _underMaint.Contains(machine);

    public const int MinSamples = 3;
    public const int MaxSamples = 30;
    public static double Factor { get; set; } = 1.5;

    public static void Apply(IEnumerable<LotRowVm> lots)
    {
        foreach (var g in lots.GroupBy(l => l.Machine))
        {
            var minutes = g.Where(l => l.Status == "DONE" && l.EndTime.HasValue)
                .OrderByDescending(l => l.StartTime).Take(MaxSamples)
                .Select(l => (l.EndTime!.Value - l.StartTime).TotalMinutes)
                .Where(m => m >= 0.5 && m <= 720).OrderBy(m => m).ToList();
            double typical = minutes.Count < MinSamples ? 0
                : minutes.Count % 2 == 1 ? minutes[minutes.Count / 2] : (minutes[minutes.Count / 2 - 1] + minutes[minutes.Count / 2]) / 2;
            foreach (var l in g)
            {
                l.TypicalMinutes = typical;
                l.OverdueShown = l.Overdue;
                l.StatusText = l.StatusLabel();
            }
        }
    }
}
