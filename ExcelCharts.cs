using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using S = DocumentFormat.OpenXml.Spreadsheet;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;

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
/// Ginagawa pagkatapos i-save ng ClosedXML ang file (ClosedXML ay walang chart), gamit ang Open XML SDK
/// na kasama na ng ClosedXML.
/// </summary>
public static class ExcelCharts
{
    private const int RowsPerChart = 24;
    private const int ColumnsPerChart = 16;

    private static string ColLetter(int col)
    {
        string s = "";
        while (col > 0) { int m = (col - 1) % 26; s = (char)('A' + m) + s; col = (col - 1) / 26; }
        return s;
    }

    private static string Range(string sheet, int col, int firstRow, int lastRow) =>
        $"{sheet}!${ColLetter(col)}${firstRow}:${ColLetter(col)}${lastRow}";

    /// <summary>
    /// Maglagay ng mga chart (isang column, pababa) sa sheet na chartSheet. Ang data ay nasa dataSheet,
    /// row firstRow hanggang lastRow; ang X axis ay galing sa catColumn.
    /// </summary>
    public static void AddLineCharts(string xlsxPath, string chartSheet, string dataSheet, int firstRow, int lastRow,
        int catColumn, IList<string> categories, IList<ExcelChartSpec> charts)
    {
        if (lastRow < firstRow || charts.Count == 0) return;

        using var doc = SpreadsheetDocument.Open(xlsxPath, true);
        var wbPart = doc.WorkbookPart ?? throw new InvalidOperationException("The workbook has no workbook part.");
        var sheet = wbPart.Workbook.Sheets!.Elements<S.Sheet>().First(x => x.Name == chartSheet);
        var wsPart = (WorksheetPart)wbPart.GetPartById(sheet.Id!.Value!);

        var drawingsPart = wsPart.AddNewPart<DrawingsPart>();
        drawingsPart.WorksheetDrawing = new Xdr.WorksheetDrawing();
        wsPart.Worksheet.Append(new S.Drawing { Id = wsPart.GetIdOfPart(drawingsPart) });

        for (int i = 0; i < charts.Count; i++)
        {
            var chartPart = drawingsPart.AddNewPart<ChartPart>();
            chartPart.ChartSpace = BuildChartSpace(charts[i], dataSheet, firstRow, lastRow, catColumn, categories);
            chartPart.ChartSpace.Save();

            int row0 = 2 + i * RowsPerChart;                       // 0-based row; row 1 ay para sa paalala
            var anchor = new Xdr.TwoCellAnchor(
                new Xdr.FromMarker(new Xdr.ColumnId("0"), new Xdr.ColumnOffset("0"), new Xdr.RowId(row0.ToString()), new Xdr.RowOffset("0")),
                new Xdr.ToMarker(new Xdr.ColumnId(ColumnsPerChart.ToString()), new Xdr.ColumnOffset("0"),
                    new Xdr.RowId((row0 + RowsPerChart - 1).ToString()), new Xdr.RowOffset("0")),
                new Xdr.GraphicFrame(
                    new Xdr.NonVisualGraphicFrameProperties(
                        new Xdr.NonVisualDrawingProperties { Id = (uint)(i + 2), Name = "Chart " + (i + 1) },
                        new Xdr.NonVisualGraphicFrameDrawingProperties()),
                    new Xdr.Transform(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = 0L, Cy = 0L }),
                    new A.Graphic(new A.GraphicData(new C.ChartReference { Id = drawingsPart.GetIdOfPart(chartPart) })
                        { Uri = "http://schemas.openxmlformats.org/drawingml/2006/chart" })),
                new Xdr.ClientData());
            drawingsPart.WorksheetDrawing.Append(anchor);
        }

        drawingsPart.WorksheetDrawing.Save();
        wsPart.Worksheet.Save();
    }

    public static int RowsUsedBy(int chartCount) => 2 + chartCount * RowsPerChart;

    // ---------- chart ----------

    private static C.ChartSpace BuildChartSpace(ExcelChartSpec spec, string dataSheet, int firstRow, int lastRow, int catColumn, IList<string> categories)
    {
        var lineChart = new C.LineChart(new C.Grouping { Val = C.GroupingValues.Standard }, new C.VaryColors { Val = false });

        uint order = 0;
        foreach (var s in spec.Series)
        {
            lineChart.Append(BuildSeries(s, order, dataSheet, firstRow, lastRow, catColumn, categories));
            order++;
        }

        lineChart.Append(new C.ShowMarker { Val = true });
        lineChart.Append(new C.AxisId { Val = 111111111U });
        lineChart.Append(new C.AxisId { Val = 222222222U });

        var catAxis = new C.CategoryAxis(
            new C.AxisId { Val = 111111111U },
            new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
            new C.Delete { Val = false },
            new C.AxisPosition { Val = C.AxisPositionValues.Bottom },
            new C.NumberingFormat { FormatCode = "General", SourceLinked = true },
            new C.MajorTickMark { Val = C.TickMarkValues.Outside },
            new C.MinorTickMark { Val = C.TickMarkValues.None },
            new C.TickLabelPosition { Val = C.TickLabelPositionValues.Low },
            new C.TextProperties(
                new A.BodyProperties { Rotation = -2700000 },
                new A.ListStyle(),
                new A.Paragraph(new A.ParagraphProperties(new A.DefaultRunProperties { FontSize = 800 }), new A.EndParagraphRunProperties { Language = "en-US" })),
            new C.CrossingAxis { Val = 222222222U },
            new C.Crosses { Val = C.CrossesValues.AutoZero },
            new C.AutoLabeled { Val = true },
            new C.LabelAlignment { Val = C.LabelAlignmentValues.Center },
            new C.LabelOffset { Val = (ushort)100 },
            new C.NoMultiLevelLabels { Val = false });

        var valAxis = new C.ValueAxis(
            new C.AxisId { Val = 222222222U },
            new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
            new C.Delete { Val = false },
            new C.AxisPosition { Val = C.AxisPositionValues.Left },
            new C.MajorGridlines(),
            new C.NumberingFormat { FormatCode = "General", SourceLinked = true },
            new C.MajorTickMark { Val = C.TickMarkValues.Outside },
            new C.MinorTickMark { Val = C.TickMarkValues.None },
            new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo },
            new C.CrossingAxis { Val = 111111111U },
            new C.Crosses { Val = C.CrossesValues.AutoZero },
            new C.CrossBetween { Val = C.CrossBetweenValues.Between });

        var chart = new C.Chart(
            new C.Title(
                new C.ChartText(new C.RichText(
                    new A.BodyProperties(), new A.ListStyle(),
                    new A.Paragraph(new A.Run(new A.RunProperties { Language = "en-US", FontSize = 1400, Bold = true }, new A.Text(spec.Title))))),
                new C.Overlay { Val = false }),
            new C.AutoTitleDeleted { Val = false },
            new C.PlotArea(new C.Layout(), lineChart, catAxis, valAxis),
            new C.Legend(new C.LegendPosition { Val = C.LegendPositionValues.Bottom }, new C.Overlay { Val = false }),
            new C.PlotVisibleOnly { Val = true },
            new C.DisplayBlanksAs { Val = C.DisplayBlanksAsValues.Gap });

        var space = new C.ChartSpace();
        space.Append(new C.RoundedCorners { Val = false });
        space.Append(chart);
        return space;
    }

    private static C.LineChartSeries BuildSeries(ExcelSeriesSpec s, uint order, string dataSheet, int firstRow, int lastRow, int catColumn, IList<string> categories)
    {
        int n = lastRow - firstRow + 1;

        var line = new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = s.ColorHex })) { Width = s.ShowMarkers ? 19050 : 15875 };
        if (s.Dashed) line.Append(new A.PresetDash { Val = A.PresetLineDashValues.Dash });

        var series = new C.LineChartSeries(
            new C.Index { Val = order },
            new C.Order { Val = order },
            new C.SeriesText(new C.NumericValue(s.Name)),
            new C.ChartShapeProperties(line));

        series.Append(new C.Marker(
            new C.Symbol { Val = s.ShowMarkers ? C.MarkerStyleValues.Circle : C.MarkerStyleValues.None },
            new C.Size { Val = 5 },
            new C.ChartShapeProperties(new A.SolidFill(new A.RgbColorModelHex { Val = s.ColorHex }))));

        // mga espesyal na point: labas sa limit (pula) at pagpalit ng cantilever (lila na diamond)
        if (s.ShowMarkers)
        {
            foreach (int i in s.OutIndexes.Union(s.ChangeIndexes).OrderBy(x => x))
            {
                bool change = s.ChangeIndexes.Contains(i);
                bool outside = s.OutIndexes.Contains(i);
                var fill = outside ? "DC2626" : "7C3AED";
                series.Append(new C.DataPoint(
                    new C.Index { Val = (uint)i },
                    new C.Marker(
                        new C.Symbol { Val = change ? C.MarkerStyleValues.Diamond : C.MarkerStyleValues.Circle },
                        new C.Size { Val = (byte)(change ? 9 : 7) },
                        new C.ChartShapeProperties(new A.SolidFill(new A.RgbColorModelHex { Val = fill })))));
            }
        }

        // X axis (petsa at shift)
        var catCache = new C.StringCache(new C.PointCount { Val = (uint)n });
        for (int i = 0; i < n && i < categories.Count; i++)
            catCache.Append(new C.StringPoint(new C.NumericValue(categories[i])) { Index = (uint)i });
        series.Append(new C.CategoryAxisData(new C.StringReference(new C.Formula(Range(dataSheet, catColumn, firstRow, lastRow)), catCache)));

        // mga value
        var numCache = new C.NumberingCache(new C.FormatCode("General"), new C.PointCount { Val = (uint)n });
        for (int i = 0; i < n && i < s.Values.Length; i++)
            if (s.Values[i].HasValue)
                numCache.Append(new C.NumericPoint(new C.NumericValue(s.Values[i]!.Value.ToString("R", CultureInfo.InvariantCulture))) { Index = (uint)i });
        series.Append(new C.Values(new C.NumberReference(new C.Formula(Range(dataSheet, s.Column, firstRow, lastRow)), numCache)));

        series.Append(new C.Smooth { Val = false });
        return series;
    }
}
