# changelog

all notable changes to worldbox-suite. the app (WorldBox Studio) and every mod in the pack share one version number.

## 1.0.0

the first desktop release. WorldBox Studio is now a real app for Windows, macOS and Linux and replaces the old Python Studio (the `.bat` launcher, the local web server and the browser window).

### WorldBox Studio (the app)

* **one-click setup:** finds WorldBox through Steam, installs or updates NeoModLoader (checked against its published sha256), installs the suite mods and tells you the one game setting to turn on. it waits politely if WorldBox is running.
* **mods manager:** every suite, third-party and Workshop mod with on/off switches that use NeoModLoader's own toggle (the old `Mods_Disabled` folder trick is migrated away), dependency and conflict warnings, the opt-in ModernAge expansion, profiles (Classic Medieval, Modern Warfare, your own) and a settings editor for each mod built from the mod's own config.
* **save slots:** all 30 slots with previews, autosave restore, copy/move/import/export, and a snapshot before every change so anything can be rolled back from a Knox-style rollback dialog.
* **world editor:** world name, age and laws, kingdoms (rename, motto, color from the game's own palette, remove), cities, wars (make peace, end all, start one), per-world mod profiles with "play this world", the EraChronicle history view, and a **creatures** tab to thin out runaway wild species.
* **map editor:** paint terrain on worlds up to 24×24 chunks with brush, rectangle, fill, replace and eyedropper, undo/redo, overlays and a minimap, plus the world **stitcher** and continent templates. saving to a slot always snapshots it first.
* **diagnostics:** per-mod health from `Player.log`, compile and load errors with stack traces, a live log, a copyable report with your name and paths hidden, and **freeze detection** (a game that stopped responding is shown with the world and the creatures that were taking over).
* **updates:** the installed app updates itself in the background and keeps the suite mods up to date while the game is closed. this release isn't code-signed yet: updates are checked against the sha512 published with each GitHub release, and once a signed build is installed it only ever accepts signed updates.
* **old install cleanup:** finds the previous PowerShell install (its scheduled updater, shortcuts and Studio profiles), imports your profiles and cleans up only after you confirm.

### mods

* **CoreScale Population Guard:** wild creatures that breed without any limit (demons and fire elementals, for example) get the game's own population cap, and a world that's already overrun is thinned back to a playable size gradually, without freezing. kingdoms, leaders, favorites and boats are never touched. on by default, tunable in the app.
* mod fixes: <!-- filled in after the mod reviews are merged -->

### under the hood

* every suite mod now carries the app's version, and `scripts/validate_suite.py` checks they match.
* releases are built by GitHub Actions from the tagged source for all three platforms.
