# Changelog

All notable changes are listed here.
Format: Keep a Changelog. Versioning: MAJOR.MINOR.PATCH.

## [Unreleased]

### Added

- Repo scaffold: solution, projects, editor and git settings.
- Settings models with the defaults from spec A1 (paths, shifts, timing).
- File logger (one file per day) and clock abstraction.
- Base view model and relay command.
- WinForms shell with seven placeholder tabs and a status bar.
- Friendly message and log entry for unexpected errors.
- Settings input validation: time format, shift overlap, machine name and
  whole-number rules (spec A1, sections 3, 5, 9).
- Path checker with a timeout: exists and can be written to (spec A1, section 4).
- settings.ini builder and file writer with the 16 keys (spec A1, section 8).
- Shift engine: current, previous and next shift, with a Night shift that
  crosses midnight (spec A1, sections 5 and 7).
- Shift folder name (yyyy-mm-dd_morning / yyyy-mm-dd_night) and the service
  that makes it in the Saving path and the Server path.
- BAT runner: starts and stops one BAT file as a hidden process, with the
  output in the app log, a lock file so only one copy of the app runs it, a
  stop file for a polite exit, and a forced end after a grace period (protocol
  section 5).
- Shift supervisor: starts the BAT at the start of each shift and stops it at
  the end; manual Start at any time; manual Stop lasts until the next shift;
  retries after a delay when the BAT cannot start or exits by itself (spec A1,
  section 6).
