# changelog

all notable changes to worldbox-suite. the app (WorldBox Studio) and every mod in the pack share one version number.

## 1.2.0

fire and ice: fire elementals stay a real, dramatic threat, kingdoms learn to fight back, and the world stops melting your PC while it burns.

### mods

* **CoreScale: fire budget.** burning tiles are some of the most expensive things in a world, and a few hundred fire elementals set the ground alight with every step. past a budget of burning tiles (scaled to map size, a little lower at 20x to 60x speed and while frames are slow), new flames sputter out more and more often, the game's own rain falls over the biggest blazes (a rain cloud drifts in, the drops put the fire out and sting fire elementals, just like the Rain power) and far past it the oldest fires burn out. fire from god powers, dragons, bombs and lava always burns. the F8 HUD shows active fires against the budget. settings: `EnableFireBudget`, `FireBudgetMin`, `FireBudgetPer1000Tiles`, `FireRainOverBlazes`.
* **CoreScale: fire elementals get their own, smaller slice of land** (`FireElementalLandShare`, 0.08) instead of the 0.25 every species without a home biome gets, shared by all five kinds together (they were each getting the full share). *Chaos* keeps it at 0.25. Balance Lab, on a copy of the 234k-unit fire elemental disaster world at 60x with *Chaos*: 17 fps before, 21 fps now (worst stretch 14 → 18), and a steady ~400 fire elementals instead of a spike to 2,000 that then died out.
* **GrandWarfare: Flamewardens.** a kingdom that keeps losing people and cities to fire, fire elementals or demons trains Flamewardens, announced once ("The kingdom of X trains Flamewardens"): a few at a time, its warriors fighting near the flames or on infernal land become fire-proof (the game's own trait). when the fire is long gone they stand down and lose it again (babies who inherited it the game's way keep it), so one bad century doesn't make a realm immune to dragons forever. a kingdom whose city burned also hunts fire creatures with vengeance for a while: its people deal extra damage to fire elementals and demons. both show up on WorldBox TV and in the Hall of Legends.
* **ApexFactions: the Order of White Mages.** when fire elementals and demons seriously threaten a city, a small band of white mages appears at the edge of town and hunts them (they're not warded against fire, so a band can lose to a big horde). one band at a time, with cooldowns per kingdom and for the world and a cap on how many serve at once. they're wild white mages, so a mage who slays enough may ascend and found a white mage realm of its own under the usual Living Kingdoms rules. on WorldBox TV and in the Hall of Legends too.
* **LivingWorld: fire & ice.** fire elementals lose a little health and breed less on snow and ice, during an Ice Age and while the game's era brings rain or winter, and a big fire elemental outbreak makes the next climate era likelier to be an Ice Age. subtle on purpose.

### under the hood

* Balance Lab samples burning and burned tiles, fire elementals and the new fire counters.

## 1.1.0

a world that keeps changing, kingdoms of every kind, legends worth remembering, and a camera that watches it all for you.

### WorldBox Studio (the app)

* **check & repair worlds that won't load:** a world played with a mod that's switched off (or gone) names creatures or items the game no longer has, and WorldBox gives up and starts a fresh world. Save Slots now checks every world against your game and the mods that are on (read from your own game files, nothing shipped), tells you which mod each one needs with a button to switch it back on, or takes that mod's units, species and items out of the world (in place or into a copy, snapshot first). Diagnostics points there when the log shows a failed load.

### mods

* **new core mod: LivingWorld** (`Alt+L`), a world that keeps changing over the centuries:
  * **climate eras:** ice ages, great droughts, volcanic eras and verdant ages roll across the world every century or two. each spreads from where it would naturally start (the poles, existing deserts, lava and mountains) as a moving front, holds, then fades and hands every tile back the way it came. a verdant age heals ruined land for good. only open soil changes: houses, farms, roads and walls never do, and special biomes stay put. habitats move with the biomes, so cold creatures thrive in an ice age.
  * **land reclamation:** cities with spare gold fund projects that turn wasteland, corruption, infernal ground, creep and climate damage in and around their land back into fertile soil, a few tiles a year (worse land costs more, with caps per city, kingdom and world).
  * **sea reclamation:** crowded coastal cities pay stone and wood to fill coves and shallows next to their own land; the new sand turns into soil once land surrounds it. a tile is only filled if the sea around it stays connected, so straits and channels are never cut, inland lakes are left alone, and deep ocean is never touched.
  * **artificial islands:** crowded maritime kingdoms raise small islands in shallow seas near their cities, well clear of other land.
  * the era, its scars and every project are stored inside the save, and all of it is tunable in the app's mod settings. climate eras, new islands and big reclamations show up on WorldBox TV and in the Hall of Legends.
* **VisualPolish: WorldBox TV** (`Alt+T`, `Alt+N` for the next shot): a hands-off cinematic camera for worlds left running on a second monitor. it finds the most interesting thing happening (battles, sieges, new and falling kingdoms, creature kingdoms, disasters, slain kings, dragons), glides there, follows it and names it in a lower-third caption, then drifts over the land when things are quiet. any click or key pauses it for a few seconds. other mods can hand it their own events.
* **EraChronicle: the Hall of Legends.** heroes who rise and fall, kingdoms founded and fallen, great wars, dragon bonds and climate eras are written into the chronicle, and the app shows them in History and Chronicle. every world now keeps **its own chronicle** (a stable id stored in the save), so worlds that share a name no longer share a history; playing on from an older save starts a branch, and old name-keyed chronicles are adopted up to the world's year.
* **ApexFactions: dragon protectors.** a wild dragon that rests peacefully near a kingdom for a few years bonds as its protector: it never burns that kingdom, wakes to hunt enemies near its cities (and can raid enemy cities), and neighbours think twice before crossing a kingdom with a dragon. attack a courting dragon and it holds a grudge; when a protector falls, its kingdom mourns. a **Bless Dragon** power on the Suite: Powers bar bonds the nearest wild dragon right away.
* **balance:**
  * living kingdoms don't awaken a wild horde bigger than 600 (`MaxAwakenHorde`): a 22k ghost horde used to become 13 realms holding two thirds of all people within a year. CoreScale thins it first, then it can found kingdoms.
  * realms founded by a lone mage, necromancer, druid or plague doctor are usually orders and covens: their births slow down near 600 of their own kind and stop there (`AscendedRealmMaxPopulation`). but one ascension in ten (`AscendedLegendaryChance`) is a **Legendary Ascension**: no cap at all, announced to the world, written into the Hall of Legends and put on WorldBox TV. so the necromancer who breeds an empire over 95% of the world still happens, it's just rare and celebrated when it does. *Chaos* makes half of all ascensions legendary and lifts the cap; *Peaceful Sandbox* and *Long Chronicle* make legends rarer.
* SuiteHub: **Living World**, **Living Kingdoms** and **WorldBox TV** toggles on the Suite: Rules bar, plus **Advance the Climate** and **Bless Dragon** powers.
* VisualPolish: the F9 panel saves slider changes on its own a moment after you let go (no more Save button).

### WorldBox Studio (the app)

* **difficulty & pace presets** on the Mods page: *Classic*, *Peaceful Sandbox*, *Endless Wars*, *Long Chronicle* and *Chaos* set many mods at once. you see every change before applying, your configs are backed up first, and one click undoes it.
* History and Chronicle follow each world's own chronicle and branches, and fold in the Hall of Legends (fallen heroes marked with †, a Legends filter).
* LivingWorld ships in the bundled core pack, and the new settings (WorldBox TV, dragon protectors, legends, horde and order caps, LivingWorld) all show up in the mod settings editor.

### under the hood

* **Balance Lab** (`tools/balancelab`): runs worlds at speed with the suite under the game lock, measures kingdoms, wars, spies, creature realms, ModernAge tiers and frame time, restores everything exactly afterwards, and writes a report. it's how the presets and the balance changes above were measured.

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
