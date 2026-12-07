@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TDK-TPC Dashboard - Excel Restyle

rem ============================================================
rem  dashboard_excel_restyle.bat
rem  Updates the EXISTING Excel files to the new look (same as newly created ones):
rem  white background, colored headers, text centered + wrap text, auto fit, Table Style Dark 10
rem  (tables with merged cells get the Dark 10 look, because Excel does not allow merged cells inside a real table).
rem  Runs TDK-TPC-Dashboard.exe --restyle-excel: no window, then it exits.
rem  Looks in [Server path]\sender (from the Dashboard Settings) for group_lot_monitoring\[key].xlsx only.
rem  The Dashboard already updates these files when a group is renamed; this brings the older ones to the new look.
rem  Each file is marked once it is done, so running this again only touches the new / not yet updated files.
rem  A file that is open in Excel is skipped and tried again the next time. Files that contain a chart are never touched.
rem  Install = run it once at every Windows login (hidden), so old files are always brought to the new look.
rem  Needs TDK-TPC-Dashboard.exe in the same folder (or in the publish folder next to this file).
rem  Log: %APPDATA%\Dashboard\excel_restyle\restyle.log
rem ============================================================

set "EXE="
for %%P in ("%~dp0TDK-TPC-Dashboard.exe" "%~dp0publish\TDK-TPC-Dashboard.exe" "%~dp0bin\Release\net8.0-windows\win-x64\TDK-TPC-Dashboard.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\TDK-TPC-Dashboard.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
set "APPDIR=%APPDATA%\Dashboard\excel_restyle"
set "LOG=%APPDIR%\restyle.log"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\TDK-TPC Dashboard Excel Restyle.vbs"

:menu
cls
echo ==================================================
echo   TDK-TPC Dashboard - Excel Restyle
echo ==================================================
echo   [1] Restyle now   (update the existing Excel files once)
echo   [2] Install       (run at every Windows login, hidden)
echo   [3] Uninstall     (remove from startup)
echo   [4] Show log
echo   [5] How to use
echo   [6] Exit
echo.
choice /c 123456 /n /m "Choose 1-6: "
if errorlevel 6 exit /b 0
if errorlevel 5 goto help
if errorlevel 4 goto showlog
if errorlevel 3 goto uninstall
if errorlevel 2 goto install
if errorlevel 1 goto now
goto menu

:now
if not defined EXE goto missing
call :run
pause
goto menu

:install
if not defined EXE goto missing
> "%VBS%" echo CreateObject("WScript.Shell").Run """%EXE%"" --restyle-excel", 0, False
echo Installed. It will run hidden at every Windows login.
call :run
pause
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
echo Removed from startup.
pause
goto menu

:showlog
if exist "%LOG%" (powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 25") else (echo No log yet.)
pause
goto menu

:help
cls
echo ==================================================
echo   How to use - Excel Restyle
echo ==================================================
echo.
echo  WHAT IT DOES
echo    Brings the Excel files that were created BEFORE the new style to the same look as the new ones.
echo    White background, colored headers, centered wrapped text, auto fit, Table Style Dark 10.
echo    Merged cells keep working (they get the Dark 10 look instead of a real table).
echo.
echo  FILES IT UPDATES
echo    [Server path]\sender\...\group_lot_monitoring\[key].xlsx (the group Excel files).
echo.
echo  NOTES
echo    - Run it again any time: files already done are skipped.
echo    - If a file is open in Excel it is skipped. Close it and run again.
echo    - Files with a chart (trend) are never touched; the app rebuilds them on the next update.
echo    - Log: %LOG%
echo.
pause
goto menu

:run
if not exist "%APPDIR%\" mkdir "%APPDIR%"
echo Working... please wait.
start "" /wait "%EXE%" --restyle-excel
echo.
echo Done. Last log lines:
if exist "%LOG%" powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 12"
exit /b 0

:missing
echo TDK-TPC-Dashboard.exe was not found. The BAT looked in:
echo   %~dp0
echo   %~dp0publish\
echo Publish the app first, or put this BAT next to TDK-TPC-Dashboard.exe.
pause
goto menu
