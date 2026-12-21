namespace BMWW;

/// <summary>
/// Auto capture rule: "Window title" + "Ilalagay sa" (target). Naka-save sa AppSettings.AutoCaptureWindows, isang linya kada rule:
/// "title => target" (target = key ng EndorsementCapture.Targets; blangko o walang "=>" = Images sheet, kaya gumagana pa rin ang mga lumang entry).
/// Walang dependency sa WPF (puwedeng i-link sa Dashboard).
/// </summary>
public sealed class AutoCaptureRule
{
    public string Title { get; set; } = "";
    public string Target { get; set; } = "";

    private const string Arrow = "=>";

    /// <summary>Basahin ang naka-save na teksto. Ang "title" lang (lumang anyo) ay target na Images sheet.</summary>
    public static List<AutoCaptureRule> Parse(string? raw)
    {
        var list = new List<AutoCaptureRule>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        foreach (var part in raw.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = part.Trim();
            if (line.Length == 0) continue;
            string title = line, target = "";
            int at = line.LastIndexOf(Arrow, StringComparison.Ordinal);
            if (at >= 0) { title = line[..at].Trim(); target = line[(at + Arrow.Length)..].Trim(); }
            if (title.Length == 0) continue;
            list.Add(new AutoCaptureRule { Title = title, Target = NormalizeTarget(target) });
        }
        return list;
    }

    public static string Serialize(IEnumerable<AutoCaptureRule> rules) =>
        string.Join("\n", rules.Where(r => !string.IsNullOrWhiteSpace(r.Title))
            .Select(r => r.Title.Trim().Replace(";", ",").Replace(Arrow, "=") + (NormalizeTarget(r.Target).Length > 0 ? " " + Arrow + " " + NormalizeTarget(r.Target) : "")));

    /// <summary>Hindi kilalang target = Images sheet (walang masisira).</summary>
    public static string NormalizeTarget(string? target)
    {
        var t = (target ?? "").Trim().ToLowerInvariant();
        return t is "correl" or "calibration" or "repeat" or "mastertrend" or "machinetrend" or "lots" ? t : "";
    }

    public static bool Matches(AutoCaptureRule rule, string windowTitle) =>
        windowTitle.Contains(rule.Title, StringComparison.OrdinalIgnoreCase);
}
