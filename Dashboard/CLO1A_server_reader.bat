@echo off
setlocal EnableExtensions DisableDelayedExpansion
title TDK-TPC Dashboard - CLO1A Reader

rem ============================================================
rem  CLO1A_server_reader.bat
rem  Keeps scanning the CLO1A folder on the Server path every 2 seconds and keeps a local copy of the CLO1A send log
rem  (_log) and sender status (_status) in %APPDATA%\Dashboard\CLO1AReader\Cache. The Dashboard CLO1A tab reads that
rem  local copy, so a slow or broken network cannot make the Dashboard lag.
rem  Install asks for the Server path (the folder that contains the CLO1A folder). Choose [7] to change it later.
rem  It only reads the server; it never writes or deletes anything there. Needs CLO1A_server_reader.ps1 in the same folder.
rem ============================================================

set "PS1=%~dp0CLO1A_server_reader.ps1"
set "APPDIR=%APPDATA%\Dashboard\CLO1AReader"
set "SPFILE=%APPDIR%\server_path.txt"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\TDK-TPC Dashboard CLO1A Reader.vbs"
set "BEAT=%APPDIR%\heartbeat.txt"

if /i "%~1"=="hidden" goto hidden

:menu
cls
echo ==================================================
echo   TDK-TPC Dashboard - CLO1A Reader
echo ==================================================
echo   [1] Install   (ask Server path, start now and at every login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live (run in this window)
echo   [7] Change Server path
echo   [8] Exit
echo.
choice /c 12345678 /n /m "Choose 1-8: "
if errorlevel 8 exit /b 0
if errorlevel 7 goto setpath
if errorlevel 6 goto watch
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

:install
if not exist "%PS1%" goto missing
call :askpath
if errorlevel 1 goto menu
> "%VBS%" echo CreateObject("WScript.Shell").Run "cmd /c """"%~f0"""" hidden", 0, False
echo Installed. It will start hidden at every Windows login.
call :launch
pause
goto menu

:setpath
call :askpath
if errorlevel 1 goto menu
echo The reader uses the new Server path on its next scan (within 2 seconds).
pause
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :kill
echo Uninstalled and stopped. The saved Server path is kept: %SPFILE%
pause
goto menu

:start
if not exist "%PS1%" goto missing
if not exist "%SPFILE%" (
    call :askpath
    if errorlevel 1 goto menu
)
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
if exist "%BEAT%" powershell -NoProfile -Command "if (((Get-Date) - (Get-Item -LiteralPath '%BEAT%').LastWriteTime).TotalSeconds -lt 30) { exit 0 } else { exit 1 }" && set "MSG=Running"
echo Status: %MSG%
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
if exist "%SPFILE%" (echo Server path: & powershell -NoProfile -Command "Get-Content -LiteralPath '%SPFILE%' -Encoding UTF8 -TotalCount 1") else (echo Server path: not set yet)
if exist "%APPDIR%\reader.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\reader.log' -Tail 5")
pause
goto menu

:watch
if not exist "%PS1%" goto missing
if not exist "%SPFILE%" (
    call :askpath
    if errorlevel 1 goto menu
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%PS1%"
pause
goto menu

:hidden
powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%PS1%"
exit /b 0

:askpath
if not exist "%APPDIR%\" mkdir "%APPDIR%"
set "DEF="
for /f "usebackq delims=" %%A in (`powershell -NoProfile -Command "try { $t = ''; if (Test-Path -LiteralPath '%SPFILE%') { $t = [string](Get-Content -LiteralPath '%SPFILE%' -Encoding UTF8 -TotalCount 1) }; if (-not $t.Trim()) { $j = Get-Content -LiteralPath (Join-Path $env:APPDATA 'Dashboard\dashboard_settings.json') -Raw -Encoding UTF8 | ConvertFrom-Json; $t = [string]$j.ServerPath }; $t.Trim() } catch { '' }"`) do if not defined DEF set "DEF=%%A"
echo.
echo Enter the Server path: the folder that contains the CLO1A folder
echo (the same Server path that CLO1A.exe sends to), for example \\server\share\TDK
if defined DEF echo Press Enter to keep: %DEF%
set "SP="
set /p "SP=Server path: "
if not defined SP set "SP=%DEF%"
if not defined SP (
    echo No Server path was entered.
    pause
    exit /b 1
)
set "SP=%SP:"=%"
if not exist "%SP%\" (
    echo That folder was not found: %SP%
    echo Use a full path, for example D:\Data or \\server\share.
    pause
    exit /b 1
)
set "CLO1A_SP=%SP%"
powershell -NoProfile -Command "Set-Content -LiteralPath '%SPFILE%' -Value $env:CLO1A_SP -Encoding UTF8"
echo Server path saved: %SP%
exit /b 0

:launch
if not exist "%APPDIR%\" mkdir "%APPDIR%"
powershell -NoProfile -Command "Start-Process -WindowStyle Hidden -FilePath powershell -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-File','\"%PS1%\"'"
exit /b 0

:kill
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*CLO1A_server_reader.ps1*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:missing
echo CLO1A_server_reader.ps1 was not found next to this file.
pause
goto menu
