@echo off
setlocal EnableExtensions
title TDK-TPC - Update from folder
rem ============================================================
rem  Update_From_Folder.bat  -  walang internet / WiFi. Tinitingnan ang isang folder (lokal o shared path)
rem  kung may mas bagong file kaysa sa folder ng app na ito, at kung meron, kinokopya ang mga iyon.
rem
rem  PAANO:
rem    1) Ilagay sa UPDATE_SOURCE.txt (katabi nito) ang path ng folder na may bagong naka-unzip na build. Isang linya lang.
rem         hal.  \\SERVER\share\TDK-TPC_latest      o      D:\TDK-TPC_latest
rem    2) I-double-click ito (may tanong na Y/N), o
rem       gamitin sa shortcut ng app:  Update_From_Folder.bat /auto
rem         /auto       = walang tanong; kung wala o hindi maabot ang folder, buksan lang ang app; pagkatapos ng check, binubuksan ang app
rem         /dashboard  = ang Dashboard ang bubuksan imbes na TDK-TPC
rem    Puwede ring path ang argument:  Update_From_Folder.bat "\\SERVER\share\TDK-TPC_latest" /auto
rem
rem  Mga kinokopya: mga file na MAS BAGO sa source lang (/XO). Hindi binubura ang kahit ano sa folder ng app.
rem  Hindi ginagalaw: settings, Update_App.bat, Update_From_Folder.bat, UPDATE_SOURCE.txt.
rem ============================================================

set "APP=%~dp0"
if "%APP:~-1%"=="\" set "APP=%APP:~0,-1%"
set "AUTO=0"
set "OPEN=TDK-TPC.exe"
set "SRC="
for %%A in (%*) do call :arg "%%~A"

if not defined SRC if exist "%APP%\UPDATE_SOURCE.txt" set /p SRC=<"%APP%\UPDATE_SOURCE.txt"
if not defined SRC goto :nosrc
set "SRC=%SRC:"=%"
if "%SRC:~-1%"=="\" set "SRC=%SRC:~0,-1%"

if not exist "%SRC%\" goto :unreachable
set "FROM=%SRC%"
if not exist "%FROM%\TDK-TPC.exe" for /d %%D in ("%SRC%\*") do if exist "%%D\TDK-TPC.exe" set "FROM=%%D"
if not exist "%FROM%\TDK-TPC.exe" goto :noexe
if /i "%FROM%"=="%APP%" goto :same

set "XF=Update_App.bat Update_From_Folder.bat UPDATE_SOURCE.txt Slider_lapping_settings.json"
set "CNT=0"
for /f %%N in ('robocopy "%FROM%" "%APP%" /E /L /XO /NJH /NJS /NDL /NP /NC /NS /XF %XF% ^| find /c /v ""') do set "CNT=%%N"

if "%CNT%"=="0" echo Up to date. Nothing newer in the source folder.
if "%CNT%"=="0" goto :launch

echo Folder : %APP%
echo Source : %FROM%
echo New / newer files found: %CNT%
echo.
if "%AUTO%"=="0" (
    echo This closes TDK-TPC and the Dashboard, then copies the newer files.
    choice /c YN /n /m "Continue? (Y/N): "
    if errorlevel 2 exit /b 0
)

echo Closing the apps ...
taskkill /f /im TDK-TPC.exe >nul 2>&1
taskkill /f /im TDK-TPC-Dashboard.exe >nul 2>&1
timeout /t 2 /nobreak >nul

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
if "%AUTO%"=="1" if exist "%APP%\%OPEN%" start "" "%APP%\%OPEN%"
if "%AUTO%"=="0" if "%CNT%"=="0" timeout /t 3 /nobreak >nul
if "%AUTO%"=="0" if not "%CNT%"=="0" if exist "%APP%\%OPEN%" start "" "%APP%\%OPEN%"
exit /b 0

:arg
if /i "%~1"=="/auto" (set "AUTO=1" & exit /b 0)
if /i "%~1"=="/dashboard" (set "OPEN=TDK-TPC-Dashboard.exe" & exit /b 0)
if not defined SRC set "SRC=%~1"
exit /b 0

:nosrc
echo No source folder set. Put the folder path (one line) in:
echo   %APP%\UPDATE_SOURCE.txt
echo   e.g.  \\SERVER\share\TDK-TPC_latest
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:unreachable
echo Cannot reach the source folder: %SRC%
echo Check the path / network share (no update done).
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:noexe
echo TDK-TPC.exe was not found in: %SRC%
echo Put the unzipped app files (TDK-TPC.exe, ...) in that folder.
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch

:same
echo The source folder is the same as the app folder. Nothing to do.
if "%AUTO%"=="0" pause
set "CNT=0"
goto :launch
