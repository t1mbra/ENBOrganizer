## ENB Organizer 3.0.0

A Windows desktop manager for ENB binaries and presets, continued from Breems' ENB Organizer 2.1.1.

- Dark interface with a dashboard, compact sidebar, EXE icons and per-game selection.
- Reorder games, binaries and presets by dragging the grip or pressing Alt + Up/Down.
- Sync changes back to an individual active item.
- File-level backup and restoration for overlapping presets and binaries, with interrupted operation recovery.
- Custom library folders, optional Windows startup and close to tray. The Master List interface has been removed.

### Install and upgrade

Requires Windows with .NET Framework 4.8. Download **ENB-Organizer-3.0.0.zip**, extract the entire archive to a writable folder and run **ENB Organizer.exe**. Keep the configuration file and lib folder together with the executable.

Back up your existing organiser folder and game files before upgrading. Close the old version and preserve its library and XML files. A separate installation starts with its own local settings and library. Do not manage the same game with multiple versions at once.

Originals are saved under `%LOCALAPPDATA%\ENB Organizer\Backups` on this PC. Files already overwritten before backups were introduced cannot be reconstructed without an earlier copy. Sync only handles files currently controlled by the selected item.

The Windows checks use an isolated test directory. They do not cover every game or mod combination.
