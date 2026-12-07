# CHARTS AUDIT (2026-12-07, slider_lapping)

Deep check ng lahat ng chart sa repo (TDK-TPC at Dashboard). Walang binago sa design; ang ginawa lang ay ang dalawang nakalistang GAP sa ibaba.
HINDI PA NA-BUILD / NA-TEST sa Windows (walang dotnet sa pinagbuuan).

## Paano iginuguhit ang mga chart
Lahat ay hand-drawn sa WPF `Canvas` (walang chart package; ang tanging NuGet ay ClosedXML). Ang animation ay "wipe replay": ina-animate ang Clip ng canvas
mula kaliwa pakanan (1.6 s) kapag lumabas ang chart at inuulit kada 60 segundo habang nakikita ang page. Hindi ito tuloy-tuloy na pagpasok ng bagong point.

## Listahan
| Chart | File | Animation |
|---|---|---|
| Trend at Master trend (TDK-TPC) | TrendCharts.cs, TrendView.xaml.cs | OO (ChartAnimator) |
| Master at Calibration: Correl scatter, Diff vs Master, Repeatability | MasterCharts.cs, MasterView.xaml.cs, CalibrationView.xaml.cs | OO (ChartAnimator) |
| Master Unit AVERAGE TREND | MasterUnitChart.cs, MasterUnitView.xaml.cs | OO (ChartAnimator) |
| Dashboard Trend at Master trend (native) | Dashboard\DashTrendChart.cs | OO (DashChartAnimator) |
| Dashboard wafer / group chart | Dashboard\WaferLimits.cs (WaferLimitUi.BuildChart) | GAP: dating WALA -> AYOS na (S5-06) |
| Dashboard Per shift lane chart | Dashboard\ShiftLaneChart.cs | GAP: dating WALA -> AYOS na (S5-06) |
| Excel chart sa trend xlsx | ExcelCharts.cs (TrendExport) | HINDI MAAANIMATE (static na Excel chart) |

## Ginawa (S5-06)
- WaferLimits.cs: Tag = DashChartAnimator.ChartTag ang canvas; `host.Loaded` > DashChartAnimator.Replay(host).
- ShiftLaneChart.cs: Tag ang overview at lanes canvas; `host.Loaded` > DashChartAnimator.Replay(host).
- Dashboard\MainWindow.xaml.cs: DashChartAnimator.Attach(LotPageScroll) = replay kada 60 segundo habang bukas ang Lot tracking.
- Walang bagong package; walang ginalaw na design, data o export.

## HINDI ginawa: tunay na "live" chart (LiveCharts2 / ScottPlot / OxyPlot)
Opsyon: LiveChartsCore.SkiaSharpView.WPF (pinakamalapit sa gumuguhit na linya at lumalabas na points). Hindi ginawa dahil:
1. Ang parehong Canvas drawing ay ginagamit din sa PNG export (MasterCharts.ToPng) para sa Endorsement, PDF at Dashboard images; kailangang gawing muli ang export.
2. Maraming custom na feature na ililipat isa-isa: cantilever change line, zoom, barcode tints, tooltip, limit lines.
3. Hindi ma-build / ma-test dito, at ayaw ni Ceron na galawin ang existing code maliban kung kailangan.
Mungkahi: PILOT muna sa isang chart (hal. Master Unit AVERAGE TREND). Kapag gumana, saka lang ang iba. Hinihintay ang "sige" ni Ceron.
