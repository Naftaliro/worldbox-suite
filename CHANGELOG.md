# changelog

all notable changes to worldbox-suite. the app (WorldBox Studio) and every mod in the pack share one version number.

## unreleased

### WorldBox Studio (the app)

* **check & repair worlds that won't load:** a world played with a mod that's switched off (or gone) names creatures or items the game no longer has, and WorldBox gives up and starts a fresh world. Save Slots now checks every world against your game and the mods that are on (read from your own game files, nothing shipped), tells you which mod each one needs with a button to switch it back on, or takes that mod's units, species and items out of the world (in place or into a copy, snapshot first). Diagnostics points there when the log shows a failed load.

### mods

* **new core mod: LivingWorld** (`Alt+L`), a world that keeps changing over the centuries:
  * **climate eras:** ice ages, great droughts, volcanic eras and verdant ages roll across the world every century or two. each spreads from where it would naturally start (the poles, existing deserts, lava and mountains) as a moving front, holds, then fades and hands every tile back the way it came. a verdant age heals ruined land for good. only open soil changes: houses, farms, roads and walls never do, and special biomes stay put. habitats move with the biomes, so cold creatures thrive in an ice age.
  * **land reclamation:** cities with spare gold fund projects that turn wasteland, corruption, infernal ground, creep and climate damage in and around their land back into fertile soil, a few tiles a year (worse land costs more, with caps per city, kingdom and world).
  * **sea reclamation:** crowded coastal cities pay stone and wood to fill coves and shallows next to their own land; the new sand turns into soil once land surrounds it. a tile is only filled if the sea around it stays connected, so straits and channels are never cut, and deep ocean is never touched.
  * **artificial islands:** crowded maritime kingdoms raise small islands in shallow seas near their cities, well clear of other land.
  * the era, its scars and every project are stored inside the save, and all of it is tunable in the app's mod settings.
* SuiteHub: a **Living World** toggle on the Suite: Rules bar and an **Advance the Climate** power.

## 1.0.0

the first desktop release. WorldBox Studio is now a real app for Windows, macOS and Linux and replaces the old Python Studio (the `.bat` launcher, the local web server and the browser window).

### WorldBox Studio (the app)

* **one-click setup:** finds WorldBox through Steam, installs or updates NeoModLoader (checked against its published sha256), installs the suite mods and tells you the one game setting to turn on. it waits politely if WorldBox is running.
* **mods manager:** every suite, third-party and Workshop mod with on/off switches that use NeoModLoader's own toggle (the old `Mods_Disabled` folder trick is migrated away), dependency and conflict warnings, the opt-in ModernAge expansion, profiles (Classic Medieval, Modern Warfare, your own) and a settings editor for each mod built from the mod's own config.
* **save slots:** all 30 slots with previews, autosave restore, copy/move/import/export, and a snapshot before every change so anything can be rolled back from a Knox-style rollback dialog.
* **world editor:** world name, age and laws, kingdoms (rename, motto, color from the game's own palette, remove), cities, wars (make peace, end all, start one), per-world mod profiles with "play this world", the EraChronicle history view, and a **creatures** tab to thin out runaway wild species.
* **map editor:** paint terrain on worlds up to 24×24 chunks with brush, rectangle, fill, replace and eyedropper, undo/redo, overlays and a minimap, plus the world **stitcher** and continent templates. saving to a slot always snapshots it first.
* **paint with life:** place kingdoms (with a capital, king and founders), cities, scattered creatures and lairs right on the map, or clear units from an area.
* **worlds from a picture:** turn a heightmap or color image into a world, or roll a procedural earth-like planet, with sea level, mountain and biome sliders and a live preview.
* **share with a friend:** export a slot as a `.wbshare` file with its mod profile, and import one into any slot (snapshot first) with a mod comparison and one-click profile.
* **history & legends:** replay a world's borders over time from its snapshots and autosaves, with a population chart, a hall of legends (longest reigns, heroes, fallen kingdoms, deadliest wars) and a readable chronicle.
* **report a problem:** opens a prefilled GitHub issue with the scrubbed diagnostic report.
* **diagnostics:** per-mod health from `Player.log`, compile and load errors with stack traces, a live log, a copyable report with your name and paths hidden, and **freeze detection** (a game that stopped responding is shown with the world and the creatures that were taking over).
* **updates:** the installed app updates itself in the background and keeps the suite mods up to date while the game is closed. this release isn't code-signed yet: updates are checked against the sha512 published with each GitHub release, and once a signed build is installed it only ever accepts signed updates.
* **old install cleanup:** finds the previous PowerShell install (its scheduled updater, shortcuts and Studio profiles), imports your profiles and cleans up only after you confirm.

### mods

* **ApexFactions living kingdoms:** almost anything alive can found a kingdom now. demons, ice spirits, fire skulls, ghosts, skeletons, angels, fairies, bandits, aliens, insects and more found one when enough gather; lone mages, necromancers, druids and plague doctors found one once they're old or strong enough and gather followers; fire elementals serve demon kingdoms. every creature has its own toggle.
* **CoreScale carrying capacity:** wild species now level off on their own. births slow as a species fills its habitat (its biomes, or a share of the land for demons and fire elementals) instead of exploding, so long worlds stay playable for centuries. the **population guard** stays as an emergency backstop and thins a runaway species gradually without freezing; kingdoms, leaders, favorites and boats are never touched.
* **CoreScale performance safety:** if the game struggles for 20 seconds straight it steps hyper speed down and tells you, instead of locking up.
* **fixes:**
  * CoreScale's 60× hyper speed actually ran at 180×; it's real 60× now. battalion compression no longer counts wild monsters, so it stops merging real armies on crowded worlds.
  * GrandWarfare, WorldRelics and ModernAge no longer carry state into the next world you load (spy missions, pacts, grudges, ruin weathering, tectonic events and tier-3 vehicles used to hit unrelated kingdoms).
  * ModernAge: vehicles are capped properly (4 per kingdom, 96 per world), aircraft actually fight, research and lend-lease only go to allies, and highways no longer pave over buildings and farms.
  * WorldRelics: sea bridges only join major allied cities and never raise land under boats; walls and citadels leave farmland alone.
  * ApexFactions: big worlds no longer freeze in the animal-kingdom scan, a settled alien kingdom no longer blocks every war forever, Warden status no longer leaks between worlds, and UFO kills earn salvage.
  * CoopHost: 6-digit PINs with a 5-minute lockout after 10 wrong guesses, a PIN is always required, and the web console is hardened (no cross-site API access, escaped names, capped connections, nothing sensitive in the log).
  * LinkedContinents: automatic edge transfers are opt-in (they used to remove boats and their passengers by default).
  * SuiteHub: the multi-continent world builder works again and asks before replacing your world; the in-game updater is retired (the app keeps mods current).
  * EraChronicle: chronicles stop growing forever, eras aren't re-announced on every load, and no more year −1 entries.
  * lots of per-frame work in big worlds is now proportional to the units that matter instead of every unit in the world.

### under the hood

* every suite mod now carries the app's version, and `scripts/validate_suite.py` checks they match.
* releases are built by GitHub Actions from the tagged source for all three platforms.
