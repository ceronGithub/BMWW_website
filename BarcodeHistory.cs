// FILE: BarcodeHistory.cs
// PURPOSE: BARCODE-05 (#8, #5b) - history ng bawat pagbabago ng barcode at bawat OVERRIDE ng lot.
//          [Saving]\lot_tracking\[Machine]\barcode_history.csv at [Sender folder]\lot_tracking\barcode_history.csv
//          Hanay: Time, Machine, PC / user, Action (SET / CHANGE / OVERRIDE), Lot id, Start, Old barcode, New barcode, Reason.
//          Ang ulat ng lahat ng OVERRIDE (sino, kailan, dahilan): i-filter ang Action = OVERRIDE sa Excel.
// DEPENDS: LotTracking.cs (LotRow, LotConfig), Mirror.cs, ErrorTrap.cs
// VERSION: v1 | 2026-12-19 | BARCODE-05 | bago
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;

namespace BMWW;

public static class BarcodeHistory
{
    public const string FileName = "barcode_history.csv";
    private const string Header = "Time,Machine,PC / User,Action,Lot id,Lot start,Old barcode,New barcode,Reason";

    private static readonly ConcurrentQueue<string> Pending = new();
    private static readonly object Gate = new();

    /// <summary>Ilagay sa pila ang isang pagbabago. Isusulat ng FlushAsync (hindi humaharang sa UI).</summary>
    public static void Add(string action, LotRow row, string oldBarcode, string newBarcode, string reason, string by)
    {
        Pending.Enqueue(string.Join(",",
            Csv(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            Csv(row.MachineText), Csv(by), Csv(action), Csv(row.Id), Csv(row.StartText),
            Csv(oldBarcode), Csv(newBarcode), Csv(reason)));
    }

    /// <summary>"[PC] / [Windows user]" ng gumawa ng pagbabago sa PC na ito.</summary>
    public static string ThisUser => Environment.MachineName + " / " + Environment.UserName;

    public static Task FlushAsync(AppSettings s) => Pending.IsEmpty ? Task.CompletedTask : Task.Run(() => Flush(s));

    private static void Flush(AppSettings s)
    {
        lock (Gate)
        {
            var lines = new List<string>();
            while (Pending.TryDequeue(out var l)) lines.Add(l);
            if (lines.Count == 0) return;

            var saving = Mirror.SavingDir(s, LotConfig.Folder);
            var server = Mirror.ServerDir(s, LotConfig.Folder);
            bool savingOk = saving != null && Append(saving, lines);
            if (server == null) return;
            try
            {
                if (savingOk)
                {
                    Directory.CreateDirectory(server);
                    File.Copy(Path.Combine(saving!, FileName), Path.Combine(server, FileName), true);       // ang Server ay kapareho ng Saving (naaabutan din ang mga naiwan noong offline)
                }
                else Append(server, lines);
            }
            catch (Exception ex) { ErrorTrap.Log("Barcode history server", ex); }
        }
    }

    private static bool Append(string dir, List<string> lines)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, FileName);
            var sb = new StringBuilder();
            if (!File.Exists(path)) sb.AppendLine(Header);
            foreach (var l in lines) sb.AppendLine(l);
            File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex) { ErrorTrap.Log("Barcode history", ex); return false; }
    }

    private static string Csv(string v) =>
        v.Contains(',') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
}
