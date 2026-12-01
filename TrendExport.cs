using System.Diagnostics;
using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Slider_lapping;

/// <summary>
/// Export ng Trend. Ginagawa sa Saving path AT sa Server path (kung nakalagay ang dalawa):
///   [root]\trend\[Machine name]\[petsa ng export]\trend-[Machine]-[start]-[end].xlsx   (ang saklaw na pinili sa Run Trend)
///   [root]\trend\[Machine name]\master_trend.xlsx                                       (pang-lahatan: lahat ng nasa Data source 1; inuupdate lang)
///   [root]\trend\[Machine name]\trend_latest.png                                        (picture ng 6 chart)
/// Ang mga chart sa loob ng Excel ay totoong Excel chart (hindi picture).
/// </summary>
public static class TrendExport
{
    public const string TopFolder = "trend";
    public const string PictureName = "trend_latest.png";
    public const string MasterTrendName = "master_trend.xlsx";

    // layout ng Data sheet (1-based na column)
    private const int ColPoint = 1, ColShiftDay = 2, ColShift = 3, ColTime = 4, ColCantilever = 5, ColChange = 6,
                      ColFile = 7, ColSet = 8, ColValue = 9;                    // ColValue + m = value ng metric m
    private static int ColLimit(int metric, int kind) => ColValue + TrendMetrics.List.Count + metric * 3 + kind;   // kind: 0 UCL, 1 CL, 2 LCL
    private const string DataSheet = "Data";
    private const string ChartSheet = "Charts";
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Clean(string text)
    {
        var t = (text ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length == 0 ? "_" : t;
    }

    public static List<string> Roots(AppSettings s) => ExportService.Roots(s);

    public static string MachineFolder(string root) => Path.Combine(root, TopFolder, Clean(SettingsRules.MachineFolderName));

    // =====================================================================
    //  EXPORT (saklaw ng Run Trend)
    // =====================================================================

    public static ExportResult Export(AppSettings s, TrendRun run, IList<TrendPoint> points, IList<TrendChange> changes, byte[]? chartsPng)
    {
        var result = new ExportResult();
        var roots = Roots(s);
        if (roots.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        var name = $"trend-{Clean(SettingsRules.MachineFolderName)}-{run.Start:yyyyMMdd}-{run.End:yyyyMMdd}.xlsx";
        foreach (var root in roots)
        {
            try
            {
                var dir = Path.Combine(MachineFolder(root), DateTime.Today.ToString("yyyy-MM-dd"));
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, name);
                WriteWorkbook(path, s, points.ToList(), $"Trend {run.Start:yyyy-MM-dd} to {run.End:yyyy-MM-dd}", false);
                result.Files.Add(path);

                if (chartsPng != null)
                {
                    var p = Path.Combine(MachineFolder(root), PictureName);
                    File.WriteAllBytes(p, chartsPng);
                    result.Files.Add(p);
                }
            }
            catch (Exception ex) { result.Errors.Add($"{root}: {ex.Message}"); }
        }
        return result;
    }

    // =====================================================================
    //  master_trend (pang-lahatan, inuupdate lang)
    // =====================================================================

    /// <summary>
    /// Isama ang lahat ng nabasa sa Data source 1 (allPoints) sa umiiral na master_trend.xlsx ng bawat root.
    /// Ang slot (petsa + shift) na nasa Data source ay napapalitan ng bago; ang mga slot na wala na sa Data source ay nananatili.
    /// </summary>
    public static ExportResult UpdateMasterTrend(AppSettings s, IList<TrendPoint> allPoints)
    {
        var result = new ExportResult();
        var roots = Roots(s);
        if (roots.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        foreach (var root in roots)
        {
            try
            {
                var dir = MachineFolder(root);
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, MasterTrendName);

                // hindi na-overwrite kung hindi mabasa ang lumang file (hal. nakabukas sa Excel)
                var merged = new Dictionary<string, TrendPoint>();
                if (File.Exists(path))
                    foreach (var p in ReadExisting(path)) merged[p.SlotKey] = p;
                foreach (var p in allPoints) merged[p.SlotKey] = p;

                var list = merged.Values
                    .OrderBy(p => p.ShiftDay, StringComparer.Ordinal)
                    .ThenBy(p => p.Shift == "Morning" ? 0 : 1)
                    .ToList();

                var temp = Path.Combine(dir, "~master_trend_tmp.xlsx");
                WriteWorkbook(temp, s, list, "master_trend (all data of Data source 1, updated on every export)", true);
                File.Move(temp, path, true);
                result.Files.Add($"{path}  ({list.Count} points)");
            }
            catch (Exception ex) { result.Errors.Add($"{root}: master_trend: {ex.Message}"); }
        }
        return result;
    }

    private static List<TrendPoint> ReadExisting(string path)
    {
        var list = new List<TrendPoint>();
        using var wb = new XLWorkbook(path);
        if (!wb.TryGetWorksheet(DataSheet, out var ws)) return list;

        int last = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= last; r++)
        {
            var day = ws.Cell(r, ColShiftDay).GetString().Trim();
            var shiftText = ws.Cell(r, ColShift).GetString().Trim();
            if (day.Length == 0 || shiftText.Length == 0) continue;

            var shift = shiftText == "Day" ? "Morning" : shiftText;
            if (!DateTime.TryParseExact(ws.Cell(r, ColTime).GetString().Trim(), TimeFormat, Inv, DateTimeStyles.None, out var time)) continue;

            var values = new double?[TrendMetrics.List.Count];
            for (int m = 0; m < values.Length; m++)
            {
                var cell = ws.Cell(r, ColValue + m);
                if (!cell.IsEmpty() && cell.TryGetValue<double>(out var d)) values[m] = d;
            }

            var cantilever = ws.Cell(r, ColCantilever).GetString().Trim();
            list.Add(new TrendPoint
            {
                SlotKey = day + "|" + shift, Shift = shift, ShiftDay = day,
                IsOverride = ws.Cell(r, ColSet).GetString().Trim() == "Yes",
                Record = new TrendRecord
                {
                    Id = time.Ticks + "|" + cantilever, Time = time, FileName = ws.Cell(r, ColFile).GetString(),
                    Cantilever = cantilever, Values = values, Shift = shift, ShiftDay = day
                }
            });
        }
        return list;
    }

    // =====================================================================
    //  OPEN FILE LOCATION
    // =====================================================================

    /// <summary>Buksan sa Explorer ang folder ng Trend sa Saving path AT Server path (naka-select ang master_trend kung nandoon na).</summary>
    public static ExportResult OpenLocations(AppSettings s)
    {
        var result = new ExportResult();
        var roots = Roots(s);
        if (roots.Count == 0)
        {
            result.Errors.Add("No Saving path or Server path is set in Settings.");
            return result;
        }

        foreach (var root in roots)
        {
            var dir = MachineFolder(root);
            try
            {
                var master = Path.Combine(dir, MasterTrendName);
                if (File.Exists(master))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{master}\"") { UseShellExecute = true });
                else if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                else
                {
                    result.Errors.Add($"{dir}: nothing exported here yet. Press EXPORT TO EXCEL first.");
                    continue;
                }
                result.Files.Add(dir);
            }
            catch (Exception ex) { result.Errors.Add($"{dir}: {ex.Message}"); }
        }
        return result;
    }

    // =====================================================================
    //  workbook (Data sheet + Info sheet + Charts sheet na may totoong chart)
    // =====================================================================

    private static void WriteWorkbook(string path, AppSettings s, List<TrendPoint> points, string title, bool fullDate)
    {
        var changes = TrendAnalysis.FindCantileverChanges(points);
        var changeAt = changes.ToDictionary(c => c.Index);

        using (var wb = new XLWorkbook())
        {
            // ---- Data ----
            var ws = wb.Worksheets.Add(DataSheet);
            var headers = new List<string> { "Point", "Shift day", "Shift", "Record time", "Cantilever", "Cantilever change", "File", "Set by user" };
            headers.AddRange(TrendMetrics.List.Select(m => m.Label));
            foreach (var (_, label) in TrendMetrics.List) { headers.Add(label + " UCL"); headers.Add(label + " CL"); headers.Add(label + " LCL"); }
            for (int i = 0; i < headers.Count; i++) ws.Cell(1, i + 1).Value = headers[i];
            var head = ws.Range(1, 1, 1, headers.Count);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F5");

            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                int r = i + 2;
                ws.Cell(r, ColPoint).Value = fullDate ? p.ShiftDay + " " + TrendConfig.ShiftDisplay(p.Shift) : p.Label;
                ws.Cell(r, ColShiftDay).Value = p.ShiftDay;
                ws.Cell(r, ColShift).Value = TrendConfig.ShiftDisplay(p.Shift);
                ws.Cell(r, ColTime).Value = p.Record.Time.ToString(TimeFormat, Inv);
                ws.Cell(r, ColCantilever).Value = p.Record.Cantilever;
                if (changeAt.TryGetValue(i, out var ch))
                {
                    ws.Cell(r, ColChange).Value = $"{ch.From} → {ch.To}";
                    ws.Range(r, 1, r, ColSet).Style.Fill.BackgroundColor = XLColor.FromHtml("#E9DDFB");
                }
                ws.Cell(r, ColFile).Value = p.Record.FileName;
                ws.Cell(r, ColSet).Value = p.IsOverride ? "Yes" : "";

                for (int m = 0; m < TrendMetrics.List.Count; m++)
                {
                    var limit = LimitOf(s, m);
                    var v = p.Record.Values[m];
                    if (v.HasValue)
                    {
                        var cell = ws.Cell(r, ColValue + m);
                        cell.Value = Math.Round(v.Value, TrendConfig.Digits[m] + 2);
                        if (TrendAnalysis.StateOf(v, limit) != LimitState.Ok)
                        {
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F5C6C0");
                            cell.Style.Font.Bold = true;
                        }
                    }
                    if (limit.Ucl.HasValue) ws.Cell(r, ColLimit(m, 0)).Value = limit.Ucl.Value;
                    if (limit.Cl.HasValue) ws.Cell(r, ColLimit(m, 1)).Value = limit.Cl.Value;
                    if (limit.Lcl.HasValue) ws.Cell(r, ColLimit(m, 2)).Value = limit.Lcl.Value;
                }
            }
            for (int c = 1; c <= headers.Count; c++)
            {
                ws.Column(c).AdjustToContents(1, Math.Min(points.Count + 1, 200));
                if (ws.Column(c).Width > 40) ws.Column(c).Width = 40;
            }
            ws.SheetView.FreezeRows(1);

            // ---- Info ----
            var info = wb.Worksheets.Add("Info");
            int row = 1;
            info.Cell(row, 1).Value = title; info.Cell(row, 1).Style.Font.Bold = true; info.Cell(row, 1).Style.Font.FontSize = 14; row++;
            info.Cell(row, 1).Value = "Machine"; info.Cell(row, 2).Value = SettingsRules.MachineFolderName; row++;
            info.Cell(row, 1).Value = "Sender"; info.Cell(row, 2).Value = s.SenderName ?? ""; row++;
            info.Cell(row, 1).Value = "Updated"; info.Cell(row, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv); row++;
            info.Cell(row, 1).Value = "Points"; info.Cell(row, 2).Value = points.Count; row++;
            info.Cell(row, 1).Value = "Cantilever changes"; info.Cell(row, 2).Value = changes.Count; row++;
            row++;
            info.Cell(row, 1).Value = "Value"; info.Cell(row, 2).Value = "UCL"; info.Cell(row, 3).Value = "CL"; info.Cell(row, 4).Value = "LCL";
            info.Range(row, 1, row, 4).Style.Font.Bold = true;
            row++;
            for (int m = 0; m < TrendMetrics.List.Count; m++)
            {
                var l = LimitOf(s, m);
                info.Cell(row, 1).Value = TrendMetrics.List[m].Label;
                if (l.Ucl.HasValue) info.Cell(row, 2).Value = l.Ucl.Value;
                if (l.Cl.HasValue) info.Cell(row, 3).Value = l.Cl.Value;
                if (l.Lcl.HasValue) info.Cell(row, 4).Value = l.Lcl.Value;
                row++;
            }
            info.Columns().AdjustToContents();

            // ---- Charts (lalagyan ng mga chart; idinadagdag sa ibaba) ----
            var cs = wb.Worksheets.Add(ChartSheet);
            cs.Cell(1, 1).Value = "Blue line = value.  Red dashed = UCL / LCL.  Green dashed = CL.  Red dot = out of limit.  Purple diamond = cantilever changed at this point.";
            cs.Cell(1, 1).Style.Font.Bold = true;

            wb.SaveAs(path);
        }

        // totoong Excel chart (hindi picture)
        if (points.Count == 0) return;
        int first = 2, last = points.Count + 1;
        var categories = Enumerable.Range(0, points.Count)
            .Select(i => fullDate ? points[i].ShiftDay + " " + TrendConfig.ShiftDisplay(points[i].Shift) : points[i].Label).ToList();

        var specs = new List<ExcelChartSpec>();
        for (int m = 0; m < TrendMetrics.List.Count; m++)
        {
            var limit = LimitOf(s, m);
            var main = new ExcelSeriesSpec
            {
                Name = TrendMetrics.List[m].Label, Column = ColValue + m, ColorHex = "2563EB", ShowMarkers = true,
                Values = points.Select(p => p.Record.Values[m]).ToArray()
            };
            for (int i = 0; i < points.Count; i++)
            {
                if (TrendAnalysis.StateOf(points[i].Record.Values[m], limit) != LimitState.Ok) main.OutIndexes.Add(i);
                if (changeAt.ContainsKey(i)) main.ChangeIndexes.Add(i);
            }

            var spec = new ExcelChartSpec { Title = TrendMetrics.List[m].Label };
            spec.Series.Add(main);
            void Limit(double? value, int kind, string name, string color)
            {
                if (!value.HasValue) return;
                spec.Series.Add(new ExcelSeriesSpec
                {
                    Name = name, Column = ColLimit(m, kind), ColorHex = color, Dashed = true,
                    Values = points.Select(_ => (double?)value.Value).ToArray()
                });
            }
            Limit(limit.Ucl, 0, "UCL", "DC2626");
            Limit(limit.Cl, 1, "CL", "16A34A");
            Limit(limit.Lcl, 2, "LCL", "DC2626");
            specs.Add(spec);
        }

        ExcelCharts.AddLineCharts(path, ChartSheet, DataSheet, first, last, ColPoint, categories, specs);
    }

    private static TrendLimit LimitOf(AppSettings s, int metric) =>
        s.TrendLimits.TryGetValue(TrendMetrics.List[metric].Key, out var l) ? l : new TrendLimit();
}
