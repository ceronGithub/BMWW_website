TDK-TPC Dashboard (read-only)
=============================
Hiwalay na WPF project sa loob ng Slider_lapping.sln. Binabasa lang ang SERVER PATH; ang tanging isinusulat doon ay ang lock file ng password ng Games (settings\games_password.lock).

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
  - CLO1A                : mga file na ipinasa ng clo1a_sync (MACHINE, SENT BY). Sa ibaba: MASTER correlation - ang MASTER file (hal. 12061AP07M1, RES values) ay iniuugnay sa CLO1A Master preparation (DELTA_H, bawat position);
                           X = Master, Y = Actual, R2 / Slope / Intercept, kulay Green / Yellow / Red kada point, PASS / WARNING / FAIL ayon sa R2 (0.99 / 0.97, kapareho ng slider lapping). Saturated (Max / Min ng header) at spike ay Red at hindi kasama sa regression.
                           OPEN FILE / OPEN FOLDER = buksan ang MASTER file. Binabasa ng clo1a_reader.bat ang MASTER ng huling 3 petsa kada machine papunta sa lokal na kopya.

Bookmark : taas pababa: CYCLE, BSL, CLO1A, BMWW, QST. Bawat isa ay may sariling panel at view. Ang BMWW ang dashboard; ang iba ay placeholder pa ("Nothing here yet.").
           Pindot sa bookmark = lilipat sa view niya at lalabas ang panel; pindot ulit = bukas / sara ang panel; pindot sa BMWW = balik sa dashboard.
Layout   : isa na lang (Classic + Dark Console theme); nakatago ang button na nagpapalit ng layout.
Settings : Settings... button. Server path at Games.
           %APPDATA%\Dashboard\dashboard_settings.json  (kung blangko ang Server path, kinukuha ang nasa Monitor ng TDK-TPC)
Reader   : INALIS na ang Data source at ang dashboard_reader.bat. Kung may PC na naka-install pa ang reader (Windows Startup), patakbuhin ang
           lumang dashboard_reader.bat > [2] Uninstall bago mag-update, o burahin ang "TDK-TPC Dashboard Reader.vbs" sa shell:startup.
Server reader (BA313): dashboard_server_reader.bat + dashboard_server_reader.ps1 (katabi ng exe). Menu: Install / Uninstall / Start / Stop / Status / Watch live (kapareho ng machine_status_detector.bat ng Slider_lapping).
           Tuloy-tuloy nitong binabasa ang Server path (background, read-only) at kinokopya ang maliliit na file na kailangan ng Dashboard sa %APPDATA%\Dashboard\ServerCache (status, ongoing, lot, master unit, huling Master / Calibration xlsx at png, trend, shift_times).
           Ang Dashboard ang lokal na kopya na lang ang binabasa, kaya hindi na nagla-lag o nag-e-error ang window kapag mabagal o putol ang network.
           Indication sa header: "Reader running" (berde) o "Reader NOT running" / "Reader not installed" (pula; pindot = bubukas ang BAT menu). Kapag hindi tumatakbo, direkta pa ring binabasa ang server (tulad ng dati) at maaaring mag-lag.
           Heartbeat / status / log: %APPDATA%\Dashboard\ServerReader\ (heartbeat.txt, status.json, reader.log). Ang pag-install ay isang beses lang kada PC na ginagamitan ng Dashboard.
Games    : may password. Naka-save sa Server path, sa naka-lock na file: [Server path]\settings\games_password.lock (naka-encrypt gamit ang lock password).
           Default na password ng Games: CeronMatthewCalsena@123456789 (kusang ginagawa ng Dashboard ang lock file kapag wala pa).
           Walang palitan ng password sa Dashboard: ang Slider_lapping (TDK-TPC) Settings lang ang makakapagpalit ng Games password at ng lock password (hinihingi ang lock password).
           Hinihingi tuwing bubuksan ang Games. Walang laro na kusang tumatakbo: kailangan i-click ang START sa bawat laro (pati pagkatapos ng game over). Humihinto ang Snake kapag umalis ang user sa window.
Dashboard: isang tab na "Dashboard" ang Machines, Master & Calibration at Trend (sub-tabs sa loob). Sidebar: Dashboard, Lot tracking, Endorsement.
Log      : %APPDATA%\Dashboard\dashboard.log
Design   : ginagamit ang ..\Theme.xaml ng TDK-TPC (naka-link, hindi kinopya).
Run      : dotnet run --project Dashboard\Dashboard.csproj   (o buksan ang Slider_lapping.sln sa Visual Studio, startup project = Dashboard)
