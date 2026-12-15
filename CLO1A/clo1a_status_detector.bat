@echo off
setlocal EnableExtensions DisableDelayedExpansion
title CLO1A - Status Detector

rem ============================================================
rem  clo1a_status_detector.bat
rem  Watches the CLO1A sender (clo1a_sync) and reports its status: Running / Stopped.
rem  Running = clo1a_sync updated its heartbeat within the last 60 seconds.
rem  The status is saved in the Saving path (set in CLO1A.exe, default %APPDATA%\CLO1A) as status.txt
rem  and sent to [Server path]\CLO1A\_status\[PC name].detect.txt, where the Dashboard CLO1A tab shows it.
rem  It only reads clo1a_sync's files; it never changes or deletes anything else.
rem  Install adds it to the Windows Startup folder: it starts at login, hidden in the background.
rem  Needs clo1a_status_detector.ps1 in the same folder.
rem ============================================================

set "PS1=%~dp0clo1a_status_detector.ps1"
set "APPDIR=%APPDATA%\CLO1A"
rem  Saving path: if the user set one in CLO1A.exe it is in saving_path.txt (always in %APPDATA%\CLO1A).
if exist "%APPDIR%\saving_path.txt" for /f "usebackq delims=" %%L in ("%APPDIR%\saving_path.txt") do if not "%%L"=="" set "APPDIR=%%~L"
set "STARTUP=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup"
set "VBS=%STARTUP%\CLO1A Status Detector.vbs"
rem  Installed copy: Install copies this BAT and its .ps1 into [Saving path]\installed_bat and Startup runs that copy (not the folder next to the exe).
rem  Uninstall removes the Startup entry and that installed copy. The original files next to the exe are never touched.
set "INSTDIR=%APPDIR%\installed_bat"
set "INSTBAT=%INSTDIR%\clo1a_status_detector.bat"
set "INSTPS1=%INSTDIR%\clo1a_status_detector.ps1"
set "BEAT=%APPDIR%\detector_heartbeat.txt"
set "STATUS=%APPDIR%\status.txt"

if /i "%~1"=="hidden" goto hidden
if /i "%~1"=="install" (set "ONESHOT=1" & goto install)

:menu
cls
echo ==================================================
echo   CLO1A - Status Detector
echo ==================================================
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Start     (hidden, this session only)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live (run in this window)
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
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
if exist "%BEAT%" powershell -NoProfile -Command "if (((Get-Date) - (Get-Item -LiteralPath '%BEAT%').LastWriteTime).TotalSeconds -lt 30) { exit 0 } else { exit 1 }" && set "MSG=Running"
echo Status detector: %MSG%
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
echo Saving path: %APPDIR%
if exist "%STATUS%" (echo. & echo Last detected: & type "%STATUS%")
if exist "%APPDIR%\detector.log" (echo. & echo Last log lines: & powershell -NoProfile -Command "Get-Content -LiteralPath '%APPDIR%\detector.log' -Tail 8")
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
powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*clo1a_status_detector.ps1*' -and $_.ProcessId -ne $PID } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
exit /b 0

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
echo clo1a_status_detector.ps1 was not found next to this file.
pause
goto menu
