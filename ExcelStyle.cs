using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

/// <summary>
/// Pare-parehong itsura ng LAHAT ng Excel na ginagawa o ina-update ng TDK-TPC (Slider_lapping) at ng Dashboard:
///   - puting background (walang gridlines), text naka-center (pahalang at patayo), wrap text, auto fit
///   - lahat ng header ay may kulay (asul, puting bold na text)
///   - bawat data ay table format na Table Style Dark 10 (totoong Excel Table)
///   - kapag may MERGED CELL sa loob ng data, hindi puwede ang totoong Excel Table (bawal ng Excel), kaya ginagaya ang itsura
///     ng Dark 10 (kulay ng header, guhit-guhit na row, border) sa halip, at naka-center + wrap pa rin ang merged cell
/// Naka-link ito sa Dashboard\Dashboard.csproj (isa lang ang code para sa dalawang app). Global namespace para magamit ng dalawa.
/// </summary>
internal static class XlStyle
{
    /// <summary>Kulay ng header (lahat ng header sa lahat ng Excel).</summary>
    public static readonly XLColor HeaderFill = XLColor.FromHtml("#1F4E78");
    public static readonly XLColor HeaderText = XLColor.White;

    // Pang-gaya ng Dark 10 kapag may merge (hindi puwede ang totoong table): kulay ng guhit ng row at ng guhit (border)
    private static readonly XLColor StripeFill = XLColor.FromHtml("#DDE5F0");
    private static readonly XLColor BodyFill = XLColor.White;
    private static readonly XLColor LineColor = XLColor.FromHtml("#8EA2BD");

    /// <summary>Pinakamalapad na column (character) at pinakamataas na row (point) na ibinibigay ng auto fit.</summary>
    public const double MaxColWidth = 60;
    private const double MaxRowHeight = 400;

    // ------------------------------------------------------------------ header / center / wrap

    /// <summary>Header: may kulay, puting bold na text, naka-center, wrap.</summary>
    public static void Header(IXLRange r)
    {
        r.Style.Fill.BackgroundColor = HeaderFill;
        r.Style.Font.FontColor = HeaderText;
        r.Style.Font.Bold = true;
        CenterWrap(r);
        r.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        r.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        r.Style.Border.OutsideBorderColor = LineColor;
        r.Style.Border.InsideBorderColor = LineColor;
    }

    /// <summary>Text center (pahalang at patayo) at wrap text. Hindi ginagalaw ang kulay o font.</summary>
    public static void CenterWrap(IXLRange r)
    {
        r.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        r.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        r.Style.Alignment.WrapText = true;
    }

    // ------------------------------------------------------------------ table

    /// <summary>
    /// Gawing table ang range (header row + data rows) at lagyan ng Table Style Dark 10. Kapag may merged cell sa loob, walang data row,
    /// o ang header ay blangko / may doble, hindi puwede ang totoong Excel Table: ginagaya na lang ang itsura (Emulate).
    /// Tawagin PAGKATAPOS isulat ang data at i-merge. Ibinabalik ang table kung totoong table ang nagawa, kung hindi ay null.
    /// </summary>
    public static IXLTable? Table(IXLWorksheet ws, int headerRow, int lastRow, int firstCol, int lastCol, string name)
    {
        if (lastCol < firstCol) return null;
        if (lastRow < headerRow) lastRow = headerRow;

        if (!CanBeRealTable(ws, headerRow, lastRow, firstCol, lastCol))
        {
            Emulate(ws, headerRow, lastRow, firstCol, lastCol);
            return null;
        }

        try
        {
            var range = ws.Range(headerRow, firstCol, lastRow, lastCol);
            var table = range.CreateTable(UniqueTableName(ws.Workbook, name));
            table.Theme = XLTableTheme.TableStyleDark10;
            table.ShowAutoFilter = false;
            table.ShowRowStripes = true;
            Header(ws.Range(headerRow, firstCol, headerRow, lastCol));
            if (lastRow > headerRow) CenterWrap(ws.Range(headerRow + 1, firstCol, lastRow, lastCol));
            return table;
        }
        catch
        {
            // hindi nagawa ang totoong table (hal. may nakapatong na ibang table): huwag mabigo ang buong Excel, gayahin na lang
            Emulate(ws, headerRow, lastRow, firstCol, lastCol);
            return null;
        }
    }

    /// <summary>
    /// Table Style Dark 7 (totoong Excel Table): center, fit to word (auto fit ang lapad, hindi wrap), font BLACK sa data. Walang sariling kulay
    /// ng header, ang Dark 7 ang bahala. Kapag may merged cell / walang data row, hindi puwede ang totoong table: ginagaya ang itsura (Emulate)
    /// pero center, fit to word at black pa rin ang data. Para lang sa lot_groups, lot_monitoring at trend; ang iba ay Dark 10 pa rin.
    /// </summary>
    public static IXLTable? TableDark7(IXLWorksheet ws, int headerRow, int lastRow, int firstCol, int lastCol, string name)
    {
        if (lastCol < firstCol) return null;
        if (lastRow < headerRow) lastRow = headerRow;

        IXLTable? table = null;
        if (CanBeRealTable(ws, headerRow, lastRow, firstCol, lastCol))
        {
            try
            {
                var range = ws.Range(headerRow, firstCol, lastRow, lastCol);
                range.Style.Fill.PatternType = XLFillPatternValues.None;      // alisin ang sariling kulay para ang Dark 7 ang lumabas
                table = range.CreateTable(UniqueTableName(ws.Workbook, name));
                table.Theme = XLTableTheme.TableStyleDark7;
                table.ShowAutoFilter = false;
                table.ShowRowStripes = true;
            }
            catch { table = null; }
        }
        if (table == null) EmulateDark7(ws, headerRow, lastRow, firstCol, lastCol);

        var all = ws.Range(headerRow, firstCol, lastRow, lastCol);
        all.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        all.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        all.Style.Alignment.WrapText = false;
        ws.Range(headerRow, firstCol, headerRow, lastCol).Style.Font.Bold = true;
        if (lastRow > headerRow) ws.Range(headerRow + 1, firstCol, lastRow, lastCol).Style.Font.FontColor = XLColor.Black;

        for (int c = firstCol; c <= lastCol; c++)                                // fit to word
        {
            var col = ws.Column(c);
            col.AdjustToContents(headerRow, Math.Min(lastRow, headerRow + 500));
            col.Width = Math.Min(MaxColWidth, col.Width + 2);
        }
        return table;
    }

    private static readonly XLColor D7Header = XLColor.Black;
    private static readonly XLColor D7Band1 = XLColor.FromHtml("#70AD47");
    private static readonly XLColor D7Band2 = XLColor.FromHtml("#8CC168");
    private static readonly XLColor D7Line = XLColor.FromHtml("#375623");

    /// <summary>
    /// Gaya ng Table Style Dark 7 (berde) para sa range na may merged cell, kung saan bawal ang totoong Excel Table:
    /// itim na header na puti ang text, guhit-guhit na berdeng row, border. Ang cell na may sariling kulay na ay hindi pinapalitan.
    /// </summary>
    public static void EmulateDark7(IXLWorksheet ws, int headerRow, int lastRow, int c1, int c2)
    {
        var h = ws.Range(headerRow, c1, headerRow, c2);
        h.Style.Fill.BackgroundColor = D7Header;
        h.Style.Font.FontColor = XLColor.White;
        h.Style.Font.Bold = true;
        for (int r = headerRow + 1; r <= lastRow; r++)
        {
            var fill = (r - headerRow) % 2 == 1 ? D7Band1 : D7Band2;
            for (int c = c1; c <= c2; c++)
            {
                var cell = ws.Cell(r, c);
                if (cell.Style.Fill.PatternType == XLFillPatternValues.None) cell.Style.Fill.BackgroundColor = fill;
            }
        }
        var all = ws.Range(headerRow, c1, Math.Max(headerRow, lastRow), c2);
        all.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        all.Style.Border.OutsideBorderColor = D7Line;
        all.Style.Border.InsideBorderColor = D7Line;
    }

    private static bool CanBeRealTable(IXLWorksheet ws, int headerRow, int lastRow, int c1, int c2)
    {
        if (lastRow <= headerRow) return false;                       // kailangan ng kahit isang data row

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int c = c1; c <= c2; c++)
        {
            var h = ws.Cell(headerRow, c).GetString().Trim();
            if (h.Length == 0 || !seen.Add(h)) return false;          // blangko o doble ang header
        }

        foreach (var m in ws.MergedRanges)                            // may merged cell sa loob
        {
            var a = m.RangeAddress;
            if (a.FirstAddress.RowNumber <= lastRow && a.LastAddress.RowNumber >= headerRow &&
                a.FirstAddress.ColumnNumber <= c2 && a.LastAddress.ColumnNumber >= c1) return false;
        }

        foreach (var t in ws.Tables)                                  // hindi puwedeng magpatong ang dalawang table
        {
            var a = t.RangeAddress;
            if (a.FirstAddress.RowNumber <= lastRow && a.LastAddress.RowNumber >= headerRow &&
                a.FirstAddress.ColumnNumber <= c2 && a.LastAddress.ColumnNumber >= c1) return false;
        }
        return true;
    }

    /// <summary>
    /// Gaya ng Table Style Dark 10 para sa range na may merged cell: kulay na header, guhit-guhit na row, border, center + wrap.
    /// Ang cell na may sariling kulay na (hal. highlight o status) ay hindi pinapalitan ng guhit.
    /// </summary>
    public static void Emulate(IXLWorksheet ws, int headerRow, int lastRow, int c1, int c2)
    {
        Header(ws.Range(headerRow, c1, headerRow, c2));
        if (lastRow <= headerRow) return;

        for (int r = headerRow + 1; r <= lastRow; r++)
        {
            var fill = (r - headerRow) % 2 == 1 ? BodyFill : StripeFill;
            for (int c = c1; c <= c2; c++)
            {
                var cell = ws.Cell(r, c);
                if (cell.Style.Fill.PatternType == XLFillPatternValues.None) cell.Style.Fill.BackgroundColor = fill;
            }
        }
        var body = ws.Range(headerRow + 1, c1, lastRow, c2);
        CenterWrap(body);
        body.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        body.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        body.Style.Border.OutsideBorderColor = LineColor;
        body.Style.Border.InsideBorderColor = LineColor;
    }

    private static string UniqueTableName(XLWorkbook wb, string raw)
    {
        var clean = Regex.Replace(raw ?? "", @"[^A-Za-z0-9_]", "");
        if (clean.Length == 0 || !char.IsLetter(clean[0])) clean = "T" + clean;
        var used = new HashSet<string>(wb.Worksheets.SelectMany(w => w.Tables).Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
        var name = clean;
        int n = 2;
        while (used.Contains(name)) name = clean + n++;
        return name;
    }

    // ------------------------------------------------------------------ group sheet (SHIFT / LOT UNIT / MACHINE / DATE + lot table)

    /// <summary>
    /// Sheet ng group (Slider_lapping at Dashboard): row 1..top-1 = label (SHIFT, LOT UNIT, MACHINE, DATE, NAME, LAST UPDATED) at value,
    /// header sa row `top`, data hanggang lastRow. May merge ang table kaya Dark 10 look ang ginagamit. Ligtas ulitin (ginagamit din sa update).
    /// </summary>
    public static void GroupSheet(IXLWorksheet ws, int top, int cols, int lastRow)
    {
        for (int r = 1; r < top; r++)
        {
            var label = ws.Cell(r, 1);
            if (label.IsEmpty()) continue;
            Header(ws.Range(r, 1, r, 1));
            CenterWrap(ws.Range(r, 2, r, 2));
        }
        Emulate(ws, top, Math.Max(top, lastRow), 1, cols);
    }

    // ------------------------------------------------------------------ pangwakas

    /// <summary>
    /// Tawagin pagkatapos ma-set ang lapad ng mga column: puting background (walang gridlines) at taas ng row ng mga merged cell
    /// (ang auto fit ng Excel ay hindi tumatama sa merged cell, kaya kinukwenta rito ang taas para kita ang buong wrapped text).
    /// </summary>
    public static void Finish(IXLWorksheet ws)
    {
        ws.ShowGridLines = false;
        FitMerged(ws);
        Mark(ws.Workbook);
    }

    // ------------------------------------------------------------------ marka na naka-style na ang workbook

    private const string MarkName = "TdkTpcExcelStyle";

    /// <summary>Lagyan ng marka ang workbook para malaman ng --restyle-excel na tapos na (hindi inuulit).</summary>
    public static void Mark(XLWorkbook wb)
    {
        try
        {
            if (!IsMarked(wb)) wb.CustomProperties.Add(MarkName, "1");
        }
        catch { /* ang marka ay pandagdag lang; huwag ipabagsak ang Excel */ }
    }

    public static bool IsMarked(XLWorkbook wb)
    {
        try { return wb.CustomProperties.Any(p => string.Equals(p.Name, MarkName, StringComparison.Ordinal)); }
        catch { return false; }
    }

    /// <summary>
    /// S6-12 (Endorsement Excel): center | fit to word | wrap kung merged, sa LAHAT ng cell. Ang mga cell na may sariling alignment
    /// (Left / Right na itinakda ng code) ay hindi ginagalaw; ang mahabang text sa isang cell (hindi merged) ay hindi winarap para hindi tumaas ang row.
    /// Tawagin BAGO ang Finish (na kumukwenta ng taas ng merged cell).
    /// </summary>
    public static void CenterAll(IXLWorksheet ws)
    {
        try
        {
            foreach (var cell in ws.CellsUsed())
            {
                var al = cell.Style.Alignment;
                bool merged = cell.IsMerged();
                // mahabang text sa isang (hindi merged) cell: iniiwan sa dating alignment, dahil ang naka-center na text na lumalampas ay naputol sa kaliwa
                if (!merged && cell.DataType == XLDataType.Text && cell.GetString().Length > ws.Column(cell.Address.ColumnNumber).Width * 1.1) continue;
                if (al.Horizontal == XLAlignmentHorizontalValues.General) al.Horizontal = XLAlignmentHorizontalValues.Center;
                if (al.Vertical == XLAlignmentVerticalValues.Bottom) al.Vertical = XLAlignmentVerticalValues.Center;
                if (merged) al.WrapText = true;              // merged: wrap text (ang taas ay kinukwenta ng FitMerged)
            }
        }
        catch { /* pang-ayos lang ng itsura; huwag ipabagsak ang Excel */ }
    }

    public static void FitMerged(IXLWorksheet ws)
    {
        foreach (var m in ws.MergedRanges.ToList())
        {
            var a = m.RangeAddress;
            int r1 = a.FirstAddress.RowNumber, r2 = a.LastAddress.RowNumber;
            int c1 = a.FirstAddress.ColumnNumber, c2 = a.LastAddress.ColumnNumber;
            var cell = ws.Cell(r1, c1);
            var text = cell.GetFormattedString();
            if (string.IsNullOrEmpty(text)) continue;

            double width = 0;
            for (int c = c1; c <= c2; c++) width += ws.Column(c).Width;
            double size = Math.Max(8, cell.Style.Font.FontSize);
            double charsPerLine = Math.Max(1, width * 11.0 / size * 0.95);
            int lines = 0;
            foreach (var part in text.Split('\n')) lines += Math.Max(1, (int)Math.Ceiling(part.Length / charsPerLine));

            double need = lines * size * 1.35 + 3;
            double have = 0;
            for (int r = r1; r <= r2; r++) have += ws.Row(r).Height;
            if (need > have) ws.Row(r2).Height = Math.Min(MaxRowHeight, ws.Row(r2).Height + (need - have));
        }
    }
}
