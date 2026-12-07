# changelog

all notable changes to worldbox-suite. the app (WorldBox Studio) and every mod in the pack share one version number.

## 1.2.7

A release-signing update: nothing changes in the mods or the app.

* **release:** the mods pack's checksum is now signed with the publisher's release key
  (`WorldBoxSuite-mods-<version>.zip.sha256.sig`), so Kestrel's Nest can tell the pack really
  comes from this project before it installs it.
* **mods:** every mod.json carries its Steam Workshop id.

## 1.2.6

A security update for the app: a newer Electron.

### app

* **security:** Electron 44.12.1, with the upstream fixes for Chromium, V8, ANGLE and Skia it brings.

## 1.2.5

A co-op fix: guests can't pass as the host in chat.

### app

* **co-op: a guest can't look like the host in chat.** the host's chat colour is the host's alone (it was also the sixth guest's), and a guest who joins with the host's name, or a name another guest already has, is shown numbered ("Alex (2)"). looks only: what a guest may do always came from its own connection and level, never its name.

## 1.2.4

CoopHost works with Kestrel's Nest too, and guests' cursors are readable on big screens.

### mods

* **CoopHost names the app it's linked to.** the game's link to a co-op app on your own PC now works the same for Kestrel's Nest (the multi-game app) as for WorldBox Studio, and the CoopHost window says which one is connected ("Kestrel's Nest connected, not hosting"). with no app connected it says "No co-op app connected" and names both.
* **CoopHost: guests' cursors follow the game's window size.** the cursors and name tags guests have in your world were drawn at a fixed pixel size, which made them tiny on 1440p and 4K screens; they now scale with the suite windows.
* **wording:** SuiteHub's Mod Updates tip, its CoopHost button and CoopHost's settings comments name both apps.

### for the repo

* the mods' build references Unity's UI and image-conversion modules, which some mods used without declaring them.

## 1.2.3

co-op rebuilt around WorldBox Studio, faster 60x on slow worlds, a one-switch Performance mode, and honest benchmark numbers.

### mods

* **CoopHost, rebuilt: co-op from WorldBox Studio.** up to 1.2.2 the game ran a small web server with a 6-digit PIN and a browser page offering a dozen hand-picked powers, over plain HTTP. now the game only opens a link to Studio on your own PC (`127.0.0.1`, with a fresh token every start), and Studio does the hosting: an invite code to send, an encrypted connection (AES-256-GCM, keys from the code's 128-bit secret), up to 8 guests, and Watch / Build / Everything permissions per guest that you can change or revoke any time. guests get every god power your game's toolbar has, in its own tabs with its own icons and brush sizes (other mods' creatures and powers included), carried out as your own clicks; a live map of your world (the game's map picture, kingdom borders, units in kingdom colors, city names, your camera); chat; and their cursors in your game in their own colors. tested against the real game: a guest joined, spawned creatures, painted mountains (the change reached the guest's map) and was refused a bomb at Build. the browser page, the PIN and its lockout are gone. see [docs/mods/CoopHost.md](docs/mods/CoopHost.md).
* **CoreScale: Auto Speed** (`AutoSpeed`, on). every simulation tick moves the world on by the same game time, so on a world where one tick costs far more than drawing the frame, the third tick of 60x adds only a few percent of game speed but costs a third of the frame rate. Auto Speed measures both and runs the fewest ticks per frame that keep the game speed within `AutoSpeedMaxLoss` (5%) of running them all; on a fast world it never steps in. Balance Lab at 60x: a long-played 9×9 archipelago at 12.9 fps instead of 9.2 for 5% less game speed, an 18×18 map of 14,000 units at 3.4 instead of 2.3 for 3% less. switch in the CoreScale window, which shows what it settled on.
* **CoreScale: Turbo Mode turns on Smooth Speed**, so the one switch is a full performance mode: the archipelago at 40x runs at 22.8 fps, more than twice vanilla's 10.3, with 8% more game time per second than vanilla.
* **CoreScale: a one-time Turbo Mode tip.** when a world at 40x or 60x stays under 15 fps for a minute with Turbo Mode off, a message says once where Turbo Mode is (`ShowPerformanceTip`, on; it never shows again).
* **every suite window in the game's own look.** the windows are drawn with WorldBox's own stone window frame (with its raised title plate), its buttons, tooltip, close icon and Roboto font, read from the running game, in the game's orange, white and grey-green. they're sized like the game's windows too: they follow its window scale (and so its UI-size setting) instead of staying at a fixed pixel size, which made them tiny on 1440p and 4K screens. switches that are on are the same stone buttons in green; long windows scroll. each window remembers where you last dragged it, and clicks, scrolling and god powers over a suite window no longer reach the map underneath (the game sees the window as its own UI). if a future game version renames that art, the windows fall back to a drawn look in the same colors.
* **SuiteHub: a Suite: Windows tab.** every suite window is a button on the power bar now: SuiteHub's hub, War & Diplomacy Monitor, War Ticker and World Builder, each installed mod's window, and the Hall of Legends. while a window is open its button wears the game's yellow selected frame; click it again or use the window's X to close. you never need a key; window titles no longer name one. the Species Kingdom Manager and War & Diplomacy Monitor buttons moved here from Suite: Powers.
* **EraChronicle: the Hall of Legends in the game.** a window with this world's legends, newest first, filtered by heroes, kingdoms, great wars or other mods' moments (it used to be readable only in WorldBox Studio). it opens from Suite: Windows or the EraChronicle window, and stays open on its own.
* **EraChronicle: a Hall of Legends worth reading.** a hero with few kills needs to be a king or city leader to become a legend on renown alone (or two and a half times the renown): in a 2,500-year test world, 165 of the 500 lines kept were heroes with no kills, mostly druid elders, and they had pushed out older kingdoms and wars. when the hall is full, the least telling lines (heroes rising, then fallen heroes with the fewest kills) go before any kingdom, war or other mod's moment. "fell after 0 kills" reads "died (renown N)", kings and city leaders are named as such, and "1 kills" is "1 kill".
* **ModernAge in the Hall of Legends:** kingdoms entering the Blackpowder, Industrial and Modern Ages are written down (the first of the world says so), with a WorldBox TV shot for the first into each age and every entry into the Modern Age. a Research Hub now lifts its allies one tier at a time (about every 9 seconds) instead of all the way at once, which handed a whole alliance jets in one tick; its pupils get one line per hub.
* **every key is a setting:** for people who like keys, WorldRelics (`Alt+R`), ModernAge (`Alt+M`) and CoopHost (`Alt+C`) get a `PanelKey` setting like the other mods' (`None` turns a key off).
* **ModernAge's window and SuiteHub's War Ticker no longer share a window id**, which could make one of them ignore clicks or drags while both were open.
* **VisualPolish:** the Always HD hooks are only installed once Always HD is used. they wrapped a check the game makes thousands of times a frame, for every player.

### WorldBox Studio (the app)

* **Co-op page.** **Host my world**: start hosting, copy the invite code (hidden on screen unless you show it), make a new one, see and manage guests, chat, and a live map of what they see. it finds your home-network and Tailscale addresses, and **Let friends join over the internet** asks your router to forward the port (UPnP) while you host and removes it when you stop. **Join a friend**: paste a code and play in their world with their powers, a zoomable map and chat.
* **Performance mode** on the Mods page: CoreScale's Turbo Mode as one switch, next to the difficulty & pace presets, so it's easy to find without opening the game. it changes only that setting.

### benchmarks, corrected

the Balance Lab used to leave each mod's settings as the player had them, and the PC they ran on had CoreScale's Turbo Mode on, so the suite numbers published with 1.2.1 and 1.2.2 were measured with Turbo. the lab now starts every mod from its defaults for each test (the player's own settings are restored afterwards, exactly). measured again at the defaults, the archipelago at 40x: **12.5 fps with the suite vs 10.3 in vanilla (+21%)**, and 17% more game time per real second; the 18×18 map of 14,000 units at 40x: 3.3 fps vs 2.7 (+22%), 24% more game time; Smooth Camera while zooming: 32 fps instead of 3 on the 18×18 map at 40x, 28 instead of 9 on the archipelago at 60x. README and [docs/PERFORMANCE.md](docs/PERFORMANCE.md) now show the default-settings numbers, with the older tables labelled.

### for the repo

* **Balance Lab:** sessions start every mod from its default settings (`defaultSettings`, on; a run's `settings` and a mod set's `overrides` still apply on top); a run's `zoom` can be a number (the camera size over the biggest city).

## 1.2.2

smooth zooming on huge worlds, and no more freeze when a save loads overrun by a horde.

### mods

* **CoreScale: Smooth Camera** (`SmoothCamera`, on). the camera only moves once per frame, and on a huge world at high speed a frame is mostly simulation (one tick of an 18×18 map with 14,000 units takes ~120 ms), so zooming and panning crawled at 2–3 fps. while you zoom or pan, a frame now runs only the simulation ticks that fit in `SmoothCameraBudgetMs` (40 ms), never holding the world for more than `SmoothCameraMaxHoldSeconds` (0.5 s); the moment the camera is still the world runs at full speed again, and following a unit doesn't count. the world plays exactly the same (the game's delayed actions wait along with it). Balance Lab, zooming in and out continuously: 32 fps instead of 3 on the 18×18 map at 40x, 33 instead of 8 on a 9×9 archipelago at 60x; game time runs at 30–70% of normal while the camera moves. switch in the `F8` HUD.
* **CoreScale: a save that loads overrun is thinned while it loads.** a world more than 1.5x over its unit budget (made without the Population Guard, then overrun by a horde) has its excess wild units removed right after loading, before the first tick: 233,000 demons and fire elementals in half a second of extra loading. before, the horde fought on for ~45 s of 10–16 s frames (its own fire attacks landing on tiles holding hundreds of units) until the per-frame thinning was through.
* **CoreScale: no fire-budget rain over a packed horde.** rain hits every unit on the tiles it lands on; on a world packed with fire elementals each drop killed dozens, their fire blood started new fires and those called more rain. the fire budget no longer calls rain while the Population Guard is thinning or the world is more than twice over its unit budget (sputtering and burning out the oldest fires still work).

### for the repo

* **Balance Lab:** `lab.zoomSweep:<seconds>:<count>` swings the camera between close in and the whole map like a mouse wheel and logs every frame's zoom (`zoom_frames`); `lab.zoomFar` / `lab.zoomNear`; samples carry the world's game time.

## 1.2.1

faster than vanilla on busy worlds, measured. a new Balance Lab benchmark runs the same worlds with no suite mods and with the full suite, and CoreScale now skips the game's most wasted work: on a long-played 9×9 archipelago at 40x the suite runs at 14.0 fps vs vanilla's 11.7 (+20%) with a quarter of vanilla's frames over 100 ms, and an 18×18 map of 14,000 units at 3.7 vs 2.9 fps. every table in [docs/PERFORMANCE.md](docs/PERFORMANCE.md).

### mods

* **CoreScale: failed path memory** (`RememberFailedPathSearches`, on). a unit that can't reach its target waits a moment and asks for the same path again, over and over, and the game runs its whole path search every time to find nothing again: on a busy archipelago about a hundred wasted searches every simulation tick, a third of the frame. a search that found no path is now remembered and answered the same way until something it looked at changes (a tile type or a region in the map chunks it searched, or its route). the search reads nothing else, so the answers are exactly the game's own: a check mode that still ran the real search behind every remembered answer compared over a million of them, with no difference. Balance Lab, a long-played 9×9 archipelago at 40x: about +20% fps with it (four 10-minute on/off pairs, and two more after a last fix that also watches the neighbouring chunk at chunk edges) and a fifth to a quarter of the frames over 100 ms; +14% fps on an 18×18 map of 14,000 units.
* **CoreScale: Smooth Speed** (`SmoothSpeed`, off by default, `SmoothSpeedBudgetMs` 50). at 40x and 60x the game runs two or three simulation ticks every frame; with Smooth Speed on, a frame that would take longer than the budget runs one tick fewer, so the picture stays smooth and game time slows down for a moment instead. the world plays exactly the same, just a little slower while it's busy. switch and held-back share in the F8 HUD. on the archipelago at 40x: ~25 fps instead of ~13, for about 5% less game speed.
* **CoreScale: the parallel-jobs setting tells the truth.** `KeepParallelJobsOff` said it kept the game's multi-threaded updates off, but the game switches them back on from its own debug option every frame, so every release ran with them on (and the second flag it set is never read by the game). its one real effect, shorter garbage-collector slices, is now `ShortGcSlices` (your old value carries over), and `ForceParallelJobsOff` (off) really turns them off, for troubleshooting only. forcing them off measured no difference on the archipelago.

### for the repo

* **Balance Lab: vanilla vs suite benchmarks.** a `modSets` entry with no mods runs the game with only NeoModLoader and the harness; `root` deploys another checkout (an older release) and `overrides` sets settings per launch, so one session lines up vanilla, the last release and the new code. `launchPerRun` gives every run a freshly started game: vanilla starves units in a second world loaded in one launch (thousands of hunger deaths in three game years), so a fair benchmark only measures the first world of a launch. `vanilla-copy` makes a world the game loads without the suite (Wardens become humans). intensity scenes as actions: wars between the biggest neighbours, a horde that breaks out and dies at once, fire storms, meteorites, atomic bombs, earthquakes and tornadoes. every frame's time, GC frames and the world's statistics are kept, and `bench` / `equiv` turn them into steady and scene tables (fps, percentiles, freezes over 100 and 500 ms) and outcome comparisons. `path_stats` and `dirty_stats` break down pathfinding and stat refreshes.
* the lab asks Steam a second time when the game doesn't start.
* `docs/PERFORMANCE.md`: vanilla vs 1.2.0 vs 1.2.1 on a long-played archipelago, an 18×18 map, two runaway-horde worlds and fresh worlds, with how it was measured.

## 1.2.0

fire and ice, steadier long worlds, and ready for the steam workshop. fire elementals stay a real, dramatic threat, kingdoms learn to fight back, and the world stops melting your PC while it burns.

### mods

* **CoreScale: fire budget.** burning tiles are some of the most expensive things in a world, and a few hundred fire elementals set the ground alight with every step. past a budget of burning tiles (scaled to map size, a little lower at 20x to 60x speed and while frames are slow), new flames sputter out more and more often, the game's own rain falls over the biggest blazes (a rain cloud drifts in, the drops put the fire out and sting fire elementals, just like the Rain power) and far past it the oldest fires burn out. fire from god powers, dragons, bombs and lava always burns. the F8 HUD shows active fires against the budget. settings: `EnableFireBudget`, `FireBudgetMin`, `FireBudgetPer1000Tiles`, `FireRainOverBlazes`.
* **CoreScale: fire elementals get their own, smaller slice of land** (`FireElementalLandShare`, 0.08) instead of the 0.25 every species without a home biome gets, shared by all five kinds together (they were each getting the full share). *Chaos* keeps it at 0.25. Balance Lab, on a copy of the 234k-unit fire elemental disaster world at 60x with *Chaos*: 17 fps before, 21 fps now (worst stretch 14 → 18), and a steady ~400 fire elementals instead of a spike to 2,000 that then died out.
* **GrandWarfare: Flamewardens.** a kingdom that keeps losing people and cities to fire, fire elementals or demons trains Flamewardens, announced once ("The kingdom of X trains Flamewardens"): a few at a time, its warriors fighting near the flames or on infernal land become fire-proof (the game's own trait). when the fire is long gone they stand down and lose it again (babies who inherited it the game's way keep it), so one bad century doesn't make a realm immune to dragons forever. a kingdom whose city burned also hunts fire creatures with vengeance for a while: its people deal extra damage to fire elementals and demons. both show up on WorldBox TV and in the Hall of Legends.
* **ApexFactions: the Order of White Mages.** when fire elementals and demons seriously threaten a city, a small band of white mages appears at the edge of town and hunts them (they're not warded against fire, so a band can lose to a big horde). one band at a time, with cooldowns per kingdom and for the world and a cap on how many serve at once. they're wild white mages, so a mage who slays enough may ascend and found a white mage realm of its own under the usual Living Kingdoms rules. on WorldBox TV and in the Hall of Legends too.
* **LivingWorld: fire & ice.** fire elementals lose a little health and breed less on snow and ice, during an Ice Age and while the game's era brings rain or winter, and a big fire elemental outbreak makes the next climate era likelier to be an Ice Age. subtle on purpose.
* **your settings and chronicles moved out of the mod folders**, into WorldBox's data folder: `mods_config/<mod id>/` next to your saves (NeoModLoader's own folder for mod settings). a Workshop update or a reinstall replaces a mod's folder, and now nothing of yours is in it. on its first start each mod copies its old files over, checks every byte, and tucks the originals into a `.pre-1.2` folder inside the mod folder (moving them back gives you 1.1 exactly). Steam Cloud doesn't sync that folder, same as before.
* every mod runs on its own, with just NeoModLoader: each one was loaded alone in the game, ran a world and opened its panels without an error.
* every mod has a 512×512 Workshop preview (`preview.png`) and its Workshop categories in `mod.json`.
* **CoreScale: detail tiers you can read.** the F8 HUD now says which detail tier the world is on, why (how many units, slow frames, or Turbo Mode), and exactly what that tier trims, with Adaptive, Auto and Turbo switches side by side. every LOD setting in the app has a plain description.
* **CoreScale: Auto** (on by default) watches how long frames take on your PC: slower than its target (`AutoTargetFps`, 30) for a couple of seconds and it trims one tier more, plenty of room for ten seconds and it gives one back. it used to jump straight to the heaviest tier the moment fps dipped under 28.
* **CoreScale:** behaviour throttles (enemy search, new decisions, behaviour updates) take turns per simulation tick instead of per frame, so at 40x/60x a unit waits at most one tick, not a whole frame of three. at 40x and 60x, work that only feeds the picture (walk animations, what's on screen, the zoomed-out map's unit pixels) runs once per drawn frame instead of once per tick, with Adaptive or Turbo on.
* **CoreScale: Turbo Mode** now always runs the most-trimmed tier (3) instead of tier 2, so it's actually faster than what Auto does on its own.
* **CoreScale: fixed units turning immune while zoomed out or on a busy world.** the hit wobble CoreScale skipped is also the game's short damage cooldown, so a unit hit once while trimming was on stayed immune to water, block and other skip-if-shaking damage for good. unit shakes now always run like vanilla (only building wobble is trimmed). worlds lose a few more units to the sea and to hazards than in 1.1, exactly as many as vanilla does.
* **CoreScale:** forests, plants and fungi spread exactly as fast as in vanilla on crowded worlds again (the old stagger quietly slowed them to a half or a quarter), and buildings hit just as trimming kicked in no longer stay stuck half-way off their spot. hovering creatures bob like vanilla again (their height feeds the game's in-water checks).
* **CoreScale: saves never fail because of one broken plot.** a plot that still pointed at a city (kingdom, war) the game had already recycled made every autosave and manual save of a long world fail ("error while auto saving"). the broken reference is now saved as "none"; the live plot is left alone.
* **CoreScale:** no more `InputField.GenerateCaret` error spam (and the error console popping open) when a text field still has focus while the game switches its interface canvas off, e.g. during a world load.
* ApexFactions, GrandWarfare, LinkedContinents, WorldRelics and ModernAge wait for a world to finish loading before their periodic ticks (ApexFactions could throw on a half-loaded world).
* **tectonics moved from WorldRelics to LivingWorld**, next to the climate eras: Pangaea Drift, the empire-safe Tectonic Rift and rare natural rifts. **Lock Age of Hope moved from VisualPolish to LivingWorld** too (it changes the world, not the picture). the first 1.2 start copies your old values over once (WorldRelics' and VisualPolish's files are only read). WorldRelics' old tectonic buttons hand over to LivingWorld, or say plainly that it's needed.
* **Pangaea Drift asks before it knocks down every building in the world**: the first press says what it does, a second press within 8 seconds starts it, from LivingWorld's panel and SuiteHub's button alike.
* the unit guard tectonics need (`Actor.checkCalibrateTargetPosition`) is only patched in once a tectonic event has moved units, and comes off when you leave that world, instead of running for every unit all the time.
* **SuiteHub only shows a mod's buttons and switches when that mod is installed** (a Workshop subscriber with SuiteHub alone gets its own tools, not a bar of dead buttons), the hub marks missing mods "not installed", the Rules tab counts its real switches, the updates line says Steam Workshop or WorldBox Studio depending on where SuiteHub was loaded from, and `F2`–`F5` are settings. the unused `AutoUpdateMods` is gone.
* **GrandWarfare: a Powers tab in the War Room** with the four divine interventions, the 2-click spy and the pact forge (press, then click the map), so they work without SuiteHub. blockades no longer stop when supply attrition is off. **defense pacts are kept in the save**, and Forge Defense Pact picks the kingdom with the fewest pacts and its best partner (own alliance, then a friend, then the nearest), or the kingdom you click, instead of always the top two. a Research Hub schools a few of its people every trade pulse on its own.
* the Warfare and Dense Cities bundle switches on SuiteHub's Rules bar show as on while any system they flip is on (they ignored five of seven, and sea bridges).
* **ModernAge:** the power-bar drops and the panel deploy the same column (2 main battle tanks + 2 light tanks, or 2 jets + 2 attack helicopters), for the kingdom that owns the land you click (it used to be the biggest kingdom wherever you clicked), and within the kingdom's vehicle limit. tech tiers are kept in the save.
* **WorldRelics:** ruin sites are kept in the save, so ruins go on weathering after a reload.
* **LinkedContinents:** travellers arrive with the level and health they left with.
* **CoopHost:** a guest's "start a war" goes through the game's normal war start, so ApexFactions' and GrandWarfare's war rules (doctrines, truces, pacts) see it.
* **VisualPolish: close zoom-in works.** the game's zoom-in limit is a constant baked into its camera code, so `CloseZoomMin` never did anything; the camera's clamps now read it (2.5, the game's own limit is 10).
* **ApexFactions moved off `F12`** (Steam's screenshot key) to `Alt+A`. an older settings file's `F12` becomes `Alt+A`; any other key you chose is kept.
* CoreScale's `UnlockParallelism` is now `KeepParallelJobsOff` (it always kept the game's parallel jobs off for stability; same value carried over). settings that did nothing are gone: CoreScale `ZoomInMin`, VisualPolish `StrategicBorderBoost`, ApexFactions `ShowFeralDomainRings`.
* every `mod.json` description says what the mod does now (GrandWarfare stopped promising vassals).
* checked: a world with GrandWarfare's spies loads fine without GrandWarfare (the game quietly drops traits it doesn't know), and SuiteHub's 16x16 and 20x10 world builder sizes work without CoreScale.

### WorldBox Studio (the app)

* mod settings, difficulty & pace presets (and their undo), History and Chronicle, the diagnostics report and removing a mod all use the new folder, and still find the old files until a mod has moved them.
* **suite mods from the Steam Workshop:** they count as installed, Steam keeps them up to date and the app never writes into Steam's folders or puts a second copy in `Mods` over them. when you have both, each copy says where it comes from and which one loads. their settings can be edited like any other.
* the Workshop id and disclosure NeoModLoader's uploader writes into `mod.json` survive updates and don't count as a change.
* the diagnostics report lists where each suite mod's settings are and where it was loaded from.

### for the repo

* `scripts/workshop_stage.py` builds clean upload folders, checks them (and installed folders) the way Steam and NML's uploader will, makes the previews, and copies Workshop ids back into the repo. [docs/WORKSHOP.md](docs/WORKSHOP.md) walks through publishing every mod with NML's in-game uploader.
* Balance Lab backs up and restores the new `mods_config` folder, writes presets where the mods read them, and can run several launches with one mod at a time under one lock (`modSets`, `probePanels`).
* Balance Lab: a steady-state frame summary per run (fps, p50/p95/p99/worst frame, years per minute, GC collections, LOD tier share), per-run mod settings and camera, and optional timing of the game's own sections, every batch job and every suite patch.
* Balance Lab samples burning and burned tiles, fire elementals and the new fire counters.
* Balance Lab runs can call into the mods at set times (`actions`, optionally only with or without some mods), read values at the end (`probes`, `traits`) and save the lab's own world copy and load it back (`saveReload`) to check what the mods keep in a save. `probePanels` now really draws each mod's panels.
* docs: every mod page has a *new in 1.2* section, and [FEATURE-PLACEMENT.md](docs/mods/FEATURE-PLACEMENT.md) says what was resolved.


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
