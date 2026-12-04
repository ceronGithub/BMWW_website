TDK-TPC Dashboard (read-only)
=============================
Hiwalay na WPF project sa loob ng Slider_lapping.sln. Binabasa lang ang SERVER PATH; walang sinusulat o binabago doon.

Ipinapakita:
  - Machines             : OPERATIONAL / UNDER-MAINT, reason, fail count, huling Master at Calibration
                           (sender\[PC]\[Sender]\machine_status\machine_status.json)
  - Master & Calibration : pinakabagong .xlsx ng Correlation\Master at Correlation\Calibration
                           (Status, Record, Shift, R Square, Slope, Intercept, AVG, at readings table)
  - Endorsement          : parehong pahina ng Endorsement tab ng TDK-TPC (isang tab kada machine; trend at master trend = 1 png kada row, may scroll bar).
                           Read-only. Ang shift ay galing sa [Server path]\settings\shift_times.json (isinusulat ng TDK-TPC; kung wala pa, default na oras).
                           PRINT / EMAIL / Reports folder: pinakabagong Endorsement_*.pdf sa [Server path]\endorsement\ (gawa ng TDK-TPC sa palitan ng shift o Create Report).
                           Walang Save PDF dito, at hindi na kailangang bukas ang Dashboard sa palitan ng shift.
  - Lot tracking         : rows ng lot_tracking\lot_tracking.json ng lahat ng machine (filter: All / ONGOING / DONE)

  - Data source          : ang binabasa ng dashboard_reader.bat (mga run: [BARCODE]_[yyMMddHHmmss].csv at ..._Time.csv;
                           _Time = DONE, wala = ONGOING; Average = L18, L19, L20 ng data file), may status ng reader (Running / Not running / Not installed)

Bookmark : taas pababa: CYCLE, BSL, CLO1A, BMWW, QST. Bawat isa ay may sariling panel at view. Ang BMWW ang dashboard; ang iba ay placeholder pa ("Nothing here yet.").
           Pindot sa bookmark = lilipat sa view niya at lalabas ang panel; pindot ulit = bukas / sara ang panel; pindot sa BMWW = balik sa dashboard.
Layout   : "Layout" button sa sidebar (sa itaas ng Games) - paikot: Classic (dati) > Compact Bar > Right Panel > Hero Banner > Tab Strip > Dark Console.
           Hindi nagagalaw ang BMWW sliding bar. Naka-save ang napili sa dashboard_settings.json (Layout).
Settings : Settings... button. Server path, Data source, reader interval, lookback days.
           %APPDATA%\Dashboard\dashboard_settings.json  (kung blangko ang Server path, kinukuha ang nasa Monitor ng TDK-TPC)
Reader   : dashboard_reader.bat (menu: Install / Uninstall / Start / Stop / Status / Watch live / How to use) + dashboard_reader.ps1, katabi ng exe.
           Tuloy-tuloy na binabasa ang Data source at isinusulat ang %APPDATA%\Dashboard\Reader\feed.json (+ heartbeat.txt, reader.log).
           Binabasa lang nito ang Data source; hindi nagsusulat o nagbubura doon. Ang "Open reader" button sa tab ay nagbubukas ng menu.
Games    : may password: ang Windows (SINET) password ng user na naka-login sa PC; walang sine-save (ang Windows ang nagbe-verify). Hinihingi tuwing bubuksan ang Games.
           Walang laro na kusang tumatakbo: kailangan i-click ang START sa bawat laro (pati pagkatapos ng game over). Humihinto ang Snake kapag umalis ang user sa window.
Dashboard: isang tab na "Dashboard" ang Machines, Master & Calibration at Trend (sub-tabs sa loob). Sidebar: Dashboard, Lot tracking, Endorsement, Data source.
Log      : %APPDATA%\Dashboard\dashboard.log
Design   : ginagamit ang ..\Theme.xaml ng TDK-TPC (naka-link, hindi kinopya).
Run      : dotnet run --project Dashboard\Dashboard.csproj   (o buksan ang Slider_lapping.sln sa Visual Studio, startup project = Dashboard)
