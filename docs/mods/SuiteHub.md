# SuiteHub

**core pack · works on its own (but is most useful with the others) · hotkeys `F2`–`F5`**

SuiteHub is the front door for the whole pack. it adds two tabs to WorldBox's own bottom power bar, **Suite: Powers** and **Suite: Rules**, with 32x32 pixel-art icons and the game's own tooltips, so you can drop Wardens, bless a dragon, send a spy or start an ice age without opening a single panel. it also has a few things of its own: a **Live War Ticker**, a **War & Diplomacy Monitor** with war causes and casualties, **Jump to Active Battle**, and the in-game **Multi-Continent World Builder**.

## what it does

### the two power-bar tabs
the tabs appear about a second and a half after a world first opens. every button calls into the mod that owns the feature; if that mod isn't installed, the button says so ("GrandWarfare is not loaded.") and does nothing. the ModernAge group only appears when ModernAge is installed.

**Suite: Powers** (click on the map, or one-click actions):

| group | button | needs |
|---|---|---|
| factions | Drop Sentinel Wardens (brush) | ApexFactions |
| | Drop Wolfkin Settlers (brush) | ApexFactions |
| | Bless Dragon (brush) | ApexFactions |
| | Species Kingdom Manager (opens `F12`) | ApexFactions |
| | Awaken All Wild Animals | ApexFactions |
| war | War & Diplomacy Monitor (opens `F4`) | SuiteHub |
| | Armory Blessing (brush) | GrandWarfare |
| | Anoint War Hero (brush) | GrandWarfare |
| | Royal Dynasty Blessing (brush) | GrandWarfare |
| | Deploy Mercenary Company (brush) | GrandWarfare |
| | Dispatch Covert Spy (2-click brush) | GrandWarfare |
| | Jump to Active Battle | SuiteHub |
| relics | Build Imperial Highways & Citadels | WorldRelics |
| | Fortify Large Cities Now | WorldRelics |
| | Build Sea Strait Bridges | WorldRelics |
| | Age Ruins +60 Years | WorldRelics |
| worlds | Pangaea Plate Drift (destroys every building first, see WorldRelics) | WorldRelics |
| | Empire-Safe Tectonic Rift | WorldRelics |
| | Generate Multi-Continent World (click twice) | SuiteHub |
| | Dispatch Ocean Expedition | LinkedContinents |
| | Record Chronicle Snapshot | EraChronicle |
| | Cycle Hyper Speed (1x–60x) | CoreScale |
| | Advance the Climate | LivingWorld |
| modern | Advance #1 Kingdom +1 Tech Tier, Drop Armored Column (brush), Scramble Air Wing (brush) | ModernAge |

**Suite: Rules** (switches; the icon is bright when on, dim when off):

| button | what it switches | needs |
|---|---|---|
| CoreScale Turbo & Performance Mode | Turbo Mode | CoreScale |
| Wild Population Guard | the population guard | CoreScale |
| Always Day (Visual) | always day | VisualPolish |
| Distinct Kingdom Colors & Sharp Borders | both together | VisualPolish |
| Extended HD Zoom Detail | HD zoom | VisualPolish |
| WorldBox TV | the auto camera | VisualPolish |
| Live War Ticker | the ticker | SuiteHub |
| Warfare, Espionage & Alliance Trade | all seven GrandWarfare systems | GrandWarfare |
| Auto Animal Kingdoms | animal auto-founding | ApexFactions |
| Living Kingdoms | creature kingdoms | ApexFactions |
| Dense Cities & Imperial Infrastructure | dense cities, walls, bridges, highways, citadels | WorldRelics |
| Living World (Climate & Reclamation) | climate, land and sea reclamation, islands | LivingWorld |
| Co-Op God Console Host | the co-op server | CoopHost |
| ModernAge Auto Tech | automatic tech tiers | ModernAge |

each feature's details are in that mod's own page.

### live war ticker (`F3`)
a compact feed in the top-right corner, shown whenever wars are going on: each war's sides, its cause and its dead, with a **Go** button that jumps the camera to the fighting. it collapses to a small "Wars: N" box, lists a handful of wars and points to `F4` for the rest, and hides with the game's interface (`F6` photo mode).

### war & diplomacy monitor (`F4`)
* **Wars & Battles:** every active war with its length, dead, cause, who started it, each side's population, warriors and dead, the top opinion drivers between them, **Jump** and **Force Peace** (a white peace). below that, live battle hotspots with **Go** buttons.
* **Relations Matrix:** the biggest kingdoms with **Find** buttons and how each one stands with the others (opinion score, war status, the biggest reasons), on hover.
* war causes come from the game, plus ApexFactions (Warden retaliations, species doctrines) and GrandWarfare (caught spies) when installed. a war where a GrandWarfare defense pact pulled allies in is marked.

### jump to active battle
SuiteHub quietly notes where kingdoms are hitting each other (clusters within 18 tiles, forgotten after 16 seconds). **Jump to Active Battle** goes to the most recent clash, or to an active war if there's none.

### multi-continent world builder (`F2`)
builds a new world right in the game:
* **size:** Twin Standard (8x4 chunks), Twin Wide (10x4), Continental Wide (12x6), Colossal Square (12x12), Mega Twin (16x8), Continental Square (16x16), Ultra Twin (20x10).
* **layout:** twin continents east/west, four quadrants, north/south divide, or super archipelago.
* **biomes** for continent A and B: temperate grass, lush jungle, sun savanna, enchanted forest, frozen permafrost, infernal volcanic, mystic swamp.
* **ocean divide width** (6%–30%), **stepping-stone islands** in the divide, and **seed starting settlers** (12 humans on each continent).
* generating **replaces the current world**, so it asks for a second click within 5 seconds (from the panel and from the power-bar button). it runs through the game's own new-map steps, with SuiteHub painting the continents.

### the hub (`F5`)
an optional panel with switches for the monitor, ticker and builder, and one button per suite mod that opens its own panel. it also notes that updates are handled by WorldBox Studio.

## hotkeys & panels

* `F2`: Multi-Continent World Builder
* `F3`: Live War Ticker on/off
* `F4`: War & Diplomacy Monitor
* `F5`: the hub
* these keys are fixed (not in the settings).

## settings

`suitehub_config.json` has one field, `AutoUpdateMods` (off). it's left over from the retired in-game updater and isn't used; WorldBox Studio keeps the suite up to date. the builder's choices and the ticker's on/off aren't saved between sessions (the ticker starts on).

## what's saved where

* **settings:** `suitehub_config.json` in the SuiteHub mod folder (unused, see above).
* **in your world save:** nothing of its own. a world made with the builder is an ordinary world.

<!-- 1.2 additions: TODO at merge: settings move out of the mod folder (new location), performance pass changes -->

## works alone? / pairs well with

on its own you get the War Ticker, the War & Diplomacy Monitor, Jump to Active Battle and the Multi-Continent World Builder; the power-bar buttons for other mods just say the mod isn't loaded. every other suite mod adds its buttons (see the tables above).

## compatibility

* SuiteHub uses NeoModLoader's own tab API for the power bar, so it sits next to other mods' tabs.
* the world builder takes over the game's map size and terrain generator **only** while one of its own requests is pending (up to 3 minutes); normal new worlds aren't touched.
* `F2`–`F5` aren't configurable; another mod using the same keys will open both.

## for modders

Harmony patches:

* `Actor.getHit` (postfix, notes battle hotspots between kingdoms)
* `MapBox.addClearWorld`, `MapBox.setMapSize` (prefix, swaps in the builder's size while a request is pending)
* `MapGenerator.prepare` (prefix, replaces the terrain step with the continent painter while a request is pending)

how companion calls work: SuiteHub finds `<Mod>.Main` by name, reads its static `Instance`, and calls public instance methods on it by name (`GetState(string)`, `ToggleHud()`, and the actions listed in each mod's page). a method that returns a string has that string shown as a message. so any mod with a `Main.Instance` and those methods can be driven from SuiteHub, and none of them need SuiteHub to load.

## known limitations

* the power-bar buttons are there whether or not their mod is installed; with only some suite mods you'll see buttons that just say "… is not loaded".
* **Pangaea Plate Drift** on the Powers tab starts with one click and knocks down every building in the world (see WorldRelics).
* the hub's "Updates: Managed by WorldBox Studio" line assumes you use the app; for a Workshop install, Steam updates the mods.
* the Suite: Rules tooltip still says "9 master toggles"; there are 13 (14 with ModernAge).
