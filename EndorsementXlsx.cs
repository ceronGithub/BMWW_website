using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace BMWW;

/// <summary>
/// Endorsement bilang Excel (.xlsx), kusang nagagawa pagpasok ng bagong shift (kasabay ng PDF, parehong folder):
///   [Saving path o Server path]\endorsement\[petsa]-[shift]\Endorsement_[petsa]-[shift].xlsx
/// Sheet "Summary": MACHINE NAME | bilog na may kulay | STATUS | Last Master | Last Calibration | Lots.
/// Isang sheet kada machine: MASTER CORREL + chart, CALIBRATION CORREL + chart (LEVEL = hugis | kulay | text, may legend), MASTER COMPARE SLIDERS (vs previous),
/// MASTER REPEATABILITY + chart, CALIBRATION REPEATABILITY + chart, TREND (isang chart kada parameter), at ang lahat ng LOTS
/// na na-measure sa shift (hindi pinuputol). Wala nang MASTER TREND dito (S4-18; nasa Trend page pa rin ng app).
/// Sa Summary (SUMMARY-L2, machine first): ATTENTION, machine status, tapos isang bloke kada machine: MASTER / CALIBRATION CORREL at REPEATABILITY (table muna, chart sa ilalim),
/// MASTER TREND (master_trend.png) at MACHINE TREND (trend_latest.png); ang mga manual na captured picture ay nasa ilalim ng mga machine, at sa dulo ang
/// COMBINE LOT MEASUREMENT (lahat ng machine, ascending ayon sa START; S4-20).
/// Option A (dashboard kada machine): ang sheet ng machine ay may asul na header, chips (Master / Calibration / Lots / Attention) at 2 column
/// (Master kaliwa, Calibration kanan: Correl, Repeatability), Trend 3 x 2, at ang lot table. Ang sheet na "Images" ay may manual captures at auto-captured images.
/// Binabasa lang ang mga file; walang binabago sa Data sources.
/// </summary>
public static class EndorsementXlsx
{
    private const int Cols = 14;                    // lapad ng sheet (A..N)
    private const int SumCols = 13;                 // lapad ng Summary (A..M, kapantay ng lot table): ATTENTION, status table at section bars ay pare-pareho ang lapad
    private const double ColWidth = 14;             // ~103 px bawat column
    private const int PicsPerRow = 1;                // 1 chart kada row (Trend at Master trend)
    private const int PicSpan = 5;                  // lapad ng bawat chart slot, sa columns
    private const int PicWidth = 1000;              // malaki at malinaw ang bawat chart (~1000 px)
    private const int CorrelPicWidth = 520;
    private const int BelowPicWidth = 800;          // SUMMARY-L2: chart sa ILALIM ng table (Correl at Repeatability)
    private const int HalfCols = 7;                 // Option A: ang sheet ng machine ay 2 column (kaliwa A..G, kanan H..N)
    private const int RightCol = 8;                 // simula ng kanang kalahati (H)
    private const int HalfPicWidth = 640;           // chart sa isang kalahati (~720 px ang lapad)
    private const int TrendSlot = 4;                // Option A: Trend 3 x 2, 4 columns kada chart
    private const int TrendPicWidth = 400;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly XLColor Ink = XLColor.FromHtml("#0F1A2A");
    private static readonly XLColor Ok = XLColor.FromHtml("#2E7D4F");
    private static readonly XLColor Warn = XLColor.FromHtml("#B7791F");
    private static readonly XLColor Bad = XLColor.FromHtml("#B83227");
    private static readonly XLColor Gray = XLColor.FromHtml("#8A94A3");
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#E4E8EE");
    private static readonly XLColor Blue = XLColor.FromHtml("#195FA6");           // Option A: asul na header bar ng machine

    public static string FileName(string shiftKey) => "Endorsement_" + EndorsementReport.NameOf(shiftKey) + ".xlsx";

    /// <summary>I-save sa Saving path at Server path (kapareho ng PDF). Hindi nagta-throw: ang error ay nasa resulta.</summary>
    public static ReportSaveResult Save(AppSettings s, string shiftKey, IReadOnlyList<EndorsementMachine> machines,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images)
    {
        byte[] bytes;
        try { bytes = Build(s, shiftKey, machines, images); }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement xlsx build", ex);
            return new ReportSaveResult(null, null, ex.Message);
        }

        var name = EndorsementReport.NameOf(shiftKey);
        string? savingFile = null, serverFile = null;
        var errors = new List<string>();
        foreach (var (label, root) in new[] { ("Saving path", EndorsementReport.SavingRoot(s)), ("Server path", EndorsementReport.ServerRoot(s)) })
        {
            if (root == null) continue;
            try
            {
                var dir = Path.Combine(root, name);
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, FileName(shiftKey));
                File.WriteAllBytes(file, bytes);
                if (label == "Saving path") savingFile = file; else serverFile = file;
            }
            catch (Exception ex)
            {
                errors.Add(label + ": " + ex.Message);
                ErrorTrap.Log("Endorsement xlsx " + label, ex);
            }
        }
        return new ReportSaveResult(savingFile, serverFile, errors.Count == 0 ? null : string.Join(" | ", errors));
    }

    // ---------- workbook ----------

    private static byte[] Build(AppSettings s, string shiftKey, IReadOnlyList<EndorsementMachine> machines,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images)
    {
        var shifts = s.Shifts ?? new ShiftTimes();
        bool InShift(DateTime? t) => t.HasValue && ShiftClock.KeyAt(t.Value, shifts) == shiftKey;
        // NS endorsement: kasama ang lot na nagsimula sa DS ng parehong araw (EndorsementLotScope)
        bool InLotScope(DateTime? t) => InShift(t) || EndorsementLotScope.IsCombinedDayLot(t, shifts, shiftKey);
        var shiftLabel = ShiftLabel(shiftKey);

        using var wb = new XLWorkbook();
        var summary = wb.Worksheets.Add("Summary");
        var attention = AttentionLines(machines, InShift);
        int headerRow = attention.Count > 0 ? 4 + attention.Count + 2 : 4;              // Layout E: ATTENTION block muna kung may problema
        BuildSummaryHeader(summary, shiftLabel, headerRow);
        BuildAttention(summary, attention);

        int sumRow = headerRow + 1, lotHeaderRow = 0, lotLastRow = 0, statusLastRow = headerRow;
        var allLots = new List<(EndorsementMachine M, LotRow R)>();
        var details = new List<(EndorsementMachine M, string State, XLColor Color)>();
        var lotsByMachine = new Dictionary<EndorsementMachine, List<LotRow>>();
        foreach (var m in machines)
        {
            var state = m.Status == null || string.IsNullOrWhiteSpace(m.Status.State) ? "NO DATA" : m.Status.State.Trim().ToUpperInvariant();
            var stateColor = ColorOf(state);
            var masterIn = InShift(m.Status?.LastMasterDate);
            var calIn = InShift(m.Status?.LastCalibrationDate);
            var lots = LotsOf(m, InLotScope);
            allLots.AddRange(lots.Select(r => (m, r)));
            lotsByMachine[m] = lots;
            details.Add((m, state, stateColor));

            var sheet = wb.Worksheets.Add(UniqueSheetName(wb, m.Sender.Length > 0 ? m.Sender : m.Pc));
            BuildMachineSheet(s, sheet, m, state, stateColor, shiftLabel, shiftKey, InShift, lots, images);

            // Summary row
            summary.Cell(sumRow, 1).Value = m.Pc + " / " + m.Sender;
            summary.Cell(sumRow, 2).Value = "\u25CF";                                   // bilog na may kulay
            summary.Cell(sumRow, 2).Style.Font.FontColor = stateColor;
            summary.Cell(sumRow, 2).Style.Font.FontSize = 16;
            summary.Cell(sumRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            summary.Cell(sumRow, 3).Value = state;
            summary.Cell(sumRow, 3).Style.Font.FontColor = stateColor;
            summary.Cell(sumRow, 3).Style.Font.Bold = true;
            summary.Cell(sumRow, 4).Value = masterIn && m.Status != null && m.Status.LastMasterStatus.Length > 0
                ? m.Status.LastMasterStatus + "   " + Time(m.Status.LastMasterDate) : "No Master in this shift";
            summary.Cell(sumRow, 5).Value = calIn && m.Status != null
                ? (m.Status.LastCalibrationPass ? "PASS" : "FAIL") + "   " + Time(m.Status.LastCalibrationDate) : "No Calibration in this shift";
            var masterAll = RecipeStatus(m, InShift, true);        // 2+ recipe: pinagsamang status
            var calAll = RecipeStatus(m, InShift, false);
            if (masterAll != null) summary.Cell(sumRow, 4).Value = masterAll;
            if (calAll != null) summary.Cell(sumRow, 5).Value = calAll;
            if (masterAll != null || calAll != null) summary.Range(sumRow, 4, sumRow, 5).Style.Alignment.WrapText = true;
            foreach (var (col, isMaster) in new[] { (4, true), (5, false) })
            {
                var note = EarlierNote(m, InShift, isMaster);
                if (note.Length == 0) continue;
                summary.Cell(sumRow, col).Value = summary.Cell(sumRow, col).GetString() + note;
                summary.Cell(sumRow, col).Style.Alignment.WrapText = true;
            }
            summary.Cell(sumRow, 6).Value = lots.Count(r => r.Status == LotConfig.Ongoing);
            summary.Cell(sumRow, 7).Value = lots.Count(r => r.Status == LotConfig.Done);
            summary.Cell(sumRow, 8).Value = RecipesText(m, InShift);                    // Sheet5: recipe ng Master / Calibration sa shift (sa dulo para hindi magalaw ang ibang column)
            summary.Range(sumRow, 8, sumRow, SumCols).Merge();
            sumRow++;
        }
        if (machines.Count == 0) summary.Cell(sumRow, 1).Value = "No machines found in the Server path.";
        else
        {
            // Summary sheet: bawat grupo ay may bloke kada machine (kapareho ng laman ng sheet ng machine)
            int detailRow = sumRow + 1;
            detailRow = RecipeSummary(summary, detailRow, details, InShift, lotsByMachine);     // Sheet5: lalabas lang kung may machine na 2 o higit pang recipe sa shift
            // SUMMARY-L2 (Machine first): isang bloke kada machine: Correl (table, chart), Repeatability (table, chart), Trends.
            foreach (var d in details)
            {
                MachineBar(summary, detailRow, d.M, d.State);
                detailRow += 2;
                foreach (var run in RecipeBlocksOf(d.M, InShift))      // isang buong bloke kada recipe: result, correl, repeatability
                {
                    if (run != null) detailRow = RecipeResult(summary, detailRow, d.M, run, InShift);
                    detailRow = CorrelBlocks(s, shiftKey, summary, detailRow, d.M, InShift, images, false, true, run);
                    detailRow = RepeatSection(s, summary, detailRow, "MASTER REPEATABILITY" + Suffix(run), "Master", d.M, InShift, below: true, recipe: run?.Recipe ?? SingleRecipe(d.M, InShift)?.Recipe);
                    detailRow = RepeatSection(s, summary, detailRow, "CALIBRATION REPEATABILITY" + Suffix(run), "Calibration", d.M, InShift, below: true, recipe: run?.Recipe ?? SingleRecipe(d.M, InShift)?.Recipe);
                    if (run == null) continue;
                    detailRow = RecipeTrend(summary, detailRow, "MASTER TREND" + Suffix(run), run.MasterTrendMetricFiles, images);
                    detailRow = RecipeTrend(summary, detailRow, "MACHINE TREND (latest run)" + Suffix(run), run.TrendMetricFiles.Where(f => InShift(f.Time)).ToList(), images);
                }
                detailRow = AutoTargetBlock(summary, detailRow, s, shiftKey, d.M, "repeat", "AUTO CAPTURED - REPEATABILITY");
                Section(summary, detailRow, "MASTER TREND (master_trend.png)", SumCols, true);
                detailRow = TrendPng(summary, detailRow + 2, d.M.TrendImage, d.M.TrendTime, Bytes(images, d.M.TrendImage), InShift);
                detailRow = AutoTargetBlock(summary, detailRow, s, shiftKey, d.M, "mastertrend", "AUTO CAPTURED - MASTER TREND");
                Section(summary, detailRow, "MACHINE TREND (trend_latest.png)", SumCols, true);
                detailRow = TrendPng(summary, detailRow + 2, d.M.TrendLatestImage, d.M.TrendLatestTime, Bytes(images, d.M.TrendLatestImage), InShift);
                detailRow = AutoTargetBlock(summary, detailRow, s, shiftKey, d.M, "machinetrend", "AUTO CAPTURED - MACHINE TREND");
                detailRow++;
            }
            detailRow = CapturedBlock(summary, detailRow, s, shiftKey, "correl", "CAPTURED PICTURES - CORREL");
            detailRow = CapturedBlock(summary, detailRow, s, shiftKey, "calibration", "CAPTURED PICTURES - CALIBRATION");
            detailRow = CapturedBlock(summary, detailRow, s, shiftKey, "repeat", "CAPTURED PICTURES - REPEATABILITY");
            detailRow = CapturedBlock(summary, detailRow, s, shiftKey, "mastertrend", "CAPTURED PICTURES - MASTER TREND");
            detailRow = CapturedBlock(summary, detailRow, s, shiftKey, "machinetrend", "CAPTURED PICTURES - MACHINE TREND");

            // S4-20: COMBINE LOT MEASUREMENT sa dulo; parehong header ng per machine lot monitoring, ascending ayon sa START
            int combo = detailRow + 1;
            Section(summary, combo, "COMBINE LOT MEASUREMENT", SumCols);
            combo++;
            int afterLots;
            if (allLots.Count == 0)
            {
                summary.Cell(combo, 1).Value = "No lots in this shift.";
                summary.Cell(combo, 1).Style.Font.FontColor = Gray;
                afterLots = combo + 2;
            }
            else
            {
                lotHeaderRow = combo;
                afterLots = LotTable(summary, combo, allLots, false) + 1;
                lotLastRow = afterLots - 2;
            }
            afterLots = Captured(summary, afterLots, s, shiftKey, "lots");
            foreach (var d in details) afterLots = AutoTargetBlock(summary, afterLots, s, shiftKey, d.M, "lots", "AUTO CAPTURED - LOTS");
            statusLastRow = sumRow - 1;
        }

        // machine status table ng Summary: header may kulay, center + wrap, Dark 10 (blangko ang header ng bilog kaya Dark 10 look)
        XlStyle.Table(summary, headerRow, sumRow - 1, 1, SumCols, "MachineStatus");

        // lapad ng column: sa table ng machine status at sa lot table lang (ang mahahabang tala at ang mga chart ay hindi nagpapalapad)
        for (int c = 1; c <= LotHeads.Length; c++)
        {
            var col = summary.Column(c);
            double w = ColWidth;
            if (c < 8) { col.AdjustToContents(headerRow, Math.Max(headerRow, statusLastRow)); w = col.Width; }   // ang RECIPES (naka-merge H..M) ay hindi nagpapalapad ng column H
            if (lotHeaderRow > 0) { col.AdjustToContents(lotHeaderRow, lotLastRow); w = Math.Max(w, col.Width); }
            col.Width = Math.Min(Math.Max(w + 2, ColWidth), 60);
        }
        // 6 lang dati: ang column B ay may Actual / Master values sa Master Correl, kaya ######. Hindi bababa sa 11 para kasya ang 0.0000
        if (allLots.Count == 0) summary.Column(2).Width = Math.Max(summary.Column(2).Width, 11);
        summary.Column(1).Width = Math.Max(summary.Column(1).Width, 28);
        if (summary.Column(8).Width > 30) summary.Column(8).Width = 30;       // RECIPES: mahabang pangalan, nagra-wrap sa loob ng cell

        // sheet "Images": mga picture na idinagdag mula sa chart dialog ng app (Add to Endorsement Excel > Images) at ang auto-captured images ng bawat machine
        BuildCapturingSheet(s, wb.Worksheets.Add(UniqueSheetName(wb, EndorsementCapture.SheetName)), shiftLabel, shiftKey, machines);

        foreach (var w in wb.Worksheets) { XlStyle.CenterAll(w); XlStyle.Finish(w); }      // S6-12: center / wrap sa lahat ng cell; Finish = puting background at taas ng merged cell

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Mga picture na idinagdag mula sa chart dialog para sa section na ito ng Summary (key = EndorsementCapture.Targets). Ibinabalik ang susunod na row.</summary>
    private static int Captured(IXLWorksheet ws, int row, AppSettings s, string shiftKey, string key)
    {
        foreach (var c in EndorsementCapture.Read(s, shiftKey, key))
        {
            ws.Cell(row, 1).Value = c.Title + "   " + Time(c.Time);
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            row++;
            try { row += Picture(ws, c.Data, row, 1, PicWidth); }
            catch (Exception ex)
            {
                ws.Cell(row, 1).Value = "Cannot show this picture: " + ex.Message;
                ws.Cell(row, 1).Style.Font.FontColor = Bad;
                row++;
            }
            row++;
        }
        return row;
    }

    private static void BuildCapturingSheet(AppSettings s, IXLWorksheet ws, string shiftLabel, string shiftKey, IReadOnlyList<EndorsementMachine> machines)
    {
        ws.Columns(1, Cols).Width = ColWidth;
        ws.ShowGridLines = false;
        ws.Cell(1, 1).Value = "IMAGES";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 18;
        ws.Cell(2, 1).Value = shiftLabel;
        ws.Cell(2, 1).Style.Font.FontSize = 12;

        int row = 4;
        var captures = EndorsementCapture.Read(s, shiftKey);
        if (captures.Count == 0)
        {
            ws.Cell(row, 1).Value = "No captures in this shift. Click a chart in the Endorsement page, then press \"Add to Endorsement Excel > Images\".";
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            row += 2;
        }
        foreach (var c in captures)
        {
            Section(ws, row, c.Title + "   " + Time(c.Time), ws.Name == "Summary" ? SumCols : Cols);
            row++;
            try { row += Picture(ws, c.Data, row, 1, PicWidth); }
            catch (Exception ex)
            {
                ws.Cell(row, 1).Value = "Cannot show this picture: " + ex.Message;
                ws.Cell(row, 1).Style.Font.FontColor = Bad;
                row++;
            }
            row++;
        }

        // Option A: auto-captured images (AutoCapture) ng bawat machine, 2 column
        foreach (var m in machines)
        {
            var autos = AutoImages(s, shiftKey, m.Pc);
            if (autos.Count == 0) continue;
            Section(ws, row, m.Pc + " / " + m.Sender + " - AUTO CAPTURED (" + autos.Count + ")", Cols, true);
            row += 2;
            for (int i = 0; i < autos.Count; i += 2)
            {
                int tallest = 0;
                for (int k = 0; k < 2 && i + k < autos.Count; k++)
                {
                    var a = autos[i + k];
                    int col = k == 0 ? 1 : RightCol;
                    ws.Cell(row, col).Value = a.Title + "   " + Time(a.Time);
                    ws.Cell(row, col).Style.Font.Bold = true;
                    ws.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                    try { tallest = Math.Max(tallest, Picture(ws, a.Data, row + 1, col, HalfPicWidth)); }
                    catch (Exception ex)
                    {
                        ws.Cell(row + 1, col).Value = "Cannot show this picture: " + ex.Message;
                        ws.Cell(row + 1, col).Style.Font.FontColor = Bad;
                        tallest = Math.Max(tallest, 1);
                    }
                }
                row += 1 + tallest;
            }
            row++;
        }
    }

    /// <summary>
    /// Auto capture rule na may target (Settings > Auto capture): ang PINAKABAGONG kuha ng machine na ito para sa target (auto_capture\[target]\)
    /// ay nilalagay sa Summary, sa block ng machine, sa ilalim ng section ng target. Ang mga lumang kuha ay nananatili sa folder (hindi isinasama sa Excel).
    /// Walang kuha = walang bar. Ibinabalik ang susunod na row.
    /// </summary>
    private static int AutoTargetBlock(IXLWorksheet ws, int row, AppSettings s, string shiftKey, EndorsementMachine m, string target, string title)
    {
        var shot = LatestAuto(s, shiftKey, m.Pc, target);
        if (shot == null) return row;
        Section(ws, row, m.Pc + " / " + m.Sender + " - " + title, SumCols, true);
        row += 2;
        ws.Cell(row, 1).Value = shot.Value.Title + "   " + Time(shot.Value.Time);
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        row++;
        try { row += Picture(ws, shot.Value.Data, row, 1, PicWidth); }
        catch (Exception ex)
        {
            ws.Cell(row, 1).Value = "Cannot show this picture: " + ex.Message;
            ws.Cell(row, 1).Style.Font.FontColor = Bad;
            row++;
        }
        return row + 1;
    }

    private static (string Title, DateTime Time, byte[] Data)? LatestAuto(AppSettings s, string shiftKey, string pc, string target)
    {
        if (string.IsNullOrWhiteSpace(pc) || target.Length == 0) return null;
        FileInfo? best = null;
        foreach (var root in new[] { EndorsementReport.ServerRoot(s), EndorsementReport.SavingRoot(s) })
        {
            if (root == null) continue;
            try
            {
                var dir = Path.Combine(root, EndorsementReport.NameOf(shiftKey), EndorsementAutoImages.FolderName, target);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png"))
                    if (EndorsementAutoImages.TryParse(f.Name, pc, out _)
                        && (best == null || string.CompareOrdinal(f.Name, best.Name) > 0)) best = f;      // nasa pangalan ang petsa at oras
            }
            catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx auto target", ex); }
        }
        if (best == null) return null;
        try
        {
            var stem = Path.GetFileNameWithoutExtension(best.Name);
            EndorsementAutoImages.TryParse(best.Name, pc, out var title);
            var time = stem.Length >= 15 && DateTime.TryParseExact(stem[..15], "yyyyMMdd_HHmmss", Inv, DateTimeStyles.None, out var parsed) ? parsed : best.LastWriteTime;
            return (title.Length > 0 ? title : "Image", time, File.ReadAllBytes(best.FullName));
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx auto target read", ex); return null; }
    }

    private const int MaxAutoImages = 24;       // kapareho ng app (EndorsementAutoImages): pinakabago lang, para hindi bumigat ang Excel

    /// <summary>Auto-captured picture ng PC na ito sa shift na ito: [Server / Saving path]\[petsa-shift]\auto_capture\[stamp]_[PC]_[title].png. Pinakabago ang kinukuha; ayos ay pataas ayon sa oras.</summary>
    private static List<(string Title, DateTime Time, byte[] Data)> AutoImages(AppSettings s, string shiftKey, string pc)
    {
        var list = new List<(string Title, DateTime Time, byte[] Data)>();
        if (string.IsNullOrWhiteSpace(pc)) return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<FileInfo>();
        foreach (var root in new[] { EndorsementReport.ServerRoot(s), EndorsementReport.SavingRoot(s) })
        {
            if (root == null) continue;
            try
            {
                var dir = Path.Combine(root, EndorsementReport.NameOf(shiftKey), EndorsementAutoImages.FolderName);
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.png"))
                    if (EndorsementAutoImages.TryParse(f.Name, pc, out _) && seen.Add(f.Name)) files.Add(f);
            }
            catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx auto images", ex); }
        }

        foreach (var f in files.OrderByDescending(f => f.Name, StringComparer.Ordinal).Take(MaxAutoImages).OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            try
            {
                var stem = Path.GetFileNameWithoutExtension(f.Name);
                EndorsementAutoImages.TryParse(f.Name, pc, out var title);
                var time = stem.Length >= 15 && DateTime.TryParseExact(stem[..15], "yyyyMMdd_HHmmss", Inv, DateTimeStyles.None, out var parsed) ? parsed : f.LastWriteTime;
                list.Add((title.Length > 0 ? title : "Image", time, File.ReadAllBytes(f.FullName)));
            }
            catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx auto image read", ex); }
        }
        return list;
    }

    /// <summary>Layout E: mga machine na may problema (parehong rule ng banner sa app, EndorsementAttention): hindi OPERATIONAL, FAIL o wala ang Master ng shift, FAIL ang Calibration.</summary>
    private static List<string> AttentionLines(IReadOnlyList<EndorsementMachine> machines, Func<DateTime?, bool> inShift)
    {
        var lines = new List<string>();
        foreach (var m in machines)
        {
            var issues = MachineIssues(m, inShift);
            if (issues.Count > 0) lines.Add(m.Pc + " / " + m.Sender + ": " + string.Join(" | ", issues));
        }
        return lines;
    }

    /// <summary>
    /// Status ng Master o Calibration kapag 2+ recipe ang nasukat sa shift (display lang): may FAIL sa kahit isa = FAIL, tapos WARNING.
    /// null = wala pang 2 recipe, kaya ang dating status ng machine ang gamit.
    /// </summary>
    internal static string? RecipeStatus(EndorsementMachine m, Func<DateTime?, bool> inShift, bool master)
    {
        var runs = CurrentRuns(m, inShift)
            .Where(r => r.Recipe.Length > 0 && (master ? RunMasterIn(m, r, inShift) : RunCalIn(m, r, inShift))).ToList();
        if (runs.Count < 2) return null;

        string Of(RecipeRun r) => (master ? r.MasterStatus : r.CalStatus).ToUpperInvariant();
        foreach (var word in new[] { "FAIL", "WARNING" })
        {
            var hit = runs.Where(r => Of(r).Contains(word)).Select(r => r.Recipe).ToList();
            if (hit.Count > 0) return word + " (" + string.Join(", ", hit) + "), " + hit.Count + " of " + runs.Count;
        }
        // FAIL sa machine status (hal. Trend limits) kahit PASS ang mga file ng recipe: hindi itinatago
        bool machineFail = m.Status != null && (master
            ? inShift(m.Status.LastMasterDate) && m.Status.LastMasterStatus.Contains("FAIL", StringComparison.OrdinalIgnoreCase)
            : inShift(m.Status.LastCalibrationDate) && !m.Status.LastCalibrationPass);
        if (machineFail) return "FAIL (latest)";
        int pass = runs.Count(r => Of(r).Contains("PASS"));
        return pass == runs.Count ? "PASS (" + pass + " recipes)" : "NOT RATED (" + (runs.Count - pass) + " of " + runs.Count + " recipes)";
    }

    /// <summary>"   |   1 earlier FAIL (recipe)" kapag may naunang FAIL sa shift na napatungan ng bagong sukat; blangko kung wala.</summary>
    internal static string EarlierNote(EndorsementMachine m, Func<DateTime?, bool> inShift, bool master)
    {
        var hit = CurrentRuns(m, inShift)
            .Where(r => (master ? RunMasterIn(m, r, inShift) : RunCalIn(m, r, inShift)) && (master ? r.MasterEarlierFails : r.CalEarlierFails) > 0).ToList();
        if (hit.Count == 0) return "";
        var names = string.Join(", ", hit.Select(r => r.Recipe).Where(n => n.Length > 0));
        return "   |   " + hit.Sum(r => master ? r.MasterEarlierFails : r.CalEarlierFails) + " earlier FAIL" + (names.Length > 0 ? " (" + names + ")" : "");
    }

    /// <summary>Recipe na may Master pero walang Calibration sa shift (kapag 2+ recipe lang).</summary>
    internal static List<string> MissingCalibration(EndorsementMachine m, Func<DateTime?, bool> inShift)
    {
        var runs = CurrentRuns(m, inShift).Where(r => r.Recipe.Length > 0).ToList();
        return runs.Count < 2 ? new List<string>()
            : runs.Where(r => RunMasterIn(m, r, inShift) && !RunCalIn(m, r, inShift)).Select(r => r.Recipe).ToList();
    }

    /// <summary>Ang nag-iisang recipe na nasukat sa shift; null = wala o 2+ (para hindi makuha ang Repeatability ng ibang recipe).</summary>
    internal static RecipeRun? SingleRecipe(EndorsementMachine m, Func<DateTime?, bool> inShift)
    {
        var runs = CurrentRuns(m, inShift);
        return runs.Count == 1 && runs[0].Recipe.Length > 0 ? runs[0] : null;
    }

    /// <summary>Mga dahilan ng ATTENTION ng isang machine (iisang rule para sa Summary at sa chip ng sheet ng machine).</summary>
    private static List<string> MachineIssues(EndorsementMachine m, Func<DateTime?, bool> inShift)
    {
        var state = m.Status == null || string.IsNullOrWhiteSpace(m.Status.State) ? "NO DATA" : m.Status.State.Trim().ToUpperInvariant();
        var issues = new List<string>();
        if (state != "OPERATIONAL") issues.Add(state);
        var master = RecipeStatus(m, inShift, true);
        var cal = RecipeStatus(m, inShift, false);
        if (master != null) { if (master.StartsWith("FAIL", StringComparison.Ordinal)) issues.Add("Master " + master); }
        else if (m.Status != null)
        {
            if (!inShift(m.Status.LastMasterDate)) issues.Add("No Master in this shift");
            else if (m.Status.LastMasterStatus.Contains("FAIL", StringComparison.OrdinalIgnoreCase)) issues.Add("Master FAIL");
        }
        if (cal != null) { if (cal.StartsWith("FAIL", StringComparison.Ordinal)) issues.Add("Calibration " + cal); }
        else if (m.Status != null && inShift(m.Status.LastCalibrationDate) && !m.Status.LastCalibrationPass) issues.Add("Calibration FAIL");
        var missing = MissingCalibration(m, inShift);
        if (missing.Count > 0) issues.Add("No Calibration (" + string.Join(", ", missing) + ")");
        return issues;
    }

    /// <summary>Row 4: ATTENTION bar (pula), tapos isang naka-merge na row kada machine (A..H). Walang ginagawa kung walang problema.</summary>
    private static void BuildAttention(IXLWorksheet ws, List<string> lines)
    {
        if (lines.Count == 0) return;
        var bar = ws.Range(4, 1, 4, SumCols);
        bar.Style.Fill.BackgroundColor = Bad;
        bar.Style.Font.FontColor = XLColor.White;
        bar.Style.Font.Bold = true;
        ws.Cell(4, 1).Value = "ATTENTION";
        ws.Cell(4, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        for (int i = 0; i < lines.Count; i++)
        {
            var rg = ws.Range(5 + i, 1, 5 + i, SumCols);
            rg.Merge();
            rg.Style.Fill.BackgroundColor = XLColor.FromHtml("#FCEBEB");
            rg.Style.Font.FontColor = Bad;
            rg.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            ws.Cell(5 + i, 1).Value = lines[i];
        }
    }

    private static void BuildSummaryHeader(IXLWorksheet ws, string shiftLabel, int headerRow)
    {
        ws.Cell(1, 1).Value = "ENDORSEMENT";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 18;
        ws.Cell(2, 1).Value = shiftLabel;
        ws.Cell(2, 1).Style.Font.FontSize = 12;
        ws.Cell(3, 1).Value = "Generated " + DateTime.Now.ToString("yyyy-MM-dd hh:mm:ss tt", Inv);
        ws.Cell(3, 1).Style.Font.FontColor = Gray;
        ws.Range(1, 1, 3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;     // pare-parehong kaliwa ang title block (dati nagbabago ayon sa haba ng text)

        var heads = new[] { "MACHINE NAME", "", "STATUS", "LAST MASTER", "LAST CALIBRATION", "LOTS ONGOING", "LOTS DONE", "RECIPES" };
        for (int i = 0; i < heads.Length; i++) ws.Cell(headerRow, i + 1).Value = heads[i];
        Header(ws.Range(headerRow, 1, headerRow, SumCols));
        ws.Range(headerRow, heads.Length, headerRow, SumCols).Merge();                  // RECIPES: umaabot sa dulo ng lapad para kapantay ng ATTENTION at ng mga bar
    }

    private static void BuildMachineSheet(AppSettings s, IXLWorksheet ws, EndorsementMachine m, string state, XLColor stateColor,
        string shiftLabel, string shiftKey, Func<DateTime?, bool> inShift, List<LotRow> lots,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images)
    {
        ws.Columns(1, Cols).Width = ColWidth;
        ws.ShowGridLines = false;

        // Option A: asul na header bar (MACHINE | shift | STATUS), chips (Master / Calibration / Lots / Attention), tapos 2 column
        var bar = ws.Range(1, 1, 1, Cols);
        bar.Style.Fill.BackgroundColor = Blue;
        bar.Style.Font.FontColor = XLColor.White;
        bar.Style.Font.Bold = true;
        bar.Style.Font.FontSize = 14;
        ws.Cell(1, 1).Value = m.Pc + " / " + m.Sender + "   |   " + shiftLabel + "   |   " + state;
        ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        ws.Cell(1, 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(1).Height = 28;
        if (m.Status != null && m.Status.Reason.Length > 0)
        {
            ws.Cell(2, 1).Value = m.Status.Reason;
            ws.Cell(2, 1).Style.Font.FontColor = Gray;
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        }

        var green = XLColor.FromHtml("#DFF1E3"); var yellow = XLColor.FromHtml("#FFF6E0"); var red = XLColor.FromHtml("#FBE9E9"); var gray = XLColor.FromHtml("#F2F2F2");
        bool masterIn = inShift(m.Status?.LastMasterDate), calIn = inShift(m.Status?.LastCalibrationDate);
        var masterText = masterIn && m.Status != null && m.Status.LastMasterStatus.Length > 0 ? m.Status.LastMasterStatus : "none in this shift";
        var masterAll = RecipeStatus(m, inShift, true);
        if (masterAll != null) { masterText = masterAll; masterIn = true; }
        var masterUp = masterText.ToUpperInvariant();
        Chip(ws, 3, 1, 3, "Master: " + masterText + EarlierNote(m, inShift, true),
            !masterIn ? yellow : masterUp.Contains("FAIL") ? red : masterUp.Contains("PASS") ? green : yellow,
            !masterIn ? Warn : masterUp.Contains("FAIL") ? Bad : masterUp.Contains("PASS") ? Ok : Warn);
        var calAll = RecipeStatus(m, inShift, false);
        var calText = calAll ?? (!calIn || m.Status == null ? "none in this shift" : m.Status.LastCalibrationPass ? "PASS" : "FAIL");
        Chip(ws, 3, 4, 7, "Calibration: " + calText + EarlierNote(m, inShift, false),
            calText.StartsWith("FAIL") ? red : calText.StartsWith("PASS") ? green : calText.StartsWith("none") ? gray : yellow,
            calText.StartsWith("FAIL") ? Bad : calText.StartsWith("PASS") ? Ok : calText.StartsWith("none") ? Gray : Warn);
        int done = lots.Count(r => r.Status == LotConfig.Done), ongoing = lots.Count(r => r.Status == LotConfig.Ongoing);
        Chip(ws, 3, RightCol, 10, "Lots: " + done + " done" + (ongoing > 0 ? " / " + ongoing + " ongoing" : ""), green, Ok);
        int issues = MachineIssues(m, inShift).Count;
        Chip(ws, 3, 11, Cols, issues > 0 ? "Attention: " + issues : "Attention: none", issues > 0 ? red : green, issues > 0 ? Bad : Ok);
        ws.Row(3).Height = 24;
        if (masterAll != null || calAll != null || EarlierNote(m, inShift, true).Length + EarlierNote(m, inShift, false).Length > 0)        // mahaba ang may pangalan ng recipe
        {
            ws.Range(3, 1, 3, 7).Style.Alignment.WrapText = true;
            ws.Row(3).Height = 36;
        }

        int row = 5;

        foreach (var run in RecipeBlocksOf(m, inShift))      // 2+ recipe: result, correl, repeatability ng bawat isa
        {
            if (run != null) row = RecipeResult(ws, row, m, run, inShift);
            row = CorrelBlocks(s, shiftKey, ws, row, m, inShift, images, true, only: run);
            if (run == null) continue;
            int left = RepeatSection(s, ws, row, "MASTER REPEATABILITY" + Suffix(run), "Master", m, inShift, 1, HalfCols, true, recipe: run.Recipe);
            int right = RepeatSection(s, ws, row, "CALIBRATION REPEATABILITY" + Suffix(run), "Calibration", m, inShift, RightCol, HalfCols, true, recipe: run.Recipe);
            row = Math.Max(left, right);
            row = RecipeTrend(ws, row, "TREND (latest run)" + Suffix(run), run.TrendMetricFiles.Where(f => inShift(f.Time)).ToList(), images);
        }

        // ---- MASTER COMPARE SLIDERS (sheet ng machine lang; wala sa Summary) ----
        row = CompareSection(ws, row, m, inShift, true);

        // ---- MASTER REPEATABILITY (kaliwa) at CALIBRATION REPEATABILITY (kanan) (S4-18; auto tuwing Lunes, S4-06a) ----
        if (RecipeBlocksOf(m, inShift)[0] == null)          // may 2+ recipe = nasa bloke na ng bawat recipe sa itaas
        {
            int repMaster = RepeatSection(s, ws, row, "MASTER REPEATABILITY", "Master", m, inShift, 1, HalfCols, true, recipe: SingleRecipe(m, inShift)?.Recipe);
            int repCal = RepeatSection(s, ws, row, "CALIBRATION REPEATABILITY", "Calibration", m, inShift, RightCol, HalfCols, true, recipe: SingleRecipe(m, inShift)?.Recipe);
            row = Math.Max(repMaster, repCal);
        }

        // ---- TREND (latest run, isang chart kada parameter, 3 x 2) ----
        // Kung walang trend na ginawa sa shift na ito, ipinapakita pa rin ang pinakabagong trend (may tala kung kailan ito huling na-update)
        var trendFiles = m.TrendMetricFiles.Where(f => inShift(f.Time)).ToList();
        bool trendInShift = trendFiles.Count > 0 || inShift(m.TrendLatestTime);
        if (!trendInShift) trendFiles = m.TrendMetricFiles.ToList();
        row = TrendSection(ws, row, "TREND (latest run)",
            trendFiles.Select(f => (f.Label, Bytes(images, f.Path))).ToList(),
            trendInShift || m.TrendLatestTime != null ? Bytes(images, m.TrendLatestImage) : null, "No Trend yet.",
            !trendInShift && m.TrendLatestTime != null ? "Latest trend, updated " + m.TrendLatestTime.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) + " (none made in this shift yet)" : "",
            true);

        // (S4-18) Wala nang MASTER TREND sa Endorsement Excel.

        // ---- LOTS sa shift (lahat, hindi pinuputol) ----
        Section(ws, row, "LOTS MEASURED IN THIS SHIFT", Cols, true);
        row++;
        if (lots.Count == 0)
        {
            ws.Cell(row, 1).Value = m.Lots == null ? "No data" : "No lots in this shift.";
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            return;
        }
        LotTable(ws, row, lots.Select(r => (m, r)).ToList(), true);
    }

    /// <summary>Option A: maliit na kahon (merged) na may kulay, para sa Master / Calibration / Lots / Attention ng machine.</summary>
    private static void Chip(IXLWorksheet ws, int row, int c1, int c2, string text, XLColor fill, XLColor ink)
    {
        var rg = ws.Range(row, c1, row, c2);
        rg.Merge();
        rg.Style.Fill.BackgroundColor = fill;
        rg.Style.Font.FontColor = ink;
        rg.Style.Font.Bold = true;
        rg.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        rg.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        rg.Style.Border.OutsideBorder = XLBorderStyleValues.Thick;
        rg.Style.Border.OutsideBorderColor = XLColor.White;
        ws.Cell(row, c1).Value = text;
    }

    // ---------- mga bahagi ----------

    // ---------- Sheet5 #189-192: Master / Calibration kada recipe ----------

    private static string RecipeLabel(string recipe) => recipe.Length == 0 ? "(no recipe)" : recipe;

    internal static bool RunMasterIn(EndorsementMachine m, RecipeRun r, Func<DateTime?, bool> inShift) =>
        r.MasterImage != null && (inShift(r.MasterTime) || (r.Recipe.Length == 0 && inShift(m.Status?.LastMasterDate)));

    internal static bool RunCalIn(EndorsementMachine m, RecipeRun r, Func<DateTime?, bool> inShift) =>
        r.CalImage != null && (inShift(r.CalTime) || (r.Recipe.Length == 0 && inShift(m.Status?.LastCalibrationDate)));

    /// <summary>Mga recipe ng machine na may Master o Calibration sa shift na ito. Walang laman = walang recipe file (dating daloy ang gamit).</summary>
    internal static List<RecipeRun> RunsInShift(EndorsementMachine m, Func<DateTime?, bool> inShift) =>
        m.Runs.Where(r => RunMasterIn(m, r, inShift) || RunCalIn(m, r, inShift)).ToList();

    /// <summary>B89 (Excel lang): may run na may recipe = LAHAT ng recipe na nasukat sa shift (ayon sa oras, luma muna); wala = dating daloy.</summary>
    private static List<RecipeRun> CurrentRuns(EndorsementMachine m, Func<DateTime?, bool> inShift)
    {
        var runs = RunsInShift(m, inShift);
        DateTime Latest(RecipeRun r) => new[] { inShift(r.MasterTime) ? r.MasterTime : null, inShift(r.CalTime) ? r.CalTime : null }.Max() ?? DateTime.MinValue;
        var current = runs.Where(r => r.Recipe.Length > 0).OrderBy(Latest).ToList();
        return current.Count > 0 ? current : runs;
    }

    private static string RecipesText(EndorsementMachine m, Func<DateTime?, bool> inShift) =>
        string.Join("; ", CurrentRuns(m, inShift).Where(r => r.Recipe.Length > 0).Select(r => r.Recipe));

    private static byte[]? PngBytes(IReadOnlyDictionary<string, (byte[]? Data, string Error)> images, string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (images.TryGetValue(path, out var known) && known.Data != null) return known.Data;
        return ImageLoader.ReadBytes(path).Data;
    }

    /// <summary>Mga recipe na may sariling bloke. Isa lang o wala = isang null (dating daloy, walang pagbabago sa itsura).</summary>
    private static List<RecipeRun?> RecipeBlocksOf(EndorsementMachine m, Func<DateTime?, bool> inShift)
    {
        var runs = CurrentRuns(m, inShift);
        return runs.Count > 1 ? runs.Cast<RecipeRun?>().ToList() : new List<RecipeRun?> { null };
    }

    private static string Suffix(RecipeRun? run) => run == null ? "" : "  -  RECIPE: " + RecipeLabel(run.Recipe);

    /// <summary>Banner ng recipe at ang RESULT ng Master / Calibration nito.</summary>
    private static int RecipeResult(IXLWorksheet ws, int row, EndorsementMachine m, RecipeRun run, Func<DateTime?, bool> inShift)
    {
        row = RecipeBanner(ws, row, run.Recipe) - 1;
        ws.Cell(row, 1).Value = "MASTER RESULT";
        ws.Cell(row, 2).Value = RunMasterIn(m, run, inShift) ? StatusTime(run.MasterStatus, run.MasterTime) : "No Master in this shift";
        ws.Cell(row + 1, 1).Value = "CALIBRATION RESULT";
        ws.Cell(row + 1, 2).Value = RunCalIn(m, run, inShift) ? StatusTime(run.CalStatus, run.CalTime) : "No Calibration in this shift";
        ws.Range(row, 1, row + 1, 1).Style.Font.Bold = true;
        return row + 3;
    }

    private static int RecipeTrend(IXLWorksheet ws, int row, string title, List<TrendMetricFile> files,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images) =>
        TrendSection(ws, row, title, files.Select(f => (f.Label, PngBytes(images, f.Path))).ToList(), null, "No Trend of this recipe yet.", "", true);

    private static int RecipeBanner(IXLWorksheet ws, int row, string recipe)
    {
        var bar = ws.Range(row, 1, row, Cols);
        bar.Style.Fill.BackgroundColor = HeaderFill;
        bar.Style.Font.Bold = true;
        bar.Style.Font.FontSize = 12;
        ws.Cell(row, 1).Value = "RECIPE: " + RecipeLabel(recipe);
        ws.Row(row).Height = 22;
        return row + 2;
    }

    private static string StatusTime(string status, DateTime? time) => (status.Length > 0 ? status + "   " : "") + Time(time);

    /// <summary>
    /// Table sa Summary: isang row kada (machine, recipe) na may LAST MASTER at LAST CALIBRATION ng recipe na iyon at bilang ng lot.
    /// Lalabas lang kapag may machine na 2 o higit pang recipe sa shift; kapag isa lang, walang dagdag (kapareho ng dati).
    /// Ang mga chart ay nasa mga bloke sa ibaba (MASTER &amp; CALIBRATION CORREL).
    /// </summary>
    private static int RecipeSummary(IXLWorksheet ws, int row, List<(EndorsementMachine M, string State, XLColor Color)> details,
        Func<DateTime?, bool> inShift, Dictionary<EndorsementMachine, List<LotRow>> lotsByMachine)
    {
        var items = new List<(EndorsementMachine M, RecipeRun Run)>();
        bool multi = false;
        foreach (var d in details)
        {
            var runs = CurrentRuns(d.M, inShift);
            if (runs.Count > 1) multi = true;
            foreach (var r in runs) items.Add((d.M, r));
        }
        if (!multi) return row;

        Section(ws, row, "MASTER & CALIBRATION BY RECIPE");
        row += 2;
        var heads = new[] { "MACHINE / RECIPE", "", "LOTS", "LAST MASTER", "LAST CALIBRATION" };
        for (int i = 0; i < heads.Length; i++) ws.Cell(row, i + 1).Value = heads[i];
        Header(ws.Range(row, 1, row, heads.Length));
        int head = row;
        row++;
        foreach (var (m, run) in items)
        {
            ws.Cell(row, 1).Value = m.Pc + " / " + m.Sender + "\n" + RecipeLabel(run.Recipe);
            ws.Cell(row, 1).Style.Alignment.WrapText = true;
            ws.Cell(row, 3).Value = lotsByMachine.TryGetValue(m, out var lots) ? lots.Count(l => ExportService.RecipeKey(l.Recipe) == run.Recipe) : 0;
            ws.Cell(row, 4).Value = RunMasterIn(m, run, inShift) ? StatusTime(run.MasterStatus, run.MasterTime) : "No Master in this shift";
            ws.Cell(row, 5).Value = RunCalIn(m, run, inShift) ? StatusTime(run.CalStatus, run.CalTime) : "No Calibration in this shift";
            row++;
        }
        XlStyle.Table(ws, head, row - 1, 1, heads.Length, "RecipeSummary");
        return row + 1;
    }

    /// <summary>
    /// MASTER CORREL at CALIBRATION CORREL (table + chart). Ginagamit ng sheet ng machine at ng Summary.
    /// Kung may recipe file sa server: isang bloke kada recipe (may banner kapag 2 o higit); kung wala, ang dating daloy.
    /// </summary>
    private static int CorrelBlocks(AppSettings s, string shiftKey, IXLWorksheet ws, int row, EndorsementMachine m, Func<DateTime?, bool> inShift,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images, bool side = false, bool below = false, RecipeRun? only = null)
    {
        var all = CurrentRuns(m, inShift);
        var runs = only == null ? all : new List<RecipeRun> { only };
        if (runs.Count == 0) return CorrelBlocksSingle(s, shiftKey, ws, row, m, inShift, images, side, below);

        bool multi = only == null && runs.Count > 1;
        foreach (var run in runs)
        {
            var auto = run == all[all.Count - 1];      // isang beses lang ang auto captured: sa pinakabagong recipe
            if (multi) row = RecipeBanner(ws, row, run.Recipe);
            else if (only == null && run.Recipe.Length > 0)
            {
                ws.Cell(row, 1).Value = "Recipe: " + run.Recipe;
                ws.Cell(row, 1).Style.Font.FontColor = Gray;
                row += 2;
            }
            bool masterIn = RunMasterIn(m, run, inShift);
            bool calIn = RunCalIn(m, run, inShift);
            if (side)       // Option A: Master sa kaliwa, Calibration sa kanan, parehong row
            {
                int left = CorrelSection(ws, row, "MASTER CORREL", masterIn, run.MasterRecord, run.MasterRows, null,
                    "No Master in this shift.", images, masterIn ? PngBytes(images, run.MasterImage) : null, 1, HalfCols, true, shot: auto ? LatestAuto(s, shiftKey, m.Pc, "correl") : null);
                int right = CorrelSection(ws, row, "CALIBRATION CORREL", calIn, run.CalRecord, run.CalRows, null,
                    "No Calibration in this shift.", images, calIn ? PngBytes(images, run.CalImage) : null, RightCol, HalfCols, true, shot: auto ? LatestAuto(s, shiftKey, m.Pc, "calibration") : null);
                row = Math.Max(left, right);
                continue;
            }
            row = CorrelSection(ws, row, "MASTER CORREL", masterIn, run.MasterRecord, run.MasterRows, null,
                "No Master in this shift.", images, masterIn ? PngBytes(images, run.MasterImage) : null, below: below, shot: auto ? LatestAuto(s, shiftKey, m.Pc, "correl") : null);
            row = CorrelSection(ws, row, "CALIBRATION CORREL", calIn, run.CalRecord, run.CalRows, null,
                "No Calibration in this shift.", images, calIn ? PngBytes(images, run.CalImage) : null, below: below, shot: auto ? LatestAuto(s, shiftKey, m.Pc, "calibration") : null);
        }
        return row;
    }

    /// <summary>Ang dating daloy (isang Master at isang Calibration kada machine), kapag walang recipe file.</summary>
    private static int CorrelBlocksSingle(AppSettings s, string shiftKey, IXLWorksheet ws, int row, EndorsementMachine m, Func<DateTime?, bool> inShift,
        IReadOnlyDictionary<string, (byte[]? Data, string Error)> images, bool side = false, bool below = false)
    {
        // ---- MASTER CORREL + chart ----
        bool masterIn = inShift(m.MasterImageTime) || inShift(m.Status?.LastMasterDate);
        int row0 = row;
        int masterEnd = CorrelSection(ws, row, "MASTER CORREL", masterIn, m.MasterRecord ?? "", m.MasterRows,
            masterIn ? m.MasterImage : null, "No Master in this shift.", images, null, 1, side ? HalfCols : Cols, side, below, LatestAuto(s, shiftKey, m.Pc, "correl"));
        row = side ? row0 : masterEnd;

        // ---- CALIBRATION CORREL + chart (huling Calibration sa server) ----
        string? calPng = null; DateTime? calTime = null; string calRecord = ""; var calRows = new List<MasterReadingRow>();
        try
        {
            var root = EndorsementLoader.Root(s);
            var dir = root == null ? null : Path.Combine(root, m.Pc, m.Sender, ExportService.CorrelFolder, "Calibration");
            if (dir != null && Directory.Exists(dir))
            {
                var newest = new DirectoryInfo(dir).EnumerateFiles("*.png")
                    .Where(f => !f.Name.EndsWith("-compare.png", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest != null)
                {
                    calPng = newest.FullName;
                    calTime = newest.LastWriteTime;
                    var xlsx = Path.ChangeExtension(newest.FullName, ".xlsx");
                    if (File.Exists(xlsx)) ReadCorrel(xlsx, out calRecord, calRows);
                }
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx calibration", ex); }

        bool calIn = calPng != null && (inShift(calTime) || inShift(m.Status?.LastCalibrationDate));
        byte[]? calBytes = null;
        if (calIn && calPng != null)
        {
            if (images.TryGetValue(calPng, out var known) && known.Data != null) calBytes = known.Data;
            else { var read = ImageLoader.ReadBytes(calPng); calBytes = read.Data; }
        }
        int calEnd = CorrelSection(ws, row, "CALIBRATION CORREL", calIn, calRecord, calRows, null, "No Calibration in this shift.", images, calBytes,
            side ? RightCol : 1, side ? HalfCols : Cols, side, below, LatestAuto(s, shiftKey, m.Pc, "calibration"));
        return side ? Math.Max(masterEnd, calEnd) : calEnd;
    }

    /// <summary>Isang png ng trend (master_trend.png o trend_latest.png) ng machine. Walang file = "No Trend yet."</summary>
    private static int TrendPng(IXLWorksheet ws, int row, string? path, DateTime? time, byte[]? png, Func<DateTime?, bool> inShift)
    {
        if (png == null)
        {
            ws.Cell(row, 1).Value = path == null ? "No Trend yet." : "The picture cannot be loaded: " + path;
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            return row + 2;
        }
        if (time != null)
        {
            ws.Cell(row, 1).Value = "Updated " + Time(time) + (inShift(time) ? "" : "   (none made in this shift yet)");
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            row++;
        }
        return row + Picture(ws, png, row, 1, PicWidth) + 1;
    }

    private static int CorrelSection(IXLWorksheet ws, int row, string title, bool has, string record, List<MasterReadingRow> rows,
        string? pngPath, string emptyText, IReadOnlyDictionary<string, (byte[]? Data, string Error)> images, byte[]? pngBytes = null,
        int c0 = 1, int span = Cols, bool top = false, bool below = false, (string Title, DateTime Time, byte[] Data)? shot = null)
    {
        // B90: below (Summary) = table | chart | captured image, magkakatabi. top (sheet ng machine) = kalahating lapad: table, chart sa ilalim, captured image sa ilalim.
        Section(ws, row, title, span, top, c0);
        row++;
        if (!has)
        {
            ws.Cell(row, c0).Value = emptyText;
            ws.Cell(row, c0).Style.Font.FontColor = Gray;
            row++;
            if (shot != null) row += Picture(ws, shot.Value.Data, row, c0, top ? HalfPicWidth : CorrelPicWidth);
            return row + 1;
        }
        if (record.Length > 0)
        {
            ws.Cell(row, c0).Value = "Record: " + record;
            ws.Cell(row, c0).Style.Font.FontColor = Gray;
            row++;
        }

        var bytes = pngBytes ?? Bytes(images, pngPath);
        int start = row;
        var heads = new[] { "Barcode", "Actual", "Master", "Diff", "Level" };
        for (int i = 0; i < heads.Length; i++) ws.Cell(row, c0 + i).Value = heads[i];
        Header(ws.Range(row, c0, row, c0 + heads.Length - 1));
        row++;
        foreach (var r in rows)
        {
            ws.Cell(row, c0).Value = r.Barcode;
            SetNum(ws.Cell(row, c0 + 1), r.Actual);
            SetNum(ws.Cell(row, c0 + 2), r.Master);
            SetNum(ws.Cell(row, c0 + 3), r.Diff);
            // S4-21: LEVEL = HUGIS | KULAY | TEXT (Green = bilog, Yellow = tatsulok, Red = parisukat; iba = diamond)
            ws.Cell(row, c0 + 4).Value = LevelCell(r.Level, out var levelColor);
            ws.Cell(row, c0 + 4).Style.Font.FontColor = levelColor;
            ws.Cell(row, c0 + 4).Style.Font.Bold = true;
            row++;
        }
        XlStyle.Table(ws, start, row - 1, c0, c0 + heads.Length - 1, "Correl");        // Table Style Dark 10
        if (rows.Count == 0) { ws.Cell(row, c0).Value = "No readings could be read from the file."; ws.Cell(row, c0).Style.Font.FontColor = Gray; row++; }
        else row = Legend(ws, row, c0);
        if (top)
        {
            row++;
            if (bytes != null) row += Picture(ws, bytes, row, c0, HalfPicWidth);
            else
            {
                ws.Cell(row, c0).Value = "Chart not available.";
                ws.Cell(row, c0).Style.Font.FontColor = Gray;
                row++;
            }
            if (shot != null) row += Picture(ws, shot.Value.Data, row + 1, c0, HalfPicWidth) + 1;
            return row + 2;
        }

        // chart sa kanan ng table
        int picRows = 0;
        if (bytes != null) picRows = Picture(ws, bytes, start, 7, CorrelPicWidth);
        else
        {
            ws.Cell(start, 7).Value = "Chart not available.";
            ws.Cell(start, 7).Style.Font.FontColor = Gray;
        }
        // captured image sa kanan ng chart
        int shotRows = 0;
        if (shot != null) shotRows = Picture(ws, shot.Value.Data, start, 7 + (int)Math.Ceiling(CorrelPicWidth / (ColWidth * 7)) + 1, CorrelPicWidth);
        return Math.Max(row, start + Math.Max(picRows, shotRows)) + 2;
    }

    /// <summary>
    /// MASTER COMPARE SLIDERS (previous vs today) ng sheet ng machine. Galing sa sheet na "Compare sliders" ng .xlsx ng
    /// huling Master at sa [pangalan]-compare.png na katabi nito. Hindi ito inilalagay sa Summary.
    /// </summary>
    private static int CompareSection(IXLWorksheet ws, int row, EndorsementMachine m, Func<DateTime?, bool> inShift, bool light = false)
    {
        var runs = CurrentRuns(m, inShift);
        if (runs.Count == 0)
        {
            // parehong batayan ng MASTER CORREL: Master lang ng shift na ito
            bool masterIn = inShift(m.MasterImageTime) || inShift(m.Status?.LastMasterDate);
            return CompareFor(ws, row, "MASTER COMPARE SLIDERS (vs previous)", masterIn, m.MasterFile, light);
        }
        foreach (var run in runs)        // Sheet5: Compare ng Master ng bawat recipe
        {
            var title = "MASTER COMPARE SLIDERS (vs previous)" + (runs.Count > 1 ? "  -  RECIPE: " + RecipeLabel(run.Recipe) : "");
            row = CompareFor(ws, row, title, RunMasterIn(m, run, inShift), run.MasterFile, light);
        }
        return row;
    }

    private static int CompareFor(IXLWorksheet ws, int row, string title, bool masterIn, string? masterFile, bool light = false)
    {
        Section(ws, row, title, Cols, light);
        row++;

        var info = new List<(string Label, string Value)>();
        var rows = new List<CompareReadingRow>();
        if (masterIn && masterFile != null) ReadCompare(masterFile, info, rows);

        if (rows.Count == 0)
        {
            ws.Cell(row, 1).Value = !masterIn ? "No Master in this shift." : "No Compare sliders in the Master export of this shift.";
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            return row + 2;
        }

        foreach (var (label, value) in info)
        {
            ws.Cell(row, 1).Value = label;
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).Value = value;
            ws.Range(row, 2, row, 4).Merge();
            row++;
        }

        int start = row;
        var heads = new[] { "Barcode", "Prev Actual", "Prev Master", "Prev Diff", "Today Actual", "Today Master", "Today Diff", "Change", "Trend" };
        for (int i = 0; i < heads.Length; i++) ws.Cell(row, i + 1).Value = heads[i];
        Header(ws.Range(row, 1, row, heads.Length));
        row++;
        foreach (var r in rows)
        {
            ws.Cell(row, 1).Value = r.Barcode;
            for (int i = 0; i < r.Values.Length; i++) SetNum(ws.Cell(row, i + 2), r.Values[i]);
            var trend = ws.Cell(row, heads.Length);
            trend.Value = TrendCell(r.Trend, out var trendColor);
            trend.Style.Font.FontColor = trendColor;
            trend.Style.Font.Bold = true;
            row++;
        }
        XlStyle.Table(ws, start, row - 1, 1, heads.Length, "Compare");

        if (rows.Any(r => r.Barcode.EndsWith("*", StringComparison.Ordinal)))
        {
            ws.Cell(row, 1).Value = "* The Master changed from the previous record, so the Diff is against its own Master.";
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            row++;
        }

        // chart sa ILALIM ng table (9 columns ang table, kaya walang lugar sa kanan)
        row++;
        var png = Path.Combine(Path.GetDirectoryName(masterFile!) ?? "", Path.GetFileNameWithoutExtension(masterFile!) + "-compare.png");
        var bytes = File.Exists(png) ? ImageLoader.ReadBytes(png).Data : null;
        if (bytes != null) return row + Picture(ws, bytes, row, 1, PicWidth) + 1;

        ws.Cell(row, 1).Value = "Chart not available.";
        ws.Cell(row, 1).Style.Font.FontColor = Gray;
        return row + 2;
    }

    private sealed record CompareReadingRow(string Barcode, double?[] Values, string Trend);

    /// <summary>Basahin ang sheet na "Compare sliders" (gawa ng ExportService). Walang sheet o hindi mabasa = walang laman.</summary>
    private static void ReadCompare(string path, List<(string Label, string Value)> info, List<CompareReadingRow> target)
    {
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Compare sliders", out var ws)) return;

            var wanted = new[] { "Previous record", "Today record", "R Square", "Status", "Worse / Better / Same" };
            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int header = 0;
            for (int r = 1; r <= last; r++)
            {
                var a = ws.Cell(r, 1).GetString().Trim();
                if (a == "Barcode" && ws.Cell(r, 2).GetString().Trim() == "Prev Actual") { header = r; break; }
                if (wanted.Contains(a)) info.Add((a, ws.Cell(r, 2).GetString().Trim()));
            }
            if (header == 0) return;
            for (int r = header + 1; r <= last; r++)
            {
                var barcode = ws.Cell(r, 1).GetString().Trim();
                if (barcode.Length == 0) break;
                var values = Enumerable.Range(2, 7).Select(c => Number(ws.Cell(r, c))).ToArray();   // Prev Actual .. Change
                target.Add(new CompareReadingRow(barcode, values, ws.Cell(r, 9).GetString().Trim()));
            }
        }
        catch (Exception ex)
        {
            target.Clear();
            ErrorTrap.Log("Endorsement xlsx compare " + path, ex);
        }
    }

    /// <summary>Trend na may hugis at kulay: Worse = pula pataas, Better = berde pababa, iba = abo.</summary>
    private static string TrendCell(string trend, out XLColor color)
    {
        if (trend.Length == 0) { color = Gray; return ""; }
        if (trend == nameof(SliderTrend.Worse)) { color = Bad; return "\u25B2  " + trend; }
        if (trend == nameof(SliderTrend.Better)) { color = Ok; return "\u25BC  " + trend; }
        color = Gray;
        return "\u25CF  " + trend;
    }

    private static int TrendSection(IXLWorksheet ws, int row, string title, List<(string Label, byte[]? Data)> metrics,
        byte[]? combined, string emptyText, string note = "", bool grid = false)
    {
        Section(ws, row, title, Cols, grid);
        row++;
        if (note.Length > 0)
        {
            ws.Cell(row, 1).Value = note;
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            row++;
        }

        var pics = metrics.Where(x => x.Data != null).ToList();
        if (pics.Count == 0 && combined != null) pics.Add(("", combined));
        if (pics.Count == 0)
        {
            ws.Cell(row, 1).Value = emptyText;
            ws.Cell(row, 1).Style.Font.FontColor = Gray;
            return row + 2;
        }

        // Option A (grid): 3 chart kada row (3 x 2 kapag 6 ang parameter); ang dating anyo ay 1 kada row
        int perRow = grid ? 3 : PicsPerRow, span = grid ? TrendSlot : PicSpan;
        int picWidth = grid && !(pics.Count == 1 && pics[0].Label.Length == 0) ? TrendPicWidth : PicWidth;
        int i = 0;
        while (i < pics.Count)
        {
            int tallest = 0;
            for (int c = 0; c < perRow && i < pics.Count; c++, i++)
            {
                int col = 1 + c * span;
                if (pics[i].Label.Length > 0)
                {
                    ws.Cell(row, col).Value = pics[i].Label;
                    ws.Cell(row, col).Style.Font.Bold = true;
                }
                tallest = Math.Max(tallest, Picture(ws, pics[i].Data!, row + 1, col, picWidth));
            }
            row += 1 + tallest;
        }
        return row + 1;
    }

    /// <summary>SUMMARY-L2: ang chart sa ilalim ng table. Walang chart = "Chart not available." Ibinabalik ang susunod na row.</summary>
    private static int BelowChart(IXLWorksheet ws, int row, int c0, byte[]? png)
    {
        row++;
        if (png == null)
        {
            ws.Cell(row, c0).Value = "Chart not available.";
            ws.Cell(row, c0).Style.Font.FontColor = Gray;
            return row + 2;
        }
        return row + Picture(ws, png, row, c0, BelowPicWidth) + 1;
    }

    /// <summary>SUMMARY-L2: mga picture na idinagdag mula sa chart dialog (Add to Endorsement Excel) para sa section na ito. Walang laman = walang bar.</summary>
    private static int CapturedBlock(IXLWorksheet ws, int row, AppSettings s, string shiftKey, string key, string title)
    {
        if (EndorsementCapture.Read(s, shiftKey, key).Count == 0) return row;
        Section(ws, row, title, SumCols, true);
        return Captured(ws, row + 2, s, shiftKey, key);
    }

    /// <summary>SUMMARY-L2: dark bar ng isang machine (pangalan at status); ang laman ng machine ay nasa ilalim nito.</summary>
    private static void MachineBar(IXLWorksheet ws, int row, EndorsementMachine m, string state)
    {
        var bar = ws.Range(row, 1, row, SumCols);
        bar.Style.Fill.BackgroundColor = Ink;
        bar.Style.Font.FontColor = XLColor.White;
        bar.Style.Font.Bold = true;
        bar.Style.Font.FontSize = 14;
        ws.Cell(row, 1).Value = m.Pc + " / " + m.Sender + "   |   " + state;
        ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        ws.Row(row).Height = 24;
    }

    private static int Picture(IXLWorksheet ws, byte[] data, int row, int col, int targetWidth)
    {
        var pic = ws.AddPicture(new MemoryStream(data)).MoveTo(ws.Cell(row, col));
        if (pic.Width > targetWidth) pic.Scale((double)targetWidth / pic.Width);
        return (int)Math.Ceiling(pic.Height / 20.0) + 1;        // ~20 px ang default na taas ng row
    }

    // ---------- LEVEL design, legend (S4-21) ----------

    private const string ShapeGreen = "\u25CF";     // bilog
    private const string ShapeYellow = "\u25B2";    // tatsulok
    private const string ShapeRed = "\u25A0";       // parisukat
    private const string ShapeOther = "\u25C6";     // diamond

    /// <summary>Level text na may hugis at kulay (kapareho ng Dashboard, S3-I). Blangko = walang hugis.</summary>
    private static string LevelCell(string? level, out XLColor color)
    {
        var t = (level ?? "").Trim();
        var lv = t.ToLowerInvariant();
        if (lv.Length == 0) { color = Gray; return ""; }
        if (lv.Contains("green") || lv.Contains("pass") || lv.Contains("good") || lv == "ok") { color = Ok; return ShapeGreen + "  " + t; }
        if (lv.Contains("yellow") || lv.Contains("warn")) { color = Warn; return ShapeYellow + "  " + t; }
        if (lv.Contains("red") || lv.Contains("fail") || lv.Contains("bad") || lv.Contains("out")) { color = Bad; return ShapeRed + "  " + t; }
        color = Gray;
        return ShapeOther + "  " + t;
    }

    /// <summary>Legend ng color coding sa ilalim ng correl table. Sample na salita lang (hindi pa pinal ayon kay Ceron).</summary>
    private static int Legend(IXLWorksheet ws, int row, int c0 = 1)
    {
        ws.Cell(row, c0).Value = "LEGEND";
        ws.Cell(row, c0).Style.Font.Bold = true;
        ws.Cell(row, c0).Style.Font.FontColor = Gray;
        row++;
        var items = new[]
        {
            (ShapeGreen + "  Green = Good", Ok), (ShapeYellow + "  Yellow = Warning", Warn),
            (ShapeRed + "  Red = Out of limit", Bad), (ShapeOther + "  Other = Not rated", Gray),
        };
        foreach (var (text, color) in items)
        {
            ws.Cell(row, c0).Value = text;
            ws.Cell(row, c0).Style.Font.FontColor = color;
            row++;
        }
        return row;
    }

    // ---------- MASTER / CALIBRATION REPEATABILITY (S4-18) ----------

    /// <summary>
    /// Pinakabagong Repeatability ng machine (kind = Master o Calibration) mula sa [Server]\sender\[PC]\[Sender]\Repeatability\[kind]:
    /// summary lines ng .xlsx + ang chart (.png na katabi). Walang file = "No ... yet". Binabasa lang.
    /// </summary>
    private static int RepeatSection(AppSettings s, IXLWorksheet ws, int row, string title, string kind, EndorsementMachine m,
        Func<DateTime?, bool> inShift, int c0 = 1, int span = Cols, bool top = false, bool below = false, string? recipe = null)
    {
        // below = SUMMARY-L2: stats at table muna, chart sa ILALIM. top = Option A: kalahating lapad (c0..c0+span-1), chart sa taas, tapos stats at table. Kung hindi, ang dating anyo.
        Section(ws, row, title, span, top, c0);
        row++;

        string? xlsx = null; DateTime time = default; byte[]? png = null;
        try
        {
            var root = EndorsementLoader.Root(s);
            var dir = root == null ? null : Path.Combine(root, m.Pc, m.Sender, ExportService.RepeatFolder, kind);
            if (dir != null && Directory.Exists(dir))
            {
                var newest = new DirectoryInfo(dir).EnumerateFiles("*.xlsx")
                    .Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal))
                    .Where(f => recipe == null || string.Equals(ExportService.RecipeOfFile(f.Name), recipe, StringComparison.Ordinal))
                    .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest != null)
                {
                    xlsx = newest.FullName;
                    time = newest.LastWriteTime;
                    var pngPath = Path.ChangeExtension(newest.FullName, ".png");
                    if (File.Exists(pngPath)) png = ImageLoader.ReadBytes(pngPath).Data;
                }
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx repeatability " + kind, ex); }

        if (xlsx == null)
        {
            ws.Cell(row, c0).Value = "No " + kind + " Repeatability yet.";
            ws.Cell(row, c0).Style.Font.FontColor = Gray;
            return row + 2;
        }

        ws.Cell(row, c0).Value = Path.GetFileName(xlsx) + "   |   updated " + Time(time) + (inShift(time) ? "" : "   (none made in this shift yet)");
        ws.Cell(row, c0).Style.Font.FontColor = Gray;
        row++;

        if (top)
        {
            if (png != null) row += Picture(ws, png, row, c0, HalfPicWidth);
            else { ws.Cell(row, c0).Value = "Chart not available."; ws.Cell(row, c0).Style.Font.FontColor = Gray; row++; }
        }

        int start = row;
        foreach (var (label, value) in ReadRepeatLines(xlsx))
        {
            ws.Cell(row, c0).Value = label;
            ws.Cell(row, c0).Style.Font.Bold = true;
            ws.Cell(row, c0 + 1).Value = value;
            ws.Cell(row, c0 + 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            if (label.Equals("Status", StringComparison.OrdinalIgnoreCase))
            {
                var v = value.ToLowerInvariant();
                ws.Cell(row, c0 + 1).Style.Font.Bold = true;
                if (v.Contains("fail")) ws.Cell(row, c0 + 1).Style.Font.FontColor = Bad;
                else if (v.Contains("pass")) ws.Cell(row, c0 + 1).Style.Font.FontColor = Ok;
            }
            row++;
        }
        if (row == start) { ws.Cell(row, c0).Value = "The summary could not be read from the file."; ws.Cell(row, c0).Style.Font.FontColor = Gray; row++; }

        // DATA ng Repeatability: kada slider (Barcode, Master, huling record, Actual Avg, Avg Diff, Max Diff)
        var (tableHeads, tableRows) = ReadRepeatTable(xlsx);
        if (tableRows.Count > 0)
        {
            row++;
            int tableStart = row;
            for (int i = 0; i < tableHeads.Length; i++) ws.Cell(row, c0 + i).Value = tableHeads[i];
            Header(ws.Range(row, c0, row, c0 + tableHeads.Length - 1));
            row++;
            foreach (var t in tableRows)
            {
                ws.Cell(row, c0).Value = t.Barcode;
                for (int i = 0; i < t.Values.Length; i++) SetNum(ws.Cell(row, c0 + i + 1), t.Values[i]);
                row++;
            }
            XlStyle.Table(ws, tableStart, row - 1, c0, c0 + tableHeads.Length - 1, "Repeat");
        }
        if (below) return BelowChart(ws, row, c0, png);
        if (top) return row + 2;

        int picRows = 0;
        if (png != null) picRows = Picture(ws, png, start, 7, CorrelPicWidth);
        else { ws.Cell(start, 7).Value = "Chart not available."; ws.Cell(start, 7).Style.Font.FontColor = Gray; }
        return Math.Max(row, start + picRows) + 2;
    }

    /// <summary>Mga linya sa taas ng sheet na "Repeatability" (label sa column A, value sa B; hanggang sa unang blangkong row).</summary>
    internal static List<(string Label, string Value)> ReadRepeatLines(string path)
    {
        var list = new List<(string, string)>();
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Repeatability", out var ws)) return list;
            for (int r = 2; r <= 40; r++)
            {
                var label = ws.Cell(r, 1).GetString().Trim();
                if (label.Length == 0) break;
                list.Add((label, ws.Cell(r, 2).GetString().Trim()));
            }
        }
        catch (Exception ex) { ErrorTrap.Log("Endorsement xlsx read repeatability " + path, ex); list.Clear(); }
        return list;
    }

    public sealed record RepeatTableRow(string Barcode, double?[] Values);

    /// <summary>
    /// Table ng sheet na "Repeatability" (Barcode | Master | [record columns] | Actual Avg | Avg Diff | Max Diff).
    /// Kinukuha ang Barcode, Master, ang HULING record column, at ang tatlong stats. Blangko kung iba ang anyo ng file.
    /// </summary>
    internal static (string[] Heads, List<RepeatTableRow> Rows) ReadRepeatTable(string path)
    {
        var rows = new List<RepeatTableRow>();
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Repeatability", out var ws)) return (Array.Empty<string>(), rows);

            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int header = 0;
            for (int r = 1; r <= last; r++)
                if (ws.Cell(r, 1).GetString().Trim() == "Barcode" && ws.Cell(r, 2).GetString().Trim() == "Master") { header = r; break; }
            if (header == 0) return (Array.Empty<string>(), rows);

            int lastCol = ws.Row(header).LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (lastCol < 5) return (Array.Empty<string>(), rows);
            int actualCol = lastCol - 2, avgCol = lastCol - 1, maxCol = lastCol;     // Actual Avg, Avg Diff, Max Diff
            int latestCol = actualCol - 1;                                            // huling record (kung may record column)
            bool hasLatest = latestCol >= 3;

            var heads = new List<string> { "Barcode", "Master" };
            if (hasLatest) heads.Add(ws.Cell(header, latestCol).GetString().Trim());
            heads.AddRange(new[] { "Actual Avg", "Avg Diff", "Max Diff" });

            for (int r = header + 1; r <= last; r++)
            {
                var barcode = ws.Cell(r, 1).GetString().Trim();
                if (barcode.Length == 0) break;
                var vals = new List<double?> { Number(ws.Cell(r, 2)) };
                if (hasLatest) vals.Add(Number(ws.Cell(r, latestCol)));
                vals.Add(Number(ws.Cell(r, actualCol)));
                vals.Add(Number(ws.Cell(r, avgCol)));
                vals.Add(Number(ws.Cell(r, maxCol)));
                rows.Add(new RepeatTableRow(barcode, vals.ToArray()));
            }
            return (heads.ToArray(), rows);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Endorsement xlsx read repeatability table " + path, ex);
            return (Array.Empty<string>(), new List<RepeatTableRow>());
        }
    }

    // ---------- LOT MONITORING table (S4-17) ----------

    private static readonly string[] LotHeads =
        { "DATE", "WAFER", "BAR CODE", "ROWBAR", "BLOCK", "BAR TYPE", "START", "END", "MACHINE", "OPERATOR", "STATUS", "TAG", "REMARKS" };

    private static string MachineName(EndorsementMachine m, LotRow r) => r.Machine.Length > 0 ? r.Machine : m.Pc + " / " + m.Sender;

    /// <summary>
    /// Lot monitoring table: DATE (merge) | WAFER (merge) | BAR CODE | ROWBAR | BLOCK | BAR TYPE | START | END | MACHINE (merge) |
    /// OPERATOR (merge) | STATUS | TAG | REMARKS. Naka-bold ang header, naka-center ang text, auto fit ang column (autoFit).
    /// Ascending ayon sa START (totoong oras; hindi binabago). Ibinabalik ang susunod na row.
    /// </summary>
    private static int LotTable(IXLWorksheet ws, int row, List<(EndorsementMachine M, LotRow R)> items, bool autoFit)
    {
        int cols = LotHeads.Length;
        int headerRow = row;
        for (int i = 0; i < cols; i++) ws.Cell(row, i + 1).Value = LotHeads[i];
        Header(ws.Range(row, 1, row, cols));
        row++;

        var rows = items.OrderBy(x => x.R.Start).ThenBy(x => MachineName(x.M, x.R), StringComparer.OrdinalIgnoreCase).ToList();
        int n = rows.Count, first = row;

        // Mga column na naka-merge: ang halaga ay nasa unang row ng magkakasunod na pareho (key blangko = walang merge)
        void MergeCol(int col, Func<int, string> key, Func<int, string> val)
        {
            int i = 0;
            while (i < n)
            {
                var k = key(i);
                int j = i + 1;
                if (k.Length > 0) while (j < n && key(j) == k) j++;
                ws.Cell(first + i, col).Value = val(i);
                if (j - i > 1) ws.Range(first + i, col, first + j - 1, col).Merge();
                i = j;
            }
        }

        MergeCol(1, i => rows[i].R.DateText, i => rows[i].R.DateText);
        MergeCol(2, i => rows[i].R.Wafer.Length == 0 ? "" : rows[i].R.DateText + "|" + rows[i].R.Wafer, i => rows[i].R.Wafer);
        MergeCol(9, i => MachineName(rows[i].M, rows[i].R), i => MachineName(rows[i].M, rows[i].R));
        MergeCol(10, i => rows[i].R.Operator.Length == 0 ? "" : MachineName(rows[i].M, rows[i].R) + "|" + rows[i].R.Operator, i => rows[i].R.Operator);

        for (int i = 0; i < n; i++)
        {
            var r = rows[i].R;
            ws.Cell(first + i, 3).Value = r.BarcodeText;
            ws.Cell(first + i, 4).Value = r.RowbarNo;
            ws.Cell(first + i, 5).Value = r.Block;
            ws.Cell(first + i, 6).Value = r.BarTypeText;
            ws.Cell(first + i, 7).Value = r.StartText;
            ws.Cell(first + i, 8).Value = r.EndText;
            ws.Cell(first + i, 11).Value = r.StatusText;
            ws.Cell(first + i, 11).Style.Font.FontColor = r.Status == LotConfig.Ongoing ? Warn : Ok;
            ws.Cell(first + i, 11).Style.Font.Bold = true;
            ws.Cell(first + i, 12).Value = r.TagText;
            ws.Cell(first + i, 13).Value = r.Note ?? "";
        }

        int last = first + n - 1;
        var all = ws.Range(headerRow, 1, last, cols);
        all.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        all.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

        // Per-machine LOT MEASURED at COMBINE LOT MEASUREMENT: Table Style Dark 7, center, fit to word.
        // May merged cell (DATE / WAFER / MACHINE / OPERATOR) kaya bawal ang totoong Excel Table: ginagaya ng TableDark7 ang itsura ng Dark 7.
        XlStyle.TableDark7(ws, headerRow, last, 1, cols, "LotMeasurement");
        all.Style.Alignment.WrapText = true;          // wrap text ang Lot measurement table (ang ibang Excel na gumagamit ng TableDark7 ay hindi ginagalaw)

        if (autoFit)
            for (int c = 1; c <= cols; c++)
            {
                var col = ws.Column(c);
                col.AdjustToContents(headerRow, last);
                col.Width = Math.Min(Math.Max(col.Width + 2, ColWidth), 60);
            }
        return last + 1;
    }

    // ---------- tulong ----------

    // LOTS MEASURED (per sheet) at COMBINE LOT MEASUREMENT: ang lot ay kasama sa shift kung saan ito NAGSIMULA (START).
    // Dagdag (2026-12-10): sa NS report, kasama rin ang lot na nagsimula sa DS ng parehong araw. DS report: DS lot lang.
    private static List<LotRow> LotsOf(EndorsementMachine m, Func<DateTime?, bool> inShift) =>
        m.Lots == null ? new List<LotRow>() : m.Lots.Rows.Where(r => inShift(r.Start)).ToList();

    private static byte[]? Bytes(IReadOnlyDictionary<string, (byte[]? Data, string Error)> images, string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        return images.TryGetValue(path, out var v) ? v.Data : null;
    }

    private static void ReadCorrel(string path, out string record, List<MasterReadingRow> target) =>
        ReadCorrelFull(path, out record, out _, target);

    /// <summary>Basahin ang sheet "Correlation" ng Master / Calibration .xlsx: Record, Status at ang table ng Barcode / Actual / Master / Diff / Level.</summary>
    internal static void ReadCorrelFull(string path, out string record, out string status, List<MasterReadingRow> target)
    {
        record = "";
        status = "";
        try
        {
            var ms = new MemoryStream();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                fs.CopyTo(ms);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            if (!wb.TryGetWorksheet("Correlation", out var ws)) return;

            int last = ws.LastRowUsed()?.RowNumber() ?? 0;
            int header = 0;
            for (int r = 1; r <= last; r++)
            {
                var a = ws.Cell(r, 1).GetString().Trim();
                if (a == "Record" && record.Length == 0) record = ws.Cell(r, 2).GetString().Trim();
                if (a == "Status" && status.Length == 0) status = ws.Cell(r, 2).GetString().Trim();
                if (a == "Barcode" && ws.Cell(r, 2).GetString().Trim() == "Actual") { header = r; break; }
            }
            if (header == 0) return;
            for (int r = header + 1; r <= last; r++)
            {
                var barcode = ws.Cell(r, 1).GetString().Trim();
                if (barcode.Length == 0) break;
                target.Add(new MasterReadingRow
                {
                    Barcode = barcode,
                    Actual = Number(ws.Cell(r, 2)), Master = Number(ws.Cell(r, 3)), Diff = Number(ws.Cell(r, 4)),
                    Level = ws.Cell(r, 5).GetString().Trim(),
                });
            }
        }
        catch (Exception ex)
        {
            target.Clear();
            ErrorTrap.Log("Endorsement xlsx read " + path, ex);
        }
    }

    private static double? Number(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        if (cell.TryGetValue<double>(out var d)) return d;
        return double.TryParse(cell.GetString(), NumberStyles.Float, Inv, out d) ? d : null;
    }

    private static void SetNum(IXLCell cell, double? v)
    {
        if (!v.HasValue) return;
        cell.Value = v.Value;
        cell.Style.NumberFormat.Format = "0.0000";
    }

    private static void Section(IXLWorksheet ws, int row, string title, int cols = Cols, bool light = false, int c0 = 1)
    {
        var rg = ws.Range(row, c0, row, c0 + cols - 1);
        rg.Style.Fill.BackgroundColor = light ? HeaderFill : Ink;          // light = Option A: abong bar, madilim na text (sheet ng machine)
        rg.Style.Font.FontColor = light ? Ink : XLColor.White;
        rg.Style.Font.Bold = true;
        ws.Cell(row, c0).Value = title;
        ws.Cell(row, c0).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;     // pare-parehong kaliwa ang title ng bar (hindi naka-center sa column A)
    }

    private static void Header(IXLRange rg)
    {
        XlStyle.Header(rg);                         // iisang kulay ng header sa lahat ng Excel
    }

    private static XLColor ColorOf(string state) => state switch
    {
        "OPERATIONAL" => Ok,
        "UNDER-MAINT" => Bad,
        _ => Gray,
    };

    private static string Time(DateTime? t) => t.HasValue && t.Value.Year > 1 ? t.Value.ToString("yyyy-MM-dd hh:mm:ss tt", Inv) : "";

    /// <summary>"2026-12-03|Night" -> "2026-12-03   Night shift (NS)".</summary>
    private static string ShiftLabel(string key)
    {
        var parts = key.Split('|');
        var date = parts.Length > 0 ? parts[0] : key;
        var name = parts.Length > 1 ? parts[1] : "";
        var text = name.Equals("Night", StringComparison.OrdinalIgnoreCase) ? "Night shift (NS)"
            : name.Equals("Morning", StringComparison.OrdinalIgnoreCase) ? "Morning shift (DS)" : name + " shift";
        return date + "   " + text;
    }

    private static string UniqueSheetName(XLWorkbook wb, string raw)
    {
        var clean = Regex.Replace(raw, @"[\\/*?:\[\]]", "_").Trim();
        if (clean.Length == 0) clean = "Machine";
        if (clean.Length > 28) clean = clean.Substring(0, 28);
        var name = clean;
        int n = 2;
        while (wb.Worksheets.Any(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) name = clean + "_" + n++;
        return name;
    }
}
