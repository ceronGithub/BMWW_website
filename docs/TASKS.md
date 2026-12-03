# TASKS

## NEXT
Test ni Ceron sa PC: T01 (1 png kada row + scroll), T03 (Endorsement tab sa Dashboard), T05 (slider_monitor.bat), T21, T22. Pagkatapos, T06 pataas.

## LIST
[~] T01 Endorsement layout: row1 header (1 col) / row2 Reading + Chart (2 cols) /
        row3 Trend + Master trend (2 cols) / row4 footer (1 col). Gayahin ang Lot Monitoring.
        Trend at Master trend: ipakita ang isang png kada parameter (trend_<Param>.png,
        master_trend_<Param>.png; 6 parameter: Mean Offset, Stdev, CV, Slope, Intercept, R2)
        UPDATE (2026-12-03): 1 png kada ROW (1 col) na may scroll bar sa screen. Sa PDF / print walang scroll,
        kaya compact na 2 col (EndorsementCard.MetricColumns / MetricMaxHeight / MetricScroll).
[~] T02 Slider_lapping: full screen (Maximized)
[~] T03 Endorsement sa Dashboard, A-lite (walang bagong BAT; read-only; binabasa ang Server path)
        - Dashboard: bagong tab "Endorsement" (Dashboard\EndorsementTab.*), parehong pahina ng T01
          (naka-link ang EndorsementPage.xaml, EndorsementPage.xaml.cs at EndorsementCard.cs sa Dashboard.csproj)
        - PRINT / EMAIL / Reports folder: pinakabagong Endorsement_*.pdf sa [Server path]\endorsement\ (DashReport)
        - Walang Save PDF sa Dashboard; nasa TDK-TPC pa rin ang auto-save sa palitan ng shift at ang SAVE PDF
        - Shift times: isinusulat ng TDK-TPC sa [Server path]\settings\shift_times.json (ServerShift.cs; sa Save ng
          Settings at sa pagsisimula ng Endorsement tab); binabasa ng Dashboard (DashShift). Walang file = default na oras
[x] T04 Basahin ang improvement.xlsx at ilista ang items (T05 pataas)
[~] T05 Settings: ayusin ang error ng monitor bat (slider_monitor.bat)
        Sanhi (malamang): LF-only ang mga .bat sa repo; ang cmd.exe ay puwedeng pumalpak sa label (goto :found). Ginawang CRLF ang lahat ng .bat,
        may .gitattributes (*.bat text eol=crlf) para hindi bumalik. Hinahanap na rin ng bat ang exe sa publish\ at bin\Release / bin\Debug,
        at ipinapakita ang lahat ng pinaghanapan kapag wala.
[ ] T06 Master unit tab: wala pa ang tab; gawing automatic (Saving at Server path)
[ ] T07 Trend: tiyaking automatic ang trend at master trend; isang png kada parameter
[ ] T08 Trend: option para palitan ang data point (hal. 11/07); kasunod din ang master trend
[ ] T09 Trend at master trend: zoom in/out kada chart
[ ] T10 Trend: gawing dialog ang "records of the day"; alisin ang nasa baba
[ ] T11 Master at Calibration: shift dropdown, automatic ayon sa shift settings
[ ] T12 Master: pagpindot ng Correl, automatic na ang compare vs previous;
        layout ng Correl at Compare = 1 row, 2 cols
[ ] T13 Calibration correl: walang lumalabas na result pagkatapos ng auto calibration correl
[ ] T14 Lot tracking / Lot monitoring: columns (Date, Lot unit, Wafer, Rowbar no., Block,
        Machine name, Receive time, End time, Barcode, Operator, Bar type, Remarks, Status, Tag);
        sariling sub folder sa Saving at Server path (LOT MONITORING)
[ ] T15 Lot tagging: add/remove tag sa Settings; sub folder kada tag-name; 2 modes: ALL / NEW
[ ] T16 Dashboard: gumawa ng desktop shortcut kapag kumpleto na ang path (tulad ng Slider_lapping)
[ ] T17 Dashboard: dagdag na Master unit monitoring
[ ] T18 Dashboard: ihiwalay ang Lot tracking ng bawat machine
[ ] T19 Dashboard Settings: alisin ang Data source (tanong: para saan ito?);
        password sa Games (tingnan kung gumagana na)
[ ] T20 Games: walang laro na kusang magsisimula; kailangang i-click ang START (tingnan kung gumagana na)

[~] T21 Endorsement (TDK-TPC at Dashboard): pindot sa chart (Master chart, Trend, Master trend) = bubukas sa dialog (Ctrl + gulong = zoom,
        double-click = fit, Esc = isara). Nasa EndorsementPage.xaml.cs (Chart_Click), iisang code para sa dalawa.
[~] T22 Trend: sariling subfolder ang Trend at Master trend, sa Saving path at Server path (TrendExport.TrendFolder / MasterTrendFolder):
        [trend]\trend\ = trend_latest.png, trend_<Parameter>.png, [petsa]\trend-....xlsx
        [trend]\master_trend\ = master_trend.xlsx, master_trend.png, master_trend_<Parameter>.png
        Ang mga lumang file sa dating lugar ay kusang inililipat sa susunod na export; hanggang doon, binabasa pa rin ng Endorsement at Dashboard
        ang dating lugar (fallback).

## NOTES (desisyon ni Ceron)
- Focus muna sa Endorsement (T01 hanggang T03).
- T03: opsyon A: ilipat ang buong Endorsement, kasama ang Save PDF, Print at Email. Kailangang bukas ang Dashboard sa palitan ng shift para sa auto-save ng PDF.
- T02: Maximized (hindi borderless).
- T01 at T02: [~] = tapos na ang code, hinihintay ang test ni Ceron sa PC (hindi napatunayan ang build).
- T01: grid ng 6 png kada panel (2 cols x 3 rows); footer = Lot monitoring.
- T01 (2026-12-03): trend at master trend = 1 png kada row na may scroll bar. T03: sumang-ayon sa A-lite ("okay go sa recommendations").
- T03: hindi na kailangang bukas ang Dashboard sa palitan ng shift (ang TDK-TPC ang gumagawa ng PDF).
- T03: hindi napatunayan ang build (walang dotnet sa pinagbuuan). Ang GitHub Actions (publish.yml) ang unang makakapag-check.
- Sheet2 ng xlsx: MWW 1 at MWW 2, "madaming data" (walang detalye pa).
