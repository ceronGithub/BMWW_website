@echo off
setlocal EnableExtensions DisableDelayedExpansion
title CLO1A - Sync

rem ============================================================
rem  clo1a_sync.bat
rem  Keeps reading the paths set in CLO1A.exe (CLO1A_settings.json): PTR, FS, PROFILE, MASTER, CLO1A.
rem  A blank path is skipped. Every new or changed file is sent to
rem      [Server path]\CLO1A\[Machine name]\[PTR|FS|PROFILE|MASTER|CLO1A]\[yyyy-MM-dd]\
rem  The Machine name (required) is asked in CLO1A.exe: all sent files are inside that subfolder.
rem  Scans every 2 seconds. A path can be a folder or a single file.
rem  and written in [Server path]\CLO1A\_log\[PC name].csv (Machine + Sender PC) for the Dashboard CLO1A tab.
rem  It only reads the sources; it never changes or deletes them.
rem  Install adds it to the Windows Startup folder: it starts at login, hidden in the background.
rem  Needs clo1a_sync.ps1 in the same folder.
rem ============================================================

set "PS1=%~dp0clo1a_sync.ps1"
set "APPDIR=%APPDATA%\CLO1A"
rem  Saving path: kung may itinakda ang user sa CLO1A.exe, nasa saving_path.txt (laging nasa %APPDATA%\CLO1A). Dito ang heartbeat.txt at sync.log.
if exist "%APPDIR%\saving_path.txt" for /f "usebackq delims=" %%L in ("%APPDIR%\saving_path.txt") do if not "%%L"=="" set "APPDIR=%%~L"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\CLO1A Sync.vbs"
rem  Installed copy: Install copies this BAT and its .ps1 into [Saving path]\installed_bat and Startup runs that copy (not the folder next to the exe).
rem  Uninstall removes the Startup entry and that installed copy. The original files next to the exe are never touched.
set "INSTDIR=%APPDIR%\installed_bat"
set "INSTBAT=%INSTDIR%\clo1a_sync.bat"
set "INSTPS1=%INSTDIR%\clo1a_sync.ps1"
set "BEAT=%APPDIR%\heartbeat.txt"

if /i "%~1"=="hidden" goto hidden
if /i "%~1"=="install" (set "ONESHOT=1" & goto install)

:menu
cls
echo ==================================================
echo   CLO1A - Sync
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live (run in this window)
echo   [7] Help      (full instructions)
echo   [8] Exit
echo.
choice /c 12345678 /n /m "Choose 1-8: "
if errorlevel 8 exit /b 0
if errorlevel 7 goto help
if errorlevel 6 goto watch
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

:install
if not exist "%PS1%" goto missing
if not exist "%INSTDIR%\" mkdir "%INSTDIR%"
if /i "%~dp0"=="%INSTDIR%\" goto copied
copy /y "%~f0" "%INSTBAT%" >nul
copy /y "%PS1%" "%INSTPS1%" >nul
:copied
if not exist "%INSTBAT%" goto copyfail
if not exist "%INSTPS1%" goto copyfail
> "%VBS%" echo CreateObject("WScript.Shell").Run "cmd /c """"%INSTBAT%"""" hidden", 0, False
echo Installed in the Saving path: %INSTDIR%
echo It will start hidden at every Windows login.
set "PS1=%INSTPS1%"
call :launch
pause
if defined ONESHOT exit /b 0
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
call :kill
call :removecopy
echo Uninstalled and stopped. Startup entry and the installed copy in the Saving path were removed.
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
if exist "%APPDIR%\sync.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\sync.log' -Tail 8")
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
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*clo1a_sync.ps1*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

:help
cls
echo ==================================================
echo   CLO1A - Sync - Help
echo ==================================================
echo   WHAT IT DOES
echo     Keeps reading the paths set in CLO1A.exe and sends every
echo     new or changed file to the SERVER path. Sources are only
echo     read: nothing is changed or deleted.
echo.
echo   SETUP (each PC that sends)
echo     1. Open CLO1A.exe, enter the Machine name and the paths, Save.
echo        PTR, FS, PROFILE, MASTER, CLO1A can be blank (skipped).
echo        SERVER is required.
echo     2. Run this file and choose [1] Install.
echo        It copies this BAT into the Saving path (installed_bat folder),
echo        then starts now and at every Windows login, hidden.
echo.
echo   UNINSTALL
echo     Choose [2]. It stops the sync, removes it from Startup and deletes
echo     the installed copy in the Saving path (installed_bat folder).
echo     Your settings and files are not touched.
echo.
echo   WHERE FILES GO
echo     [Server]\CLO1A\[Machine name]\[PTR or FS or PROFILE
echo       or MASTER or CLO1A]\[date]\
echo     The Machine name is set in CLO1A.exe (required).
echo     The date folder is yyyy-MM-dd of the file.
echo     A path can be a folder or a single file.
echo     The paths are scanned every 2 seconds.
echo     [Server]\CLO1A\_log\[PC name].csv   (read by Dashboard CLO1A tab)
echo.
echo   OTHER OPTIONS
echo     [3] Start and [4] Stop affect this session only.
echo     [5] Status shows Running or not, and the last log lines.
echo     [6] Watch live runs the sync in this window.
echo.
echo   NOTE  clo1a_sync.ps1 must be in the same folder as this file.
echo ==================================================
pause
goto menu

:removecopy
if not exist "%INSTDIR%\" exit /b 0
if /i "%~dp0"=="%INSTDIR%\" goto removelater
if exist "%INSTBAT%" del /q "%INSTBAT%"
if exist "%INSTPS1%" del /q "%INSTPS1%"
rd "%INSTDIR%" 2>nul
exit /b 0
:removelater
rem  this BAT is the installed copy itself: remove the files a moment later, after it has exited
powershell -NoProfile -Command "Start-Process -WindowStyle Hidden -FilePath powershell -ArgumentList '-NoProfile','-Command','Start-Sleep 3; Remove-Item -LiteralPath ''%INSTBAT%'',''%INSTPS1%'' -ErrorAction SilentlyContinue; Remove-Item -LiteralPath ''%INSTDIR%'' -ErrorAction SilentlyContinue'"
exit /b 0

:copyfail
echo Could not copy the BAT into the Saving path: %INSTDIR%
pause
goto menu

:missing
echo clo1a_sync.ps1 was not found next to this file.
pause
goto menu
