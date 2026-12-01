# CoreScale

**core pack · works on its own · hotkey `F8`**

CoreScale is the "make big worlds survivable" mod. it adds giant map sizes to the game's own *Create New World* screen, pushes the hourglass past 40x, and then spends the rest of its effort keeping those huge, fast worlds from grinding to a halt: it trims cosmetic work when the world gets crowded, merges oversized armies, lets wild species level off on their own instead of exploding, thins runaway hordes when they happen anyway, and slows things down for you before the game freezes. kingdoms, cities, armies, leaders and favorites are never thinned.

## what it does

### giant maps
* four extra presets in the native *Create New World* size buttons: **Colossal (12x12)**, **Continental (16x16)**, **Planetary (20x20)** and **Leviathan (24x24)** chunks (a chunk is 64x64 tiles, so Leviathan is 1536x1536 tiles). they show the game's size warning.
* map sizes up to 24 chunks are accepted as valid by the game.
* the camera can zoom out further on big maps (the maximum zoom-out grows with the map, times `ZoomOutMultiplier`).

### hyper speed
* adds a real **60x (Hyper)** speed (vanilla's biggest step, run three times per frame; an older build ran at 180x by mistake).
* with **Hourglass 10x–60x Cycle** on, clicking the game's own hourglass button goes 5x → 10x → 20x → 40x → 60x → 1x instead of stopping at vanilla's list.
* the `F8` panel has one-click 1x, 5x, 10x, 20x, 40x and 60x buttons.

### adaptive LOD (keeping crowded worlds smooth)
CoreScale counts living units every 0.75 s and picks a tier:

| tier | living units | what gets trimmed |
|---|---|---|
| 0 | under 3,000 | nothing |
| 1 | 3,000+ | unit shadows, hit wobble, building shake, hover/pollinating checks every 2nd frame, tree/plant/fungi spreading every 2nd frame, slash effects and status sparkles, at most 24 effects per frame |
| 2 | 8,000+ | also building shadows, sprite animation every 2nd frame, enemy-target scans every 2nd frame, AI decisions every 2nd frame, flora spread every 4th frame, tile flashes, at most 12 effects per frame |
| 3 | 15,000+ | AI decisions every 4th frame, AI updates every 2nd frame |

* the **FPS governor** bumps the tier up when the frame rate drops (below 44 fps at least tier 1, below 28 fps tier 3), so a struggling world gets help even under the population thresholds.
* **Strategic Anim Cull** skips sprite animation, shakes, flashes and particles when you're zoomed far out to the pixel-map view.
* **Turbo Mode** acts like tier 2 at all times, forces shadows off and limits effects to 6 per frame.
* work is staggered across the game's unit batches, so units don't all stutter on the same frame.

### battalion compression
when the world's kingdoms together have 12,000+ people (wild monsters don't count), every 25 seconds each army of 30+ soldiers folds up to 5 of its soldiers into its captain. the captain gets their pooled health, renown and the *veteran*, *strong* and *tough* traits (and *giant* after absorbing 5). kings, city leaders, favorites, units in a plot, units in boats, boats, Wardens, aliens/UFOs and spies are never merged. **Compress Mega-Armies Now** runs a pass right away, whatever the population.

### carrying capacity (wild species level off on their own)
every way the game makes a baby asks whether the species has hit its population limit. CoreScale answers that for **wild, non-sapient** species with a habitat-based limit:

* limit = `WildCapacityBase` + `WildDensityPer100Tiles` per 100 tiles of the biomes that naturally spawn that species (infernal land for demons, snow for ice spirits, and so on), clamped between `WildCapacityMin` and `WildCapacityMax`.
* species with no home biome (fire elementals, skeletons, things you spawned) live off `GeneralistLandShare` of the world's land instead.
* births start slowing at `CapacityTaperStart` (60%) of the limit and stop at the limit. nothing is removed here: births just pause until deaths make room.
* when all wild life together uses more than `WildShareOfBudget` of the world's unit budget, every limit shrinks.
* biome sizes are measured again every 30 seconds, so habitats move with the land (LivingWorld's ice ages grow cold species' habitats, for example).
* kingdoms are never limited (they already have city housing and world laws), and units you spawn with god powers aren't blocked.

### population guard (the emergency backstop)
for when a horde happens anyway (a save that already has 200k demons, births that were under way). every 3 seconds:

* the world gets a **unit budget**: at least 15,000, or 40 units per 1,000 tiles on big maps.
* no wild species may have more than 2,000 units (`WildSpeciesHardCap`), and with carrying capacity on, a wild species more than 2x its limit is brought back to 2x.
* if the whole world is over budget, the rest is taken from the most crowded wild species, never below 100 of a kind.
* removal happens a few hundred units per frame inside a small time budget, so there's no big hitch. the newest of a species go first; the old ones the world grew up with stay.
* never touched: anything in a kingdom, city members, armies, kings, leaders, favorites, boats, units in boats or buildings, sapient species, and anything created in the last 2 real minutes (so what you just spawned is safe).
* with carrying capacity **off**, a wild subspecies past 1,000 units also gets the game's own *Large Population* trait (`CapRunawayWildSpecies`), which stops its births at 1,000. this trait stays in the save.

### performance safety
if frames stay slower than 250 ms for 20 seconds (and the population guard isn't mid-run), CoreScale steps in once every 30 seconds at most, with an on-screen message:
1. it slows hyper speed one notch (60x → 40x → 20x → 10x). it never speeds back up on its own.
2. at 10x or slower (or with `SafetyAutoSlowdown` off) it lowers the population guard's unit budget to 75%, down to 30% at the lowest. after 3 smooth minutes the budget creeps back up 10% at a time.

### stability fixes
* keeps the game's two parallel-update flags **off** (`parallel_jobs_updater` races on disposed kingdoms on high-thread CPUs, `parallel_chunk_manager` races the region path finder), sets the worker pool to cores − 1 and shortens Unity's incremental GC slice to 2 ms. this is what the `UnlockParallelism` setting controls, despite its name.
* guards the game's enemy finder against kingdoms that were already disposed, so it can't throw.

## hotkeys & panels

* `F8`: **CoreScale Perf HUD** with live FPS, population, map size, LOD tier, speed buttons, the on/off switches below, a count of births held back and units thinned, and **Compress Mega-Armies Now**. every switch saves on its own.
* the key is `OverlayToggleKey` in the settings.

## suite bar buttons (with SuiteHub)

* **Suite: Powers → Cycle Hyper Speed (1x–60x)**: steps through 1x, 5x, 10x, 20x, 40x, 60x.
* **Suite: Rules → CoreScale Turbo & Performance Mode**: Turbo Mode on/off.
* **Suite: Rules → Wild Population Guard**: population guard on/off.
* SuiteHub's `F5` hub also has a button that opens the `F8` panel.

## settings

all of these are in `corescale_config.json` and in WorldBox Studio's settings editor for CoreScale (the app shows the names as plain words, e.g. `WildDensityPer100Tiles` → "Wild density per100 tiles"). ranges in brackets are what the code clamps to.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableCustomMapSizes` | on | | adds the 12x12–24x24 presets |
| `UnlockHyperSpeed` | on | | 10x–60x on the game's hourglass button |
| `EnableAdaptiveLOD` | on | | the population-based LOD tiers |
| `TurboMode` | off | | always at least tier 2, shadows off, 6 effects per frame |
| `EnableFpsGovernor` | on | | raise the LOD tier when FPS drops |
| `SkipAnimationsInStrategicZoom` | on | | skip animation and effects when zoomed out to the pixel map |
| `ThrottleParticlesAndFlashes` | on | | the effect and tile-flash limits |
| `UnlockParallelism` | on | | the stability tuning above (parallel flags off, GC slice, worker count) |
| `ForceDisableShadows` | off | | unit and building shadows always off |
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
| `CapacityTaperStart` | 0.6 | 0.1–0.95 | births start slowing at this fraction of the limit |
| `WildShareOfBudget` | 0.5 | 0.05–1 | share of the unit budget all wild life may use before limits shrink |
| `HabitatRefreshSeconds` | 30 | 5–600 | seconds between re-measuring biomes |
| `ThinAboveCapacityMultiple` | 2 | 0–20 | with the guard on, thin a species above this many times its limit back to it; 0 turns it off |
| `EnablePerformanceSafety` | on | | step in when frames stay very slow |
| `SafetyAutoSlowdown` | on | | allow it to lower hyper speed |
| `SafetySlowFrameMs` | 250 | 50–2,000 | a frame slower than this counts as struggling |
| `SafetySlowSeconds` | 20 | 5–300 | seconds of struggling before it steps in |
| `ZoomOutMultiplier` | 2.4 | | how far out the camera can zoom on big maps |
| `ZoomInMin` | 4.0 | | not used by the current code |
| `OverlayToggleKey` | `F8` | | opens the panel |

## what's saved where

* **settings:** `corescale_config.json` in the CoreScale mod folder. panel switches save right away.
* **in your world save:** nothing of CoreScale's own. the only lasting marks are the game's normal results: merged captains keep their traits, thinned units are gone, and (only with carrying capacity off) runaway wild subspecies keep the *Large Population* trait.

<!-- 1.2 additions: TODO at merge: settings move out of the mod folder (new location), Fire Budget + FireElementalLandShare (fire containment), performance pass changes -->

## works alone? / pairs well with

works completely on its own. every other suite mod is optional.

* **SuiteHub:** puts Cycle Hyper Speed, Turbo Mode and Population Guard on the bottom power bar.
* **LivingWorld:** climate eras change biome sizes, and carrying capacity re-measures them every 30 s, so cold creatures really do thrive in an ice age and shrink back after it. without CoreScale, climate eras still move biomes, but nothing ties wild populations to them.
* **ApexFactions:** its Living Kingdoms only awaken a wild horde of 600 or fewer (`MaxAwakenHorde`); CoreScale's limits are what bring a bigger horde down to that size. ApexFactions' ascended-realm cap stacks with carrying capacity (both only ever say "no more babies").
* **GrandWarfare:** spies (`suite_spy` trait) are never merged by battalion compression.
* **SuiteHub's world builder:** its biggest presets (16x16, 20x10) are easiest to play with CoreScale's LOD and zoom.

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

public methods other mods call by reflection on `CoreScale.Main.Instance`: `GetState(key)` (`lod`, `turbo`, `anim_cull`, `no_shadows`, `battalions`, `hyper_speed`, `pop_guard`), `ToggleTurboMode`, `TogglePopulationGuard`, `ToggleAdaptiveLod`, `ToggleAnimCull`, `ToggleShadows`, `ToggleAutoBattalions`, `ToggleHyperSpeed`, `CycleHyperSpeed`, `CompressArmiesNow`, `ToggleHud`.

## known limitations

* the "strategic zoom" checks use the game's own pixel-map switch. VisualPolish's Extended HD Zoom moves that switch further out (and *Always HD* turns it off), so with VisualPolish installed the strategic cull starts later or never.
* `ZoomInMin` is in the settings file but nothing reads it.
* battalion compression really removes the merged soldiers; it keeps the army's health and renown in its captain, not its head count.
* performance safety never raises speed again; set it back yourself once the world is calm.
* the unit budget and limits are per world size, not per PC: a slower computer may want a lower `PopulationGuardMinTotalUnits`.
