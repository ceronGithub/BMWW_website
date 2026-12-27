using System.Windows;
using System.Windows.Controls;

namespace BMWW;

/// <summary>
/// Layout E ("Attention first"): banner sa itaas ng machine tabs ng Endorsement (BMWW at Dashboard) na naglilista ng mga machine na may problema.
/// Parehong rule ng sheet na Summary sa Excel (EndorsementXlsx): hindi OPERATIONAL ang status, FAIL o wala ang Master ng shift, FAIL ang Calibration.
/// Walang Calibration sa shift = hindi problema. Binabasa lang ang EndorsementCard; naka-link din sa Dashboard.csproj.
/// </summary>
public static class EndorsementAttention
{
    /// <summary>Isang linya kada machine na may problema, hal. "MWW 2: UNDER-MAINT | Calibration FAIL". Walang laman = walang problema.</summary>
    public static List<string> Issues(IEnumerable<EndorsementCard> cards)
    {
        var lines = new List<string>();
        foreach (var c in cards)
        {
            var issues = new List<string>();
            var state = (c.StatusText ?? "").Trim();
            bool noData = state.Equals("NO DATA", StringComparison.OrdinalIgnoreCase);
            if (state.Length > 0 && !state.Equals("OPERATIONAL", StringComparison.OrdinalIgnoreCase)) issues.Add(state);
            if (!noData)
            {
                var master = c.Kpis.FirstOrDefault(k => k.Label == "LAST MASTER");
                if (master != null)
                {
                    if (master.Sub.StartsWith("No Master", StringComparison.OrdinalIgnoreCase)) issues.Add("No Master in this shift");
                    else if (master.Value.Contains("FAIL", StringComparison.OrdinalIgnoreCase)) issues.Add("Master FAIL" + c.FailDetailMaster);
                }
                var cal = c.Kpis.FirstOrDefault(k => k.Label == "LAST CALIBRATION");
                if (cal != null && cal.Value.Contains("FAIL", StringComparison.OrdinalIgnoreCase)) issues.Add("Calibration FAIL" + c.FailDetailCalibration);
                if (c.MissingCalibration.Length > 0) issues.Add("No Calibration (" + c.MissingCalibration + ")");
            }
            if (issues.Count > 0) lines.Add(c.Title + ": " + string.Join(" | ", issues));
        }
        return lines;
    }

    /// <summary>Ipakita ang banner kung may problema; itago kung wala (o kung walang cards).</summary>
    public static void Apply(Border box, TextBlock text, IEnumerable<EndorsementCard>? cards)
    {
        var lines = cards == null ? new List<string>() : Issues(cards);
        text.Text = string.Join(Environment.NewLine, lines);
        box.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
