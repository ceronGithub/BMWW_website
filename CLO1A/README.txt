CLO1A  (project: CLO1A\CLO1A.csproj, nasa Slider_lapping.sln)
=====================================================================
ANO ITO
  CLO1A.exe        6 paths lang ang laman: PTR, FS, PROFILE, MASTER, CLO1A, SERVER. Blangko ang source = hindi babasahin.
  clo1a_sync.bat   Install / Uninstall / Start / Stop / Status / Help (kapareho ng machine_status_detector.bat). Nakalagay katabi ng CLO1A.exe.
  clo1a_sync.ps1   Ang tuloy-tuloy na bumabasa ng mga path na may laman at nagpapasa ng bawat bago o nabagong file sa SERVER.
  Dashboard        Bagong tab na CLO1A (Dashboard\Clo1aPage.cs): MACHINE at SENT BY (PC) ng bawat naipasang file.

SETUP (kada PC na magpapasa)
  1. Buksan ang CLO1A.exe, i-paste ang mga path, Save.
  2. Open sync menu > [1] Install. Magsisimula ito agad (hidden) at sa bawat Windows login.
  3. Uninstall: ang parehong menu > [2].

MGA PATH
  PTR, FS    Folder na naglalaman ng year folders. Kusang kinukuha ang pinakabagong Year\Month folder (ayon sa date modified).
  PROFILE    Folder mismo lang (walang subfolder).
  MASTER     C:\CLO1A2\dat  (folder mismo lang)
  CLO1A      C:\CLO1A2\dat\ALL FOLDER  (kasama ang subfolders)
  SERVER     Dito pupunta ang lahat.

SERVER LAYOUT
  <Server>\CLO1A\PTR | FS | PROFILE | MASTER | CLO1A \ ...     ang mga file (subfolder kada kind)
  <Server>\CLO1A\_log\<PC>.csv                                 ano ang naipasa, kailan, MACHINE, at SENT BY (binabasa ng Dashboard)
  <Server>\CLO1A\_status\<PC>.txt                              heartbeat ng sender (para makita kung tumatakbo pa)

MACHINE
  Kinukuha ang AP07-style code sa pangalan ng file (hal. 12061AP07M1), at sa .DAT ay pati sa header (Machine#:CLO1AP07).
  Kung wala (hal. PTR, FS, PROFILE), blangko ang MACHINE pero nakikita pa rin ang SENT BY (PC).

ASSUMPTIONS (puwedeng baguhin)
  - Unang takbo ng bawat path: ang mga file na nandoon na ay "natatandaan" lang (hindi ipapasa); ang pinakabagong file lang ang ipapasa.
  - Hindi kailanman nagbubura o nagbabago ng source. Ang kopya ay may pansamantalang pangalan muna (.clo1a_tmp) bago i-rename.
  - Ang file na kasisulat pa lang (wala pang 5 segundo) ay hihintayin sa susunod na cycle.
  - Ang name matcher ng PROFILE vs CLO1A (H3ABCBE_33 vs H3ABCBE_3) ay wala pa dito: ipinapasa muna ang lahat ng madetect.
