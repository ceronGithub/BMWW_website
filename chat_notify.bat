@echo off
setlocal EnableExtensions DisableDelayedExpansion
title BMWW Dashboard - Chat Notify
set "PS1=%~dp0chat_notify.ps1"
set "VBS=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\BMWW Dashboard Chat Notify.vbs"
set "FIND=Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*chat_notify.ps1*' -and $_.ProcessId -ne $PID }"

:menu
cls
echo   BMWW Dashboard - Chat Notify
echo   [1] Install   (start now and at every Windows login, hidden)
echo   [2] Uninstall (stop and remove from startup)
echo   [3] Status
echo   [4] Exit
choice /c 1234 /n /m "Choose 1-4: "
if errorlevel 4 exit /b 0
if errorlevel 3 goto status
if errorlevel 2 goto uninstall

if not exist "%PS1%" (
    echo chat_notify.ps1 was not found next to this file.
    pause
    goto menu
)
> "%VBS%" echo CreateObject("WScript.Shell").Run "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""%PS1%""", 0, False
wscript "%VBS%"
echo Installed and started.
pause
goto menu

:uninstall
if exist "%VBS%" del /q "%VBS%"
powershell -NoProfile -Command "%FIND% | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
echo Uninstalled and stopped.
pause
goto menu

:status
powershell -NoProfile -Command "if (%FIND%) { 'Status: Running' } else { 'Status: Not running' }"
if exist "%VBS%" (echo Auto-start at login: installed) else (echo Auto-start at login: not installed)
pause
goto menu
