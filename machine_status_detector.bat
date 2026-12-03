@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TDK-TPC - Machine Status Detector

rem ============================================================
rem  machine_status_detector.bat
rem  Keeps watching Data source 1 and Data source 4 (from the TDK-TPC Settings).
rem  If a new or changed CSV appears while TDK-TPC is closed, it opens TDK-TPC.
rem  If TDK-TPC is already open (even minimized or hidden), TDK-TPC itself brings
rem  itself to the front, updates the machine status and runs the auto correl.
rem  It only reads files. Needs machine_status_detector.ps1 in the same folder.
rem ============================================================

set "PS1=%~dp0machine_status_detector.ps1"
set "APPDIR=%APPDATA%\Slider_lapping\StatusDetector"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\TDK-TPC Status Detector.vbs"
set "BEAT=%APPDIR%\heartbeat.txt"

if /i "%~1"=="hidden" goto hidden

:menu
cls
echo ==================================================
echo   TDK-TPC - Machine Status Detector
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live (run in this window)
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
if errorlevel 6 goto watch
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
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
if exist "%BEAT%" powershell -NoProfile -Command "if (((Get-Date) - (Get-Item -LiteralPath '%BEAT%').LastWriteTime).TotalSeconds -lt 60) { exit 0 } else { exit 1 }" && set "MSG=Running"
echo Status: %MSG%
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
if exist "%APPDIR%\detector.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\detector.log' -Tail 5")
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
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*machine_status_detector.ps1*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo machine_status_detector.ps1 was not found next to this file.
pause
goto menu
