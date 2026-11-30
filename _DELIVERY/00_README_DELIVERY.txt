T02 - SHIFT ENGINE AT SHIFT FOLDER (PATCH ZIP, v1)

LAMAN
  BmwwMachineMacro/   mga bago at binagong file lang, tamang path
  _DELIVERY/          ito; hindi parte ng repo

PAANO I-APPLY
  Sundin ang GIT_COMMANDS.txt (2 commit sa branch feature/T02-shift-engine).

PAANO I-BUILD AT I-TEST (Visual Studio 2022)
  1. Build > Build Solution. Dapat 0 errors.
  2. Test > Run All Tests. Dapat pumasa ang lahat.
  3. Walang bagong NuGet package at walang nabagong .csproj.
  DAPAT MAKITA: walang red na test; bumubukas pa rin ang app (F5) tulad ng dati.
  DAPAT HINDI MAKITA: bagong screen o button. Walang UI ang task na ito.
  Opsyonal na tingnan sa PC: patakbuhin ang mga test sa Shifts folder
    (ShiftEngineTests): ang 2:00 AM ng Night shift ay dapat "2026-11-26_night".

MGA ASSUMPTION (isang linya bawat isa; sabihin kung ibabago)
  1. Puwedeng may puwang sa pagitan ng dalawang shift. Sa puwang na iyon, walang
     kasalukuyang shift (GetCurrent = null). Hindi ito ipinagbabawal ng A1. Ang
     tanong B1 #2 (puwang sa shift para sa Master) ay hiwalay pa ring bukas.
  2. Ang Start ng shift ay kasama; ang End ay hindi. Sa eksaktong End, tapos na ang shift.
  3. "Last shift" (A4) = ang huling shift na natapos na (End na hindi lalampas sa ngayon).
  4. Ang shift folder ay direkta sa loob ng Saving path at Server path (<path>\<yyyy-mm-dd_shift>),
     ayon sa A1 sec 7. Ang mga subfolder sa loob nito (lot tracking, atbp.) ay sa susunod na task.
  5. Blangkong Saving path o Server path = "Failed" ang folder (hindi ginagawa).
  6. Lokal na oras ang gamit at walang DST adjustment (walang DST sa Pilipinas).

HINDI PA SAKOP (susunod na task)
  - Ang awtomatikong Start at Stop sa simula at katapusan ng shift (timer): T03 BAT runner.
  - Ang pagtawag sa ShiftFolderService at sa PathChecker mula sa screen: T03 at Settings screen.
  - Ang paggawa ng server folder pagbalik ng connection: T07 server-sync.

STATUS NG PAGSUBOK (tapat)
  Nabuo (build)      : na-compile ang Core, Infrastructure, Presentation at tests
                       gamit ang Mono mcs 6.8. HINDI nabuo gamit ang Visual Studio
                       o MSBuild.
  Tests              : 152 ang pumasa, 0 ang bumagsak (kasama ang T00 at T01),
                       pinatakbo sa Mono gamit ang pansamantalang runner at hindi
                       ang totoong xunit.
  Hindi napatunayan  : ang totoong xunit at NuGet restore; ang paggawa ng folder
                       sa totoong network share sa Windows.
