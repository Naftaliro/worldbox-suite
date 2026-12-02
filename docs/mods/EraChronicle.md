# EraChronicle

**core pack · works on its own · windows: Suite: Windows tab or `F7`**

EraChronicle keeps a world's history. kingdoms climb through five eras as they grow, with a small reward each time, and every few years the mod writes down who ruled what, how big everyone was and which wars were raging. on top of that it keeps a **Hall of Legends**: heroes who rose and fell, kingdoms founded and fallen, and great wars once they end. each world gets its own chronicle file. the in-game panel shows the latest era milestones; the full history, charts and legends are read by WorldBox Studio (History and Chronicle pages), so on its own the chronicle is a set of JSON files.

## what it does

### kingdom eras
every 2 seconds (unpaused) each civilized kingdom's era is worked out from its population and number of cities:

| era | needs |
|---|---|
| Dawn Age | (start) |
| Bronze Kingdoms | 60+ people and 2+ cities |
| Iron Empires | 160+ people and 3+ cities |
| Gunpowder & Sail | 400+ people and 5+ cities |
| High Hegemony | 800+ people and 8+ cities |

when a kingdom reaches a higher era (it never goes back down):
* its king is fully healed; from Iron Empires on the king gets *wise*, at High Hegemony *blessed*.
* up to 30 of its soldiers heal half their health; from Gunpowder & Sail on they get *veteran*.
* a line goes into the chronicle and the panel's *recent milestones*.

when a world loads, the eras kingdoms already have are recorded quietly first, so loading a save doesn't re-announce (or re-reward) every era.

### chronicle snapshots
every `SnapshotIntervalYears` (5) in-game years the mod records: the year, world age, total population, every living kingdom (name, era, population, cities, king) and every active war with its dead, plus the era milestones since the last snapshot. **Record Chronicle Snapshot Now** writes one right away. a chronicle keeps at most 720 snapshots; past that the older half is thinned (every other one dropped) so a world run for thousands of years keeps its whole timeline at a coarser grain.

### hall of legends
* **heroes:** a member of a real kingdom (classic or creature) with 25+ kills becomes a legend once; on renown alone it takes 100+ for a king or city leader and 250+ (two and a half times `LegendHeroRenown`) for anyone else, since long-lived elders of small orders pass 100 without ever fighting (before 1.2.3 they filled a long world's hall: in one 2,500-year world, 165 of 500 lines were heroes with no kills). once a legend, and if they later die it's written down how they fell. a hero carries a small flag in their own save data, so reloading doesn't announce them twice.
* **kingdoms:** founded (creature kingdoms named as such) and fallen, with their age and last ruler.
* **great wars:** wars that end with at least `LegendGreatWarDeaths` (100) dead, with their length and toll.
* other mods can add their own lines (see *pairs well with*).
* at most `MaxLegends` (500) are kept per world. over that, the least telling lines go first: heroes rising, then fallen heroes with the fewest kills, and only then the oldest kingdoms, wars and other mods' moments.

### one chronicle per world
* each world gets a stable id stored inside its own save, so two worlds with the same name keep separate histories.
* playing on from an **older save** of a world starts a **branch**: a new chronicle that begins with the parent's history up to that point.
* a world first seen without an id adopts the old name-based chronicle (from older versions of the mod) up to the world's current year; the old file is left as it was.
* files are written by a background worker and swapped in whole, never half-written.

## windows & keys

* **EraChronicle window** (**Suite: Windows → EraChronicle** with SuiteHub, or `F7`) with the year, tracked kingdoms, last snapshot year, which chronicle file is in use, switches for era progression, auto snapshots and the Hall of Legends, **Record Chronicle Snapshot Now**, **Open the Hall of Legends** and the four most recent era milestones. the key is `ChronicleHudKey` (`None` turns it off).
* **Hall of Legends window** (**Suite: Windows → Hall of Legends**, or the button in the EraChronicle window): this world's legends, newest first, with filters for heroes, kingdoms, great wars and other mods' moments. it reads the world's chronicle in the background and refreshes every 10 seconds while open.

## suite bar buttons (with SuiteHub)

* **Suite: Powers → Record Chronicle Snapshot**.
* **Suite: Windows → EraChronicle** and **Suite: Windows → Hall of Legends** open the two windows.

## settings

in `erachronicle_config.json` and WorldBox Studio's settings editor. values outside the range are pulled back into it when the file loads.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableEraProgression` | on | | kingdom eras and their rewards |
| `EnableAutoSnapshots` | on | | write snapshots on a schedule |
| `SnapshotIntervalYears` | 5 | 1–500 | years between snapshots |
| `EnableLegends` | on | | the Hall of Legends |
| `LegendHeroKills` | 25 | 5–500 | kills that make a hero a legend |
| `LegendHeroRenown` | 100 | 10–5,000 | or this much renown as a king or city leader (two and a half times this for anyone else) |
| `LegendGreatWarDeaths` | 100 | 10–100,000 | dead for a war to count as great |
| `MaxLegends` | 500 | 50–5,000 | legends kept per world |
| `ChronicleHudKey` | `F7` | | opens the window (`None`: no key) |

## what's saved where

* **settings:** `erachronicle_config.json` in `mods_config/DEV_3HZ_WORLDBOX_ERACHRONICLE/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_ERACHRONICLE\`).
* **chronicles:** `chronicles/` in the same folder: one `<world name>_<id>_chronicle.json` per world (snapshots and legends) plus `index.json`, which remembers every world id, its name, file and which world it branched from.
* **in your world save:** the world's chronicle id (`erachronicle_world_id` in the map's custom data) and a small "already a legend" flag on hero units. both are harmless if you remove the mod.

## new in 1.2

* settings and every world's chronicle moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_ERACHRONICLE/`: a Workshop update or reinstall replaces the mod folder, and your history isn't in it any more. the first 1.2 start copies `erachronicle_config.json` and the whole `chronicles/` folder over, checks every file byte for byte, and moves the originals into the mod folder's `.pre-1.2` folder (moving them back gives you 1.1 exactly). WorldBox Studio reads the new folder, and the old one until the mod has moved it.
* Flamewardens (GrandWarfare), the Order of White Mages (ApexFactions) and other 1.2 events write into the Hall of Legends when those mods are installed.
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own. to *read* the history comfortably you want **WorldBox Studio**: its History page replays borders and charts population from these files, and Chronicle / Hall of Legends shows the legends (fallen heroes marked †). in the game, the Hall of Legends window lists the legends too.

other suite mods write into the Hall of Legends when EraChronicle is installed (by reflection, so they don't need it):
* **ApexFactions:** a dragon bonding with a kingdom (`dragon_bond`), a protector dragon falling (`dragon_fell`) and a Legendary Ascension (`legendary_ascension`).
* **LivingWorld:** climate eras beginning and ending (`climate_era`, `climate_era_end`), big land reclamations of 40+ tiles (`land_reclaimed`) and new artificial islands (`island_raised`).
* **SuiteHub:** the Record Chronicle Snapshot button.
* any mod can add a line: call the static `EraChronicle.Main.RecordLegendEvent(string kind, string name, string species, string kingdom, string text)` on the main thread. it's ignored while legends are off or before a world is loaded.

## compatibility

* era rewards add the game's own traits (*wise*, *blessed*, *veteran*); other mods that hand out or remove the same traits can overlap but won't break.
* EraChronicle hooks the game's kill, renown and death calls (see below); mods that replace those methods outright could stop heroes from being noticed.

## for modders

Harmony patches:

* `MapBox.clearWorld` (prefix and postfix, so nothing that dies while a world is being cleared is recorded)
* `Actor.increaseKills`, `Actor.addRenown(int)`, `Actor.addRenown(int, float)` (postfix)
* `Actor.die` (prefix)

public API: static `Main.RecordLegendEvent(kind, name, species, kingdom, text)`; on `EraChronicle.Main.Instance`: `GetState(key)` (`eras`, `snapshots`), `ToggleEraProgression`, `ToggleAutoSnapshots`, `RecordSnapshotNow`, `ToggleHud`.

chronicle file shape: `WorldName`, `WorldId`, `ParentId`, `BranchedAtYear`, `MigratedFrom`, `Entries[]` (`Year`, `WorldTime`, `WorldAge`, `TotalPopulation`, `Kingdoms[]`, `ActiveWars[]`, `Events[]`) and `Legends[]` (`Year`, `WorldTime`, `Kind`, `Name`, `Species`, `Kingdom`, `Kills`, `Renown`, `Level`, `Age`, `Deaths`, `Text`).

## known limitations

* there's no in-game viewer for the Hall of Legends or the snapshots; without WorldBox Studio you'd read the JSON files yourself.
* era rewards are a real gameplay effect (healing and traits), even though this is the "history" mod. turn off `EnableEraProgression` if you only want the record.
* eras are recalculated from size, not saved: after a load the mod re-learns them quietly, so a kingdom that shrank and regrew won't be rewarded twice in one session, but could be across sessions.
* "Gunpowder & Sail" is only a name; the core pack has no firearms.
