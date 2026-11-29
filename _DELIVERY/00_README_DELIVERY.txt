T00 - SCAFFOLD AT SETTINGS MODEL (FULL ZIP, v1)

LAMAN
  BmwwMachineMacro/   ang buong repo (tamang hierarchy)
  _DELIVERY/          ito; hindi parte ng repo. Burahin pagkatapos.

PAANO I-APPLY (sa Windows PC)
  1. I-unzip. Makikita ang dalawang folder: BmwwMachineMacro at _DELIVERY.
  2. Ilagay ang dalawa sa iisang parent folder (magkatabi).
  3. Buksan ang Command Prompt sa loob ng BmwwMachineMacro.
  4. Sundin ang GIT_COMMANDS.txt (tatlong commit).

PAANO I-BUILD AT I-TEST
  1. Kailangan: Visual Studio 2022 na may ".NET desktop development" workload.
  2. Buksan ang BmwwMachineMacro.sln.
  3. Build > Build Solution. Dapat 0 errors. (Awtomatikong magre-restore ng NuGet;
     kailangan ng internet sa unang build.)
  4. Test > Run All Tests. Dapat 18 ang pumasa.
  5. I-set ang BmwwMachineMacro.App.WinForms bilang Startup Project, F5.
  DAPAT MAKITA: bintanang "BMWW Machine Macro", pitong tabs (Settings, Lot Tracking,
    Dashboard, Hold Lots, Master, Calibration, File Search) na may "This screen is
    not built yet.", at status bar na "Status: Stopped".
  DAPAT MAKITA PAGKATAPOS ISARA: logs folder sa tabi ng .exe (bin\Debug\net48\logs)
    na may yyyy-MM-dd.log na may "App started." at "App closed."
  DAPAT HINDI MAKITA: error popup, o freeze ng bintana.

STATUS NG PAGSUBOK (tapat)
  Nabuo (build)      : na-compile ang C# code sa Mono mcs; HINDI nabuo gamit ang
                       Visual Studio / MSBuild (hindi available dito).
  Tests              : 18 ang pumasa, pinatakbo sa Mono gamit ang pansamantalang
                       runner (hindi ang totoong xunit).
  Hindi napatunayan  : .csproj, .sln, app.manifest at App.config (high DPI);
                       ang pagbubukas sa WinForms designer; ang totoong xunit
                       at NuGet restore; ang itsura ng bintana.
