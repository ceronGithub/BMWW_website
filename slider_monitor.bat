@echo off
setlocal EnableExtensions
title TDK-TPC - Monitor

rem ============================================================
rem  slider_monitor.bat
rem  Opens the TDK-TPC Monitor (project monitoring): the latest status, master, trend and
rem  lot monitoring of every machine, read from the Server path. Read-only.
rem  The window checks the Server path by itself and updates when something changes,
rem  so just leave it open. Needs TDK-TPC.exe in the same folder (or in the publish folder next to this file).
rem ============================================================

set "EXE="
for %%P in ("%~dp0TDK-TPC.exe" "%~dp0publish\TDK-TPC.exe" "%~dp0bin\Release\net8.0-windows\win-x64\TDK-TPC.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\TDK-TPC.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
if defined EXE goto :found

echo TDK-TPC.exe was not found. The BAT looked in:
echo   %~dp0
echo   %~dp0publish\
echo   %~dp0bin\Release\net8.0-windows\win-x64\
echo   %~dp0bin\Debug\net8.0-windows\win-x64\
echo.
echo Publish TDK-TPC first (Slider_lapping.bat, option 2), or put this BAT next to TDK-TPC.exe.
pause
exit /b 1

:found
start "" "%EXE%" --monitor
if errorlevel 1 (
    echo Cannot start:
    echo   %EXE%
    pause
    exit /b 1
)
exit /b 0
