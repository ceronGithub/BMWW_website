@echo off
setlocal EnableExtensions
title BMWW - Monitor
cd /d "%~dp0"

rem ============================================================
rem  slider_monitor.bat
rem  Opens the BMWW Monitor (project monitoring): the latest status, master, trend and
rem  lot monitoring of every machine, read from the Server path. Read-only.
rem  The window checks the Server path by itself and updates when something changes,
rem  so just leave it open. Double-click = menu; argument "start" = open the Monitor right away.
rem  Needs BMWW.exe in the same folder (or in the publish folder next to this file).
rem ============================================================

set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\BMWW Monitor.vbs"
set "EXE="
for %%P in ("%~dp0BMWW.exe" "%~dp0publish\BMWW.exe" "%~dp0bin\Release\net8.0-windows\win-x64\BMWW.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\BMWW.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
if /i "%~1"=="start" (
    if not defined EXE goto :missing
    call :launch
    exit /b 0
)

:menu
cls
echo ==================================================
echo   BMWW - Monitor
echo ==================================================
echo   [1] Install   (open now and at every Windows login)
echo   [2] Uninstall (close and remove from startup)
echo   [3] Start     (open the Monitor)
echo   [4] Stop      (close the Monitor only)
echo   [5] Status
echo   [6] Exit
echo.
choice /c 123456 /n /m "Choose 1-6: "
if errorlevel 6 exit /b 0
if errorlevel 5 goto :status
if errorlevel 4 goto :stop
if errorlevel 3 goto :start
if errorlevel 2 goto :uninstall

if not defined EXE goto :missing
> "%VBS%" echo CreateObject("WScript.Shell").Run """%EXE%"" --monitor", 1, False
echo Installed. The Monitor will open at every Windows login.
call :launch
pause
goto :menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :kill
echo Uninstalled and closed.
pause
goto :menu

:start
if not defined EXE goto :missing
call :launch
echo Monitor opened.
pause
goto :menu

:stop
call :kill
echo Stopped.
pause
goto :menu

:status
powershell -NoProfile -Command "if (Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'BMWW.exe' -and $_.CommandLine -like '*--monitor*' }) { 'Status: Running' } else { 'Status: Not running' }"
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
pause
goto :menu

:launch
start "" "%EXE%" --monitor
exit /b 0

:kill
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'BMWW.exe' -and $_.CommandLine -like '*--monitor*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo BMWW.exe was not found. The BAT looked in:
echo   %~dp0
echo   %~dp0publish\
echo   %~dp0bin\Release\net8.0-windows\win-x64\
echo   %~dp0bin\Debug\net8.0-windows\win-x64\
echo.
echo Publish BMWW first (BMWW.bat, option 2), or put this BAT next to BMWW.exe.
pause
exit /b 1
