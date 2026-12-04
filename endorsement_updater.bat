@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TDK-TPC - Endorsement Auto Updater

rem ============================================================
rem  endorsement_updater.bat
rem  Runs TDK-TPC.exe --endorsement-updater: no window, always running in the background.
rem  It keeps checking the Saving path, Server path and Data source 1, 2, 3 (from the TDK-TPC Settings).
rem  When anything changes, it updates the Endorsement Excel of the current shift:
rem    [Saving path / Server path]\endorsement\[date]-[shift]\Endorsement_[date]-[shift].xlsx
rem  New shift = a new Excel file (the finished shift is saved one last time).
rem  It only reads the folders; it writes only into the endorsement folder.
rem  Needs TDK-TPC.exe in the same folder (or in the publish folder next to this file).
rem  Log: %APPDATA%\Slider_lapping\endorsement_updater\updater.log
rem ============================================================

set "EXE="
for %%P in ("%~dp0TDK-TPC.exe" "%~dp0publish\TDK-TPC.exe" "%~dp0bin\Release\net8.0-windows\win-x64\TDK-TPC.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\TDK-TPC.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
set "APPDIR=%APPDATA%\Slider_lapping\endorsement_updater"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\TDK-TPC Endorsement Updater.vbs"
set "BEAT=%APPDIR%\heartbeat.txt"

:menu
cls
echo ==================================================
echo   TDK-TPC - Endorsement Auto Updater
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] How to use
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
if errorlevel 6 goto help
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

:install
if not defined EXE goto missing
> "%VBS%" echo CreateObject("WScript.Shell").Run """%EXE%"" --endorsement-updater", 0, False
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
if not defined EXE goto missing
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
if exist "%BEAT%" powershell -NoProfile -Command "if (((Get-Date) - (Get-Item -LiteralPath '%BEAT%').LastWriteTime).TotalSeconds -lt 60) { exit 0 } else { exit 1 }" && set "MSG=Running"
echo Status: %MSG%
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
if exist "%APPDIR%\updater.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\updater.log' -Tail 8")
pause
goto menu

:help
cls
echo ==================================================
echo   How to use - Endorsement Auto Updater
echo ==================================================
echo.
echo  WHAT IT DOES
echo    Keeps checking (every 15 seconds): Saving path, Server path, Data source 1, 2 and 3.
echo    When something changes, it updates the Endorsement Excel of the current shift.
echo    New shift = a new Excel file. The finished shift is saved one last time.
echo    Excel file: [Saving path / Server path]\endorsement\[date]-[shift]\Endorsement_[date]-[shift].xlsx
echo    The content comes from the Server path, so new data appears once it is there.
echo.
echo  BEFORE YOU START
echo    1. Open TDK-TPC once and set the Saving path, Server path and Data source 1, 2, 3 in Settings.
echo    2. Keep TDK-TPC.exe in the same folder as this file (or in the publish folder).
echo.
echo  MENU
echo    [1] Install   - starts now and at every Windows login, hidden. Best for daily use.
echo    [2] Uninstall - stops it and removes it from startup.
echo    [3] Start     - hidden, this Windows session only.
echo    [4] Stop
echo    [5] Status    - Running / Not running and the last log lines.
echo.
echo  NOTES
echo    - It has no window. Use [5] Status to see if it is running.
echo    - If the Excel is open in Excel, it cannot be updated. It tries again at the next change. Close it or open a copy.
echo    - It can run together with TDK-TPC. Both write the same file with the same content.
echo    - Log: %APPDIR%\updater.log
echo.
pause
goto menu

:launch
if not exist "%APPDIR%\" mkdir "%APPDIR%"
start "" "%EXE%" --endorsement-updater
exit /b 0

:kill
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*--endorsement-updater*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo TDK-TPC.exe was not found. The BAT looked in:
echo   %~dp0
echo   %~dp0publish\
echo   %~dp0bin\Release\net8.0-windows\win-x64\
echo   %~dp0bin\Debug\net8.0-windows\win-x64\
echo Publish TDK-TPC first (Slider_lapping.bat, option 2), or put this BAT next to TDK-TPC.exe.
pause
goto menu
