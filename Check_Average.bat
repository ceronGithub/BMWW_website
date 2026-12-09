@echo off
rem  Check_Average.bat - READ ONLY check for blank AVERAGE / missing graph. Run on the machine PC.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Check_Average.ps1" %*
pause
