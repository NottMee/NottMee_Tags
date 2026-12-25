# NottMee Tags: modern UI and overlay plan

## Direction

Keep the tested ADS format, file index, journal, queue worker, and Shell context menu implementation in native C++. Replace only the manager window with a WinUI 3 front end after validating a small prototype. The Shell extension remains a separate native DLL and does not depend on the UI process. The portable root files are `!NottMee_Tags.txt` and `!NottMee_Files.txt`; the leading `!` keeps them grouped near the top in Explorer.

## Migration status

WinUI 3 manager phase 1 is in `source/winui`. It reads `!NottMee_Tags.txt` and `!NottMee_Files.txt` beside the classic executable and reads each file's ADS live. It provides the modern two-line file rows, tag filtering, search, AND/OR, missing-file filter, sort buttons, automatic/light/dark palette, full-path tooltips, open and pending-list context actions, and drag reorder for tags. It saves tag order using the existing catalog format while holding the shared `worker.lock`.

The legacy `NottMee_Tags.exe` remains the Shell queue worker and classic feature-complete manager. The WinUI app is shipped as `NottMee_Tags_Modern.exe`, with app-local runtime files in `NottMee_Tags_WinUI_x64.zip`. Its button opens the legacy manager for tag create/edit/delete, folder scan, multi-file tagging, relocation, and other not-yet-migrated actions. This overlap keeps Shell registration and tested behavior working during the staged migration.

## Manager window

- Left navigation rail: tag chips with `access text | emoji`, add/edit/reorder controls, and a compact search/filter header.
- Main pane: search box, active filter chips, AND/OR control, missing-file filter, and a two-line file row: `tags | name` then `path · size · modified`.
- Selection footer: tagged/pending count and selected count.
- Theme: automatic, light, and dark palettes; use WinUI resources so controls, flyouts, focus, and accessibility states share one theme.
- Interactions: native multi-selection, keyboard navigation, drag/drop, context menus, and explicit confirmation for bulk tag rename.

## Overlay architecture

Build `NottMee_Overlay.dll` as an independent Explorer overlay handler. It reads the ADS directly and returns one generic “has tags” badge. Keep the Shell overlay identifier count bounded; do not register one handler per tag. The handler should cache path-to-overlay results briefly, invalidate through `SHChangeNotify`, and fall back to no overlay when ADS cannot be read. The separate transparent `NottMee_Overlay.ico` badge lives beside the DLL. New or older configs default it on; the manager checkbox lets the user disable it. Registration writes the machine-wide handler key and can require UAC elevation.

## Migration gates

1. Validate WinUI 3 file rows, tag filtering, sort, tooltip, themes, and drag reorder on local and mapped NTFS paths.
2. Move tag create/edit/delete and menu settings into WinUI with the same storage lock and Shell registration path.
3. Move pending-file selection, folder scan, batch ADS writing, record removal, and relocation into WinUI.
4. Retire the classic manager screen only after feature parity is verified; keep the native Shell extension and queue worker.
5. Test overlay cache refresh, mapped paths, and Shell restart behavior on Windows 11.