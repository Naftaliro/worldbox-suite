# WorldRelics

**core pack · works on its own · hotkey `Alt+R`**

WorldRelics leaves marks on the land. prosperous cities wall themselves in, capitals grow fortified citadels, major cities are joined by wide paved highways, friendly coasts get stone bridges across narrow straits, and when a fortified city falls, its walls slowly crack, grow moss and go wild over the centuries. it also has an optional **Dense Cities** mode and two tectonic events that split continents apart.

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

### dense cities (off by default)
tightens building footprints, gives homes and halls more room (up to 2.5x on manors and halls) and makes construction and upgrades about 30% faster. it changes the game's building definitions while it's on and puts the vanilla values back when it's turned off.

### tectonics
* **Empire-Safe Tectonic Rift:** carves an organic, widening ocean strait across the map. units in its path are moved to dry land nearby, the new shore softens to sand, and only buildings standing right on the flooded tiles collapse; inland cities and walls stay.
* **Pangaea Drift:** physically slides the two halves of a continent apart across open ocean, opening a jagged sea with volcanic islets and carrying living units along on their plates. **it knocks down every building in the world first**, so zones stay consistent. it needs at least 40 land tiles and ocean room at the map edges (a 4-tile ocean border is always kept).
* both run step by step: *Cinematic* (0.9 s a step, done in about 12–20 s) or *Geological* (6 s a step, unfolds over minutes). `TectonicMaxDriftSteps` (6–24) sets how wide the new sea gets (about 2 tiles per step). press **Stop Tectonic Event** (or the power-bar button again) to stop.
* **Rare Natural Tectonic Events** (off by default): when nothing else is going on, there's an 8% chance every 3 minutes that the world opens an empire-safe rift on its own.

## hotkeys & panels

`Alt+R` opens the **WorldRelics panel**: built counts (wall tiles, bridges, highways, citadels, ruin sites), switches for dense cities, highways, citadels, walls, bridges and ruin decay, buttons to build highways & citadels, walls and bridges right now, **Age Ruins +60 Years**, the tectonics section (Pangaea Drift, Tectonic Rift, Stop, speed, max drift steps, natural events), and the ruin list. the key isn't configurable.

## suite bar buttons (with SuiteHub)

* **Suite: Powers:** Build Imperial Highways & Citadels, Fortify Large Cities Now, Build Sea Strait Bridges, Age Ruins +60 Years, Pangaea Plate Drift, Empire-Safe Tectonic Rift.
* **Suite: Rules → Dense Cities & Imperial Infrastructure:** one switch for dense cities, walls, bridges, highways and citadels together.
* SuiteHub's `F5` hub has a button that opens `Alt+R`.

## settings

in `worldrelics_config.json` and WorldBox Studio's settings editor. panel switches save on their own.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableCityWalls` | on | | cities build walls |
| `MinPopForWalls` | 85 | | people a city needs for walls |
| `MinPopForIronWalls` | 260 | | people for iron instead of stone |
| `EnableSeaBridges` | on | | bridges across narrow straits |
| `MaxBridgeWaterTiles` | 28 | 8 or more | widest strait a bridge crosses |
| `EnableImperialHighways` | on | | highways between major cities |
| `EnableCitadelCompounds` | on | | fortress rings around capitals |
| `EnableRuinDecay` | on | | fallen cities' walls weather |
| `AncientStageYears` | 45 | | years to *cracked ancient* |
| `MossyStageYears` | 120 | | years to *mossy* |
| `WildOvergrowthYears` | 210 | | years to *wild overgrowth* |
| `EnableDenseCities` | off | | compact footprints, more housing, faster builds |
| `TectonicSlowGeological` | off | | off = Cinematic speed, on = Geological |
| `TectonicMaxDriftSteps` | 14 | 6–24 | how wide a tectonic sea gets |
| `EnableNaturalTectonicEvents` | off | | occasional rifts on their own |

## what's saved where

* **settings:** `worldrelics_config.json` in the WorldRelics mod folder.
* **in your world save:** walls, highways, bridges and citadels are ordinary game tiles, so they're saved with the world and stay if you remove the mod. so are the results of tectonic events.
* **not saved:** the list of ruin sites and their ages is kept in memory. after loading a world, ruins already on the map stay as they are but stop weathering; cities that fall from then on are tracked again.

<!-- 1.2 additions: TODO at merge: settings move out of the mod folder (new location), performance pass changes -->

## works alone? / pairs well with

works completely on its own.

* **SuiteHub:** the six power-bar buttons and the bundle switch.
* **VisualPolish:** Extended HD Zoom keeps walls, citadels and highways visible further out.
* **LivingWorld:** both mods change coastlines; LivingWorld's sea reclamation uses the same game terraform call as WorldRelics' bridges, and its climate eras never change roads or walls.
* **ModernAge:** its own Tier 2+ highways leave WorldRelics' walls and fortifications alone.

## compatibility

* Dense Cities edits the game's building definitions (footprints, housing, construction cost) for as long as it's on. other mods that change the same building values may be overwritten while it's on, or restored to vanilla when it's switched off.
* walls, highways and bridges are built with the game's own road and wall tiles, so other mods see them as normal buildings and roads.

## for modders

Harmony patches:

* `City.destroyCity` (prefix, remembers the fallen city's walls and roads)
* `MapBox.clearWorld` (postfix, forgets ruin sites, highway pairs and any running tectonic event)
* `Actor.checkCalibrateTargetPosition` (prefix, skips the check when a unit's target tile is missing, which can happen after tectonics move it; this runs for every unit, not just during tectonic events)

public methods on `WorldRelics.Main.Instance`: `GetState(key)` (`walls`, `bridges`, `ruins`, `dense_cities`, `highways`, `citadels`, `infra`, `relics_cities`, `tectonic_slow`, `tectonic_natural`), `BuildInfrastructureNow`, `FortifyNow`, `BuildBridgesNow`, `AgeRuinsNow`, `TriggerPangaeaDrift`, `TriggerTectonicRift`, `ToggleInfrastructure`, `ToggleRelicsAndCitiesBundle`, `ToggleDenseCities`, `ToggleCityWalls`, `ToggleSeaBridges`, `ToggleRuinDecay`, `ToggleTectonicSpeed`, `ToggleNaturalTectonics`, `ToggleHud`.

## known limitations

* **Pangaea Drift destroys every building in the world** the moment it starts, and the power-bar button has no confirmation. save first.
* ruin sites aren't saved, so ruins stop aging after a reload.
* the **Dense Cities & Imperial Infrastructure** bundle switch also flips sea bridges, but its "on" light only looks at dense cities, highways, citadels and walls.
* `Alt+R` can't be rebound.
