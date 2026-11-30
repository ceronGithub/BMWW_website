# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/). Version: MAJOR.MINOR.PATCH (nasa `Directory.Build.props`).

## [Unreleased]

### Added
- T01: Settings core: `AppSettings` (6 folder), `IniSettingsStore` (`settings.ini` sa `%LocalAppData%`), `FolderPathValidator`, `SettingsValidator`, at unit tests.

## [0.1.0] - 2026-12-01

### Added
- T00: Solution scaffold (Core, Infrastructure, Presentation, App.Wpf, Tests) para sa .NET Framework 4.8.
- Logger: `IAppLogger`, `FileAppLogger` (isang file kada araw, may retention), `LogDirectoryResolver`.
- `IClock` at `SystemClock` para sa oras na masusubok.
- WPF shell: single instance, global exception handler, `app.manifest` (asInvoker, PerMonitorV2), placeholder na MainWindow.
- Unit tests para sa logger at log folder resolver.
