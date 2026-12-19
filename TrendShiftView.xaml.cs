using System.Globalization;
using System.Windows.Controls;

namespace BMWW;

/// <summary>Isang linya ng label at value na pang-display lang (read-only).</summary>
public class InfoRowVm
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>
/// Read-only na Trend limits at Shift. Ginagamit sa Settings page.
/// </summary>
public partial class TrendShiftView : UserControl
{
    public TrendShiftView()
    {
        InitializeComponent();
    }

    private static string Fmt(double? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "—";

    public void Show(AppSettings s, double baseDelayMs = 0)
    {
        s.Normalize();

        var trend = TrendMetrics.List.Select(m =>
        {
            var limit = s.TrendLimits[m.Key];
            return new TrendRowVm
            {
                Key = m.Key,
                Label = m.Label,
                Ucl = Fmt(limit.Ucl),
                Cl = Fmt(limit.Cl),
                Lcl = Fmt(limit.Lcl),
            };
        }).ToList();

        var masterTrend = TrendMetrics.List.Select(m =>                                  // MASTER-TREND-LIMIT: ang limit na ginagamit talaga (blangko = Trend limit)
        {
            var limit = s.LimitFor(m.Key, true);
            return new TrendRowVm { Key = m.Key, Label = m.Label, Ucl = Fmt(limit.Ucl), Cl = Fmt(limit.Cl), Lcl = Fmt(limit.Lcl) };
        }).ToList();

        var shift = new List<InfoRowVm>
        {
            new() { Label = "Day (Morning): start",         Value = SettingsRules.FormatClock12(s.Shifts.DayStart) },
            new() { Label = "Day (Morning): end (Master only)", Value = SettingsRules.FormatClock12(s.Shifts.DayEnd) },
            new() { Label = "Night: start",                 Value = SettingsRules.FormatClock12(s.Shifts.NightStart) },
            new() { Label = "Night: end (Master only)",     Value = SettingsRules.FormatClock12(s.Shifts.NightEnd) },
        };

        var status = new List<InfoRowVm>
        {
            new() { Label = "Under-maint (manual)", Value = s.ManualUnderMaint ? "ON: this machine is set to under-maint" + (string.IsNullOrWhiteSpace(s.ManualMaintReason) ? "" : " (" + s.ManualMaintReason.Trim() + ")") : "OFF" },
        };

        Motion.Reload(TrendList, trend, baseDelayMs);
        Motion.Reload(MasterTrendList, masterTrend, baseDelayMs + 4 * 55);
        Motion.Reload(ShiftList, shift, baseDelayMs + 6 * 55);
        Motion.Reload(StatusList, status, baseDelayMs + 10 * 55);
    }
}
