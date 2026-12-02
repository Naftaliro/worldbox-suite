# CoreScale

**core pack · works on its own · window: Suite: Windows tab or `F8`**

CoreScale is the "make big worlds survivable" mod. it adds giant map sizes to the game's own *Create New World* screen, pushes the hourglass past 40x, and then spends the rest of its effort keeping those huge, fast worlds from grinding to a halt: it trims cosmetic work when the world gets crowded, merges oversized armies, lets wild species level off on their own instead of exploding, thins runaway hordes when they happen anyway, and slows things down for you before the game freezes. kingdoms, cities, armies, leaders and favorites are never thinned.

## what it does

### giant maps
* four extra presets in the native *Create New World* size buttons: **Colossal (12x12)**, **Continental (16x16)**, **Planetary (20x20)** and **Leviathan (24x24)** chunks (a chunk is 64x64 tiles, so Leviathan is 1536x1536 tiles). they show the game's size warning.
* map sizes up to 24 chunks are accepted as valid by the game.
* the camera can zoom out further on big maps (the maximum zoom-out grows with the map, times `ZoomOutMultiplier`).

### hyper speed
* adds a real **60x (Hyper)** speed (vanilla's biggest step, run three times per frame; an older build ran at 180x by mistake).
* with **Hourglass 10x–60x Cycle** on, clicking the game's own hourglass button goes 5x → 10x → 20x → 40x → 60x → 1x instead of stopping at vanilla's list.
* the CoreScale window has one-click 1x, 5x, 10x, 20x, 40x and 60x buttons.

### adaptive LOD (keeping crowded worlds smooth)
CoreScale picks a detail tier from three things, and the highest wins: how many units are alive, how long your frames take (**Auto**), and **Turbo Mode**. the CoreScale window shows the tier, why it's there, and exactly what it trims.

| tier | living units | what gets trimmed |
|---|---|---|
| 0 | under 3,000 | nothing |
| 1 | 3,000+ | no building wobble, slash or status sparkles, no unit shadows; flora spread staggered across frames (same speed as vanilla); at most 24 effects per frame |
| 2 | 8,000+ | also walk animations every 2nd frame, enemy search and new decisions every 2nd simulation tick, no tile flashes or building shadows, at most 12 effects per frame |
| 3 | 15,000+ | also behaviour updates every 2nd tick and new decisions every 4th |

* **Auto** (`EnableFpsGovernor`, on) watches how long frames take on your PC: slower than `AutoTargetFps` (30) for a couple of seconds and it trims one tier more; plenty of room for ten seconds and it gives one back.
* **Strategic Anim Cull** skips sprite animation, building shakes, flashes and particles when you're zoomed far out to the pixel-map view.
* **Turbo Mode** always runs tier 3, forces shadows off, limits effects to 6 per frame and turns on Smooth Speed.
* throttles take turns per simulation tick, so at 40x/60x a unit waits at most one tick; with Adaptive or Turbo on, work that only feeds the picture (walk animations, what's on screen, the zoomed-out map's unit pixels) runs once per drawn frame at 40x and 60x.
* unit hit wobble always runs like vanilla (it doubles as the game's short damage cooldown), and forests, plants and fungi spread as fast as vanilla.

### failed path memory (since 1.2.1)
a unit that can't reach its target doesn't give up right away: it waits a moment and asks for the same path again, over and over until its task times out. vanilla runs the whole path search (A*, a few hundred tiles) every time and finds nothing again. on a busy archipelago that's around a hundred wasted searches every simulation tick, about a third of the frame.

CoreScale remembers a search that found no path: its start and end tile, its settings, the route of regions it was allowed to cross, and which map chunks it looked at. the next identical search gets the same "no path" without running, as long as nothing it looked at has changed (no tile type and no region in those chunks, same route). the search reads nothing else, so the answer is exactly what it would have been; any change (a road, a field, terraforming, a new region) forgets the memory and the search runs again. everything around the search (the route through the regions, the unit's target, its waiting) still runs like vanilla. `RememberFailedPathSearches` (on). a check mode that still ran the real search behind every remembered answer compared 1.43 million of them in the Balance Lab, with no difference; on the archipelago it's worth about +20% fps at 40x and a fifth of the frames over 100 ms, +14% on an 18×18 map of 14,000 units. measurements: [PERFORMANCE.md](../PERFORMANCE.md).

### smooth speed, auto speed and smooth camera
at 40x and 60x the game runs two or three simulation ticks every frame. with **Smooth Speed** on (`SmoothSpeed`, off by default, and always on with Turbo Mode), a frame that would take longer than `SmoothSpeedBudgetMs` (50 ms) runs one tick fewer, so the picture keeps moving and game time slows down for a moment instead. the world plays exactly the same, just a little slower while it's busy. the CoreScale window has the switch and shows how many ticks it held back. with Turbo Mode the archipelago at 40x runs at 22.8 fps instead of 12.5, for 7% less game speed than the defaults (most of a frame's time there is the simulation ticks, so one fewer nearly doubles the frame rate).

**Auto Speed** (`AutoSpeed`, on) is for 60x on a slow world. every tick moves the world on by the same game time, so when one tick costs far more than drawing the frame, the third tick of 60x adds only a few percent of game speed but costs a third of the frame rate. Auto Speed measures what a tick and the rest of the frame cost and runs the fewest ticks per frame that keep the game speed within `AutoSpeedMaxLoss` (5%) of running them all. it only steps in when that trade is lopsided: on a fast world, or at 40x on the archipelago, it runs every tick. Balance Lab at 60x: the archipelago **12.9 fps instead of 9.2 for 5% less game speed**, the 18×18 map 3.4 instead of 2.3 for 3% less. the CoreScale window has the switch and shows what it settled on.

**Smooth Camera** (`SmoothCamera`, on) is for zooming and panning. the camera only moves once per frame, and on a huge world at high speed a frame is mostly simulation: one tick of an 18×18 map with 14,000 units takes ~120 ms, so zooming there crawled at 2–3 fps. while you zoom or pan, a frame now runs only the ticks that fit in `SmoothCameraBudgetMs` (40 ms), none if one tick alone is slower, but the world never waits longer than `SmoothCameraMaxHoldSeconds` (0.5 s) at a time. the moment the camera is still, the world runs at full speed again; following a unit doesn't count as moving. nothing about how the world plays changes (the game's delayed actions, like the stages of an earthquake, wait along with it). Balance Lab, zooming in and out continuously: the 18×18 map at 40x **32 fps instead of 3**, the archipelago at 60x **28 fps instead of 9**; game time runs at about half of normal (43–63%) while the camera moves.
### battalion compression
when the world's kingdoms together have 12,000+ people (wild monsters don't count), every 25 seconds each army of 30+ soldiers folds up to 5 of its soldiers into its captain. the captain gets their pooled health, renown and the *veteran*, *strong* and *tough* traits (and *giant* after absorbing 5). kings, city leaders, favorites, units in a plot, units in boats, boats, Wardens, aliens/UFOs and spies are never merged. **Compress Mega-Armies Now** runs a pass right away, whatever the population.

### carrying capacity (wild species level off on their own)
every way the game makes a baby asks whether the species has hit its population limit. CoreScale answers that for **wild, non-sapient** species with a habitat-based limit:

* limit = `WildCapacityBase` + `WildDensityPer100Tiles` per 100 tiles of the biomes that naturally spawn that species (infernal land for demons, snow for ice spirits, and so on), clamped between `WildCapacityMin` and `WildCapacityMax`.
* species with no home biome (skeletons, things you spawned) live off `GeneralistLandShare` of the world's land instead; all fire elementals together live off `FireElementalLandShare`.
* births start slowing at `CapacityTaperStart` (60%) of the limit and stop at the limit. nothing is removed here: births just pause until deaths make room.
* when all wild life together uses more than `WildShareOfBudget` of the world's unit budget, every limit shrinks.
* biome sizes are measured again every 30 seconds, so habitats move with the land (LivingWorld's ice ages grow cold species' habitats, for example).
* kingdoms are never limited (they already have city housing and world laws), and units you spawn with god powers aren't blocked.

### population guard (the emergency backstop)
for when a horde happens anyway (a save that already has 200k demons, births that were under way). every 3 seconds:

* the world gets a **unit budget**: at least 15,000, or 40 units per 1,000 tiles on big maps.
* no wild species may have more than 2,000 units (`WildSpeciesHardCap`), and with carrying capacity on, a wild species more than 2x its limit is brought back to 2x.
* if the whole world is over budget, the rest is taken from the most crowded wild species, never below 100 of a kind.
* a world that loads far over its budget (more than 1.5x: a save made without the guard, overrun by a horde) is thinned right away, while the loading screen is still up, before the first tick: 233,000 wild units in half a second of extra loading. left to the running game, a 234k horde used to fight on for ~45 s of 10–16 s frames before the thinning was through.
* otherwise removal happens a few hundred units per frame inside a small time budget, so there's no big hitch. the newest of a species go first; the old ones the world grew up with stay.
* never touched: anything in a kingdom, city members, armies, kings, leaders, favorites, boats, units in boats or buildings, sapient species, and anything created in the last 2 real minutes (so what you just spawned is safe).
* with carrying capacity **off**, a wild subspecies past 1,000 units also gets the game's own *Large Population* trait (`CapRunawayWildSpecies`), which stops its births at 1,000. this trait stays in the save.

### performance safety
if frames stay slower than 250 ms for 20 seconds (and the population guard isn't mid-run), CoreScale steps in once every 30 seconds at most, with an on-screen message:
1. it slows hyper speed one notch (60x → 40x → 20x → 10x). it never speeds back up on its own.
2. at 10x or slower (or with `SafetyAutoSlowdown` off) it lowers the population guard's unit budget to 75%, down to 30% at the lowest. after 3 smooth minutes the budget creeps back up 10% at a time.

### stability fixes
* `ShortGcSlices` (on): gives Unity's incremental garbage collector 2 ms slices instead of the game's 3 ms. up to 1.2.0 this was `KeepParallelJobsOff` (and up to 1.1 `UnlockParallelism`); an older file's value is read into the new name.
* the game's own multi-threaded unit and building updates run like in vanilla. **they always did:** `KeepParallelJobsOff` said it kept them off, but the game sets that flag again from its own debug option at the start of every frame, so it never lasted past the first frame (and `parallel_chunk_manager` isn't read by the game at all). every suite release so far ran with them on, and no crash in the Balance Lab's runs pointed at them. `ForceParallelJobsOff` (off) now really runs those updates on one thread, for troubleshooting only.
* guards the game's enemy finder against kingdoms that were already disposed, so it can't throw.
* **saves never fail because of one broken plot**: a plot still pointing at a city, kingdom or war the game had already recycled made every save of a long world fail; the broken reference is saved as "none" (the live plot is left alone).
* no more `InputField.GenerateCaret` error spam when a text field still has focus while the game switches its interface off (during a world load, say).

### fire budget (since 1.2)
burning tiles are some of the most expensive things in a world. past a budget of burning tiles (`FireBudgetMin`, 400, or `FireBudgetPer1000Tiles`, 3 per 1,000 map tiles; a little lower at 20x–60x and while frames are slow) new flames sputter out more and more often, the game's own rain falls over the biggest blazes (`FireRainOverBlazes`; not while the population guard is thinning or the world is more than twice over its unit budget, where rain landing on tiles packed with fire elementals set off a chain of deaths, fire blood and new fires) and far past it the oldest fires burn out. fire from god powers, dragons, bombs and lava always burns. the CoreScale window shows active fires against the budget. fire elementals also get their own, smaller slice of land in carrying capacity (`FireElementalLandShare`, 0.08, shared by all five kinds) instead of the generalists' 0.25.

## windows & keys

* **CoreScale window** (**Suite: Windows → CoreScale: Performance** with SuiteHub, or `F8`) with live FPS, population, map size, LOD tier, speed buttons, the on/off switches below, a count of births held back and units thinned, and **Compress Mega-Armies Now**. every switch saves on its own.
* the key is `OverlayToggleKey` in the settings (`None` turns it off).

## suite bar buttons (with SuiteHub)

* **Suite: Powers → Cycle Hyper Speed (1x–60x)**: steps through 1x, 5x, 10x, 20x, 40x, 60x.
* **Suite: Rules → CoreScale Turbo & Performance Mode**: Turbo Mode on/off.
* **Suite: Rules → Wild Population Guard**: population guard on/off.
* **Suite: Windows → CoreScale: Performance** opens the window (so does SuiteHub's hub).

## settings

all of these are in `corescale_config.json` and in WorldBox Studio's settings editor for CoreScale (the app shows the names as plain words, e.g. `WildDensityPer100Tiles` → "Wild density per100 tiles"). ranges in brackets are what the code clamps to.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableCustomMapSizes` | on | | adds the 12x12–24x24 presets |
| `UnlockHyperSpeed` | on | | 10x–60x on the game's hourglass button |
| `EnableAdaptiveLOD` | on | | the population-based LOD tiers |
| `TurboMode` | off | | always tier 3, shadows off, 6 effects per frame, Smooth Speed on |
| `EnableFpsGovernor` | on | | Auto: trim a tier more when frames are slow, give it back when there's room |
| `AutoTargetFps` | 30 | 15–60 | frame rate Auto tries to hold |
| `SkipAnimationsInStrategicZoom` | on | | skip animation and effects when zoomed out to the pixel map |
| `ThrottleParticlesAndFlashes` | on | | the effect and tile-flash limits |
| `ShortGcSlices` | on | | 2 ms garbage collector slices; was `KeepParallelJobsOff` (and `UnlockParallelism`) |
| `ForceParallelJobsOff` | off | | troubleshooting: run the game's parallel unit and building updates on one thread |
| `ForceDisableShadows` | off | | unit and building shadows always off |
| `RememberFailedPathSearches` | on | | answer a repeated path search that already found no path, until something it looked at changes |
| `SmoothSpeed` | off | | at 40x/60x, run one tick fewer in a frame that would be too slow |
| `SmoothSpeedBudgetMs` | 50 | 20–500 | frame time Smooth Speed tries to stay under |
| `AutoSpeed` | on | | at 60x (and 40x), run fewer ticks per frame when the extra ones add almost no game speed |
| `AutoSpeedMaxLoss` | 0.05 | 0–0.5 | share of game speed Auto Speed may give up for frame rate |
| `SmoothCamera` | on | | while you zoom or pan, run only the simulation ticks that fit in the budget below |
| `SmoothCameraBudgetMs` | 40 | 10–200 | simulation time per frame while the camera moves |
| `SmoothCameraMaxHoldSeconds` | 0.5 | 0.1–5 | longest the world waits while the camera keeps moving |
| `EnableBattalionCompression` | on | | merge oversized armies |
| `BattalionPopThreshold` | 12000 | | kingdom population before automatic merging starts |
| `MinArmySizeForCompression` | 30 | 12 or more | smallest army that gets merged |
| `SoldiersPerRegimentMerge` | 5 | 2 or more | soldiers folded into the captain per pass |
| `LodTier1Population` | 3000 | | living units for tier 1 |
| `LodTier2Population` | 8000 | | living units for tier 2 |
| `LodTier3Population` | 15000 | | living units for tier 3 |
| `EnablePopulationGuard` | on | | the emergency thinning |
| `CapRunawayWildSpecies` | on | | with carrying capacity off: give a 1,000+ wild subspecies the game's *Large Population* trait |
| `PopulationGuardMinTotalUnits` | 15000 | 2,000–500,000 | unit budget for any map |
| `PopulationGuardUnitsPer1000Tiles` | 40 | 5–400 | bigger maps get a bigger budget |
| `WildSpeciesHardCap` | 2000 | 100–100,000 | most wild units one species may have |
| `WildSpeciesKeepAtLeast` | 100 | 25–10,000 | never thin a species below this |
| `PopulationGuardRemovalsPerFrame` | 250 | 10–5,000 | fewest removals per frame while thinning |
| `PopulationGuardFrameBudgetMs` | 8 | 1–250 | time per frame for thinning (a frozen world gets up to a quarter of its frame time) |
| `PopulationGuardIntervalSeconds` | 3 | 0.5–60 | seconds between checks |
| `PopulationGuardGraceSeconds` | 120 | 0–3,600 | units younger than this (real seconds) are never removed |
| `EnableCarryingCapacity` | on | | habitat-based birth limits for wild species |
| `WildDensityPer100Tiles` | 2 | 0–50 | wild units of one species each 100 home-biome tiles feed |
| `WildCapacityBase` | 60 | 0–5,000 | room every wild species gets anyway |
| `WildCapacityMin` | 40 | 5–5,000 | smallest limit |
| `WildCapacityMax` | 1600 | 50–100,000 | largest limit (also never above `WildSpeciesHardCap`) |
| `GeneralistLandShare` | 0.25 | 0–1 | share of the land species without a home biome live off |
| `FireElementalLandShare` | 0.08 | 0–1 | share of the land all fire elementals together live off |
| `CapacityTaperStart` | 0.6 | 0.1–0.95 | births start slowing at this fraction of the limit |
| `WildShareOfBudget` | 0.5 | 0.05–1 | share of the unit budget all wild life may use before limits shrink |
| `HabitatRefreshSeconds` | 30 | 5–600 | seconds between re-measuring biomes |
| `ThinAboveCapacityMultiple` | 2 | 0–20 | with the guard on, thin a species above this many times its limit back to it; 0 turns it off |
| `EnablePerformanceSafety` | on | | step in when frames stay very slow |
| `SafetyAutoSlowdown` | on | | allow it to lower hyper speed |
| `SafetySlowFrameMs` | 250 | 50–2,000 | a frame slower than this counts as struggling |
| `SafetySlowSeconds` | 20 | 5–300 | seconds of struggling before it steps in |
| `ShowPerformanceTip` | on | | once, when a world at 40x or 60x stays under 15 fps for a minute with Turbo Mode off, a tip says where Turbo Mode is |
| `TurboTipShown` | off | | set once that tip has been shown, so it never shows again |
| `EnableFireBudget` | on | | flames sputter past the fire budget |
| `FireBudgetMin` | 400 | 50–100,000 | burning tiles any map may have |
| `FireBudgetPer1000Tiles` | 3 | 0.1–100 | more for bigger maps |
| `FireRainOverBlazes` | on | | rain over the biggest blazes while over budget |
| `ZoomOutMultiplier` | 2.4 | 0.5–20 | how far out the camera can zoom on big maps (zooming in closer is VisualPolish's `CloseZoomMin`) |
| `OverlayToggleKey` | `F8` | | opens the window (`None`: no key) |

## what's saved where

* **settings:** `corescale_config.json` in `mods_config/DEV_3HZ_WORLDBOX_CORESCALE/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_CORESCALE\`). panel switches save right away. a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** nothing of CoreScale's own. the only lasting marks are the game's normal results: merged captains keep their traits, thinned units are gone, and (only with carrying capacity off) runaway wild subspecies keep the *Large Population* trait.

## new in 1.2.3

* **Auto Speed** (`AutoSpeed`, on): at 60x on a slow world, skips a simulation tick that would add almost no game speed (see above).
* Turbo Mode now turns on Smooth Speed too.
* a one-time tip: when a world at 40x or 60x stays under 15 fps for a minute with Turbo Mode off, CoreScale says once where Turbo Mode is (`ShowPerformanceTip`).

## new in 1.2.2

* **Smooth Camera** (`SmoothCamera`, on), a save that loads overrun by a horde is thinned while it loads, and no fire-budget rain over a packed horde.

## new in 1.2.1

* **failed path memory** (`RememberFailedPathSearches`, on) and opt-in **Smooth Speed** (see above).
* `KeepParallelJobsOff` is now `ShortGcSlices` (it never kept parallel jobs off; your value carries over); `ForceParallelJobsOff` really does, for troubleshooting.

## new in 1.2

* detail tiers you can read in the CoreScale window, **Auto** with `AutoTargetFps`, Turbo = tier 3, per-tick throttles (see *adaptive LOD*).
* fixed units turning immune while trimming was on, flora spreading slower than vanilla, buildings stuck half-way off their spot, hovering creatures not bobbing.
* saves no longer fail on a broken plot; no more `InputField` error spam.
* fire budget and `FireElementalLandShare`.
* `UnlockParallelism` is now `KeepParallelJobsOff` (same value); the unused `ZoomInMin` is gone.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_CORESCALE/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own. every other suite mod is optional.

* **SuiteHub:** puts Cycle Hyper Speed, Turbo Mode and Population Guard on the bottom power bar.
* **LivingWorld:** climate eras change biome sizes, and carrying capacity re-measures them every 30 s, so cold creatures really do thrive in an ice age and shrink back after it. without CoreScale, climate eras still move biomes, but nothing ties wild populations to them.
* **ApexFactions:** its Living Kingdoms only awaken a wild horde of 600 or fewer (`MaxAwakenHorde`); CoreScale's limits are what bring a bigger horde down to that size. ApexFactions' ascended-realm cap stacks with carrying capacity (both only ever say "no more babies").
* **GrandWarfare:** spies (`suite_spy` trait) are never merged by battalion compression.
* **SuiteHub's world builder:** its biggest presets (16x16, 20x10) work without CoreScale too, but they're easiest to play with CoreScale's LOD and zoom.

## compatibility

* CoreScale changes how often the game runs some unit and building updates (see *for modders*). another performance mod that skips or reorders the same `BatchActors` / `BatchBuildings` steps may double up with it; turn one of them off if units start acting sluggish.
* mods that add their own map sizes through `MapSizeLibrary` should be fine (CoreScale adds its four sizes next to whatever is there), but the game's maximum size is set to `leviathan`.

## for modders

Harmony patches (all prefixes only skip work or return early; postfixes only tighten results):

* `MapSizeLibrary.init`, `linkAssets`, `isSizeValid` (postfix)
* `WorldTemplatesWindow.OnEnable` (postfix), `increaseSize`, `decreaseSize` (prefix)
* `LocalizedTextManager.setLanguage` (postfix)
* `WorldTimeScaleAsset.getNext` (postfix)
* `MoveCamera.zoomToBounds`, `resetZoom` (postfix)
* `QualityChanger.shouldRenderUnitShadows`, `shouldRenderBuildingShadows` (postfix)
* `MapBox.Awake`, `MapBox.finishingUpLoading` (postfix)
* `BatchActors.u3_spriteAnimation`, `updateShake`, `updateHovering`, `updatePollinating`, `b3_findEnemyTarget`, `b6_0_updateDecision`, `b6_updateAI` (prefix)
* `BatchBuildings.updateShake`, `updateResourceShaker`, `updateSpreadTrees`, `updateSpreadPlants`, `updateSpreadFungi` (prefix)
* `PixelFlashEffects.flashPixel` (prefix)
* `EffectsLibrary.canShowSlashEffect`, `spawnStatusParticle`, `spawnAt(string, Vector2, float)` (prefix)
* `EnemyFinderContainer.getData` (prefix)
* `Subspecies.hasReachedPopulationLimit` (postfix, only turns false into true)
* `AStarFinder.FindPath` (prefix and postfix: failed path memory; the prefix only skips a search whose answer is already known), `ActorMove.lockRegionsForAStarSearch`, `ActorMove.cleanRegionSearch`, `MapChunk.calculateRegions` (postfix), `WorldTile.updateStats` (prefix and postfix; they only count changes)
* `MapBox.checkMainSimulationUpdate` (prefix: Auto Speed, Smooth Speed and Smooth Camera decide how many ticks a frame runs, with the game's own loop; `ForceParallelJobsOff`)
* `DelayedActionsManager.update` (prefix: in a frame that ran no tick, game-time delayed actions wait too)

public methods other mods call by reflection on `CoreScale.Main.Instance`: `GetState(key)` (`lod`, `turbo`, `anim_cull`, `no_shadows`, `battalions`, `hyper_speed`, `pop_guard`), `ToggleTurboMode`, `TogglePopulationGuard`, `ToggleAdaptiveLod`, `ToggleAnimCull`, `ToggleShadows`, `ToggleAutoBattalions`, `ToggleHyperSpeed`, `CycleHyperSpeed`, `CompressArmiesNow`, `ToggleHud`.

## known limitations

* the "strategic zoom" checks use the game's own pixel-map switch. VisualPolish's Extended HD Zoom moves that switch further out (and *Always HD* turns it off), so with VisualPolish installed the strategic cull starts later or never.
* battalion compression really removes the merged soldiers; it keeps the army's health and renown in its captain, not its head count.
* performance safety never raises speed again; set it back yourself once the world is calm.
* the unit budget and limits are per world size, not per PC: a slower computer may want a lower `PopulationGuardMinTotalUnits`.
