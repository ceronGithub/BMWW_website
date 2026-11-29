# BMWW Machine Macro

Windows desktop app (C# WinForms, .NET Framework 4.8) with BAT files for the
machine PCs. It replaces the VBA machine macro. The specs in `docs/specs` are
the source of truth.

Golden rule: C# runs the app and the screens; BAT files do the continuous
folder reading so the app never freezes.

## Requirements

- Windows 10 (1903 or newer) or Windows 11
- Visual Studio 2022 with the ".NET desktop development" workload
  (includes the .NET Framework 4.8 targeting pack)

## Structure

```
src/
  BmwwMachineMacro.Core/             logic, models, interfaces (no UI)
  BmwwMachineMacro.Infrastructure/   file IO, logger, clock
  BmwwMachineMacro.Presentation/     view models and commands (no UI types)
  BmwwMachineMacro.App.WinForms/     WinForms screens only
tests/
  BmwwMachineMacro.Tests/            unit tests
scripts/bat/                         BAT files (added from task T03)
docs/
  specs/                             read-only spec files
  protocol/                          the working protocol
```

Dependencies: App.WinForms -> Presentation -> Core <- Infrastructure.

## Build and run

1. Open `BmwwMachineMacro.sln` in Visual Studio 2022.
2. Build > Build Solution (NuGet packages restore by themselves).
3. Set `BmwwMachineMacro.App.WinForms` as the startup project and press F5.

Logs are written to the `logs` folder next to the `.exe`, one file per day.

## Working rules

- One task per branch: `feature/<TaskID>-<short-name>`.
- Commit messages follow Conventional Commits (see `docs/protocol`).
- The version number lives in `Directory.Build.props` only.
