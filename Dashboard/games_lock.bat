@echo off
setlocal
title TDK-TPC Dashboard - Games password lock
rem Changes the lock file of the Games password: [Server path]\settings\games_password.lock
rem Asks for the lock password, then for the new Games password.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0games_lock.ps1" %*
echo.
pause
