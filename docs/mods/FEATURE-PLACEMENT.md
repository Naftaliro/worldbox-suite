# feature placement audit

> **status, 1.2:** everything marked *before publication* below is resolved, and most of the *should* and *can wait* items too. the [list at the end](#before-workshop-publication-the-list) says what was done for each one. still open after 1.2: an in-game Hall of Legends viewer (EraChronicle; **done in 1.2.3**), dragon protectors as their own item (decided against for now), one battle tracker for SuiteHub and WorldBox TV, ModernAge highways deferring to WorldRelics', EraChronicle recording ModernAge tier-ups, configurable keys for WorldRelics, CoopHost and ModernAge (**done in 1.2.3**, and every window is a button on SuiteHub's Suite: Windows tab), and trailing comments on every config field. 1.2.3 also tested saves with GrandWarfare's spy traits loaded without GrandWarfare (fine, see below).

notes for the owner, ahead of publishing each mod as its own Steam Workshop item. the question for every feature: is it in the mod a subscriber would look for it in, does it work when that mod is the only one installed, and does anything surprise someone who subscribed to just one mod. based on the 1.1.0 code (`mods/*/Code`, `expansions/ModernAge/Code`, configs, locales, `mod.json`); the 1.2 work in progress isn't covered except where noted.

## the short version

the split is mostly right. ten of the eleven mods have a clear identity and their features belong where they are. the real problems for the Workshop are not thematic, they're about **what a one-mod subscriber sees**:

1. **player data lives in the mod folders.** configs, EraChronicle's chronicles and LinkedContinents' portal queue (the only copy of every unit in transit) are written next to the code. a Workshop update replaces that folder. the 1.2 move out of the mod folders has to land before publishing.
2. **SuiteHub shows ~30 buttons whether or not their mod is installed.** a SuiteHub-only subscriber gets a bar full of "… is not loaded". and four GrandWarfare god powers plus the spy brush can *only* be clicked through SuiteHub.
3. **Pangaea Drift knocks down every building in the world** the moment you press it, from a one-click power-bar button with no confirmation.
4. **`mod.json` descriptions are out of date** (they're what NeoModLoader and players see first): some promise things the code doesn't do.

structurally, the two calls worth making *before* publication (because moving things later breaks subscribers' settings and expectations) are whether WorldRelics' **tectonics** belong in LivingWorld, and whether **ApexFactions** is one mod or two. my view: tectonics → LivingWorld is worth it; splitting ApexFactions is optional.

## mod by mod

sizes are lines of C# without the shared `GameUiStyle.cs`.

### SuiteHub (2,253 lines)
**what's in it:** the two power-bar tabs (pure launcher), Live War Ticker, War & Diplomacy Monitor, battle hotspot radar / Jump to Battle, Multi-Continent World Builder, the `F5` hub.

* **right place?** the war UI and the world builder aren't "hub" features, but they work with vanilla wars and worlds and they're what makes SuiteHub worth installing alone. keep them.
* the world builder would fit CoreScale (world creation, giant maps) just as well. moving it costs ~450 lines and three Harmony patches for little player benefit. **leave it.**
* **dead buttons:** every companion button is registered unconditionally (only the ModernAge group checks `IsCompanionLoaded`). recommend the same check per group (factions → ApexFactions, war powers → GrandWarfare, relics → WorldRelics, and per button in the worlds group). cost: small, the pattern already exists. benefit: big for a Workshop subscriber. **before publication.**
* the hub says "Updates: Managed by WorldBox Studio". on a Workshop install Steam updates the mods. **before publication**, one line.
* `Suite: Rules` tooltip says "9 streamlined master toggles"; there are 13 (14 with ModernAge). one string.

### CoreScale (2,074 lines)
**what's in it:** map sizes, hyper speed, LOD throttling, battalion compression, carrying capacity, population guard, performance safety, two crash guards.

* everything is "keep big worlds playable". carrying capacity is as much ecology as performance, but its job here is to stop runaway births, so it's in the right place.
* `UnlockParallelism` does the opposite of its name (it forces both parallel flags *off* for stability). renaming the key would reset players' value; add a trailing comment to the field so the app editor explains it. cost: one line. **before publication.**
* `ZoomInMin` is never read. VisualPolish owns zoom-in (`CloseZoomMin`); CoreScale owns zoom-out (`ZoomOutMultiplier`). remove `ZoomInMin`. **before publication** (cheap, avoids a setting that does nothing).
* zoom is split across two mods (out in CoreScale, in in VisualPolish). acceptable: CoreScale's zoom-out is tied to its map sizes.

### VisualPolish (2,459 lines)
**what's in it:** extended HD zoom, distinct kingdom colors, enhanced borders, lighting presets, day/night, vignette, always day, **Lock Age of Hope**, close zoom, photo mode, WorldBox TV.

* **Lock Age of Hope is a world rule in a visual mod.** it sets the world age and pauses age progression. LivingWorld ("the world changes over the centuries") is its natural home, next to climate eras. cost: small (~60 lines, one config field, one Harmony patch on `WorldAgeManager.startNextAge`, no SuiteHub button). benefit: VisualPolish becomes honestly client-side apart from kingdom colors. **cheap enough to do before publication**; if not, at least relabel it "(changes the world)" in the panel.
* Distinct Kingdom Colors writes real kingdom colors into the save. that's fine for a "make the map readable" feature, it just isn't client-side; documented.
* WorldBox TV is big (1,290 lines) but it's a camera, so it belongs here. it could be its own Workshop item; there's no need.
* `StrategicBorderBoost` is never read. remove. **before publication.**

### GrandWarfare (4,744 lines)
**what's in it:** naval combat, coastal bombardment, blockades, supply attrition, defense pacts, governments & trade specialties & alliance trade, espionage (1,679 lines), four divine-intervention god powers.

* naval, supply, pacts and espionage are clearly "war". governments and trade are grand strategy; they fit the name well enough.
* **the four divine interventions and the 2-click spy brush have no button in GrandWarfare.** a GrandWarfare-only subscriber can't use them. options: (a) add camera-center buttons to the War Room, the way ApexFactions does for Wardens (`SpawnWardenColonyAtCamera`); (b) say "needs SuiteHub" on the Workshop page (done in `workshop/GrandWarfare.txt`). (a) costs ~40 lines. **before publication if you can; (b) is the minimum.**
* blockades are ticked inside the supply-attrition block, so `EnableSupplyAttrition = false` silently turns blockades off. move the blockade tick out. cost: a few lines. **before publication.**
* the Suite: Rules bundle switch reports `espionage && trade` but flips seven systems. make the state "any of the seven" (as WorldRelics and LivingWorld do). cost: one line.
* **Research Hub** does nothing in GrandWarfare alone (only ModernAge reads it). either give it a small effect here or note it in the specialty tooltip.
* **Forge Defense Pact** always links the same top-two pair and pacts aren't saved; the "mutual defense pacts" feature is thinner than its billing. fine to ship, documented; worth a look later (let the player pick, persist in `custom_data` like LivingWorld does).
* `mod.json` mentions "vassal … diplomacy hooks"; there are no vassals in the code.

### LinkedContinents (758 lines)
small but single-purpose. right place, right size. no Harmony patches.

* the portal queue is the only copy of units in transit and lives in the mod folder (see the short version).
* `Level` and `Health` are recorded but not restored on arrival. either restore them or stop recording them.
* `ConfigVersion` shows up in the app's settings editor; it's internal.

### EraChronicle (1,337 lines)
**what's in it:** kingdom eras with rewards, snapshots, Hall of Legends, per-world chronicle store.

* right place. the era *rewards* are gameplay in a history mod, but eras and their reward are one idea; keep.
* **the Hall of Legends has no in-game viewer.** a Workshop subscriber without WorldBox Studio gets JSON files and a four-line milestone list. an in-game "legends" list in the `F7` panel (last 20 entries from `ChronicleStore`) would make the mod stand on its own. cost: medium (~100 lines of UI). **can wait**, but it's the single biggest "why did I subscribe" gap after the SuiteHub buttons.
* eras overlap with ModernAge's tech tiers (see duplicates).

### ApexFactions (6,037 lines)
**what's in it:** Warden species + sprites + doctrine, anti-alien coalition, 30-animal kingdoms with personalities (raids, snake betrayals, Tux pact), Wolfkin, feral domains, Living Kingdoms (creatures, solitary ascension, ascended orders, kin muster, fire-elemental servants), dragon protectors, a crafting crash fix.

* **too big for one Workshop item?** it's the largest mod by far, with three panel tabs and two config files. the common thread ("who can have a kingdom, and how they behave") holds for everything except perhaps **dragon protectors** and the **alien coalition**.
* **dragon protectors** is the cleanest split: own config file already (`apexfactions_dragons_config.json`), own Harmony patches on `Dragon.*`, talks to EraChronicle by reflection, one SuiteHub button. a "DragonProtectors" Workshop item would cost: a new mod folder and `mod.json`, moving `DragonProtectors.cs` + its panel section, and pointing SuiteHub's Bless Dragon at the new `Main`. benefit: smaller ApexFactions, a nice standalone item. downside: twelve items to maintain. **optional; if you do it, do it before publication.**
* splitting Wardens from Living Kingdoms isn't worth it: both lean on `SpeciesPersonalityRegistry`, the war doctrine patches and the same panel.
* `ShowFeralDomainRings` can be toggled but nothing is drawn. remove or implement. **before publication** (cheap).
* the creature-crafting fix (`CreatureCrafting.cs`) is a bug fix for Living Kingdoms; it's in the right mod.

### WorldRelics (2,621 lines)
**what's in it:** city walls, imperial highways, capital citadels, sea bridges, ruin decay, Dense Cities, **Pangaea Drift and Tectonic Rift** (909 lines).

* walls, highways, citadels, bridges, ruins and dense cities are "what cities leave on the land". coherent.
* **tectonics is the outlier.** splitting continents is terrain change over time, which is exactly LivingWorld's pitch; WorldRelics' panel and Workshop page get muddled by it. moving it: ~900 lines + the `Actor.checkCalibrateTargetPosition` patch + three config fields + two SuiteHub buttons repointed to `LivingWorld.Main`. benefit: two clearer mods; LivingWorld gains the "rare natural rifts" that already fit its era system. **recommended before publication** (moving it afterwards means WorldRelics subscribers lose a feature and LivingWorld subscribers get one by surprise). if there's no time, keep it and accept the slightly mixed page.
* **Pangaea Drift destroys every building in the world** (`CollapseAllBuildings` in `BeginPangaea`). the panel button and the SuiteHub button start it with one click. add a two-click confirm like the world builder's. cost: ~15 lines. **before publication.**
* the Suite: Rules bundle flips sea bridges but its state ignores them. one line.
* ruin sites aren't saved (`RuinSites` is reset on `clearWorld`), so "centuries-long" ruins stop aging after every reload. persisting them in `custom_data` (LivingWorld's pattern) is medium work. **can wait**, documented.
* the `Actor.checkCalibrateTargetPosition` prefix runs for every unit all the time, though it's only needed after a tectonic move. gating it on "a tectonic event ran this session" is cheap and takes a hot-path patch off everyone else's game.

### LivingWorld (2,776 lines)
right place, right size, the cleanest of the mods (state in the save, every cross-mod link documented in `Companions.cs`). candidate home for tectonics and Lock Age of Hope (above).

* its "habitats move with the biomes" pitch depends on CoreScale's carrying capacity. that's a soft dependency and it's documented; nothing to change.

### CoopHost (1,223 lines)
single-purpose, right place.

* the guest's "start a war" calls `WarManager.newWar` directly, so the `DiplomacyManager.startWar` hooks (Warden doctrine and retaliation, species doctrines, the alien truce, defense pacts) never see wars started from the console. if that matters, route it through `DiplomacyManager.startWar` like GrandWarfare's espionage does. **can wait.**

### ModernAge (1,443 lines)
right place, kept separate for good reason.

* its governments & specialties duplicate GrandWarfare's (see duplicates).
* the power-bar drops spawn 2 MBT + 1 light tank and 1 jet + 1 helicopter; the panel spawns 2+2 and 2+2. the bar tooltip says "Main Battle Tanks and Light Tanks". pick one and match the text. drops always go to the *biggest* kingdom wherever you click, and manual spawns skip the per-kingdom cap.
* tech tiers aren't saved; a hand-advanced kingdom falls back after reload.

## duplicated systems

| system | where | verdict |
|---|---|---|
| governments & trade specialties | GrandWarfare (`GeopoliticsAndTradeSystem`) and ModernAge (own enums + fallback) | **fine as is.** ModernAge reads and writes GrandWarfare's when present. the two fallback formulas differ, so a ModernAge-only world gets different governments than the same world with GrandWarfare. harmless. |
| highways | WorldRelics (2–3 wide, between major friendly/allied cities) and ModernAge (1-wide straight road, first → last city, tier 2+) | **mild overlap.** two road builders that don't know about each other. ModernAge could skip its highway when WorldRelics' highways are on. **can wait.** |
| kingdom progression | EraChronicle eras (60/160/400/800 people, 2/3/5/8 cities) and ModernAge tiers (140/320/580 people, 2/3/5 cities) | **two ladders side by side.** EraChronicle's "Gunpowder & Sail" era can coexist with a ModernAge tier-0 kingdom and vice versa. cheap improvement: EraChronicle writes ModernAge tier-ups into the chronicle (via the existing `RecordLegendEvent`). **can wait.** |
| battle tracking | SuiteHub (own hotspot list from an `Actor.getHit` postfix) and VisualPolish WorldBox TV (the game's `BattleKeeperManager`) | **worth merging later.** SuiteHub could read `BattleKeeperManager` too and drop its `getHit` patch, which is on the hottest combat method. **can wait.** |
| population limits | CoreScale (carrying capacity, population guard), ApexFactions (ascended-order cap, `MaxAwakenHorde`, kin muster) | **by design.** every limit only turns "yes" into "no", so they stack safely, and each works alone. keep. |
| war gating | ApexFactions has three separate `DiplomacyManager.startWar` prefixes (Wardens, species, aliens) + one postfix; GrandWarfare one postfix | **fine.** could be merged into one ApexFactions prefix for readability; no player impact. |
| trait handouts | *veteran / tough / strong / wise* from CoreScale (merged captains), EraChronicle (era rewards), GrandWarfare (governments, divine interventions) | **balance note, not a placement one.** all three together make long-lived kingdoms noticeably tougher. worth a Balance Lab run with all three on. |
| coastline changes | WorldRelics (bridges, tectonics), LivingWorld (sea fill, islands, climate) | **compatible.** both use `MapAction.terraform`; LivingWorld only returns climate tiles that are still as it left them. |
| world-reset handling | `MapBox.clearWorld` postfixes in six mods; ApexFactions uses `MapBox.on_world_loaded` | fine. |
| cross-mod lookup code | SuiteHub, LivingWorld `Companions`, ApexFactions (two copies), GrandWarfare, ModernAge, CoopHost each have their own "find a type by name with back-off" | expected, like `GameUiStyle`. a shared snippet would be nice; no player impact. |
| `GameUiStyle.cs` | eleven identical copies | expected (each mod must stand alone). |

## hidden coupling a one-mod subscriber would trip over

| what | needs | effect without it | fix / timing |
|---|---|---|---|
| GrandWarfare's Armory Blessing, Anoint War Hero, Royal Dynasty Blessing, Mercenaries, 2-click spy brush | SuiteHub | no way to use them | War Room buttons, **before publication** (or say so on the page, done) |
| ApexFactions' Bless Dragon on one dragon, Wardens/Wolfkin where you click | SuiteHub | panel versions work (all dragons; camera center) | fine |
| ModernAge's tile drops | SuiteHub | panel versions work (at the capital) | fine |
| EraChronicle's history and Hall of Legends | WorldBox Studio (the app) | JSON files only | in-game viewer, **can wait**; stated on the Workshop page |
| LivingWorld's "cold creatures thrive in an ice age" | CoreScale | biomes move, wild populations don't follow | documented |
| ApexFactions' horde safety (`MaxAwakenHorde`) | CoreScale to thin hordes | a horde above 600 simply never awakens | documented |
| GrandWarfare blockades | its own supply attrition | off when supply is off | code fix, **before publication** |
| CoreScale's strategic-zoom culling | (interacts with) VisualPolish HD zoom | VisualPolish moves `QualityChanger.isLowRes`, so CoreScale culls later, never with Always HD | CoreScale could test the camera's zoom directly. **can wait** |
| SuiteHub's War Monitor pact marker | reads `GrandWarfare.Main.DefensePacts` (a static field) by reflection | silently stops working if that field is renamed | keep the field name stable or expose a method |
| saves with Wardens, creature kingdoms, ModernAge items/units | ApexFactions / ModernAge enabled at load | WorldBox can refuse to load the world; the app's repair tool handles it, Workshop users don't have it | say it on the Workshop pages (done for both) |
| saves with GrandWarfare's `suite_spy` / `suite_counter_intel` traits | GrandWarfare at load | none: the game drops unknown traits quietly | **tested in 1.2.3:** a world saved with 6 spies and 4 spymasters loaded without GrandWarfare with every unit, no traits and 0 errors |
| SuiteHub world builder presets 16x16 and 20x10 | maybe CoreScale (`MapSizeLibrary.isSizeValid` is only widened by CoreScale) | untested whether vanilla accepts those sizes | **test before publication**; if not, hide those presets when CoreScale is absent |

## hotkeys

no two suite mods share a key. `F2`–`F12`, `Alt+T/N/R/L/C/M` are each used once.

* `F12` (ApexFactions) is Steam's default screenshot key, so opening the panel also takes a screenshot. moving it to `Alt+A` would match the other Alt keys. cost: one default. **before publication** (changing a default later doesn't reach existing configs).
* every key is a setting since 1.2.3 (SuiteHub's since 1.2), and with SuiteHub every window is a button on the **Suite: Windows** tab, so keys are optional. **done.**
* WorldBox TV ignores `Alt` combinations when deciding whether you touched the controls, so opening any suite `Alt` panel doesn't pause it. intended.

## Harmony patches on the same game methods

| method | mods (kind) | conflict? |
|---|---|---|
| `Subspecies.hasReachedPopulationLimit` | CoreScale (postfix), ApexFactions (postfix) | no: both only turn false into true |
| `DiplomacyManager.startWar` | ApexFactions (3 prefixes that can cancel, 1 postfix), GrandWarfare (postfix) | no: a cancelled war returns null and both postfixes bail on null. GrandWarfare's espionage retaliation goes through this method, so ApexFactions can veto it (alien truce); intended |
| `WarManager.endWar` | ApexFactions (prefix, refuses `Peace` during a Warden retaliation) | callers: SuiteHub Force Peace (handles the refusal with a message), GrandWarfare's peaceful union (uses `Merged`, never refused). no conflict |
| `Actor.getHit` | SuiteHub (postfix, hotspots), ModernAge (prefix, damage) | no, but two patches on the hottest combat method; see battle tracking above |
| `Actor.calculateMainSprite` | ApexFactions (postfix, `warden` only), ModernAge (postfix, its vehicles only) | no: disjoint units |
| `MapBox.clearWorld` | EraChronicle (prefix + postfix), GrandWarfare, LivingWorld, VisualPolish, WorldRelics, ModernAge (postfix) | no: each resets its own state |
| `QualityChanger.*` | CoreScale (`shouldRenderUnitShadows`, `shouldRenderBuildingShadows`), VisualPolish (`getZoomRateBoundLow`, `isLowRes`, `shouldRenderBuildings`) | different methods; the `isLowRes` interaction is in the coupling table |
| `MoveCamera.*` | CoreScale (`zoomToBounds`, `resetZoom`: zoom-out limit), VisualPolish (`Awake`: zoom-in limit) | no |
| `MapBox` load/new-world steps | CoreScale (`Awake`, `finishingUpLoading`), LivingWorld (`finishMakingWorld`), SuiteHub (`addClearWorld`, `setMapSize`, only while its builder has a request pending) | no |
| `Actor` kill/renown/death | EraChronicle (`increaseKills`, `addRenown` ×2, `die`), ApexFactions (`newKillAction`) | different methods |

methods only one suite mod patches but other Workshop mods are likely to touch too (worth a line on those mods' pages, already in the docs' compatibility sections): ApexFactions' `BabyMaker.*`, `Actor.canProduceBabies`, `Actor.setKingdom`, `Actor.joinCity`, `Kingdom.setKing`, `Dragon.*`; CoreScale's `BatchActors.*` / `BatchBuildings.*` / `EffectsLibrary.*` (other performance mods); ModernAge's `ItemLibrary.init`; VisualPolish's `WorldAgeManager.*` and `WorldLog.*`; WorldRelics' `City.destroyCity`; SuiteHub's `MapGenerator.prepare`.

## settings that belong elsewhere (or nowhere)

| setting | now in | recommendation | timing |
|---|---|---|---|
| `LockAgeOfHope` | VisualPolish | LivingWorld (world rules) | before publication, or relabel |
| `ZoomInMin` | CoreScale | remove (unused; VisualPolish has `CloseZoomMin`) | before publication |
| `StrategicBorderBoost` | VisualPolish | remove (unused) | before publication |
| `ShowFeralDomainRings` | ApexFactions | remove or implement | before publication |
| `AutoUpdateMods` | SuiteHub | harmless leftover; fine to drop once old configs don't matter | can wait |
| `ConfigVersion` | LinkedContinents | hide from the app's editor | can wait |
| `TectonicSlowGeological`, `TectonicMaxDriftSteps`, `EnableNaturalTectonicEvents` | WorldRelics | move with tectonics to LivingWorld, if that happens | with the move |
| `UnlockParallelism` | CoreScale | keep, add an explaining comment | before publication |

many fields in GrandWarfare, WorldRelics, ModernAge, CoopHost, LinkedContinents and the first block of CoreScale have no trailing comment, so the app's settings editor shows them without help or range checks (`configs.ts` reads "range A to B" from the comment). adding comments is cheap and makes the docs and the app agree. **before publication, nice to have.**

## `mod.json` descriptions

NeoModLoader and the Workshop show these first, and several are stale:
* **CoreScale:** "multi-core parallelism tuning" (it turns parallel updates off), no mention of hyper speed, carrying capacity or the population guard.
* **VisualPolish:** no WorldBox TV, no HD zoom or kingdom colors.
* **GrandWarfare:** "vassal … diplomacy hooks" (no vassals); no espionage, governments or trade.
* **EraChronicle:** no Hall of Legends.
* **ApexFactions:** leads with "15% mercy ceasefires"; no dragon protectors.
* **LinkedContinents:** "without 100x RAM overhead" is a claim, not a feature.

the first lines of each `workshop/<Mod>.txt` would make good replacements. **before publication.**

## 1.2 fire containment, placement only

the planned fire work is spread over four mods (CoreScale's Fire Budget and `FireElementalLandShare`, GrandWarfare's Flamewardens, ApexFactions' Order of White Mages, LivingWorld's climate counters). that's fine as flavor, but a subscriber to only one of them gets only that piece. make sure the actual safety net (the budget) is in CoreScale and works alone, and that the others are extras that light up, like every other cross-mod feature.

## before Workshop publication: the list

must:
1. move configs, chronicles and the portal queue out of the mod folders (1.2, in progress). **resolved in 1.2:** `mods_config/<UID>/`, migrated once with a `.pre-1.2` backup.
2. two-click confirm on Pangaea Drift. **resolved in 1.2:** the first press explains that every building goes, a second within 8 s starts it (LivingWorld's panel and SuiteHub alike).
3. SuiteHub: hide buttons for mods that aren't loaded; fix the "managed by WorldBox Studio" line and the "9 toggles" tooltip. **resolved in 1.2:** per-mod gating (tectonic buttons show with LivingWorld or WorldRelics and say where tectonics went), the updates line follows where SuiteHub was loaded from, the tooltip counts the real switches.
4. rewrite the stale `mod.json` descriptions. **resolved in 1.2.**
5. test loading a GrandWarfare save (spy traits) and SuiteHub's 16x16 / 20x10 builder presets with the other mod off. **resolved in 1.2:** the game drops unknown traits quietly while loading a unit (`TraitTools.loadTraits` skips ids `AssetLibrary.get` doesn't know), so the world loads and the spies lose their traits; the builder's sizes go through `MapBox.setMapSize`, which takes any size (only `MapSizeLibrary.isSizeValid`, used by the Workshop map upload, checks). both checked in Balance Lab.

should:
6. War Room buttons for GrandWarfare's divine interventions and a spy button with a target. **resolved in 1.2:** a Powers tab arms each one for the next map click (2 clicks for the spy).
7. blockades independent of supply attrition; GrandWarfare and WorldRelics bundle states. **resolved in 1.2.**
8. remove the dead settings; comments with ranges on config fields. **resolved in 1.2** for the dead settings: `ZoomInMin`, `StrategicBorderBoost`, `ShowFeralDomainRings` and `AutoUpdateMods` are gone (implementing rings or a zoom-in duplicate wasn't worth it; SuiteHub's config got its hotkeys instead). `UnlockParallelism` became `KeepParallelJobsOff`, same value. WorldRelics' fields got comments with ranges; the other mods' bare fields still lack them.
9. ApexFactions off `F12`; configurable keys for SuiteHub, WorldRelics, CoopHost, ModernAge. **resolved in 1.2** for ApexFactions (`Alt+A`, an old `F12` migrates) and SuiteHub (`F2`–`F5` are settings). WorldRelics, CoopHost and ModernAge keys are still fixed.
10. move Lock Age of Hope to LivingWorld (or relabel it). **resolved in 1.2:** moved, value carried over once.

decide now (costly to change after publishing):
11. tectonics → LivingWorld (recommended). **resolved in 1.2:** moved with its settings (carried over once) and the calibrate guard, which now only runs after a tectonic event moved units.
12. dragon protectors as their own item (optional). not done; ApexFactions stays one item.

can wait:
13. in-game Hall of Legends viewer in EraChronicle. open.
14. persist ruin sites, defense pacts and ModernAge tiers in the save. **resolved in 1.2:** all three live in the map's custom data (`worldrelics.ruins`, `grandwarfare.pacts`, `modernage.tiers`) and are cleared for a new world. Forge Defense Pact also picks partners sensibly now, or the kingdom you click.
15. one battle tracker for SuiteHub and WorldBox TV; ModernAge highways defer to WorldRelics'; EraChronicle records ModernAge tier-ups. open.
16. CoopHost's "start a war" through `DiplomacyManager.startWar`; ModernAge drop sizes and cap; LinkedContinents restores level and health. **resolved in 1.2:** all three. ModernAge drops are also given to the kingdom that owns the clicked land. GrandWarfare's Research Hub got its own small effect (schooling).

also resolved in 1.2, from the sections above: VisualPolish's close zoom never worked (the game's limit is a `const`, inlined into the camera code); it now rewrites the clamps. WorldRelics' bundle state includes sea bridges.
