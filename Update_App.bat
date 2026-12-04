@echo off
setlocal EnableExtensions
title TDK-TPC - Update ALL (one click)
rem ============================================================
rem  Update_App.bat  -  isang click na update ng TDK-TPC at TDK-TPC Dashboard sa PC na ito.
rem  Kinukuha ang pinakabagong build (TDK-TPC-win-x64.zip), isinasara ang mga app, pinapalitan ang mga file
rem  sa folder na ito, at binubuksan ulit ang TDK-TPC. Hindi ginagalaw ang settings (nasa %APPDATA%).
rem
rem  Source ng zip (sa ayos):
rem    1) argument:   Update_App.bat "\\server\share\TDK-TPC-win-x64.zip"   (o URL)
rem    2) file na UPDATE_SOURCE.txt katabi nito (isang linya: path o URL) - para iisa lang ang ie-edit sa buong team
rem    3) default:    ang GitHub release "latest-build" ng BMWW_website
rem ============================================================

set "APP=%~dp0"
if "%APP:~-1%"=="\" set "APP=%APP:~0,-1%"
set "SRC=%~1"
if "%SRC%"=="" if exist "%APP%\UPDATE_SOURCE.txt" set /p SRC=<"%APP%\UPDATE_SOURCE.txt"
if "%SRC%"=="" set "SRC=https://github.com/ceronGithub/BMWW_website/releases/download/latest-build/TDK-TPC-win-x64.zip"

set "TMP_ZIP=%TEMP%\TDK-TPC-update.zip"
set "TMP_DIR=%TEMP%\TDK-TPC-update"

echo Folder : %APP%
echo Source : %SRC%
echo.
echo This closes TDK-TPC and the Dashboard, then replaces the files in this folder.
choice /c YN /n /m "Continue? (Y/N): "
if errorlevel 2 exit /b 0

echo.
echo [1/4] Downloading / copying the update ...
if exist "%TMP_ZIP%" del /q "%TMP_ZIP%"
echo %SRC% | findstr /i /b "http" >nul
if %errorlevel%==0 (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; Invoke-WebRequest -UseBasicParsing -Uri '%SRC%' -OutFile '%TMP_ZIP%'"
) else (
    copy /y "%SRC%" "%TMP_ZIP%" >nul
)
if not exist "%TMP_ZIP%" (
    echo Cannot get the update from: %SRC%
    echo Check the network / the path, or put the zip path in UPDATE_SOURCE.txt.
    pause
    exit /b 1
)

echo [2/4] Extracting ...
if exist "%TMP_DIR%" rmdir /s /q "%TMP_DIR%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -Force -Path '%TMP_ZIP%' -DestinationPath '%TMP_DIR%'"
if errorlevel 1 (
    echo Cannot extract the zip.
    pause
    exit /b 1
)

echo [3/4] Closing the apps ...
taskkill /f /im TDK-TPC.exe >nul 2>&1
taskkill /f /im TDK-TPC-Dashboard.exe >nul 2>&1
timeout /t 2 /nobreak >nul

echo [4/4] Replacing the files ...
rem Ang zip ay maaaring may isang folder sa loob: hanapin ang folder na may TDK-TPC.exe
set "FROM=%TMP_DIR%"
if not exist "%FROM%\TDK-TPC.exe" for /d %%D in ("%TMP_DIR%\*") do if exist "%%D\TDK-TPC.exe" set "FROM=%%D"
robocopy "%FROM%" "%APP%" /E /R:2 /W:2 /NFL /NDL /NJH /NJS /XF Update_App.bat UPDATE_SOURCE.txt
if errorlevel 8 (
    echo Some files could not be replaced. Close everything that uses this folder and run again.
    pause
    exit /b 1
)

del /q "%TMP_ZIP%" >nul 2>&1
rmdir /s /q "%TMP_DIR%" >nul 2>&1
echo.
echo Update done. Starting TDK-TPC ...
if exist "%APP%\TDK-TPC.exe" start "" "%APP%\TDK-TPC.exe"
timeout /t 3 /nobreak >nul
exit /b 0
