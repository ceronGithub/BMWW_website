@echo off
setlocal EnableExtensions DisableDelayedExpansion
title Slider_lapping - Sender Sync

rem ============================================================
rem  Sender_Sync.bat
rem  Keeps  [Server path]\sender\[PC name]\[Sender name]  up to date.
rem  It keeps checking the Saving path and copies every new or
rem  changed export to the server. It only copies, it never deletes.
rem
rem    Saving\Correlation\<Master|Calibration>\<PC>\*   ->  Sender\Correlation\<Master|Calibration>\*
rem    Saving\Repeatability\<Master|Calibration>\<PC>\* ->  Sender\Repeatability\<Master|Calibration>\*
rem    Saving\trend\<PC>\master_trend.xlsx, master_trend.png, trend_latest.png  ->  Sender\trend\
rem
rem  The paths are read from the TDK-TPC Settings (Slider_lapping_settings.json).
rem  Install also adds it to the Windows Startup folder: it starts at login, hidden in the background
rem  (no window). Use [4] Stop in the menu to stop it.
rem ============================================================

set "APPDIR=%APPDATA%\Slider_lapping\SenderSync"
set "CFG=%APPDIR%\installed.cfg"
set "LOCK=%APPDIR%\sync.lock"
set "STOP=%APPDIR%\stop.flag"
set "LOG=%APPDIR%\sync.log"
set "TMPLOG=%APPDIR%\last_copy.tmp"
set "SS_BAT=%~f0"
set "SS_LOG=%LOG%"
set "VBS=%APPDIR%\SenderSyncHidden.vbs"
set "BEAT=%APPDIR%\heartbeat.txt"
set "SS_VBS=%VBS%"
set "INTERVAL=30"
set "MACHINE=%COMPUTERNAME%"
set "LASTERR="

if /i "%~1"=="hidden" goto hidden
if /i "%~1"=="start" goto start

:menu
cls
echo ==================================================
echo   Slider_lapping - Sender Sync
echo ==================================================
echo   Keeps [Server]\sender\[PC]\[Sender] up to date
echo   with the files in your Saving path.
echo.
echo   [1] Install
echo   [2] Uninstall
echo   [3] Start   (in the background, no window)
echo   [4] Stop
echo   [5] Status
echo   [6] Watch live  (run in this window)
echo   [7] Exit
echo.
choice /c 1234567 /n /m "Choose 1-7: "
if errorlevel 7 exit /b 0
if errorlevel 6 goto start
if errorlevel 5 goto status
if errorlevel 4 goto stop
if errorlevel 3 goto bg_start
if errorlevel 2 goto uninstall
if errorlevel 1 goto install
goto menu

rem ------------------------------------------------------------
:install
cls
echo === Install ===
echo.
call :load_settings
if not errorlevel 1 goto install_go
echo %ERR%
echo.
echo Open TDK-TPC, go to Settings, press Change settings and fill in
echo the Server path, Saving path and Sender name first.
pause
goto menu

:install_go
echo Saving path   : %SAVING%
echo Server path   : %SERVER%
echo Sender folder : %DEST%
echo.
set "IV="
set /p "IV=Check every how many seconds? [5-3600, Enter = 30]: "
if not defined IV set "IV=30"
set "IVBAD="
for /f "delims=0123456789" %%X in ("%IV%") do set "IVBAD=1"
if defined IVBAD goto iv_bad
set "IVN="
set /a IVN=%IV%+0 2>nul
if not defined IVN goto iv_bad
if %IVN% LSS 5 goto iv_bad
if %IVN% GTR 3600 goto iv_bad
goto iv_ok

:iv_bad
echo.
echo Enter a whole number from 5 to 3600.
pause
goto menu

:iv_ok
if not exist "%APPDIR%\" mkdir "%APPDIR%"
> "%CFG%" echo INTERVAL=%IVN%
>> "%CFG%" echo INSTALLED_ON=%date% %time%
if not exist "%DEST%\" mkdir "%DEST%" 2>nul
if exist "%DEST%\" goto install_dest_ok
echo.
echo Cannot create the sender folder. Check that the Server path is reachable.
echo The settings were saved, so you can run Install again later.
pause
goto menu

:install_dest_ok
> "%VBS%" echo q = Chr(34)
>> "%VBS%" echo bat = "%SS_BAT%"
>> "%VBS%" echo CreateObject("WScript.Shell").Run "cmd /c " ^& q ^& q ^& bat ^& q ^& " hidden" ^& q, 0, False
powershell -NoProfile -ExecutionPolicy Bypass -Command "$w=New-Object -ComObject WScript.Shell; $d=[Environment]::GetFolderPath('Desktop'); $s=$w.CreateShortcut($d+'\Sender Sync.lnk'); $s.TargetPath=$env:SS_BAT; $s.WorkingDirectory=Split-Path $env:SS_BAT; $s.Description='Slider_lapping Sender Sync (menu)'; $s.Save(); $t=[Environment]::GetFolderPath('Startup'); $u=$w.CreateShortcut($t+'\Sender Sync.lnk'); $u.TargetPath=$env:SystemRoot+'\System32\wscript.exe'; $u.Arguments='//B '+[char]34+$env:SS_VBS+[char]34; $u.WorkingDirectory=Split-Path $env:SS_BAT; $u.Description='Slider_lapping Sender Sync (runs hidden at login)'; $u.Save()" >nul 2>nul
call :log "Installed. Checking every %IVN% seconds."
echo.
echo Doing the first copy...
call :sync_all
if errorlevel 1 echo First copy skipped: %ERR%
echo.
echo Installed.
echo - Sender Sync starts by itself every time you log in to Windows. It runs
echo   hidden in the background, so there is no window to close.
echo - A "Sender Sync" shortcut on your Desktop opens this menu (Start, Stop, Status).
echo.
choice /c YN /n /m "Start Sender Sync now? Y/N: "
if errorlevel 2 goto menu
call :bg_launch
if "%RUNNING%"=="1" (echo Sender Sync is now running in the background.) else echo It did not start. Try [6] Watch live to see why.
pause
goto menu

rem ------------------------------------------------------------
:uninstall
cls
echo === Uninstall ===
echo.
if exist "%APPDIR%\" goto un_ask
echo Sender Sync is not installed.
pause
goto menu

:un_ask
echo This stops Sender Sync, deletes its Desktop and Startup shortcuts, its settings and its log,
echo so it no longer starts at login.
echo Files already copied to the server and to your Saving path are NOT deleted.
echo.
choice /c YN /n /m "Uninstall now? Y/N: "
if errorlevel 2 goto menu
call :is_running
if "%RUNNING%"=="0" goto un_do
echo Stopping the running Sender Sync...
call :stop_running
if errorlevel 1 goto un_fail
goto un_do

:un_fail
echo Could not stop it. Try again in a few seconds.
pause
goto menu

:un_do
powershell -NoProfile -ExecutionPolicy Bypass -Command "Remove-Item -Force -ErrorAction SilentlyContinue ([Environment]::GetFolderPath('Desktop')+'\Sender Sync.lnk'), ([Environment]::GetFolderPath('Startup')+'\Sender Sync.lnk')" >nul 2>nul
rd /s /q "%APPDIR%" >nul 2>nul
echo.
echo Sender Sync was uninstalled.
pause
goto menu

rem ------------------------------------------------------------
:bg_start
cls
echo === Start in the background ===
echo.
if exist "%VBS%" goto bg_ok
echo Sender Sync is not installed yet. Choose [1] Install first.
pause
goto menu

:bg_ok
call :is_running
if "%RUNNING%"=="0" goto bg_go
echo Sender Sync is already running. Choose [4] Stop to stop it.
pause
goto menu

:bg_go
call :bg_launch
if "%RUNNING%"=="1" (echo Sender Sync is now running in the background. There is no window to close.) else echo It did not start. Try [6] Watch live to see why.
pause
goto menu

:stop
cls
echo === Stop ===
echo.
call :is_running
if "%RUNNING%"=="1" goto stop_go
echo Sender Sync is not running.
pause
goto menu

:stop_go
echo Stopping Sender Sync...
call :stop_running
if errorlevel 1 goto stop_fail
echo Sender Sync was stopped. It starts again at your next login, or choose [3] Start.
pause
goto menu

:stop_fail
echo Could not stop it. Try again in a few seconds.
pause
goto menu

rem ------------------------------------------------------------
:status
cls
echo === Status ===
echo.
if exist "%CFG%" goto st_installed
echo Installed : No   (choose [1] Install)
goto st_paths

:st_installed
echo Installed : Yes
for /f "usebackq tokens=1,* delims==" %%A in ("%CFG%") do if /i "%%A"=="INTERVAL" set "INTERVAL=%%B"
echo Interval  : every %INTERVAL% seconds
call :is_running
if "%RUNNING%"=="1" (echo Running   : Yes) else echo Running   : No
if exist "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Sender Sync.lnk" (echo At login   : Starts automatically) else echo At login   : Does not start automatically

:st_paths
call :load_settings
if errorlevel 1 goto st_err
echo Saving    : %SAVING%
echo Server    : %SERVER%
echo Sender    : %DEST%
goto st_log

:st_err
echo Settings  : %ERR%

:st_log
echo.
if not exist "%LOG%" goto st_end
echo Last log lines:
powershell -NoProfile -Command "Get-Content -Tail 8 -LiteralPath $env:SS_LOG"

:st_end
echo.
pause
goto menu

rem ------------------------------------------------------------
:start
if exist "%CFG%" goto start_ok
echo Sender Sync is not installed yet.
echo Run Sender_Sync.bat and choose [1] Install first.
pause
exit /b 1

:start_ok
for /f "usebackq tokens=1,* delims==" %%A in ("%CFG%") do if /i "%%A"=="INTERVAL" set "INTERVAL=%%B"
call :is_running
if "%RUNNING%"=="0" goto start_go
echo Sender Sync is already running (hidden or in another window). Choose [4] Stop first.
pause
exit /b 0

:start_go
del "%STOP%" >nul 2>nul
cls
echo ==================================================
echo   Sender Sync is running (live view)
echo   Checking every %INTERVAL% seconds.
echo   Keep this window open. Close it or press Ctrl+C to stop.
echo ==================================================
echo.
2>nul (
  9>>"%LOCK%" (
    call :loop
  )
) || (
  echo Could not start. Another Sender Sync may be running.
)
echo.
pause
exit /b 0

rem ------------------------------------------------------------
:hidden
if not exist "%CFG%" exit /b 1
for /f "usebackq tokens=1,* delims==" %%A in ("%CFG%") do if /i "%%A"=="INTERVAL" set "INTERVAL=%%B"
call :is_running
if "%RUNNING%"=="1" exit /b 0
del "%STOP%" >nul 2>nul
2>nul (
  9>>"%LOCK%" (
    call :loop
  )
)
exit /b 0

rem Starts the hidden background copy (the VBS launcher has no window). Sets RUNNING.
:bg_launch
del "%STOP%" >nul 2>nul
start "" "%SystemRoot%\System32\wscript.exe" //B "%VBS%"
ping -n 5 127.0.0.1 >nul
call :is_running
exit /b 0

rem Asks a running Sender Sync to stop and waits. Errorlevel 1 if it did not stop.
:stop_running
call :is_running
if "%RUNNING%"=="0" exit /b 0
> "%STOP%" echo stop
set /a TRIES=0

:sr_wait
call :is_running
if "%RUNNING%"=="0" exit /b 0
set /a TRIES+=1
if %TRIES% GTR 60 goto sr_fail
ping -n 2 127.0.0.1 >nul
goto sr_wait

:sr_fail
del "%STOP%" >nul 2>nul
exit /b 1

rem ------------------------------------------------------------
:loop
call :log "Sender Sync started. Checking every %INTERVAL% seconds."
:loop_next
if exist "%STOP%" goto loop_end
for %%F in ("%LOG%") do if %%~zF GTR 1048576 move /y "%LOG%" "%LOG%.old" >nul 2>nul
call :cycle
set /a WAITED=0

:loop_wait
if exist "%STOP%" goto loop_end
ping -n 2 127.0.0.1 >nul
set /a WAITED+=1
if %WAITED% LSS %INTERVAL% goto loop_wait
goto loop_next

:loop_end
del "%STOP%" >nul 2>nul
del "%BEAT%" >nul 2>nul
call :log "Sender Sync stopped."
exit /b 0

rem One check. The settings are read every time, so a changed path is picked up.
:cycle
call :load_settings
if errorlevel 1 goto cycle_err
call :sync_all
if errorlevel 1 goto cycle_err
> "%BEAT%" echo OK
if defined LASTERR call :log "Back to normal."
set "LASTERR="
exit /b 0

rem The Settings page reads this file to show if Sender Sync is really running.
:cycle_err
> "%BEAT%" echo WAITING: %ERR%
if "%ERR%"=="%LASTERR%" exit /b 0
set "LASTERR=%ERR%"
call :log "Waiting: %ERR%"
exit /b 0

rem ------------------------------------------------------------
rem Reads Saving path, Server path and Sender name from the app settings.
rem Sets SAVING, SERVER, SENDER, DEST. Errorlevel 1 and ERR if something is missing.
:load_settings
set "SAVING="
set "SERVER="
set "SENDER="
set "DEST="
set "ERR="
for /f "usebackq tokens=1,* delims==" %%A in (`powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='SilentlyContinue'; $a=Join-Path $env:APPDATA 'Slider_lapping'; $f=$null; $p=Join-Path $a 'location.txt'; if(Test-Path $p){$d=(Get-Content -Raw $p).Trim(); $f=Join-Path $d 'Slider_lapping_settings.json'}; if(-not $f -or -not (Test-Path $f)){$f=Join-Path $a 'settings.json'}; $j=Get-Content -Raw $f | ConvertFrom-Json; 'S='+(($j.SavingPath+'').Trim().TrimEnd('\')); 'V='+(($j.ServerPath+'').Trim().TrimEnd('\')); 'N='+(($j.SenderName+'').Trim())"`) do if "%%A"=="S" (set "SAVING=%%B") else if "%%A"=="V" (set "SERVER=%%B") else if "%%A"=="N" set "SENDER=%%B"
if not defined SAVING set "ERR=The Saving path is not set in the TDK-TPC Settings." & exit /b 1
if not defined SERVER set "ERR=The Server path is not set in the TDK-TPC Settings." & exit /b 1
if not defined SENDER set "ERR=The Sender name is not set in the TDK-TPC Settings." & exit /b 1
if /i "%SAVING%"=="%SERVER%" set "ERR=The Saving path and the Server path are the same, so there is nothing to copy." & exit /b 1
set "DEST=%SERVER%\sender\%MACHINE%\%SENDER%"
exit /b 0

rem ------------------------------------------------------------
rem Copies everything new or changed from the Saving path to the sender folder.
:sync_all
if not exist "%SAVING%\" set "ERR=The Saving path cannot be found." & exit /b 1
if not exist "%SERVER%\" set "ERR=The Server path cannot be reached." & exit /b 1
for %%T in (Correlation Repeatability) do if exist "%SAVING%\%%T\" for /d %%K in ("%SAVING%\%%T\*") do if exist "%%~fK\%MACHINE%\" call :copy_dir "%%~fK\%MACHINE%" "%DEST%\%%T\%%~nxK"
if exist "%SAVING%\trend\%MACHINE%\" call :copy_dir "%SAVING%\trend\%MACHINE%" "%DEST%\trend" master_trend.xlsx master_trend.png trend_latest.png
exit /b 0

rem %1 = source folder, %2 = target folder, %3..%5 = optional file names (all files if none)
rem /XO = only newer files, /XF ~* = skip temporary files, nothing is deleted.
:copy_dir
robocopy "%~1" "%~2" %3 %4 %5 /E /XO /FFT /R:1 /W:1 /NP /NJH /NJS /NDL /NC /NS /XF ~* /LOG:"%TMPLOG%" >nul 2>nul
if errorlevel 8 goto copy_failed
findstr /r /c:"[^ ]" "%TMPLOG%" >nul 2>nul
if errorlevel 1 exit /b 0
call :log "Updated: %~2"
type "%TMPLOG%" >> "%LOG%"
type "%TMPLOG%"
exit /b 0

:copy_failed
call :log "ERROR copying to %~2. A file may be open in Excel, or the server is not reachable."
exit /b 0

rem Sets RUNNING=1 when another Sender Sync window holds the lock.
:is_running
set "RUNNING=0"
if not exist "%LOCK%" exit /b 0
2>nul ( 9>>"%LOCK%" ( echo.>nul ) ) || set "RUNNING=1"
exit /b 0

rem Writes a line to the log file and to the screen.
:log
setlocal EnableDelayedExpansion
set "MSG=%~1"
if not exist "%APPDIR%\" mkdir "%APPDIR%" >nul 2>nul
>>"%LOG%" echo [!date! !time!] !MSG!
echo [!time!] !MSG!
endlocal
exit /b 0
