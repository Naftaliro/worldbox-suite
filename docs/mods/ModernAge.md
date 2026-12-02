# ModernAge

**optional expansion · works on its own · window: Suite: Windows tab or `Alt+M`**

ModernAge is the opt-in firearms expansion, kept out of the core pack so medieval worlds stay medieval. kingdoms climb three tech tiers as they grow, from blackpowder muskets to tanks and propeller fighters to main battle tanks, jets and radar-guided air defense. every tier has a counter: plate and wards against bullets, anti-tank weapons against armor, flak and SAMs against aircraft. it comes with custom 32x32 vehicle sprites, inter-city highways, and governments, trade and lend-lease between allies.

## what it does

### three tech tiers
every 9 seconds each civilized kingdom checks its size (Technocracies need 25% fewer people):

| tier | needs | what its soldiers get |
|---|---|---|
| Tier 1, blackpowder | `Tier1Pop` (140) people and 2 cities | Flintlock Pistol, Rifled Musket, Blunderbuss, Hand Culverin, and the counters Bastion Bulletproof Plate, Aegis Ward Amulet, Shock Halberd, Composite Warbow |
| Tier 2, industrial | `Tier2Pop` (320) people and 3 cities | adds Anti-Tank Rifle and Flak AA Autocannon; the kingdom fields **light tanks**, **prop fighters** and **early helicopters**, and paves a highway |
| Tier 3, modern | `Tier3Pop` (580) people and 5 cities | adds Guided Anti-Armor Launcher and Radar SAM Launcher; fields **main battle tanks**, **attack helicopters** and **jets**; its capital gets a **radar & SAM dome** |

* tiers only go up. each tick up to 5 soldiers of a tier 1+ kingdom are equipped with tier gear.
* vehicles are capped: 4 per kingdom (6 for a Military Junta) and 96 in the whole world.

### rock-paper-scissors combat
* **Bastion Bulletproof Plate** takes `BastionBulletReduction` (60%, at most 85%) off firearm hits.
* **Aegis Ward Amulet** halves one firearm hit every 12 seconds and raises a short shield.
* **Shock Halberd** hits gunners `HalberdVsGunBonus` (+45%) harder.
* tanks shrug off small arms and arrows (they take 35% damage); **Anti-Tank Rifles** and **Guided Launchers** hit armor `AntiTankBonus` (+165%) harder.
* **Flak** and **SAM launchers** hit aircraft `AntiAirBonus` (+185%) harder.
* **radar & SAM domes:** a tier 3 capital fires on enemy jets and helicopters within `RadarRangeTiles` (44). the domes are drawn as rings on the map (`ShowRadarRings`).

### highways
from tier 2, a kingdom paves a straight road between its first and last city (when they're 8–180 tiles apart). buildings, walls (including WorldRelics' fortifications), farm fields and water are left alone.

### governments, trade & lend-lease
* each kingdom has a government (Monarchy, Republic, Collectivist, Merchant League, Military Junta, Technocracy) and a trade specialty. **with GrandWarfare installed, ModernAge uses GrandWarfare's** for every kingdom, and the panel's **Gov** button changes GrandWarfare's; without it, ModernAge picks its own from the kingdom id.
* Technocracy reaches each tier with 25% fewer people; Military Junta fields up to 6 vehicles.
* between **allies**: an Armory State at tier 1+ sends tier gear to allies at war (lend-lease); a Research Hub lifts allies toward its own tech tier, one tier every tick (about 9 seconds).
* **in the Hall of Legends** (with EraChronicle): a kingdom entering the Blackpowder, Industrial or Modern Age, the first one of the world to get there, and the allies a Research Hub brought along (one line per hub). the first kingdom into an age, and every kingdom entering the Modern Age, is a WorldBox TV shot too (with VisualPolish). when a world is first opened with ModernAge, kingdoms catch up to their size quietly.
* without GrandWarfare: Collectivists heal some citizens, and a Breadbasket heals the kings of kingdoms it isn't at war with.

## windows & keys

the **ModernAge window** opens from **Suite: Windows → ModernAge** (with SuiteHub), or with `Alt+M` if you like keys: vehicles deployed, SAM shots, highway tiles, counter-play stats (bullets deflected, armor countered, aircraft hit), switches for automatic tech and the radar rings, sandbox buttons (**Advance #1 Kingdom +1 Tech Tier**, **Deploy Armored Column** of 2 MBTs and 2 light tanks, **Scramble Air Wing** of 2 jets and 2 attack helicopters, all for the biggest kingdom at its capital), and the first 8 kingdoms with their tier, government and specialty. the key is `PanelKey` (pressed together with Alt; `None` turns it off).

## suite bar buttons (with SuiteHub)

SuiteHub shows a ModernAge group only when ModernAge is installed:
* **Suite: Powers:** Advance #1 Kingdom +1 Tech Tier; **Drop Armored Column** (brush: 2 main battle tanks and 2 light tanks) and **Scramble Air Wing** (brush: 2 jets and 2 attack helicopters), the same column the panel's buttons deploy. a drop goes to the kingdom that owns the land you click (else the kingdom with the nearest city, else the biggest) and stops at that kingdom's vehicle limit (4, a Military Junta 6), like automatic deployment.
* **Suite: Rules:** ModernAge Auto Tech.
* **Suite: Windows → ModernAge** opens the window.

## settings

in `modernage_config.json` and WorldBox Studio's settings editor.

| setting | default | what it does |
|---|---|---|
| `EnableAutoProgression` | on | kingdoms climb tech tiers on their own |
| `PanelKey` | M | opens the panel together with Alt |
| `EnableHighways` | on | tier 2+ kingdoms pave highways |
| `EnableRadarUmbrella` | on | tier 3 capitals shoot down enemy aircraft |
| `ShowRadarRings` | on | draw the radar domes |
| `EnableTradeAndLendLease` | on | government effects, lend-lease and shared research |
| `Tier1Pop` | 140 | people for tier 1 (plus 2 cities) |
| `Tier2Pop` | 320 | people for tier 2 (plus 3 cities) |
| `Tier3Pop` | 580 | people for tier 3 (plus 5 cities) |
| `BastionBulletReduction` | 0.60 | share of firearm damage Bastion plate stops (at most 0.85) |
| `HalberdVsGunBonus` | 0.45 | extra damage Shock Halberds do to gunners |
| `AntiTankBonus` | 1.65 | extra damage anti-tank weapons do to armor |
| `AntiAirBonus` | 1.85 | extra damage flak and SAMs do to aircraft |
| `RadarRangeTiles` | 44 | radar dome radius |

## what's saved where

* **settings:** `modernage_config.json` in `mods_config/DEV_3HZ_WORLDBOX_MODERNAGE/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_MODERNAGE\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** the weapons, armor and vehicles themselves (they're this mod's own items and units), highways (ordinary road tiles).
* **tech tiers** are kept in the map's custom data since 1.2 (`modernage.tiers`), so a kingdom you advanced by hand keeps its tier after a reload; a new world starts everyone at tier 0. governments and specialties are worked out again from each kingdom (or read from GrandWarfare).

## new in 1.2

* the power-bar drops and the panel deploy the same column (2+2), for the kingdom that owns the clicked land, and within the vehicle limit.
* tech tiers are kept in the save.
* waits for a world to finish loading before its periodic ticks.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_MODERNAGE/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works on its own: it has its own governments and specialties as a fallback.

* **GrandWarfare:** one shared set of governments and specialties (ModernAge reads and writes GrandWarfare's), Research Hub gets a real effect, and Armory Blessing hands out ModernAge gear.
* **SuiteHub:** the ModernAge power-bar group and Auto Tech switch.
* **CoopHost:** the browser console gets a ModernAge spawn section (light tank, main tank, attack helicopter, jet).
* **WorldRelics:** highways leave its walls and citadels alone.

## compatibility

* **a world with ModernAge weapons or vehicles expects ModernAge to be on when it loads.** WorldBox Studio's Save Slots can check a world and remove a missing mod's units and items if you turn ModernAge off for good.
* ModernAge registers its items when the game builds its item library and adds a prefix to `Actor.getHit` that changes damage. other mods that also scale damage in `getHit` stack with it.
* vehicle sprites come from a postfix on `Actor.calculateMainSprite` that only touches ModernAge's own vehicles (ApexFactions uses the same method for Wardens only).

## for modders

Harmony patches:

* `ItemLibrary.init` (postfix, registers items, projectiles and vehicles)
* `Actor.getHit` (prefix, counter-play damage)
* `Actor.calculateMainSprite` (postfix, vehicle sprites)
* `MapBox.clearWorld` (postfix, forgets tiers and vehicle counts of the old world)
* `MapBox.finishMakingWorld` (postfix, reads the loaded world's tiers back)
* `SaveManager.currentWorldToSavedMap` (prefix, writes the tiers into the map's custom data)

item ids: `modern_flintlock`, `modern_musket`, `modern_blunderbuss`, `modern_culverin`, `modern_bastion_plate`, `modern_aegis_amulet`, `modern_shock_halberd`, `modern_warbow`, `modern_at_rifle`, `modern_flak_gun`, `modern_guided_at`, `modern_sam_launcher`. unit ids: `modern_light_tank`, `modern_prop_fighter`, `modern_early_heli`, `modern_mbt`, `modern_attack_heli`, `modern_jet`.

public methods on `ModernAge.Main.Instance`: `GetState(key)` (`auto`, `radar`), `ToggleAutoProgression`, `ToggleRadarRings`, `AdvanceTopKingdom`, `DeployArmorAtTile`, `ScrambleAirAtTile`, `ToggleHud`.

## known limitations

* a kingdom that already fields its vehicle limit gets nothing from a drop; it says so.
* the panel lists the first 8 kingdoms only.
