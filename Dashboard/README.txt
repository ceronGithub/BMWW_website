BMWW Dashboard (read-only)
=============================
Hiwalay na WPF project sa loob ng BMWW.sln. Binabasa lang ang SERVER PATH; ang tanging isinusulat doon ay ang lock file ng password ng Games (settings\games_password.lock).

Ipinapakita:
  - Machines             : OPERATIONAL / UNDER-MAINT, reason, fail count, huling Master at Calibration
                           (sender\[PC]\[Sender]\machine_status\machine_status.json)
  - Master & Calibration : pinakabagong .xlsx ng Correlation\Master at Correlation\Calibration
                           (Status, Record, Shift, R Square, Slope, Intercept, AVG, at readings table)
  - Endorsement          : parehong pahina ng Endorsement tab ng BMWW (isang tab kada machine; trend at master trend = 1 png kada row, may scroll bar).
                           Read-only. Ang shift ay galing sa [Server path]\settings\shift_times.json (isinusulat ng BMWW; kung wala pa, default na oras).
                           PRINT / EMAIL / Reports folder: pinakabagong Endorsement_*.pdf sa [Server path]\endorsement\ (gawa ng BMWW sa palitan ng shift o Create Report).
                           Walang Save PDF dito, at hindi na kailangang bukas ang Dashboard sa palitan ng shift.
  - Lot tracking         : rows ng lot_tracking\lot_tracking.json ng lahat ng machine (filter: All / ONGOING / DONE)
  - CLO1A                : mga file na ipinasa ng clo1a_sync (MACHINE, SENT BY). Sa ibaba: MASTER correlation - ang MASTER file (hal. 12061AP07M1, RES values) ay iniuugnay sa CLO1A Master preparation (DELTA_H, bawat position);
                           X = Master, Y = Actual, R2 / Slope / Intercept, kulay Green / Yellow / Red kada point, PASS / WARNING / FAIL ayon sa R2 (0.99 / 0.97, kapareho ng BMWW). Saturated (Max / Min ng header) at spike ay Red at hindi kasama sa regression.
                           OPEN FILE / OPEN FOLDER = buksan ang MASTER file. Binabasa ng CLO1A_server_reader.bat ang MASTER ng huling 3 petsa kada machine papunta sa lokal na kopya.

Bookmark : taas pababa: CYCLE, BSL, CLO1A, BMWW, QST. Bawat isa ay may sariling panel at view. Ang BMWW ang dashboard; ang iba ay placeholder pa ("Nothing here yet.").
           Pindot sa bookmark = lilipat sa view niya at lalabas ang panel; pindot ulit = bukas / sara ang panel; pindot sa BMWW = balik sa dashboard.
Layout   : isa na lang (Classic + Dark Console theme); nakatago ang button na nagpapalit ng layout.
Settings : Settings... button. Server path at Games.
           %APPDATA%\Dashboard\dashboard_settings.json  (kung blangko ang Server path, kinukuha ang nasa Monitor ng BMWW)
Reader   : INALIS na ang Data source at ang dashboard_reader.bat. Kung may PC na naka-install pa ang reader (Windows Startup), patakbuhin ang
           lumang dashboard_reader.bat > [2] Uninstall bago mag-update, o burahin ang "BMWW Dashboard Reader.vbs" sa shell:startup.
Server reader (BA313): BMWW_server_reader.bat + BMWW_server_reader.ps1 (katabi ng exe). Menu: Install / Uninstall / Start / Stop / Status / Watch live (kapareho ng machine_status_detector.bat ng BMWW).
           Tuloy-tuloy nitong binabasa ang Server path (background, read-only) at kinokopya ang maliliit na file na kailangan ng Dashboard sa %APPDATA%\Dashboard\ServerCache (status, ongoing, lot, master unit, huling Master / Calibration xlsx at png, trend, shift_times).
           Ang Dashboard ang lokal na kopya na lang ang binabasa, kaya hindi na nagla-lag o nag-e-error ang window kapag mabagal o putol ang network.
           Indication sa header: "Reader running" (berde) o "Reader NOT running" / "Reader not installed" (pula; pindot = bubukas ang BAT menu). Kapag hindi tumatakbo, direkta pa ring binabasa ang server (tulad ng dati) at maaaring mag-lag.
           Heartbeat / status / log: %APPDATA%\Dashboard\ServerReader\ (heartbeat.txt, status.json, reader.log). Ang pag-install ay isang beses lang kada PC na ginagamitan ng Dashboard.
Games    : may password. Naka-save sa Server path, sa naka-lock na file: [Server path]\settings\games_password.lock (naka-encrypt gamit ang lock password).
           Default na password ng Games: CeronMatthewCalsena@123456789 (kusang ginagawa ng Dashboard ang lock file kapag wala pa).
           Walang palitan ng password sa Dashboard: ang BMWW Settings lang ang makakapagpalit ng Games password at ng lock password (hinihingi ang lock password).
           Hinihingi tuwing bubuksan ang Games. Walang laro na kusang tumatakbo: kailangan i-click ang START sa bawat laro (pati pagkatapos ng game over). Humihinto ang Snake kapag umalis ang user sa window.
Dashboard: isang tab na "Dashboard" ang Machines, Master & Calibration at Trend (sub-tabs sa loob). Sidebar: Dashboard, Lot tracking, Endorsement.
Desktop  : (DC-01) kusang ginagawa at ina-update ng Dashboard ang Desktop\all_machines_lot_monitoring.xlsx: lahat ng measured (hindi ONGOING) lot ng lahat ng machine; pinakabagong petsa sa itaas, bawat machine magkakasama, merge ang DATE / WAFER / MACHINE / OPERATOR.
           Sumusulat lang kapag may nagbago (hindi mas madalas sa 60 segundo); kapag bukas sa Excel, nilalaktawan at susubukan ulit. Patayin: "DesktopLotCopy": false sa %APPDATA%\Dashboard\dashboard_settings.json.
Focus    : (FOCUS-01) Settings > About and Paths > Focus (BMWW at CLO1A Settings): Off / Focus only on BMWW / Focus only on CLO1A. Kapag may bagong ongoing measurement (BMWW o CLO1A), lilipat ang Dashboard sa napiling bookmark (CLO1A = Dashboard item) at hindi na lilipat ng tab sa BMWW kapag naka-CLO1A. Puwede pa ring pumunta sa ibang bookmark ang user.
           Ang CLO1A ongoing ay tinitingnan kada 15 segundo sa lokal na kopya ng CLO1A_server_reader (kailangang tumatakbo ang reader). Naka-save sa dashboard_settings.json ("Focus").
Lot track.: (LOT-LAYOUT-01) CLO1A > Lot tracking ay kapareho na ng layout ng BMWW > Lot tracking: filter bar (Machine, Status, Date, Shift, Search wafer, bilang), KPI cards (LOTS / ONGOING / DONE / NEEDS ATTENTION),
           sub-tabs Rowbar (board ONGOING | DONE | NEEDS ATTENTION, o TABLE VIEW; click ang card / double-click ang row = detalye) at Per shift (card kada petsa at shift). Read-only; hindi ginalaw ang pagbasa ng DAT.
Log      : %APPDATA%\Dashboard\dashboard.log
Design   : ginagamit ang ..\Theme.xaml ng BMWW (naka-link, hindi kinopya).
Run      : dotnet run --project Dashboard\Dashboard.csproj   (o buksan ang BMWW.sln sa Visual Studio, startup project = Dashboard)

VIEWER PC (VW-01 hanggang VW-04): ang PC na may Server path at WALANG Saving path ay VIEWER (nanonood lang). Ang PC na may Saving path ay MAIN PC.
  Badge     : "VIEWER PC (read only)" sa header ng BMWW at ng CLO1A. May card din sa Settings > About and Paths (VIEWER o MAIN PC, at ang mga hakbang).
  Hindi gagawin ng viewer: Desktop\all_machines_lot_monitoring.xlsx (DesktopLotCopy), kusang sulat sa group Excel sa Server (GroupExcelPatch), kopya sa Saving path, at lahat ng edit
           (group rename / title / add / remove, operator, bar type, tag, remarks, shift notes, Targeting, wafer limits). Ang CLO1A ay hindi nagko-correlate sa viewer: binabasa lang ang resulta sa Server.
  Setup ng BMWW Dashboard (viewer):
           1. Ilagay o i-update ang BMWW-Dashboard.exe sa PC.
           2. Settings... > About and Paths > Server path: Browse, piliin ang folder na may "sender" folder sa loob. Save.
           3. Iwanang BLANGKO ang Saving path at Receiver path.
           4. Optional: Settings > BAT files > Server reader (BAT) > Open BAT > [1] Install (BMWW_server_reader.bat). Lokal na kopya sa %APPDATA%\Dashboard\ServerCache para hindi mag-lag.
           5. Tingnan: "Reader running" (berde) sa header at may machine sa tab na Machines; may badge na VIEWER PC (read only).
  Setup ng Dashboard CLO1A (viewer):
           1. Gawin ang hakbang 1 hanggang 3 sa itaas (ang Server path ng CLO1A ay sumusunod sa Dashboard Settings kapag blangko).
           2. Dapat BLANGKO ang CLO1A Saving path: CLO1A bookmark > Settings > Saving path (CLO1A), burahin ang laman, Save.
           3. Huwag mag-upload ng master standard. Huwag i-install ang CLO1A.exe, clo1a_sync.bat, clo1a_status_detector.bat at CLO1A_auto_correlate.bat (kung naka-install na, i-Uninstall sa menu ng BAT).
           4. Optional: CLO1A_server_reader.bat (kailangan lang para sa Focus sa CLO1A ongoing).
           5. Tingnan: CLO1A > About machine/s ay nagpapakita ng huling correlation, 3 chart, at "Server copy from [PC]". Ang machine card ay may Running / Stopped, huling naipasa at Last R2.
  Kailangan sa MAIN PC ng CLO1A para may makita ang viewer: naka-set ang CLO1A Saving path at na-upload ang master standard; tumatakbo ang Dashboard CLO1A o ang CLO1A_auto_correlate.bat; naka-set ang Server path (sa CLO1A.exe at sa Dashboard);
           naka-restart ang clo1a_sync at clo1a_status_detector pagkatapos ng update. Ang main PC ang kumokopya ng master_standard, correlation, settings, sync.log at status.txt sa [Server]\CLO1A\_saving\[PC]\.
  BABALA   : ang PC na may Dashboard na walang Saving path ay viewer (read-only) na. Ang PC na dapat makapag-edit ay kailangang magtakda ng Saving path (main PC).
