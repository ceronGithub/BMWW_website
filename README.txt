TDK-TPC Dashboard (read-only)
=============================
Hiwalay na WPF project sa loob ng Slider_lapping.sln. Binabasa lang ang SERVER PATH; walang sinusulat o binabago doon.

Ipinapakita:
  - Machines             : OPERATIONAL / UNDER-MAINT, reason, fail count, huling Master at Calibration
                           (sender\[PC]\[Sender]\machine_status\machine_status.json)
  - Master & Calibration : pinakabagong .xlsx ng Correlation\Master at Correlation\Calibration
                           (Status, Record, Shift, R Square, Slope, Intercept, AVG, at readings table)
  - Lot tracking         : rows ng lot_tracking\lot_tracking.json ng lahat ng machine (filter: All / ONGOING / DONE)

  - Data source          : ang binabasa ng dashboard_reader.bat (mga run: [BARCODE]_[yyMMddHHmmss].csv at ..._Time.csv;
                           _Time = DONE, wala = ONGOING; Average = L18, L19, L20 ng data file), may status ng reader (Running / Not running / Not installed)

Settings : Settings... button. Server path, Data source, reader interval, lookback days.
           %APPDATA%\Dashboard\dashboard_settings.json  (kung blangko ang Server path, kinukuha ang nasa Monitor ng TDK-TPC)
Reader   : dashboard_reader.bat (menu: Install / Uninstall / Start / Stop / Status / Watch live) + dashboard_reader.ps1, katabi ng exe.
           Tuloy-tuloy na binabasa ang Data source at isinusulat ang %APPDATA%\Dashboard\Reader\feed.json (+ heartbeat.txt, reader.log).
           Binabasa lang nito ang Data source; hindi nagsusulat o nagbubura doon. Ang "Open reader" button sa tab ay nagbubukas ng menu.
Games    : may password (Settings > Games > Create/Change password; hash lang ang sine-save, sa dashboard_settings.json ng PC). Hinihingi tuwing bubuksan ang Games.
           Walang laro na kusang tumatakbo: kailangan i-click ang START sa bawat laro (pati pagkatapos ng game over). Humihinto ang Snake kapag umalis ang user sa window.
Log      : %APPDATA%\Dashboard\dashboard.log
Design   : ginagamit ang ..\Theme.xaml ng TDK-TPC (naka-link, hindi kinopya).
Run      : dotnet run --project Dashboard\Dashboard.csproj   (o buksan ang Slider_lapping.sln sa Visual Studio, startup project = Dashboard)
