@echo off
setlocal EnableExtensions DisableDelayedExpansion
title BMWW Dashboard - CLO1A Auto Correlate

rem ============================================================
rem  CLO1A_auto_correlate.bat
rem  Keeps the CLO1A MASTER correlation automatic, EVEN WHEN THE DASHBOARD IS CLOSED.
rem  Runs BMWW-Dashboard.exe --clo1a-autocorrel in the background (no window). Every 15 seconds it reads the CLO1A send log
rem  on the Server path (or the local copy of CLO1A_server_reader) and every NEW MASTER file is correlated against the
rem  master standard and written to [CLO1A Saving path]\correlation\[date]\[date]_[DS|NS]_master_correlation.xlsx
rem  (3 charts: Correlation (R2), Cycle curve overlay, Deviation). The Dashboard window does the same while it is open;
rem  they share one list of done files and one lock, so a file is never done twice.
rem  Needs: CLO1A Saving path and a master standard (Dashboard > CLO1A > Settings), and BMWW-Dashboard.exe next to this file.
rem  Log: %APPDATA%\Dashboard\dashboard.log (lines with "CLO1A auto correlation").
rem ============================================================

set "EXE="
for %%P in ("%~dp0BMWW-Dashboard.exe" "%~dp0publish\BMWW-Dashboard.exe" "%~dp0bin\Release\net8.0-windows\win-x64\BMWW-Dashboard.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\BMWW-Dashboard.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
set "APPDIR=%APPDATA%\Dashboard\Clo1aAutoCorrel"
set "BEAT=%APPDIR%\heartbeat.txt"
set "LOG=%APPDATA%\Dashboard\dashboard.log"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\BMWW Dashboard CLO1A Auto Correlate.vbs"

:menu
cls
echo ==================================================
echo   BMWW Dashboard - CLO1A Auto Correlate
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Show log
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
if errorlevel 6 goto showlog
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

:install
if not defined EXE goto missing
> "%VBS%" echo CreateObject("WScript.Shell").Run """%EXE%"" --clo1a-autocorrel", 0, False
echo Installed. It starts hidden at every Windows login.
call :launch
pause
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :kill
echo Uninstalled and stopped. The correlation Excel files are kept.
pause
goto menu

:start
if not defined EXE goto missing
call :launch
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
if defined EXE (echo Program: %EXE%) else (echo Program: BMWW-Dashboard.exe NOT found next to this file)
pause
goto menu

:showlog
if not exist "%LOG%" (
    echo No log yet: %LOG%
    pause
    goto menu
)
powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 400 | Where-Object { $_ -like '*CLO1A auto correlation*' } | Select-Object -Last 25"
pause
goto menu

:launch
if not exist "%APPDIR%\" mkdir "%APPDIR%"
start "" "%EXE%" --clo1a-autocorrel
echo Started in the background (no window). Status should say Running within 15 seconds.
exit /b 0

:kill
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*--clo1a-autocorrel*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo BMWW-Dashboard.exe was not found next to this file.
pause
goto menu
