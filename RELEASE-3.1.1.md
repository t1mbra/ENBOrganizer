## ENB Organizer 3.1.1 · Windows portable

- Added the banner logo to the sidebar, window, executable and tray.
- Short notifications now show sync reports and technical information under Details. Expand to pause dismissal.
- Removed routine confirmation prompts for Sync, removal and installing an available update.
- Undo restores removed library entries. Removed folders are retained next to their original location under .removed-<id>. Details shows the path. Restoring a library entry does not re-enable a disabled deployment.
- Legacy Sync backs up changed library files before replacing them. Check Details for skipped files and backup locations.

Close the app and back up your installation before updating. Extract the full ZIP into your existing portable folder, replacing the EXE, config and lib files. Preserve XML files, libraries, Covers and the backup store in %LOCALAPPDATA%\ENB Organizer\Backups. No new installer is required.

Verified on Windows using sample libraries, including restart, Sync, Undo and update rollback.
