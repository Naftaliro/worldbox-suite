# WorldRelics

**core pack · works on its own · window: Suite: Windows tab or `Alt+R`**

WorldRelics leaves marks on the land. prosperous cities wall themselves in, capitals grow fortified citadels, major cities are joined by wide paved highways, friendly coasts get stone bridges across narrow straits, and when a fortified city falls, its walls slowly crack, grow moss and go wild over the centuries. it also has an optional **Dense Cities** mode. (its tectonic events moved to LivingWorld in 1.2.)

## what it does

### city walls
every 18 seconds, cities with `MinPopForWalls` (85) or more people build gated stone walls along their borders; from `MinPopForIronWalls` (260) the walls are iron. farmland is left alone.

### imperial highways
major friendly or allied cities (45+ people) are linked by 2–3 tile wide cobblestone highways, with 2-tile stone bridges over narrow water gaps on the way.

### capital citadels
major capitals (70+ people, 4+ zones) get a double-thick gated stone or iron fortress ring with a paved crossroad, and defenders inside slowly recover health.

### sea bridges
friendly major coastal cities across a narrow strait (up to `MaxBridgeWaterTiles`, 28 water tiles) build a stone causeway so armies and villagers can walk across. bridges are only built between allied cities and never raise land under boats.

### ruins that weather for centuries
* when a city falls, the mod remembers its walls and roads.
* every 12 seconds those ruins age: after `AncientStageYears` (45) years they're *cracked ancient* stone, after `MossyStageYears` (120) *mossy ruins*, after `WildOvergrowthYears` (210) *wild overgrown ruins*.
* the panel lists the ruin sites with their age and a **Go** button.
* since 1.2 the ruin sites are kept in the save, so ruins go on weathering after a reload.

### dense cities (off by default)
tightens building footprints, gives homes and halls more room (up to 2.5x on manors and halls) and makes construction and upgrades about 30% faster. it changes the game's building definitions while it's on and puts the vanilla values back when it's turned off.

### tectonics moved to LivingWorld
Pangaea Drift, the Empire-Safe Tectonic Rift and rare natural rifts moved to [LivingWorld](LivingWorld.md) in 1.2 (terrain that changes over time is its job). LivingWorld carries your three tectonic settings over once. WorldRelics' panel says where they went (with a button that opens LivingWorld's panel), and its old `TriggerPangaeaDrift` / `TriggerTectonicRift` / `ToggleTectonicSpeed` / `ToggleNaturalTectonics` methods hand the call to LivingWorld, or answer that it needs LivingWorld when it isn't installed.

## windows & keys

the **WorldRelics window** opens from **Suite: Windows → WorldRelics: Walls & Ruins** (with SuiteHub), or with `Alt+R` if you like keys: built counts (wall tiles, bridges, highways, citadels, ruin sites), switches for dense cities, highways, citadels, walls, bridges and ruin decay, buttons to build highways & citadels, walls and bridges right now, **Age Ruins +60 Years**, a note pointing to LivingWorld's tectonics, and the ruin list. the key is `PanelKey` (pressed together with Alt; `None` turns it off).

## suite bar buttons (with SuiteHub)

* **Suite: Powers:** Build Imperial Highways & Citadels, Fortify Large Cities Now, Build Sea Strait Bridges, Age Ruins +60 Years. (the tectonic buttons belong to LivingWorld now; with WorldRelics but without LivingWorld they stay on the bar and say they need LivingWorld.)
* **Suite: Rules → Dense Cities & Imperial Infrastructure:** one switch for dense cities, walls, bridges, highways and citadels together. it shows as on while any of the five is on.
* SuiteHub's `F5` hub has a button that opens `Alt+R`.

## settings

in `worldrelics_config.json` and WorldBox Studio's settings editor. panel switches save on their own.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableCityWalls` | on | | cities build walls |
| `PanelKey` | R | | opens the panel together with Alt |
| `MinPopForWalls` | 85 | 0–100,000 | people a city needs for walls |
| `MinPopForIronWalls` | 260 | 0–100,000 | people for iron instead of stone |
| `EnableSeaBridges` | on | | bridges across narrow straits |
| `MaxBridgeWaterTiles` | 28 | 1–200 (8 at least is used) | widest strait a bridge crosses |
| `EnableImperialHighways` | on | | highways between major cities |
| `EnableCitadelCompounds` | on | | fortress rings around capitals |
| `EnableRuinDecay` | on | | fallen cities' walls weather |
| `AncientStageYears` | 45 | 0–100,000 | years to *cracked ancient* |
| `MossyStageYears` | 120 | 0–100,000 | years to *mossy* |
| `WildOvergrowthYears` | 210 | 0–100,000 | years to *wild overgrowth* |
| `EnableDenseCities` | off | | compact footprints, more housing, faster builds |

`TectonicSlowGeological`, `TectonicMaxDriftSteps` and `EnableNaturalTectonicEvents` are LivingWorld settings since 1.2. an older `worldrelics_config.json` that still has them keeps them untouched (WorldRelics writes back keys it doesn't know), so LivingWorld can carry them over.

## what's saved where

* **settings:** `worldrelics_config.json` in `mods_config/DEV_3HZ_WORLDBOX_WORLDRELICS/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_WORLDRELICS\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** walls, highways, bridges and citadels are ordinary game tiles, so they're saved with the world and stay if you remove the mod. since 1.2 the ruin sites (which city, when it fell, its wall and road tiles, how far it has weathered) are in the map's custom data too (`worldrelics.ruins`), so they keep weathering after a reload; a new world starts with none, and a world saved before 1.2 starts tracking from its next fallen city.

## new in 1.2

* tectonics moved to LivingWorld (settings carried over once; the old methods hand over or say LivingWorld is needed).
* ruin sites are kept in the save and keep weathering after a reload.
* the Dense Cities & Imperial Infrastructure bundle shows as on while any of its five systems is on (it used to ignore sea bridges).
* waits for a world to finish loading before its periodic ticks.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_WORLDRELICS/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **SuiteHub:** the four power-bar buttons and the bundle switch.
* **LivingWorld:** has the tectonic events that used to be here.
* **VisualPolish:** Extended HD Zoom keeps walls, citadels and highways visible further out.
* **LivingWorld:** both mods change coastlines; LivingWorld's sea reclamation uses the same game terraform call as WorldRelics' bridges, and its climate eras never change roads or walls.
* **ModernAge:** its own Tier 2+ highways leave WorldRelics' walls and fortifications alone.

## compatibility

* Dense Cities edits the game's building definitions (footprints, housing, construction cost) for as long as it's on. other mods that change the same building values may be overwritten while it's on, or restored to vanilla when it's switched off.
* walls, highways and bridges are built with the game's own road and wall tiles, so other mods see them as normal buildings and roads.

## for modders

Harmony patches:

* `City.destroyCity` (prefix, remembers the fallen city's walls and roads)
* `MapBox.clearWorld` (postfix, forgets ruin sites, highway pairs and citadels)
* `MapBox.finishMakingWorld` (postfix, reads the loaded world's ruin sites back)
* `SaveManager.currentWorldToSavedMap` (prefix, writes the ruin sites into the map's custom data before every save)

public methods on `WorldRelics.Main.Instance`: `GetState(key)` (`walls`, `bridges`, `ruins`, `dense_cities`, `highways`, `citadels`, `infra`, `relics_cities`; `tectonic_slow` and `tectonic_natural` answer from LivingWorld), `BuildInfrastructureNow`, `FortifyNow`, `BuildBridgesNow`, `AgeRuinsNow`, `TriggerPangaeaDrift` and `TriggerTectonicRift` (both hand over to LivingWorld), `ToggleInfrastructure`, `ToggleRelicsAndCitiesBundle`, `ToggleDenseCities`, `ToggleCityWalls`, `ToggleSeaBridges`, `ToggleRuinDecay`, `ToggleTectonicSpeed`, `ToggleNaturalTectonics` (LivingWorld's), `ToggleHud`.

## known limitations

* ruins of cities that fell in a world saved before 1.2 aren't known to the mod, so they don't weather.
* `Alt+R` can't be rebound.
