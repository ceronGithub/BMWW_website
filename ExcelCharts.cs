using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace Slider_lapping;

/// <summary>Isang linya ng chart (value, UCL, CL o LCL) na galing sa isang column ng Data sheet.</summary>
public class ExcelSeriesSpec
{
    public string Name { get; set; } = "";
    public int Column { get; set; }                       // 1-based
    public string ColorHex { get; set; } = "2563EB";
    public bool Dashed { get; set; }
    public bool ShowMarkers { get; set; }
    public double?[] Values { get; set; } = Array.Empty<double?>();
    public HashSet<int> OutIndexes { get; set; } = new();      // pulang marker (labas sa limit)
    public HashSet<int> ChangeIndexes { get; set; } = new();   // lilang diamond (nagpalit ng cantilever)
}

public class ExcelChartSpec
{
    public string Title { get; set; } = "";
    public List<ExcelSeriesSpec> Series { get; set; } = new();
}

/// <summary>
/// Totoong Excel chart (hindi picture): line chart na naka-link sa mga cell ng Data sheet.
/// Ginagawa pagkatapos i-save ng ClosedXML ang file (ClosedXML ay walang chart).
/// Diretso sa loob ng .xlsx (zip) isinusulat ang drawing at chart na XML, kaya kontrolado ang bawat tag
/// (ang dating paraan na gumamit ng Open XML SDK ang nagdulot ng "Excel found unreadable content" sa sheet Charts).
/// </summary>
public static class ExcelCharts
{
    private const int RowsPerChart = 24;
    private const int ColumnsPerChart = 16;

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PkgRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string RelDrawing = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
    private const string RelChart = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart";
    private const string TypeDrawing = "application/vnd.openxmlformats-officedocument.drawing+xml";
    private const string TypeChart = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";

    private static readonly Encoding Utf8 = new UTF8Encoding(false);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string ColLetter(int col)
    {
        string s = "";
        while (col > 0) { int m = (col - 1) % 26; s = (char)('A' + m) + s; col = (col - 1) / 26; }
        return s;
    }

    private static string RangeRef(string sheet, int col, int firstRow, int lastRow) =>
        $"{sheet}!${ColLetter(col)}${firstRow}:${ColLetter(col)}${lastRow}";

    private static string Esc(string text) => SecurityElement.Escape(text) ?? "";

    /// <summary>
    /// Maglagay ng mga chart (isang column, pababa) sa sheet na chartSheet. Ang data ay nasa dataSheet,
    /// row firstRow hanggang lastRow; ang X axis ay galing sa catColumn.
    /// </summary>
    public static void AddLineCharts(string xlsxPath, string chartSheet, string dataSheet, int firstRow, int lastRow,
        int catColumn, IList<string> categories, IList<ExcelChartSpec> charts)
    {
        if (lastRow < firstRow || charts.Count == 0) return;

        using var zip = ZipFile.Open(xlsxPath, ZipArchiveMode.Update);

        // ---- hanapin ang sheet ----
        var sheetPath = FindSheetPath(zip, chartSheet);
        var slash = sheetPath.LastIndexOf('/');
        var sheetRelsPath = sheetPath.Substring(0, slash) + "/_rels/" + sheetPath.Substring(slash + 1) + ".rels";

        var sheetDoc = ReadXml(zip, sheetPath) ?? throw new InvalidOperationException("Cannot read " + sheetPath);
        var sheetRels = ReadXml(zip, sheetRelsPath) ?? new XDocument(new XElement(PkgRel + "Relationships"));
        var types = ReadXml(zip, "[Content_Types].xml") ?? throw new InvalidOperationException("Cannot read [Content_Types].xml");

        int drawingNo = 1;
        while (zip.GetEntry($"xl/drawings/drawing{drawingNo}.xml") != null) drawingNo++;
        int chartNo = 1;
        while (zip.GetEntry($"xl/charts/chart{chartNo}.xml") != null) chartNo++;

        string drawingPath = $"xl/drawings/drawing{drawingNo}.xml";

        // ---- mga chart + drawing ----
        var drawing = new StringBuilder();
        drawing.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        drawing.Append("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" ");
        drawing.Append("xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
        drawing.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" ");
        drawing.Append("xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">");

        var drawingRels = new StringBuilder();
        drawingRels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        drawingRels.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");

        for (int i = 0; i < charts.Count; i++)
        {
            string chartPath = $"xl/charts/chart{chartNo + i}.xml";
            WriteText(zip, chartPath, BuildChartXml(charts[i], dataSheet, firstRow, lastRow, catColumn, categories));
            AddOverride(types, "/" + chartPath, TypeChart);

            string rid = "rId" + (i + 1);
            drawingRels.Append($"<Relationship Id=\"{rid}\" Type=\"{RelChart}\" Target=\"../charts/chart{chartNo + i}.xml\"/>");

            int row0 = 2 + i * RowsPerChart;                       // 0-based row; row 1 ay para sa paalala
            int row1 = row0 + RowsPerChart - 1;
            drawing.Append("<xdr:twoCellAnchor>");
            drawing.Append($"<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row0}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>");
            drawing.Append($"<xdr:to><xdr:col>{ColumnsPerChart}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row1}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>");
            drawing.Append("<xdr:graphicFrame macro=\"\">");
            drawing.Append($"<xdr:nvGraphicFramePr><xdr:cNvPr id=\"{i + 2}\" name=\"Chart {i + 1}\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>");
            drawing.Append("<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>");
            drawing.Append($"<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart r:id=\"{rid}\"/></a:graphicData></a:graphic>");
            drawing.Append("</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
        }
        drawing.Append("</xdr:wsDr>");
        drawingRels.Append("</Relationships>");

        WriteText(zip, drawingPath, drawing.ToString());
        WriteText(zip, $"xl/drawings/_rels/drawing{drawingNo}.xml.rels", drawingRels.ToString());
        AddOverride(types, "/" + drawingPath, TypeDrawing);

        // ---- i-link ang drawing sa sheet ----
        var relRoot = sheetRels.Root!;
        int n = relRoot.Elements().Count() + 1;
        string sheetRid;
        while (relRoot.Elements().Any(e => (string?)e.Attribute("Id") == (sheetRid = "rId" + n))) n++;
        sheetRid = "rId" + n;
        relRoot.Add(new XElement(PkgRel + "Relationship",
            new XAttribute("Id", sheetRid), new XAttribute("Type", RelDrawing), new XAttribute("Target", $"../drawings/drawing{drawingNo}.xml")));

        var root = sheetDoc.Root!;
        root.Elements(Main + "drawing").Remove();
        var drawingEl = new XElement(Main + "drawing",
            new XAttribute(XNamespace.Xmlns + "r", Rel.NamespaceName), new XAttribute(Rel + "id", sheetRid));
        // <drawing> ay dapat bago ng mga ito (ayon sa schema ng worksheet)
        string[] after = { "legacyDrawing", "legacyDrawingHF", "drawingHF", "picture", "oleObjects", "controls", "webPublishItems", "tableParts", "extLst" };
        var next = root.Elements().FirstOrDefault(e => e.Name.Namespace == Main && after.Contains(e.Name.LocalName));
        if (next != null) next.AddBeforeSelf(drawingEl); else root.Add(drawingEl);

        WriteXml(zip, sheetPath, sheetDoc);
        WriteXml(zip, sheetRelsPath, sheetRels);
        WriteXml(zip, "[Content_Types].xml", types);
    }

    public static int RowsUsedBy(int chartCount) => 2 + chartCount * RowsPerChart;

    // ---------- zip / xml helpers ----------

    private static XDocument? ReadXml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry == null) return null;
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    private static void WriteText(ZipArchive zip, string path, string text)
    {
        zip.GetEntry(path)?.Delete();
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), Utf8);
        w.Write(text);
    }

    private static void WriteXml(ZipArchive zip, string path, XDocument doc)
    {
        zip.GetEntry(path)?.Delete();
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), Utf8);
        doc.Save(w);
    }

    private static void AddOverride(XDocument types, string partName, string contentType)
    {
        var root = types.Root!;
        if (root.Elements(Ct + "Override").Any(e => (string?)e.Attribute("PartName") == partName)) return;
        root.Add(new XElement(Ct + "Override", new XAttribute("PartName", partName), new XAttribute("ContentType", contentType)));
    }

    internal static string FindSheetPath(ZipArchive zip, string sheetName)
    {
        var wb = ReadXml(zip, "xl/workbook.xml") ?? throw new InvalidOperationException("The workbook has no workbook part.");
        var sheet = wb.Root!.Element(Main + "sheets")!.Elements(Main + "sheet")
            .FirstOrDefault(x => (string?)x.Attribute("name") == sheetName)
            ?? throw new InvalidOperationException($"Sheet '{sheetName}' was not found.");
        var rid = (string?)sheet.Attribute(Rel + "id");

        var rels = ReadXml(zip, "xl/_rels/workbook.xml.rels") ?? throw new InvalidOperationException("The workbook has no relationships.");
        var target = rels.Root!.Elements(PkgRel + "Relationship")
            .FirstOrDefault(x => (string?)x.Attribute("Id") == rid)?.Attribute("Target")?.Value
            ?? throw new InvalidOperationException($"Sheet '{sheetName}' has no file.");

        target = target.Replace('\\', '/');
        return target.StartsWith("/") ? target.TrimStart('/') : "xl/" + target;
    }

    // ---------- chart ----------

    private static string Fill(string hex) => $"<a:solidFill><a:srgbClr val=\"{hex}\"/></a:solidFill>";

    private static string BuildChartXml(ExcelChartSpec spec, string dataSheet, int firstRow, int lastRow, int catColumn, IList<string> categories)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        sb.Append("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" ");
        sb.Append("xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
        sb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append("<c:roundedCorners val=\"0\"/>");
        sb.Append("<c:chart>");

        sb.Append("<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"1400\" b=\"1\"/>");
        sb.Append($"<a:t>{Esc(spec.Title)}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>");
        sb.Append("<c:autoTitleDeleted val=\"0\"/>");

        sb.Append("<c:plotArea><c:layout/>");
        sb.Append("<c:lineChart><c:grouping val=\"standard\"/><c:varyColors val=\"0\"/>");
        uint order = 0;
        foreach (var s in spec.Series)
        {
            AppendSeries(sb, s, order, dataSheet, firstRow, lastRow, catColumn, categories);
            order++;
        }
        sb.Append("<c:marker val=\"1\"/><c:axId val=\"111111111\"/><c:axId val=\"222222222\"/></c:lineChart>");

        sb.Append("<c:catAx><c:axId val=\"111111111\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/>");
        sb.Append("<c:axPos val=\"b\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>");
        sb.Append("<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"low\"/>");
        sb.Append("<c:txPr><a:bodyPr rot=\"-2700000\" vert=\"horz\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"800\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>");
        sb.Append("<c:crossAx val=\"222222222\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>");

        sb.Append("<c:valAx><c:axId val=\"222222222\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/>");
        sb.Append("<c:axPos val=\"l\"/><c:majorGridlines/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>");
        sb.Append("<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>");
        sb.Append("<c:crossAx val=\"111111111\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"between\"/></c:valAx>");
        sb.Append("</c:plotArea>");

        sb.Append("<c:legend><c:legendPos val=\"b\"/><c:overlay val=\"0\"/></c:legend>");
        sb.Append("<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/>");
        sb.Append("</c:chart></c:chartSpace>");
        return sb.ToString();
    }

    private static void AppendSeries(StringBuilder sb, ExcelSeriesSpec s, uint order, string dataSheet, int firstRow, int lastRow, int catColumn, IList<string> categories)
    {
        int n = lastRow - firstRow + 1;

        sb.Append($"<c:ser><c:idx val=\"{order}\"/><c:order val=\"{order}\"/><c:tx><c:v>{Esc(s.Name)}</c:v></c:tx>");

        int width = s.ShowMarkers ? 19050 : 15875;
        sb.Append($"<c:spPr><a:ln w=\"{width}\" cap=\"rnd\">{Fill(s.ColorHex)}");
        if (s.Dashed) sb.Append("<a:prstDash val=\"dash\"/>");
        sb.Append("<a:round/></a:ln></c:spPr>");

        if (s.ShowMarkers)
            sb.Append($"<c:marker><c:symbol val=\"circle\"/><c:size val=\"5\"/><c:spPr>{Fill(s.ColorHex)}<a:ln w=\"9525\">{Fill(s.ColorHex)}</a:ln></c:spPr></c:marker>");
        else
            sb.Append("<c:marker><c:symbol val=\"none\"/></c:marker>");

        // mga espesyal na point: labas sa limit (pula) at pagpalit ng cantilever (lila na diamond)
        if (s.ShowMarkers)
        {
            foreach (int i in s.OutIndexes.Union(s.ChangeIndexes).OrderBy(x => x))
            {
                if (i < 0 || i >= n) continue;
                bool change = s.ChangeIndexes.Contains(i);
                bool outside = s.OutIndexes.Contains(i);
                var fill = outside ? "DC2626" : "7C3AED";
                sb.Append($"<c:dPt><c:idx val=\"{i}\"/><c:marker><c:symbol val=\"{(change ? "diamond" : "circle")}\"/>");
                sb.Append($"<c:size val=\"{(change ? 9 : 7)}\"/><c:spPr>{Fill(fill)}<a:ln w=\"9525\">{Fill(fill)}</a:ln></c:spPr></c:marker><c:bubble3D val=\"0\"/></c:dPt>");
            }
        }

        // X axis (petsa at shift)
        sb.Append($"<c:cat><c:strRef><c:f>{Esc(RangeRef(dataSheet, catColumn, firstRow, lastRow))}</c:f><c:strCache><c:ptCount val=\"{n}\"/>");
        for (int i = 0; i < n && i < categories.Count; i++)
            sb.Append($"<c:pt idx=\"{i}\"><c:v>{Esc(categories[i])}</c:v></c:pt>");
        sb.Append("</c:strCache></c:strRef></c:cat>");

        // mga value
        sb.Append($"<c:val><c:numRef><c:f>{Esc(RangeRef(dataSheet, s.Column, firstRow, lastRow))}</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"{n}\"/>");
        for (int i = 0; i < n && i < s.Values.Length; i++)
            if (s.Values[i].HasValue)
                sb.Append($"<c:pt idx=\"{i}\"><c:v>{s.Values[i]!.Value.ToString("R", Inv)}</c:v></c:pt>");
        sb.Append("</c:numCache></c:numRef></c:val>");

        sb.Append("<c:smooth val=\"0\"/></c:ser>");
    }
}
