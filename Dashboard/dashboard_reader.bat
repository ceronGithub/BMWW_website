@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TDK-TPC Dashboard - Data Source Reader

rem ============================================================
rem  dashboard_reader.bat
rem  Keeps reading the Data source set in the Dashboard Settings and writes the result to
rem    %APPDATA%\Dashboard\Reader\feed.json
rem  The Dashboard shows that file in its "Data source" tab (and shows if this reader is running).
rem  It only reads the Data source. Needs dashboard_reader.ps1 in the same folder.
rem  Install also adds it to the Windows Startup folder: it starts at login, hidden in the background.
rem ============================================================

set "PS1=%~dp0dashboard_reader.ps1"
set "APPDIR=%APPDATA%\Dashboard\Reader"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\TDK-TPC Dashboard Reader.vbs"
set "BEAT=%APPDIR%\heartbeat.txt"

if /i "%~1"=="hidden" goto hidden

:menu
cls
echo ==================================================
echo   TDK-TPC Dashboard - Data Source Reader
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live (run in this window)
echo   [7] How to use (instructions)
echo   [8] Exit
echo.
choice /c 12345678 /n /m "Choose 1-8: "
if errorlevel 8 exit /b 0
if errorlevel 7 goto help
if errorlevel 6 goto watch
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

:help
cls
echo ==================================================
echo   How to use - Data Source Reader
echo ==================================================
echo.
echo  WHAT IT DOES
echo    Keeps reading the Data source folder and writes the result to
echo      %APPDIR%\feed.json
echo    The Dashboard shows it in the "Data source" tab. Read-only: it never
echo    writes to, changes or deletes anything in the Data source folder.
echo    Files read: [BARCODE]_[yyMMddHHmmss].csv  = ONGOING
echo                [BARCODE]_[yyMMddHHmmss]_Time.csv = DONE
echo    Average = L18, L19 and L20 of the data file.
echo.
echo  BEFORE YOU START
echo    1. Open the Dashboard, click Settings... and set the Data source folder.
echo    2. Optional: "Check every (seconds)" and "Keep files from the last (days)".
echo       Changes apply on the next check. No restart needed.
echo    3. dashboard_reader.ps1 must be in the same folder as this file.
echo.
echo  MENU
echo    [1] Install   - starts now and at every Windows login, hidden. Best for daily use.
echo    [2] Uninstall - stops the reader and removes it from startup.
echo    [3] Start     - hidden, this Windows session only (gone after restart).
echo    [4] Stop      - stops the reader.
echo    [5] Status    - Running / Not running, auto-start state, last log lines.
echo    [6] Watch live - runs in this window so you can see what it reads. Close the window to stop it.
echo.
echo  FILES  (folder: %APPDIR%)
echo    feed.json       - the result the Dashboard reads
echo    heartbeat.txt   - updated every few seconds; Running = updated within 30 seconds
echo    reader.log      - what the reader did, and its errors
echo.
echo  IF THE DASHBOARD SAYS "Reader: Not running" or "Not installed"
echo    - Choose [5] Status. If it says Not running, choose [1] Install (or [3] Start).
echo    - Choose [6] Watch live to see the error on screen.
echo    - Check that the Data source folder in Settings exists and can be opened.
echo    - Send reader.log if the problem continues.
echo.
pause
goto menu

:install
if not exist "%PS1%" goto missing
> "%VBS%" echo CreateObject("WScript.Shell").Run "cmd /c """"%~f0"""" hidden", 0, False
echo Installed. It will start hidden at every Windows login.
call :launch
pause
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :kill
echo Uninstalled and stopped.
pause
goto menu

:start
if not exist "%PS1%" goto missing
call :launch
echo Started in the background.
pause
goto menu

:stop
call :kill
echo Stopped.
pause
goto menu

:status
set "MSG=Not running"
if exist "%BEAT%" powershell -NoProfile -Command "if (((Get-Date) - (Get-Item -LiteralPath '%BEAT%').LastWriteTime).TotalSeconds -lt 30) { exit 0 } else { exit 1 }" && set "MSG=Running"
echo Status: %MSG%
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
if exist "%APPDIR%\reader.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\reader.log' -Tail 5")
pause
goto menu

:watch
if not exist "%PS1%" goto missing
powershell -NoProfile -ExecutionPolicy Bypass -File "%PS1%"
pause
goto menu

:hidden
powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%PS1%"
exit /b 0

:launch
if not exist "%APPDIR%\" mkdir "%APPDIR%"
powershell -NoProfile -Command "Start-Process -WindowStyle Hidden -FilePath powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File','\"%PS1%\"'"
exit /b 0

:kill
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*dashboard_reader.ps1*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo dashboard_reader.ps1 was not found next to this file.
pause
goto menu
