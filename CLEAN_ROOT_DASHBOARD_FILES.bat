@echo off
cd /d "%~dp0"
echo Tinatanggal ang mga Dashboard file sa repo root (nasa Dashboard\ ang tamang kopya)...
if exist "Bookmarks.cs" del /f /q "Bookmarks.cs"
if exist "DamaView.xaml" del /f /q "DamaView.xaml"
if exist "DamaView.xaml.cs" del /f /q "DamaView.xaml.cs"
if exist "DashEndorsement.cs" del /f /q "DashEndorsement.cs"
if exist "DashImages.cs" del /f /q "DashImages.cs"
if exist "DashLoader.cs" del /f /q "DashLoader.cs"
if exist "DashLog.cs" del /f /q "DashLog.cs"
if exist "DashModels.cs" del /f /q "DashModels.cs"
if exist "DashSettings.cs" del /f /q "DashSettings.cs"
if exist "DashTheme.cs" del /f /q "DashTheme.cs"
if exist "Dashboard.csproj" del /f /q "Dashboard.csproj"
if exist "EndorsementTab.xaml" del /f /q "EndorsementTab.xaml"
if exist "EndorsementTab.xaml.cs" del /f /q "EndorsementTab.xaml.cs"
if exist "GameStart.cs" del /f /q "GameStart.cs"
if exist "GamesWindow.xaml" del /f /q "GamesWindow.xaml"
if exist "GamesWindow.xaml.cs" del /f /q "GamesWindow.xaml.cs"
if exist "LayoutVariants.cs" del /f /q "LayoutVariants.cs"
if exist "MiniGames.cs" del /f /q "MiniGames.cs"
if exist "ReaderFeed.cs" del /f /q "ReaderFeed.cs"
if exist "SettingsWindow.xaml" del /f /q "SettingsWindow.xaml"
if exist "SettingsWindow.xaml.cs" del /f /q "SettingsWindow.xaml.cs"
if exist "WindowsLogin.cs" del /f /q "WindowsLogin.cs"
if exist "dashboard_reader.bat" del /f /q "dashboard_reader.bat"
if exist "dashboard_reader.ps1" del /f /q "dashboard_reader.ps1"
if exist obj rmdir /s /q obj
if exist bin rmdir /s /q bin
echo Tapos na. Buksan ulit ang Visual Studio, Build - Rebuild Solution.
pause
