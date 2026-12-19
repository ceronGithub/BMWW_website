using System.IO;
using System.Text.RegularExpressions;

namespace BMWW;

/// <summary>
/// RESCAN ALL: ang recipe name na nakasulat sa mismong DATA file ng lot (BM3100 Production Mode [Result]).
/// Ang ikalawang linya ay ang header ("Recipe name,Pad select name,...") at ang ikatlong linya ay ang laman, hal. "[2]-U_Pemto3_Long_1100HWY_MG11,[4]-8-Pad-Down,...".
/// Ang "[2]-" sa unahan (numero ng recipe sa machine) ay inaalis, kaya kapareho ng HostRecipe ng Current.ini (U_Pemto3_Long_1100HWY_MG11).
/// BASA LANG: walang sinusulat sa DATA file. Ang unang ilang linya lang ang binabasa, kaya mabilis kahit malaki ang file.
/// </summary>
public static class LotRecipeFile
{
    private const int MaxHeaderLines = 12;
    private static readonly Regex NumberPrefix = new(@"^\s*\[\d+\]\s*-?\s*", RegexOptions.Compiled);

    /// <summary>Ang recipe name ng file. Blangko kung walang file, walang "Recipe name" na header o blangko ang laman.</summary>
    public static string Read(string? dataPath)
    {
        if (string.IsNullOrWhiteSpace(dataPath)) return "";
        try
        {
            if (!File.Exists(dataPath)) return "";
            using var fs = new FileStream(dataPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);   // bukas man sa machine software
            using var sr = new StreamReader(fs, System.Text.Encoding.UTF8, true);
            int col = -1;
            for (int i = 0; i < MaxHeaderLines; i++)
            {
                var line = sr.ReadLine();
                if (line == null) break;
                var cells = line.Split(',');
                if (col < 0)
                {
                    col = Array.FindIndex(cells, c => c.Trim().Equals("Recipe name", StringComparison.OrdinalIgnoreCase));
                    continue;                                   // ang susunod na linya ang laman
                }
                return col < cells.Length ? Clean(cells[col]) : "";
            }
        }
        catch { /* hindi mabasa saglit: blangko, ang dating recipe ng row ang mananatili */ }
        return "";
    }

    /// <summary>Alisin ang numero ng recipe sa unahan ([2]-) at ang espasyo.</summary>
    public static string Clean(string? text) => NumberPrefix.Replace((text ?? "").Trim(), "").Trim();
}
