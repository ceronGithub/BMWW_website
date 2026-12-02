@echo off
setlocal EnableExtensions
title TDK-TPC - Monitor

rem ============================================================
rem  slider_monitor.bat
rem  Opens the TDK-TPC Monitor (project monitoring): the latest status, master, trend and
rem  lot monitoring of every machine, read from the Server path. Read-only.
rem  The window checks the Server path by itself and updates when something changes,
rem  so just leave it open. Needs TDK-TPC.exe in the same folder.
rem ============================================================

set "EXE=%~dp0TDK-TPC.exe"
if not exist "%EXE%" (
    echo TDK-TPC.exe was not found next to this file:
    echo   %EXE%
    pause
    exit /b 1
)

start "" "%EXE%" --monitor
exit /b 0
