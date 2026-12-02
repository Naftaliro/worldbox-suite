# LivingWorld

**core pack · works on its own · window: Suite: Windows tab or `Alt+L`**

LivingWorld makes the land itself change over the centuries. every century or two a **climate era** rolls across the world (an ice age creeping down from the poles, a great drought spreading out of the deserts, a volcanic era, or a verdant age that heals the land), holds for a while, then fades and gives the land back. meanwhile kingdoms do their own slow terraforming: cities with spare gold **reclaim ruined land**, crowded coastal cities **build out into the shallows**, and crowded maritime kingdoms **raise small islands**. it's all slow and capped, a few tiles a year, so it's something you notice over decades rather than a repaint.

since 1.2 LivingWorld is also where the world's big terrain events and rules live: **tectonics** (an empire-safe rift that opens a new strait, or Pangaea Drift, which splits the land in two) moved here from WorldRelics, and **Lock Age of Hope** moved here from VisualPolish. fire elementals also suffer in the cold (**fire & ice**).

## what it does

### climate eras
* after `FirstEraDelayYears` (60) calm years on a fresh world, an era begins. eras last `EraYearsMin`–`EraYearsMax` (60–140) years, with `CalmYearsMin`–`CalmYearsMax` (80–180) calm years between them.
* which era comes next is a weighted roll: **Ice Age** (weight 3), **Great Drought** (3), **Volcanic Era** (2), **Verdant Age** (2).
* each era spreads from where it would naturally start (the poles for an ice age, existing deserts for a drought, lava and mountains for a volcanic era) as a moving front, reaches its height, and then, over `RecoveryYears` (50), fades: every tile it changed is remembered and handed back newest first, so glaciers retreat and deserts shrink the way they came.
* a **Verdant Age** is the exception: it heals ruined land for good.
* only the biome layer of open soil changes. houses, farms, roads, walls and anything a city built are never touched, and special or magical biomes stay where they are.
* an era may change up to `EraLandShare` (8%) of the world's land at full intensity, and never more than `MaxClimateTiles` (40,000) tiles. `ClimateIntensity` scales how much land and how fast (from the next era).
* with the game's **Gaia's Covenant** world law on, only Verdant Ages happen (`RespectGaiasCovenant`).
* a small label at the top of the screen names the era while one is under way (`ShowClimateIndicator`), and a message announces each era's start and end.

### land reclamation
* once a year, a city with gold to spare picks a patch of ruined land in or right next to its territory (ash wastes, corruption, infernal ground, tumor and biomass creep with `ReclaimCreep`, frozen or parched land the climate spoiled, and desert edges inside its own land with `ReclaimDesertEdges`) and funds a project.
* it keeps `ReclaimGoldReserve` (25) gold plus `ReclaimGoldReservePerPop` (0.5) per citizen, then puts `ReclaimSpendShare` (30%) of the rest, up to `ReclaimMaxSpendPerYear` (60), into the project each year. every time the fund covers a tile's cost, one tile turns back into fertile soil (worse land costs more; every city beyond a kingdom's first makes tiles `KingdomSizeCostPerCity` (8%) dearer). desert edges become savanna.
* caps per year: 6 tiles per city, 30 per kingdom, 240 for the whole world.
* when the patch is clean the project moves on to the next ruined patch nearby, or finishes.

### sea reclamation
* a **crowded** coastal city (at `CrowdedPopShare` (85%) of its housing, or with nowhere left to grow) pays `SeaFillStoneCost` (2) stone and `SeaFillWoodCost` (1) wood per tile to fill coves and shallows next to its own land, up to 3 tiles a year per city and 120 for the world.
* new land starts as sand and becomes fertile soil after `SandMatureYears` (8) once land surrounds it.
* hard rules: deep ocean is never touched; only the sea counts (inland lakes and ponds are left alone); a tile is only filled if the water around it stays one connected sea, so straits, river mouths and one-tile channels are never cut; never next to another kingdom's land, and never under or beside boats, units or buildings.

### artificial islands
* a crowded maritime kingdom with a city holding `IslandStartStone` (40) stone and `IslandStartGold` (30) gold can start an island in a shallow sea within `IslandSearchRadius` (28) tiles, well clear of other land (no land within two tiles).
* the island grows `IslandTilesPerYear` (3) tiles a year up to `IslandMaxTiles` (20), paying stone, wood and gold per tile; open water is first raised to shallows.
* up to 2 islands per kingdom and 8 per world. they're named after their builder ("… Isle") and listed in the panel with **Go** buttons.

### tectonics (from WorldRelics, since 1.2)
* **Empire-Safe Tectonic Rift:** carves an organic, widening ocean strait across the land. units in its path are moved to dry land nearby, the new shore softens to sand, and only buildings standing right on the flooded tiles collapse; inland cities and walls stay.
* **Pangaea Drift:** physically slides the two halves of the land apart across open ocean, opening a jagged sea with a few islets and carrying living units along on their plates. **it knocks down every building in the world first** (every city's homes, halls and towers, plus trees and plants), so it never starts from one click: the first press explains that, and a second press within 8 seconds starts it (from the panel and from SuiteHub's button alike). it needs at least 40 land tiles and ocean room at the map edges (a 4-tile ocean border is always kept).
* both run step by step: *Cinematic* (0.9 s a step, done in about 12–20 s) or *Geological* (6 s a step, unfolds over minutes; `TectonicSlowGeological`). `TectonicMaxDriftSteps` (14, 6–24) sets how wide the new sea gets (about 2 tiles per step). pressing the button again, or **Stop**, stops a running event.
* **Rare Natural Rifts** (`EnableNaturalTectonicEvents`, off): while nothing else runs, an 8% chance every 3 minutes that the world opens an empire-safe rift on its own.
* a running event isn't kept in the save: leaving the world stops it, and the land it already moved is ordinary terrain.
* units moved by a plate can be left pointing at a missing target tile, which the game's `Actor.checkCalibrateTargetPosition` doesn't expect. LivingWorld guards that method only from the first tectonic event of a world until the world is left, so nobody else's game runs the extra check.

### Lock Age of Hope (from VisualPolish, since 1.2)
`LockAgeOfHope` (off) sets the world's current age to the Age of Hope, pauses the age clock and stops the game from starting the next age, for as long as it's on. it changes the world (and what's saved with it), which is why it left the visual mod. turning it off lets ages move on again.

### fire & ice (since 1.2)
`EnableInfernalClimate` (on): fire elementals lose a little health now and then (`FireElementalChillDamage`, 5% of their health) and breed less (`FireElementalChillBirthBlock`, 50%) on snow and ice, during an Ice Age and while the game's era brings rain or winter. a big outbreak (`InfernalOutbreakSize`, 300 alive at once during a calm) makes the next climate era likelier to be an Ice Age. subtle on purpose; it's a counterweight, CoreScale's fire budget is the real safety net.

### performance
LivingWorld spends at most `FrameBudgetMs` (1.5 ms) and `MaxTileChangesPerFrame` (40) tile changes per frame, spread out as world time passes.

## windows & keys

the **LivingWorld window** opens from **Suite: Windows → LivingWorld: Climate** (with SuiteHub), or with `Alt+L` if you like keys: the current era and its phase (spreading, at its height, fading) or when the next one is due, how many tiles the era changed, reclamation totals, running projects, switches for climate cycles, land reclamation, sea reclamation, islands and the era label, the climate intensity slider (0.25x–3x), **Advance the Climate** (during an era: start its fading; otherwise begin the next era now), **Run a Reclamation Year**, the fire & ice switch, the island list, and a **World Rules** section: **Lock Age of Hope**, and tectonics (status, Pangaea Drift with its confirmation and Cancel, Empire-Safe Rift, Stop, drift speed, max drift steps, rare natural rifts). the letter is `OverlayToggleKey`, always pressed with `Alt`.

## suite bar buttons (with SuiteHub)

* **Suite: Powers → Advance the Climate**, **Pangaea Plate Drift** (asks for a second click) and **Empire-Safe Tectonic Rift**.
* **Suite: Rules → Living World (Climate & Reclamation)**: one switch for climate, land reclamation, sea reclamation and islands. turning it off stops all four; the world keeps what changed so far.
* **Suite: Windows → LivingWorld: Climate** opens the window.

## settings

in `livingworld_config.json` and WorldBox Studio's settings editor. values outside a range are pulled back when the file loads.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableLandReclamation` | on | | cities heal ruined land |
| `ReclaimCreep` | on | | also clear tumor and biomass creep |
| `ReclaimDesertEdges` | on | | also green desert inside a city's land (to savanna) |
| `ReclaimGoldReserve` | 25 | 0–5,000 | gold a city always keeps |
| `ReclaimGoldReservePerPop` | 0.5 | 0–20 | extra gold kept per citizen |
| `ReclaimSpendShare` | 0.3 | 0.05–1 | share of spare gold spent per year |
| `ReclaimMaxSpendPerYear` | 60 | 1–10,000 | most gold one city spends a year |
| `ReclaimTilesPerCityPerYear` | 6 | 1–100 | tiles one city restores a year |
| `ReclaimTilesPerKingdomPerYear` | 30 | 1–1,000 | tiles one kingdom restores a year |
| `ReclaimTilesWorldPerYear` | 240 | 1–20,000 | tiles the world restores a year |
| `KingdomSizeCostPerCity` | 0.08 | 0–1 | each city beyond the first makes tiles this much dearer |
| `EnableSeaReclamation` | on | | crowded coastal cities fill shallows |
| `CrowdedPopShare` | 0.85 | 0.3–1 | share of housing that counts as crowded |
| `SeaFillTilesPerCityPerYear` | 3 | 1–50 | shallow tiles one city fills a year |
| `SeaFillTilesWorldPerYear` | 120 | 1–5,000 | shallow tiles the world fills a year |
| `SeaFillStoneCost` | 2 | 0–100 | stone per filled tile |
| `SeaFillWoodCost` | 1 | 0–100 | wood per filled tile |
| `SandMatureYears` | 8 | 1–200 | years before surrounded sand becomes soil |
| `EnableArtificialIslands` | on | | crowded maritime kingdoms raise islands |
| `MaxIslandsPerKingdom` | 2 | 0–20 | islands per kingdom |
| `MaxIslandsPerWorld` | 8 | 0–200 | islands per world |
| `IslandMaxTiles` | 20 | 3–200 | largest island, in land tiles |
| `IslandTilesPerYear` | 3 | 1–50 | growth per year |
| `IslandSearchRadius` | 28 | 8–80 | how far from its city a kingdom looks |
| `IslandStartStone` | 40 | 0–5,000 | stone a city needs to start one |
| `IslandStartGold` | 30 | 0–5,000 | gold a city needs to start one |
| `IslandTileStoneCost` | 3 | 0–100 | stone per island tile |
| `IslandTileWoodCost` | 1 | 0–100 | wood per island tile |
| `IslandTileGoldCost` | 2 | 0–100 | gold per island tile |
| `EnableClimateCycles` | on | | climate eras |
| `ClimateIntensity` | 1 | 0.25–3 | how much land an era changes and how fast |
| `FirstEraDelayYears` | 60 | 0–2,000 | calm years before a fresh world's first era |
| `CalmYearsMin` | 80 | 10–5,000 | shortest calm between eras |
| `CalmYearsMax` | 180 | `CalmYearsMin`–5,000 | longest calm |
| `EraYearsMin` | 60 | 10–2,000 | shortest era |
| `EraYearsMax` | 140 | `EraYearsMin`–2,000 | longest era |
| `RecoveryYears` | 50 | 5–1,000 | years an era takes to fade |
| `IceAgeWeight` | 3 | 0–20 | how often ice ages come |
| `DroughtWeight` | 3 | 0–20 | how often droughts come |
| `VolcanicWeight` | 2 | 0–20 | how often volcanic eras come |
| `VerdantWeight` | 2 | 0–20 | how often verdant ages come |
| `EraLandShare` | 0.08 | 0.005–0.5 | share of the land an era may change at full intensity |
| `MaxClimateTiles` | 40000 | 100–500,000 | most tiles one era may change |
| `RespectGaiasCovenant` | on | | with Gaia's Covenant on, only verdant ages |
| `ShowClimateIndicator` | on | | era label at the top of the screen |
| `LockAgeOfHope` | off | | keep the world in the Age of Hope (changes the world) |
| `TectonicSlowGeological` | off | | off = Cinematic (0.9 s a step), on = Geological (6 s) |
| `TectonicMaxDriftSteps` | 14 | 6–24 | how wide a tectonic sea gets (about 2 tiles a step) |
| `EnableNaturalTectonicEvents` | off | | now and then a rift opens on its own |
| `EnableInfernalClimate` | on | | fire elementals suffer in the cold and the wet |
| `FireElementalChillDamage` | 0.05 | 0–0.5 | share of a fire elemental's health the cold takes now and then |
| `FireElementalChillBirthBlock` | 0.5 | 0–1 | chance a chilled fire elemental fails to spawn a new one |
| `InfernalOutbreakSize` | 300 | 20–100,000 | fire elementals that count as an outbreak |
| `MaxTileChangesPerFrame` | 40 | 1–2,000 | most tiles changed in one frame |
| `FrameBudgetMs` | 1.5 | 0.2–20 | time per frame for all LivingWorld work |
| `MessageCooldownSeconds` | 20 | 0–600 | real seconds between LivingWorld news messages |
| `OverlayToggleKey` | `L` | | with Alt: opens the panel |

## what's saved where

* **settings:** `livingworld_config.json` in `mods_config/DEV_3HZ_WORLDBOX_LIVINGWORLD/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_LIVINGWORLD\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **carried over in 1.2:** the first time LivingWorld 1.2 starts it copies `LockAgeOfHope` from VisualPolish's settings and the three tectonic settings from WorldRelics' settings, once (wherever their newest copy is: their data folder, their 1.1 mod folder, or its `.pre-1.2` backup). their files are only read. a small `imported_1.2_settings.json` next to LivingWorld's settings records what was found.
* **in your world save:** the current era, its phase, every tile it changed (so it can give them back), every reclamation project, maturing sand and island under construction, all in the map's custom data (`livingworld.state`). loading the world brings it all back exactly, and a different world never sees it. the changed tiles themselves are ordinary tiles in the save.

## new in 1.2

* tectonics (from WorldRelics) and Lock Age of Hope (from VisualPolish) live here now, with your old values carried over once. Pangaea Drift asks for a second click.
* fire & ice: fire elementals suffer in the cold, and a fire outbreak tilts the next era toward an Ice Age.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_LIVINGWORLD/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **CoreScale:** its carrying capacity measures how much of each biome there is every 30 seconds, so when an ice age spreads snow, cold creatures' habitats grow with it and shrink back afterwards. without CoreScale the biomes still move, but wild populations aren't tied to them.
* **VisualPolish:** era starts and ends, new islands and finished reclamations become WorldBox TV shots.
* **EraChronicle:** climate eras (start and end), reclamations of 40+ tiles and new islands go into the Hall of Legends.
* **SuiteHub:** Advance the Climate, Pangaea Drift, Tectonic Rift and the Living World switch on the power bar.
* **CoreScale:** its fire budget is the real limit on fire; fire & ice only adds a counterweight.
* **WorldRelics:** both reshape coasts. LivingWorld never fills a strait, so WorldRelics' bridges still have something to cross, and climate eras never change roads or walls. a tectonic rift leaves walls standing at its new shore. WorldRelics' old tectonic entry points hand over to LivingWorld.

## compatibility

* other mods that repaint biomes over time (their own seasons or climate) will fight over the same tiles; LivingWorld only gives back tiles that still look the way it left them.
* every terrain change goes through the game's own terraform call, so other mods see normal tile changes.

## for modders

Harmony patches:

* `MapBox.clearWorld` (postfix, drops the old world's state)
* `MapBox.finishMakingWorld` (postfix, loads the new world's state)
* `SaveManager.currentWorldToSavedMap` (prefix, writes LivingWorld's state into the map's custom data before every save)
* `MapBox.clearWorld` (postfix, stops a tectonic event and takes the unit guard off)
* `WorldAgeManager.startNextAge` (prefix, refuses while Lock Age of Hope is on)
* `BabyMaker.startSoulborneBirth` (prefix, fire & ice: fewer fire elemental births in the cold)
* `Actor.checkCalibrateTargetPosition` (prefix, patched in only after a tectonic event moved units, removed when the world is left)

public methods on `LivingWorld.Main.Instance`: `GetState(key)` (`living_world`, `climate`, `reclamation`, `sea`, `islands`, `age_hope`, `tectonic_slow`, `tectonic_natural`, `tectonic_active`, `pangaea_armed`), `ToggleLivingWorld`, `AdvanceClimateEra`, `ReclaimNow`, `StatusLine`, `ToggleLockAgeOfHope`, `TriggerPangaeaDrift` (first call arms and explains, a second within 8 s starts; while an event runs it stops it), `TriggerTectonicRift`, `StopTectonicEvent`, `ToggleTectonicSpeed`, `ToggleNaturalTectonics`, `TectonicStatus`, `ToggleHud`.

## known limitations

* turning climate cycles off (or removing the mod) mid-era leaves the changed land as it is; the era only fades while LivingWorld runs with climate on.
* a climate tile that something else changed in the meantime isn't given back (the land "moved on").
* everything is per in-game year, so at 1x speed you'll wait a long time to see an era; it's made for worlds left running at speed.
* **Pangaea Drift knocks down every building in the world** (it asks first). save before you use it if you might want them back.
* a tectonic event that's still running when you save or leave the world doesn't continue after loading.
