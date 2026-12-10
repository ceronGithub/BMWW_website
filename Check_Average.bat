@echo off
rem  Check_Average.bat - finds why AVERAGE is blank (no graph) and, after you answer Y, fixes what can be fixed. Run on the machine PC.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Check_Average.ps1" %*
pause
