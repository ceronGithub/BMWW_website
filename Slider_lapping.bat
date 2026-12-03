@echo off
setlocal
title Slider_lapping
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET SDK 8 ay hindi naka-install.
    echo I-download: https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)

echo ==============================
echo   Slider_lapping
echo ==============================
echo  [1] Build and Run
echo  [2] Publish (single EXE + .NET runtime included, sa .\publish)
echo  [3] Exit
echo.
choice /c 123 /n /m "Piliin (1/2/3): "

if errorlevel 3 exit /b 0
if errorlevel 2 goto publish
if errorlevel 1 goto run

:run
dotnet run -c Release
if errorlevel 1 pause
exit /b 0

:publish
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ".\publish"
if errorlevel 1 (
    echo [ERROR] Pumalpak ang publish.
    pause
    exit /b 1
)
echo.
echo Tapos na: %~dp0publish\TDK-TPC.exe
pause
exit /b 0
