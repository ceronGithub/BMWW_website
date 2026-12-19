using System.Globalization;
using System.IO;

namespace BMWW;

/// <summary>
/// rescan_all.bat (BMWW.exe --rescan): walang window. (1) Ang parehong RESCAN ALL ng Lot tracking (Data source 2, 3, 4 at 5; recipe ng bawat lot galing sa data file;
/// hulaan ang recipe ng mga lumang panahon), (2) pagkatapos ay UPDATE MASTER_TREND: binabasa ang LAHAT ng Data source 1 at hinahati ayon sa recipe ng oras ng bawat record,
/// kasama ang folder na (no recipe) para sa mga nasukat bago nagkaroon ng recipe. Walang binubura at walang sinusulat sa Data source.
/// Log: %APPDATA%\BMWW\rescan\rescan.log
/// </summary>
public static class RescanJob
{
    public static string LogFile { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMWW", "rescan", "rescan.log");

    public static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
        }
        catch { /* hindi hadlang */ }
    }

    /// <summary>Exit code: 0 = tapos, 1 = may hindi natapos (nasa log ang dahilan).</summary>
    public static async Task<int> RunAsync()
    {
        int code = 0;
        try
        {
            var s = SettingsService.Load();
            Log("Rescan started.");

            // (1) Lot tracking
            var view = new LotView();
            var lots = await view.RescanHeadlessAsync(s);
            Log("Lot tracking: " + lots);
            if (!lots.StartsWith("Rescan done", StringComparison.Ordinal)) code = 1;
            await Task.Delay(1500);          // para matapos ang mga background na sulat (hal. barcode history)

            // (2) master_trend ayon sa recipe (kasama ang (no recipe))
            var folder = (s.DataSource1 ?? "").Trim();
            if (folder.Length == 0)
            {
                Log("master_trend skipped: Data source 1 is not set in Settings.");
            }
            else
            {
                var shifts = s.Shifts ?? new ShiftTimes();
                var all = await Task.Run(() => ErrorTrap.Run("Trend", () => TrendAnalysis.ReadAll(folder, shifts, null)));
                if (!all.Ok)
                {
                    Log("master_trend: " + all.Error);
                    code = 1;
                }
                else
                {
                    var overrides = TrendOverrides.Load();
                    var m = await Task.Run(() => TrendExport.UpdateMasterTrend(s, TrendAnalysis.PickAllPointsByRecipe(s, all.Value!.Records, overrides)));
                    foreach (var f in m.Files) Log("master_trend file: " + f);
                    foreach (var e in m.Errors) Log("master_trend ERROR: " + e);
                    if (m.Errors.Count > 0) code = 1;
                    Log($"master_trend updated: {m.Files.Count} file(s), {m.Errors.Count} error(s). The master_trend pictures (png) are redrawn the next time you press Update master_trend in BMWW; the Dashboard charts read the Excel.");
                }
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Rescan (bat)", ex);
            Log("FAILED: " + ex.Message);
            code = 1;
        }
        Log(code == 0 ? "Rescan finished." : "Rescan finished with problems (see above).");
        return code;
    }
}
