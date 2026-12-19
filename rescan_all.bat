@echo off
setlocal EnableExtensions DisableDelayedExpansion
title BMWW - Rescan All

rem ============================================================
rem  rescan_all.bat
rem  The same as the RESCAN ALL button of Lot tracking, run from this BAT (no window), and then the master_trend is rebuilt by recipe:
rem   1) Lot tracking: re-reads Data source 2, 3, 4 and 5, fills in the missing slider counts, averages, recipes and automatic tags,
rem      reads the recipe written inside each lot DATA file, and infers the recipe of the older periods (before Data source 5 existed).
rem      Your own edits (Tag, Status, Operator, Remarks, groups, barcode) are kept. Saved to the Saving path and the Server path.
rem   2) master_trend: reads ALL of Data source 1 and splits it by the recipe of each record's time:
rem        master_trend\[recipe]\master_trend.xlsx   and   master_trend\(no recipe)\master_trend.xlsx  (data measured BEFORE there was a recipe)
rem      The Dashboard shows them in its Recipe box ("(no recipe)" and "All recipes (combined)"). Nothing is deleted from Data source 1.
rem  BMWW must be CLOSED (a running BMWW would write its own copy of lot_tracking.json over it). This BAT stops if BMWW is open.
rem  Runs BMWW.exe --rescan: no window, then it exits.  Needs BMWW.exe in the same folder (or in the publish folder next to this file).
rem  Log: %APPDATA%\BMWW\rescan\rescan.log
rem ============================================================

set "EXE="
for %%P in ("%~dp0BMWW.exe" "%~dp0publish\BMWW.exe" "%~dp0bin\Release\net8.0-windows\win-x64\BMWW.exe" "%~dp0bin\Debug\net8.0-windows\win-x64\BMWW.exe") do (
    if not defined EXE if exist "%%~P" set "EXE=%%~P"
)
set "APPDIR=%APPDATA%\BMWW\rescan"
set "LOG=%APPDIR%\rescan.log"

if /i "%~1"=="run" (
    if not defined EXE goto :missing
    call :run
    exit /b %ERRORLEVEL%
)

:menu
cls
echo ==================================================
echo   BMWW - Rescan All
echo ==================================================
echo   [1] Rescan now   (Lot tracking + master_trend by recipe)
echo   [2] Show log
echo   [3] How to use
echo   [4] Exit
echo.
choice /c 1234 /n /m "Choose 1-4: "
if errorlevel 4 exit /b 0
if errorlevel 3 goto help
if errorlevel 2 goto showlog
if errorlevel 1 goto now
goto menu

:now
if not defined EXE goto missing
call :run
pause
goto menu

:showlog
if exist "%LOG%" (powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 25") else (echo No log yet.)
pause
goto menu

:help
cls
echo ==================================================
echo   How to use - Rescan All
echo ==================================================
echo.
echo  WHEN TO USE IT
echo    After Data source 5 (recipe) was added: to fill in the recipe of the old lots and to bring the OLD trend data
echo    (measured before there was a recipe) back into the Dashboard trend chart under "(no recipe)".
echo.
echo  STEPS
echo    1. Close BMWW (the BAT stops if BMWW is open).
echo    2. Run this BAT, choose [1]. It can take a few minutes.
echo    3. Open the Dashboard ^> Recipe box: "(no recipe)" = old data, "All recipes (combined)" = everything with a divider at each recipe change.
echo.
echo  NOTES
echo    - Safe to run again any time. Your own edits in Lot tracking are kept.
echo    - A copy of the old master_trend.xlsx is kept once as before_recipe_master_trend.xlsx.
echo    - The same button still exists in BMWW ^> Lot tracking ^> RESCAN ALL.
echo    - Log: %LOG%
echo.
pause
goto menu

:run
tasklist /fi "imagename eq BMWW.exe" /nh 2>nul | find /i "BMWW.exe" >nul
if not errorlevel 1 (
    echo BMWW is open. Close BMWW first, then run this BAT again.
    exit /b 3
)
if not exist "%APPDIR%\" mkdir "%APPDIR%"
echo Working... please wait. This can take a few minutes.
start "" /wait "%EXE%" --rescan
set "RC=%ERRORLEVEL%"
echo.
if "%RC%"=="0" (echo Done.) else (echo Finished with a problem ^(code %RC%^). See the log.)
echo Last log lines:
if exist "%LOG%" powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 12"
exit /b %RC%

:missing
echo BMWW.exe was not found. The BAT looked in:
echo   %~dp0
echo   %~dp0publish\
echo Publish the app first, or put this BAT next to BMWW.exe.
pause
goto menu
