CLO1A  (project: CLO1A\CLO1A.csproj, nasa BMWW.sln)
=====================================================================
ANO ITO
  CLO1A.exe        Machine name + 6 paths: PTR, FS, PROFILE, MASTER, CLO1A, SERVER. Blangko ang source = hindi babasahin.
  clo1a_sync.bat   Install / Uninstall / Start / Stop / Status / Help (kapareho ng machine_status_detector.bat). Nakalagay katabi ng CLO1A.exe.
  clo1a_sync.ps1   Ang tuloy-tuloy na bumabasa ng mga path na may laman at nagpapasa ng bawat bago o nabagong file sa SERVER.
  Dashboard        Bagong tab na CLO1A (Dashboard\Clo1aPage.cs): MACHINE at SENT BY (PC) ng bawat naipasang file.

SETUP (kada PC na magpapasa)
  1. Buksan ang CLO1A.exe, i-paste ang mga path, Save.
  2. Open sync menu > [1] Install. Magsisimula ito agad (hidden) at sa bawat Windows login.
  3. Uninstall: ang parehong menu > [2].

SAVING PATH (bago)
  Sa CLO1A.exe, may card na SAVING PATH. Ang USER ang nagse-set. Dito sine-save at ina-update ni CLO1A ang LAHAT ng sarili niyang file:
    settings\CLO1A_settings.json (Machine name + lahat ng path) at settings\update.cfg (kopya ng Update path / Folder name / Scan), sent_state.txt, sync.log, heartbeat.txt.
  SETTINGS SUBFOLDER: lahat ng settings ay nasa [Saving path]\settings. Kapag wala pa ang subfolder, gagawin ito sa unang Save (kasama ang CLO1A_settings.json).
    CHECKER: kapag nagpalit ng Saving path sa CLO1A.exe, titingnan kung may settings na doon. Meron = ilo-load ang mga value sa form (itatanong muna kung may tinype ka na); wala pa = gagawin sa Save; sira ang file = papalitan ng Save.
    Kapag meron na, ia-update lang ang file (hindi nawawala ang mga key na hindi kilala ng bersyon). Ang lumang CLO1A_settings.json na direkta sa Saving path ay binabasa pa rin hangga't wala pa ang bago, at inililipat sa settings subfolder sa susunod na Save.
  Blangko = default na %APPDATA%\CLO1A. Kapag nagpalit at nag-Save: kokopyahin ang mga file sa bagong folder (hindi ino-overwrite ang nandoon na, hindi binubura ang luma),
  at ang clo1a_sync.bat / clo1a_sync.ps1 ay kusang susunod sa bagong folder (tuwing 2 segundo, walang restart).
  Ang maliit na pointer file lang na saving_path.txt ang laging nasa %APPDATA%\CLO1A (para malaman kung nasaan ang Saving path).
  Hindi nalilipat: ang CLO1A Sync.vbs sa Windows Startup (kailangan doon ng Windows), ang orihinal na update.cfg sa %AppData%\BMWW-Update (shared ng BMWW / Dashboard), at ang _log / _status sa SERVER.
  Kapag hindi maabot ang Saving path (hal. network drive na patay), gagamitin pansamantala ang huling settings na nabasa ng clo1a_sync.

STATUS DETECTOR (clo1a_status_detector.bat + .ps1, katabi ng CLO1A.exe)
  Install / Uninstall / Start / Stop / Status / Watch live, kapareho ng clo1a_sync.bat. Sa CLO1A.exe: card na "Status detector" (Open BAT / Install BAT).
  Kada 5 segundo: tinitingnan ang heartbeat.txt ng clo1a_sync sa Saving path. Wala pang 60 segundo ang tanda = Running; kung hindi = Stopped. Tinitingnan din kung bukas ang CLO1A.exe.
  Isinusulat: <Saving path>\status.txt, detector_heartbeat.txt, detector.log (lahat nasa Saving path) at <Server>\CLO1A\_status\<PC>.detect.txt (kapag nagbago, o kada 15 segundo).
  Dashboard > CLO1A tab: sa listahan ng sender PC, ang detector na ang nagsasabi ng running / stopped (kapag sariwa ang ulat, wala pang 60 segundo). Kung patay ang detector, ang dating heartbeat ng sender ang gamit (running / offline).
  Read-only ito sa sources at sa mga naipasang file. Sumusunod din sa Saving path (tuwing cycle).

MGA PATH
  Puwedeng folder o isang file ang bawat path. Kada 2 segundo ini-scan ang lahat ng path na may laman.
  PTR, FS    Folder na naglalaman ng year folders. Kusang kinukuha ang pinakabagong Year\Month folder (ayon sa date modified).
  PROFILE    Folder mismo lang (walang subfolder).
  MASTER     C:\CLO1A2\dat  (folder mismo lang)
  CLO1A      C:\CLO1A2\dat\ALL FOLDER  (kasama ang subfolders)
  SERVER     Dito pupunta ang lahat.

SERVER LAYOUT
  <Server>\CLO1A\<Machine name>\PTR | FS | PROFILE | MASTER | CLO1A \ <yyyy-MM-dd> \ ...   ang mga file: lahat nasa loob ng folder ng machine, tapos kind, tapos date folder (petsa ng file, date modified)
    Hal.  <Server>\CLO1A\AP07\MASTER\2026-12-08\12061AP07M1.DAT
          (sa CLO1A path, nananatili ang mga subfolder sa loob ng date folder)
  <Server>\CLO1A\_log\<PC>.csv                                 ano ang naipasa, kailan, MACHINE, at SENT BY (binabasa ng Dashboard)
  <Server>\CLO1A\_status\<PC>.txt                              heartbeat ng sender (para makita kung tumatakbo pa)
  <Server>\CLO1A\_saving\<PC>\                                 SRV-02: kopya ng Saving path ng main PC na ito (Saving -> Server lang, walang binubura sa Server):
      settings\CLO1A_settings.json, settings\update.cfg, sync.log   (kokopyahin ng clo1a_sync, kada 15 segundo kung nagbago)
      status.txt                                                    (kokopyahin ng clo1a_status_detector, kaya makikita ang "Stopped" kahit patay ang sync)
      master_standard\ at correlation\[petsa]\                      (galing sa Dashboard CLO1A, SRV-01)
    VIEWER PC (SRV-03): Server path lang ang itinakda (walang CLO1A Saving path); binabasa ng Dashboard CLO1A ang correlation\[petsa]\_data sa folder na ito at hindi nagko-correlate.
    Temp (.part) muna saka rename. Hindi kasama: sent_state.txt, heartbeat.txt, detector_heartbeat.txt, detector.log (panloob / lokal lang).

MACHINE NAME
  Hinihingi sa CLO1A.exe (required, hal. AP07; hindi puwede ang \ / : * ? " < > |). Ito ang subfolder ng lahat ng ipapasa ng PC na ito,
  at ito rin ang MACHINE sa Dashboard CLO1A tab. Kapag blangko, walang ipapasa. Kapag pinalitan, ang bagong pangalan ang gagamiting folder.

ASSUMPTIONS (puwedeng baguhin)
  - Unang takbo ng bawat path: ang mga file na nandoon na ay "natatandaan" lang (hindi ipapasa); ang pinakabagong file lang ang ipapasa.
  - Hindi kailanman nagbubura o nagbabago ng source. Ang kopya ay may pansamantalang pangalan muna (.clo1a_tmp) bago i-rename.
  - Ang file na kasisulat pa lang (wala pang 5 segundo) ay hihintayin sa susunod na cycle.
  - Ang name matcher ng PROFILE vs CLO1A (H3ABCBE_33 vs H3ABCBE_3) ay wala pa dito: ipinapasa muna ang lahat ng madetect.

DASHBOARD: CLO1A READER (BAT)
  Dashboard\CLO1A_server_reader.bat (+ CLO1A_server_reader.ps1), katabi ng BMWW-Dashboard.exe. Dashboard > Settings > CLO1A reader (BAT) > Open BAT.
  [1] Install  Hinihingi ang Server path (ang folder na may CLO1A folder). Magsisimula agad (hidden) at sa bawat Windows login.
  [7] Change Server path.   [2] Uninstall.   [3] Start / [4] Stop (session lang).   [5] Status.   [6] Watch live.
  Kada 2 segundo ini-scan ang <Server>\CLO1A at kinokopya ang _log at _status sa %APPDATA%\Dashboard\CLO1AReader\Cache.
  Ang CLO1A tab ang lokal na kopya ang binabasa (walang lag). Kung hindi tumatakbo ang BAT, direkta pa ring binabasa ang server.
  Kasama rin sa kopya ang MASTER files (huling 3 date folder kada machine) para sa CLO1A tab > MASTER correlation.
  Read-only sa server. Ang status (berde / amber / pula) ay nasa Dashboard Settings at nagre-refresh kada 2 segundo.


VIEWER PC (kung gusto lang makita ang status ng CLO1A)
  Hindi kailangang mag-install ng CLO1A.exe o ng alinmang BAT ng CLO1A ang taong nanonood lang. Sa Dashboard ng viewer PC: Server path LANG ang itakda (Settings > About and Paths), BLANGKO ang CLO1A Saving path.
  Ang Dashboard CLO1A ng viewer ay binabasa ang status (Running / Stopped), huling naipasa at ang correlation (R2 at 3 chart) mula sa Server ([Server]\CLO1A\_saving\[PC]); hindi ito nagko-correlate.
  Ang MAIN PC ng CLO1A (may CLO1A.exe, clo1a_sync, clo1a_status_detector, Dashboard CLO1A at CLO1A_auto_correlate) ang nagkokopya papunta sa _saving\[PC]\ (master_standard, correlation, settings, sync.log, status.txt).
  Buong hakbang: Dashboard\README.txt > VIEWER PC.
