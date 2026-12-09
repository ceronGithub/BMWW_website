@echo off
setlocal EnableExtensions
title BMWW - Update from folder
rem ============================================================
rem  Update_From_Folder.bat  -  walang internet / WiFi. Hinahanap ang folder (sa isang path) na may bagong build,
rem  at kung may mas bagong file kaysa sa folder ng app na ito, kinokopya ang mga iyon.
rem
rem  SETTINGS: ang USER ang nagse-set sa Settings ng BMWW, Dashboard o CLO1A (Update from folder): ang PATH at ang FOLDER NAME.
rem    Isinusulat iyon sa %AppData%\BMWW-Update\update.cfg (path=, folder=, scan=) - iyon ang laging binabasa ng .bat na ito.
rem    Awtomatikong hinahanap ng .bat ang folder na may pangalang iyon sa loob ng path (puwede ang *, hal. BMWW_*).
rem    Kung wala pang naka-set sa Settings, ginagamit ang UPDATE_SOURCE.txt (isang linya: path) bilang fallback.
rem
rem  PAANO:
rem    Double-click (walang argument)    = MENU: Install / Uninstall / Start / Stop / Status / Check now
rem    Update_From_Folder.bat /dashboard /menu  (o /clo1a /menu) = MENU ng app na iyon (ito ang "Open BAT" ng Dashboard at CLO1A)
rem    Isang watcher KADA APP (BMWW, Dashboard, CLO1A): sariling title, sariling Stop / Status, sariling heartbeat
rem    (%AppData%\BMWW-Update\watch_<app>\heartbeat.txt) na binabasa ng Settings ng app para sa Status.
rem    Update_From_Folder.bat            = may tanong na Y/N kapag may bago
rem    Update_From_Folder.bat /auto      = walang tanong; pagkatapos ng check, binubuksan ang app
rem    Update_From_Folder.bat /watch     = TULOY-TULOY: ini-scan ang folder name sa path kada UpdateScanSeconds;
rem                                        kapag may bago, kusang nag-uupdate at binubuksan ulit ang app (isang watcher lang)
rem    /dashboard = Dashboard ang bubuksan pagkatapos    /clo1a = CLO1A ang bubuksan pagkatapos
rem    Puwede ring path ang argument:  Update_From_Folder.bat "\\SERVER\share\BMWW_latest" /auto
rem
rem  Mga kinokopya: mga file na MAS BAGO sa source lang (/XO). Hindi binubura ang kahit ano sa folder ng app.
rem  Hindi ginagalaw: settings, Update_App.bat, Update_From_Folder.bat, UPDATE_SOURCE.txt.
rem ============================================================

set "APP=%~dp0"
if "%APP:~-1%"=="\" set "APP=%APP:~0,-1%"
set "AUTO=0"
set "WATCH=0"
set "OPEN=BMWW.exe"
set "ARGSRC="
set "INSTALL=0"
set "MENU=0"
set "APPSET="
set "XF=Update_App.bat Update_From_Folder.bat UPDATE_SOURCE.txt BMWW_settings.json"
set "SELF=%~f0"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
if "%~1"=="" goto :menu
for %%A in (%*) do call :arg "%%~A"

if "%MENU%"=="1" goto :menu
if "%INSTALL%"=="1" goto :install
if "%WATCH%"=="1" goto :watch

:check
call :resolve
if not defined SRC goto :nosrc
if not exist "%SRC%\" goto :unreachable
call :findsrc
if not defined FROM goto :noexe
if /i "%FROM%"=="%APP%" goto :same

set "CNT=0"
call :count

if "%CNT%"=="0" echo Up to date. Nothing newer in the source folder.
if "%CNT%"=="0" goto :launch

echo Folder : %APP%
echo Source : %FROM%
echo New / newer files found: %CNT%
echo.
if "%AUTO%"=="0" (
    echo This closes BMWW, the Dashboard and CLO1A, then copies the newer files.
    choice /c YN /n /m "Continue? (Y/N): "
    if errorlevel 2 exit /b 0
)

echo Closing the apps ...
call :killapps

echo Copying the newer files ...
robocopy "%FROM%" "%APP%" /E /XO /R:2 /W:2 /NFL /NDL /NJH /NJS /XF %XF%
if errorlevel 8 (
    echo Some files could not be copied. Close everything that uses this folder and run again.
    if "%AUTO%"=="0" pause
    goto :launch
)
echo Update done.
goto :launch

:launch
rem  /max: ang app ay Maximized ang design; ang START ay walang sariling window state, kaya kapag naka-minimize (shortcut) o hidden (watcher) ang .bat,
rem  namamana ng app at nagbubukas ito sa taskbar na hindi nakikita. Ang /max ang nagpapatiyak na lalabas ito.
if "%AUTO%"=="1" if exist "%APP%\%OPEN%" start "" /max "%APP%\%OPEN%"
if "%AUTO%"=="1" if not exist "%APP%\%OPEN%" call :missing
if "%AUTO%"=="0" if "%CNT%"=="0" timeout /t 3 /nobreak >nul
if "%AUTO%"=="0" if not "%CNT%"=="0" if exist "%APP%\%OPEN%" start "" /max "%APP%\%OPEN%"
exit /b 0

:missing
rem  tahimik ang /auto (naka-minimize ang window), kaya message box ang paraan para makita ng user kung bakit hindi nagbukas
set "MSGVBS=%TEMP%\tdk_tpc_missing.vbs"
> "%MSGVBS%" echo MsgBox "%OPEN% was not found in:" ^& vbCrLf ^& "%APP%" ^& vbCrLf ^& vbCrLf ^& "Re-copy the app files to this folder.", 48, "BMWW"
start "" /wait wscript "%MSGVBS%"
del /q "%MSGVBS%" >nul 2>&1
exit /b 0

rem ------------------------------------------------------------
rem  TULOY-TULOY na pag-scan ng folder name sa path
rem ------------------------------------------------------------
:watch
call :appinfo
title %WTITLE%
for /f %%N in ('tasklist /v /fo csv /fi "imagename eq cmd.exe" ^| find /c "%WTITLE%"') do if %%N GTR 1 (
    echo The update watcher is already running.
    exit /b 0
)
set "LASTMSG="
echo Update watcher - folder: %APP%
echo (Close this window to stop.)
echo.

:wloop
call :resolve
set "MSG="
set "CNT=0"
set "FROM="
if not defined SRC set "MSG=No update path set. Set it in Settings > Update from folder."
if not defined MSG if not exist "%SRC%\" set "MSG=Cannot reach: %SRC%"
if not defined MSG call :findsrc
if not defined MSG if not defined FROM set "MSG=Folder not found: %NAME% in %SRC%"
if not defined MSG if /i "%FROM%"=="%APP%" set "MSG=The source folder is the app folder. Nothing to do."
if not defined MSG call :count
if not defined MSG if "%CNT%"=="0" set "MSG=Up to date. Watching: %FROM%"
if defined MSG call :wlog "%MSG%"
if defined MSG goto :wsleep

call :wlog "Found %CNT% newer file(s) in %FROM% - updating ..."
call :killapps
robocopy "%FROM%" "%APP%" /E /XO /R:2 /W:2 /NFL /NDL /NJH /NJS /XF %XF% >nul
if errorlevel 8 (
    call :wlog "Some files could not be copied. Will try again."
    goto :wsleep
)
call :wlog "Update done. Starting %OPEN% ..."
if exist "%APP%\%OPEN%" start "" /max "%APP%\%OPEN%"
set "LASTMSG="

:wsleep
rem  heartbeat: para makita ng Settings ng app na tumatakbo ang watcher (laman = scan seconds)
if not exist "%HBDIR%\" mkdir "%HBDIR%" >nul 2>&1
> "%HBDIR%\heartbeat.txt" echo %SCANN%
timeout /t %SCANN% /nobreak >nul
goto :wloop

:wlog
if "%~1"=="%LASTMSG%" exit /b 0
set "LASTMSG=%~1"
echo [%date% %time:~0,8%] %~1
exit /b 0

rem  /install = ilalagay sa Windows Startup ang watcher (hidden): magsisimula agad at sa bawat Windows login.
:install
if not exist "%APP%\%OPEN%" call :detect
call :appinfo
set "VBSOUT=%VBS%"
call :writevbs
echo Installed. The update watcher for %OPEN% will start hidden at every Windows login.
call :isrunning
if not defined RUNNING wscript "%VBS%"
pause
exit /b 0

rem ------------------------------------------------------------
rem  MENU (double-click)
rem ------------------------------------------------------------
:menu
if not defined APPSET call :detect
call :appinfo
cls
echo ==================================================
echo   BMWW - Update from folder  (%OPEN%)
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Check for update now
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
if errorlevel 6 goto :check
if errorlevel 5 goto :status
if errorlevel 4 goto :stop
if errorlevel 3 goto :start
if errorlevel 2 goto :uninstall
set "VBSOUT=%VBS%"
call :writevbs
echo Installed. It will start hidden at every Windows login.
call :isrunning
if not defined RUNNING wscript "%VBS%"
pause
goto :menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :stopwatch
echo Uninstalled and stopped.
pause
goto :menu

:start
call :isrunning
if defined RUNNING echo The update watcher is already running.
if not defined RUNNING (
    set "VBSOUT=%TEMP%\tdk_tpc_watch.vbs"
    call :writevbs
    call wscript "%TEMP%\tdk_tpc_watch.vbs"
    echo Started in the background.
)
pause
goto :menu

:stop
call :stopwatch
echo Stopped.
pause
goto :menu

:status
call :isrunning
if defined RUNNING (echo Status: Running) else (echo Status: Not running)
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
pause
goto :menu

rem ------------------------------------------------------------
rem  mga subroutine
rem ------------------------------------------------------------
:detect
set "OPEN=BMWW.exe"
if not exist "%APP%\%OPEN%" if exist "%APP%\BMWW-Dashboard.exe" set "OPEN=BMWW-Dashboard.exe"
if not exist "%APP%\%OPEN%" if exist "%APP%\CLO1A.exe" set "OPEN=CLO1A.exe"
exit /b 0

:appinfo
rem  WTITLE / PSW / HBDIR: kada app ang watcher, kaya ang Status, Stop at "already running" ay sa app na ito lang
set "FLAG="
set "VBS=%STARTUP%\BMWW Update Watcher.vbs"
set "WTITLE=BMWW - Update watcher [BMWW]"
set "PSW=$_.CommandLine -notlike '*/dashboard*' -and $_.CommandLine -notlike '*/clo1a*'"
set "HBDIR=%APPDATA%\BMWW-Update\watch_BMWW"
if /i "%OPEN%"=="BMWW-Dashboard.exe" set "FLAG=/dashboard"
if /i "%OPEN%"=="BMWW-Dashboard.exe" set "VBS=%STARTUP%\BMWW Dashboard Update Watcher.vbs"
if /i "%OPEN%"=="BMWW-Dashboard.exe" set "WTITLE=BMWW - Update watcher [Dashboard]"
if /i "%OPEN%"=="BMWW-Dashboard.exe" set "PSW=$_.CommandLine -like '*/dashboard*'"
if /i "%OPEN%"=="BMWW-Dashboard.exe" set "HBDIR=%APPDATA%\BMWW-Update\watch_BMWW-Dashboard"
if /i "%OPEN%"=="CLO1A.exe" set "FLAG=/clo1a"
if /i "%OPEN%"=="CLO1A.exe" set "VBS=%STARTUP%\CLO1A Update Watcher.vbs"
if /i "%OPEN%"=="CLO1A.exe" set "WTITLE=BMWW - Update watcher [CLO1A]"
if /i "%OPEN%"=="CLO1A.exe" set "PSW=$_.CommandLine -like '*/clo1a*'"
if /i "%OPEN%"=="CLO1A.exe" set "HBDIR=%APPDATA%\BMWW-Update\watch_CLO1A"
exit /b 0

:writevbs
> "%VBSOUT%" echo CreateObject("WScript.Shell").Run "cmd /c """"%SELF%"""" %FLAG% /watch", 0, False
exit /b 0

:isrunning
set "RUNNING="
powershell -NoProfile -Command "if (Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'cmd.exe' -and $_.CommandLine -like '*Update_From_Folder.bat*/watch*' -and %PSW% }) { exit 0 } else { exit 1 }" && set "RUNNING=1"
exit /b 0

:stopwatch
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'cmd.exe' -and $_.CommandLine -like '*Update_From_Folder.bat*/watch*' -and %PSW% } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
if exist "%HBDIR%\heartbeat.txt" del /q "%HBDIR%\heartbeat.txt" >nul 2>&1
exit /b 0

:arg
if /i "%~1"=="/auto" (set "AUTO=1" & exit /b 0)
if /i "%~1"=="/watch" (set "WATCH=1" & exit /b 0)
if /i "%~1"=="/install" (set "INSTALL=1" & exit /b 0)
if /i "%~1"=="/menu" (set "MENU=1" & exit /b 0)
if /i "%~1"=="/dashboard" (set "OPEN=BMWW-Dashboard.exe" & set "APPSET=1" & exit /b 0)
if /i "%~1"=="/clo1a" (set "OPEN=CLO1A.exe" & set "APPSET=1" & exit /b 0)
if not defined ARGSRC set "ARGSRC=%~1"
exit /b 0

:resolve
rem path / folder name / scan: argument > Settings ng user (update.cfg) > UPDATE_SOURCE.txt
set "SRC="
set "NAME="
set "CFGSCAN="
set "CFG=%APPDATA%\BMWW-Update\update.cfg"
if exist "%CFG%" for /f "usebackq tokens=1* delims==" %%A in ("%CFG%") do (
    if /i "%%A"=="path" set "SRC=%%B"
    if /i "%%A"=="folder" set "NAME=%%B"
    if /i "%%A"=="scan" set "CFGSCAN=%%B"
)
if not defined SRC if exist "%APP%\UPDATE_SOURCE.txt" set /p SRC=<"%APP%\UPDATE_SOURCE.txt"
if defined ARGSRC (set "SRC=%ARGSRC%" & set "NAME=")
if defined SRC call :cleansrc
if defined NAME call :cleanname
set "SCANN=30"
if defined CFGSCAN set /a SCANN=%CFGSCAN% 2>nul
if %SCANN% LSS 5 set "SCANN=30"
exit /b 0

rem  Tanggalin ang quote at huling "\" ng SRC at NAME. Hiwalay na subroutine para hindi kailanman basahin ng cmd ang mga linyang ito kapag
rem  walang laman ang variable: sumisira iyon sa syntax at humihinto ang buong .bat (kahit may "if defined"), kaya hindi bumubukas ang app.
:cleansrc
set "SRC=%SRC:"=%"
if not defined SRC exit /b 0
if "%SRC:~-1%"=="\" set "SRC=%SRC:~0,-1%"
exit /b 0

:cleanname
set "NAME=%NAME:"=%"
if not defined NAME exit /b 0
if "%NAME:~-1%"=="\" set "NAME=%NAME:~0,-1%"
exit /b 0

:findsrc
rem hinahanap ang folder (FROM) na may OPEN exe: unahin ang folder name sa path (SRC\NAME, SRC\*\NAME, tapos buong lalim)
set "FROM="
if not defined NAME goto :findplain
rem 1) SRC\NAME  (huling tugma ang panalo, kaya ang pinakabagong pangalan kapag may * )
for /d %%D in ("%SRC%\%NAME%") do if exist "%%D\%OPEN%" set "FROM=%%D"
rem 1b) nasa loob ng isang subfolder ng NAME (na-unzip na may extra folder)
if not defined FROM for /d %%D in ("%SRC%\%NAME%") do for /d %%E in ("%%D\*") do if exist "%%E\%OPEN%" set "FROM=%%E"
rem 2) SRC\*\NAME
if not defined FROM for /d %%P in ("%SRC%\*") do for /d %%D in ("%%P\%NAME%") do if exist "%%D\%OPEN%" set "FROM=%%D"
rem 3) kahit saang lalim sa loob ng path
if not defined FROM for /f "delims=" %%D in ('dir /ad /b /s "%SRC%\%NAME%" 2^>nul') do if not defined FROM if exist "%%D\%OPEN%" set "FROM=%%D"
exit /b 0
:findplain
if exist "%SRC%\%OPEN%" set "FROM=%SRC%"
if not defined FROM for /d %%D in ("%SRC%\*") do if exist "%%D\%OPEN%" set "FROM=%%D"
exit /b 0

:count
set "CNT=0"
for /f %%N in ('robocopy "%FROM%" "%APP%" /E /L /XO /NJH /NJS /NDL /NP /NC /NS /XF %XF% ^| find /c /v ""') do set "CNT=%%N"
exit /b 0

:killapps
taskkill /f /im BMWW.exe >nul 2>&1
taskkill /f /im BMWW-Dashboard.exe >nul 2>&1
taskkill /f /im CLO1A.exe >nul 2>&1
timeout /t 2 /nobreak >nul
exit /b 0

:nosrc
echo No update path set yet. Open the app Settings, go to "Update from folder",
echo type the Path and the Folder name, and Save. (Fallback: put the path, one line, in
echo   %APP%\UPDATE_SOURCE.txt)
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:unreachable
echo Cannot reach the source path: %SRC%
echo Check the path / network share (no update done).
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:noexe
if defined NAME (echo Folder "%NAME%" with %OPEN% was not found in: %SRC%) else (echo %OPEN% was not found in: %SRC%)
echo Put the unzipped app files (%OPEN%, ...) in that folder.
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:same
echo The source folder is the same as the app folder. Nothing to do.
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch
