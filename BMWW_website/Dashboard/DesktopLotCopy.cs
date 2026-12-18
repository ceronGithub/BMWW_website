// FILE    : Dashboard/DesktopLotCopy.cs
// PURPOSE : Kusang gumagawa at nag-a-update ng all_machines_lot_monitoring.xlsx sa Desktop (lahat ng measured lot ng lahat ng machine).
// DEPENDS : LotRowVm (DashModels.cs), XlStyle (ExcelStyle.cs, naka-link), DashSaving, DashLog, ClosedXML
// VERSION : v1 | 2026-12-11 | bago (DC-01)
//           v2 | 2026-12-19 | BARCODE-01: REMARKS ay may OVERRIDE / NO BARCODE (hindi inaalis ang lot)
using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Dashboard;

/// <summary>
/// Operator request: lahat ng measured lot (DONE) ng lahat ng machine ay may kopya sa Desktop, at kusang nag-u-update.
/// Walang button: ang Dashboard mismo ang gumagawa (kapag wala pa ang file) at nag-a-update tuwing may nagbago sa mga lot.
/// Hindi sumusulat kada refresh: kapag walang nagbago, walang sulat; kapag may nagbago, hindi mas madalas sa isang beses kada 60 segundo.
/// Background thread ang sulat (hindi nag-i-freeze ang window). Isinusulat muna sa temp file saka ire-rename; kapag bukas ang file sa Excel,
/// nilalaktawan at susubukan ulit sa susunod (walang error sa user). Kapareho ng itsura ng group Excel (XlStyle: asul na header, Dark 10 look, center, merge).
/// </summary>
public static class DesktopLotCopy
{
    public const string FileName = "all_machines_lot_monitoring.xlsx";

    private const int MinSecondsBetweenWrites = 60;     // may nagbago: hindi mas madalas dito
    private const int MinSecondsWhenMissing = 10;       // wala ang file (unang gawa o nabura ng user): mas mabilis ang gawa

    private static readonly string[] Headers =
    {
        "DATE", "WAFER", "BAR CODE", "ROWBAR", "BLOCK", "BAR TYPE", "START", "END", "MACHINE", "OPERATOR", "STATUS", "TAG", "REMARKS",
    };

    // Payak na kopya ng row (kinukuha sa UI thread) para ligtas gamitin sa background thread. Puro string / DateTime lang: ang ToString() ng record ang signature.
    private sealed record Rec(DateTime StartTime, string Machine, string Wafer, string Operator, string Barcode, string RowbarNo,
        string Block, string BarType, string Start, string End, string Status, string Tag, string Note);

    // BARCODE-01: ang kopyang ito ay para sa LAHAT ng measured lot, kaya hindi inaalis ang NO BARCODE; minamarkahan lang sa REMARKS (dahilan kung may override)
    private static string RemarksOf(LotRowVm l)
    {
        var note = (l.Note ?? "").Trim();
        string flag = l.OverrideReason.Length > 0 ? "OVERRIDE: " + l.OverrideReason : l.NeedsBarcode ? "NO BARCODE" : "";
        return flag.Length == 0 ? note : note.Length == 0 ? flag : note + " | " + flag;
    }

    private static string _lastSignature = "";
    private static string _lastLoggedProblem = "";
    private static DateTime _lastTryUtc = DateTime.MinValue;
    private static int _busy;

    /// <summary>Ang Desktop folder ng user (sinusunod ang OneDrive Desktop kung iyon ang gamit). Blangko kung wala.</summary>
    public static string FilePath
    {
        get
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            return desktop.Length > 0 && Directory.Exists(desktop) ? Path.Combine(desktop, FileName) : "";
        }
    }

    /// <summary>Tawagin sa UI thread tuwing may bagong listahan ng lot (MainWindow.Render). Mabilis ito; ang sulat ay nasa background.</summary>
    public static void Update(IEnumerable<LotRowVm> lots, bool enabled)
    {
        if (!enabled) return;
        try
        {
            var path = FilePath;
            if (path.Length == 0) return;

            // "measured" = tapos na ang pagsukat (hindi ONGOING)
            var recs = lots
                .Where(l => !string.Equals((l.Status ?? "").Trim(), "ONGOING", StringComparison.OrdinalIgnoreCase) && l.StartTime != default)
                .Select(l => new Rec(l.StartTime, l.Machine ?? "", l.Wafer ?? "", l.Operator ?? "", l.Barcode ?? "", l.RowbarNo ?? "", l.Block ?? "",
                    l.BarType ?? "", l.Start ?? "", l.End ?? "", l.Status ?? "", string.IsNullOrWhiteSpace(l.Tag) ? "NO TAG" : l.Tag, RemarksOf(l)))
                .ToList();
            if (recs.Count == 0) return;

            var signature = string.Join("\n", recs.Select(r => r.ToString()));
            bool exists = File.Exists(path);
            if (exists && signature == _lastSignature) return;                                     // walang nagbago
            if ((DateTime.UtcNow - _lastTryUtc).TotalSeconds < (exists ? MinSecondsBetweenWrites : MinSecondsWhenMissing)) return;
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;                                   // may sulat na tumatakbo
            _lastTryUtc = DateTime.UtcNow;

            _ = Task.Run(() =>
            {
                try
                {
                    Write(path, recs);
                    _lastSignature = signature;
                    _lastLoggedProblem = "";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // karaniwang bukas ang file sa Excel: tahimik, susubukan ulit sa susunod na pagbabago / oras
                    if (_lastLoggedProblem != ex.Message)
                    {
                        _lastLoggedProblem = ex.Message;
                        DashLog.Info("Desktop lot copy", "Skipped (will retry): " + ex.Message);
                    }
                }
                catch (Exception ex) { DashLog.Error("Desktop lot copy", ex); }
                finally { Interlocked.Exchange(ref _busy, 0); }
            });
        }
        catch (Exception ex) { DashLog.Error("Desktop lot copy", ex); }
    }

    private static void Write(string path, List<Rec> recs)
    {
        var bytes = Build(recs);
        var tmp = path + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, true);                  // atomic na palit; magfa-fail kung bukas sa Excel
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ang temp file ay pandagdag lang */ } }
        DashSaving.Copy(path);                           // may kopya rin sa [Saving]\dashboard\excel gaya ng ibang Excel ng Dashboard
    }

    private static byte[] Build(List<Rec> recs)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Lots");

        // pinakabagong petsa sa itaas; sa loob ng araw: bawat machine ay magkakasama (para gumana ang merge), tapos ayon sa START
        string DateOf(Rec r) => r.StartTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var list = recs.OrderByDescending(r => r.StartTime.Date)
            .ThenBy(r => r.Machine, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.StartTime).ToList();
        int n = list.Count;

        var machines = string.Join(", ", list.Select(r => r.Machine).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.OrdinalIgnoreCase));
        var head = new[]
        {
            ("SCOPE", "ALL MACHINES (measured lots)"),
            ("MACHINES", machines),
            ("LOTS", n.ToString(CultureInfo.InvariantCulture)),
            ("DATE RANGE", list.Min(r => r.StartTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " to " + list.Max(r => r.StartTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("LAST UPDATED", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
        };
        for (int i = 0; i < head.Length; i++)
        {
            ws.Cell(i + 1, 1).Value = head[i].Item1;
            ws.Cell(i + 1, 1).Style.Font.Bold = true;
            ws.Cell(i + 1, 2).Value = head[i].Item2;
            ws.Range(i + 1, 2, i + 1, 4).Merge();        // para hindi lumapad ang column B dahil sa mahabang laman ng top block
        }

        const int top = 7;
        for (int c = 0; c < Headers.Length; c++) ws.Cell(top, c + 1).Value = Headers[c];

        int first = top + 1;
        void MergeCol(int col, Func<Rec, string> key, Func<Rec, string> val)
        {
            int i = 0;
            while (i < n)
            {
                var k = key(list[i]);
                int j = i + 1;
                if (k.Length > 0) while (j < n && key(list[j]) == k) j++;
                ws.Cell(first + i, col).Value = val(list[i]);
                if (j - i > 1) ws.Range(first + i, col, first + j - 1, col).Merge();
                i = j;
            }
        }
        MergeCol(1, DateOf, DateOf);
        MergeCol(2, r => r.Wafer.Length == 0 ? "" : DateOf(r) + "|" + r.Wafer, r => r.Wafer);
        MergeCol(9, r => DateOf(r) + "|" + r.Machine, r => r.Machine);
        MergeCol(10, r => r.Operator.Length == 0 ? "" : DateOf(r) + "|" + r.Machine + "|" + r.Operator, r => r.Operator);

        for (int i = 0; i < n; i++)
        {
            var r = list[i];
            int row = first + i;
            ws.Cell(row, 3).Value = r.Barcode;
            ws.Cell(row, 4).Value = r.RowbarNo;
            ws.Cell(row, 5).Value = r.Block;
            ws.Cell(row, 6).Value = r.BarType;
            ws.Cell(row, 7).Value = r.Start;
            ws.Cell(row, 8).Value = r.End;
            ws.Cell(row, 11).Value = r.Status;
            ws.Cell(row, 11).Style.Font.FontColor = XLColor.FromHtml("#2E7D4F");
            ws.Cell(row, 11).Style.Font.Bold = true;
            ws.Cell(row, 12).Value = r.Tag;
            ws.Cell(row, 13).Value = r.Note;
        }

        int last = first + n - 1;
        // asul na header, Dark 10 look (may merge, kaya hindi totoong Excel Table), center + wrap, puting background
        XlStyle.GroupSheet(ws, top, Headers.Length, last);

        ws.SheetView.FreezeRows(top);
        for (int c = 1; c <= Headers.Length; c++)        // fit to cell: sukat ng laman ng table lang (hindi ng top block)
        {
            var col = ws.Column(c);
            col.AdjustToContents(top, last);
            if (col.Width > 40) col.Width = 40;
            if (col.Width < 10) col.Width = 10;
        }
        XlStyle.Finish(ws);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
