# TASKS

## NEXT
T03 - Ilipat ang Endorsement sa Dashboard (opsyon A: kasama ang Save PDF, Print, Email)

## LIST
[~] T01 Endorsement layout: row1 header (1 col) / row2 Reading + Chart (2 cols) /
        row3 Trend + Master trend (2 cols) / row4 footer (1 col). Gayahin ang Lot Monitoring.
        Trend at Master trend: ipakita ang isang png kada parameter (trend_<Param>.png,
        master_trend_<Param>.png; 6 parameter: Mean Offset, Stdev, CV, Slope, Intercept, R2)
[~] T02 Slider_lapping: full screen (Maximized)
[ ] T03 Ilipat ang Endorsement sa Dashboard (walang bagong BAT; binabasa ang Server path)
[x] T04 Basahin ang improvement.xlsx at ilista ang items (T05 pataas)
[ ] T05 Settings: ayusin ang error ng monitor bat (slider_monitor.bat)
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

## NOTES (desisyon ni Ceron)
- Focus muna sa Endorsement (T01 hanggang T03).
- T03: opsyon A: ilipat ang buong Endorsement, kasama ang Save PDF, Print at Email. Kailangang bukas ang Dashboard sa palitan ng shift para sa auto-save ng PDF.
- T02: Maximized (hindi borderless).
- T01 at T02: [~] = tapos na ang code, hinihintay ang test ni Ceron sa PC (hindi napatunayan ang build).
- T01: grid ng 6 png kada panel (2 cols x 3 rows); footer = Lot monitoring.
- Sheet2 ng xlsx: MWW 1 at MWW 2, "madaming data" (walang detalye pa).
