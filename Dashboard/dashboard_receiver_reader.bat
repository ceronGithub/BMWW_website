@echo off
set "PS=powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dashboard_receiver_reader.ps1""
:menu
echo.
echo  [1] Install  [2] Uninstall  [3] Start  [4] Stop  [5] Status  [0] Exit
set "c="
set /p c=Choose: 
if "%c%"=="1" %PS% install
if "%c%"=="2" %PS% uninstall
if "%c%"=="3" %PS% start
if "%c%"=="4" %PS% stop
if "%c%"=="5" %PS% status
if "%c%"=="0" exit /b
goto menu
