# SuiteHub

**core pack · works on its own (but is most useful with the others) · its windows are on the Suite: Windows tab (or `F2`–`F5`)**

SuiteHub is the front door for the whole pack. it adds three tabs to WorldBox's own bottom power bar, **Suite: Powers**, **Suite: Rules** and **Suite: Windows**, with 32x32 pixel-art icons and the game's own tooltips, so you can drop Wardens, bless a dragon, send a spy or start an ice age without opening a single panel. it also has a few things of its own: a **Live War Ticker**, a **War & Diplomacy Monitor** with war causes and casualties, **Jump to Active Battle**, and the in-game **Multi-Continent World Builder**.

## what it does

### the power-bar tabs
the tabs appear about a second and a half after a world first opens. every button calls into the mod that owns the feature, and since 1.2 **a mod's buttons and switches only appear when that mod is loaded**: with SuiteHub alone you get its own tools (War Monitor, Jump to Battle, the world builder, the war ticker) instead of a bar of dead buttons. a button that's somehow clicked without its mod says which mod it needs. the tectonic buttons are the one exception: they show with LivingWorld (their owner since 1.2) or with WorldRelics (their old owner), and without LivingWorld they say that tectonics moved there.

**Suite: Powers** (click on the map, or one-click actions):

| group | button | needs |
|---|---|---|
| factions | Drop Sentinel Wardens (brush) | ApexFactions |
| | Drop Wolfkin Settlers (brush) | ApexFactions |
| | Bless Dragon (brush) | ApexFactions |
| | Awaken All Wild Animals | ApexFactions |
| war | Armory Blessing (brush) | GrandWarfare |
| | Anoint War Hero (brush) | GrandWarfare |
| | Royal Dynasty Blessing (brush) | GrandWarfare |
| | Deploy Mercenary Company (brush) | GrandWarfare |
| | Dispatch Covert Spy (2-click brush) | GrandWarfare |
| | Jump to Active Battle | SuiteHub |
| relics | Build Imperial Highways & Citadels | WorldRelics |
| | Fortify Large Cities Now | WorldRelics |
| | Build Sea Strait Bridges | WorldRelics |
| | Age Ruins +60 Years | WorldRelics |
| worlds | Pangaea Plate Drift (destroys every building first; asks for a second click) | LivingWorld |
| | Empire-Safe Tectonic Rift | LivingWorld |
| | Generate Multi-Continent World (click twice) | SuiteHub |
| | Dispatch Ocean Expedition | LinkedContinents |
| | Record Chronicle Snapshot | EraChronicle |
| | Cycle Hyper Speed (1x–60x) | CoreScale |
| | Advance the Climate | LivingWorld |
| modern | Advance #1 Kingdom +1 Tech Tier, Drop Armored Column (brush), Scramble Air Wing (brush): the drops go to the kingdom that owns the land you click | ModernAge |

**Suite: Rules** (switches; the icon is bright when on, dim when off; the tab's tooltip counts the switches you actually have):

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
| Co-op (hosted from Studio) | asks WorldBox Studio to start or stop hosting | CoopHost |
| ModernAge Auto Tech | automatic tech tiers | ModernAge |

**Suite: Windows** (every suite window, one button each; click again or use the window's X to close; an open window's button wears the game's yellow selected frame):

| group | button | needs |
|---|---|---|
| suite | Suite Hub, War & Diplomacy Monitor, Live War Ticker, Multi-Continent World Builder | SuiteHub |
| mods | CoreScale: Performance | CoreScale |
| | VisualPolish | VisualPolish |
| | ApexFactions: Species | ApexFactions |
| | GrandWarfare: War Room | GrandWarfare |
| | WorldRelics: Walls & Ruins | WorldRelics |
| | LivingWorld: Climate | LivingWorld |
| | LinkedContinents: Portal | LinkedContinents |
| | CoopHost: Co-op | CoopHost |
| | ModernAge | ModernAge |
| history | EraChronicle, Hall of Legends | EraChronicle |

new in 1.2.3: every suite mod's windows are drawn in the game's own look (its stone window frame, buttons, tooltip and font, read from the running game) at the game's window size. before it, the windows opened with keys (`F2`–`F11`, `Alt+` letters). the keys still work, but you don't need them, and window titles no longer name them. the Species Kingdom Manager and War & Diplomacy Monitor buttons moved from Suite: Powers to this tab.

each feature's details are in that mod's own page.

### live war ticker
a compact feed in the top-right corner, shown whenever wars are going on: each war's sides, its cause and its dead, with a **Go** button that jumps the camera to the fighting. it collapses to a small "Wars: N" box, lists a handful of wars and points to the War & Diplomacy Monitor for the rest, and hides with the game's interface (`F6` photo mode).

### war & diplomacy monitor
* **Wars & Battles:** every active war with its length, dead, cause, who started it, each side's population, warriors and dead, the top opinion drivers between them, **Jump** and **Force Peace** (a white peace). below that, live battle hotspots with **Go** buttons.
* **Relations Matrix:** the biggest kingdoms with **Find** buttons and how each one stands with the others (opinion score, war status, the biggest reasons), on hover.
* war causes come from the game, plus ApexFactions (Warden retaliations, species doctrines) and GrandWarfare (caught spies) when installed. a war where a GrandWarfare defense pact pulled allies in is marked.

### jump to active battle
SuiteHub quietly notes where kingdoms are hitting each other (clusters within 18 tiles, forgotten after 16 seconds). **Jump to Active Battle** goes to the most recent clash, or to an active war if there's none.

### multi-continent world builder
builds a new world right in the game:
* **size:** Twin Standard (8x4 chunks), Twin Wide (10x4), Continental Wide (12x6), Colossal Square (12x12), Mega Twin (16x8), Continental Square (16x16), Ultra Twin (20x10).
* **layout:** twin continents east/west, four quadrants, north/south divide, or super archipelago.
* **biomes** for continent A and B: temperate grass, lush jungle, sun savanna, enchanted forest, frozen permafrost, infernal volcanic, mystic swamp.
* **ocean divide width** (6%–30%), **stepping-stone islands** in the divide, and **seed starting settlers** (12 humans on each continent).
* generating **replaces the current world**, so it asks for a second click within 5 seconds (from the panel and from the power-bar button). it runs through the game's own new-map steps, with SuiteHub painting the continents.

### the hub
an optional panel with switches for the monitor, ticker and builder, and one button per suite mod that opens its own panel. it also notes that updates are handled by WorldBox Studio.

## windows & keys

all four are on the **Suite: Windows** tab. if you like keys: `F2` world builder, `F3` war ticker on/off, `F4` War & Diplomacy Monitor, `F5` the hub. each is a setting (`HubKey`, `WarMonitorKey`, `WarTickerKey`, `WorldBuilderKey`; `None` turns one off).

## settings

in `suitehub_config.json` and WorldBox Studio's settings editor:

| setting | default | what it does |
|---|---|---|
| `HubKey` | `F5` | opens the hub |
| `WarMonitorKey` | `F4` | opens the War & Diplomacy Monitor |
| `WarTickerKey` | `F3` | Live War Ticker on/off |
| `WorldBuilderKey` | `F2` | opens the Multi-Continent World Builder |

the old `AutoUpdateMods` switch (left over from the retired in-game updater) is gone in 1.2; a file that still has it loads fine. the builder's choices and the ticker's on/off aren't saved between sessions (the ticker starts on).

the hub's **Updates** line says where updates come from, by where NeoModLoader loaded SuiteHub from: a Steam Workshop folder is kept current by Steam; a copy in WorldBox's `Mods` folder by WorldBox Studio (or by you, if you installed it by hand).

## what's saved where

* **settings:** `suitehub_config.json` in `mods_config/DEV_3HZ_WORLDBOX_SUITEHUB/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_SUITEHUB\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** nothing of its own. a world made with the builder is an ordinary world.

## new in 1.2

* a mod's buttons and switches only show when that mod is loaded; the hub lists every panel and marks the missing mods "not installed".
* the tectonic buttons call LivingWorld; Pangaea Drift asks for a second click there.
* the Rules tab's tooltip counts the switches you really have; the Updates line is right for Workshop installs.
* `F2`–`F5` are settings; the unused `AutoUpdateMods` is gone.
* the 16x16 and 20x10 builder sizes work without CoreScale too: the game's `setMapSize` takes any size, only its Workshop map upload checks sizes (Balance Lab generated and reloaded both with SuiteHub alone).
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_SUITEHUB/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

on its own you get the War Ticker, the War & Diplomacy Monitor, Jump to Active Battle and the Multi-Continent World Builder. every other suite mod adds its buttons when it's installed (see the tables above).

## compatibility

* SuiteHub uses NeoModLoader's own tab API for the power bar, so it sits next to other mods' tabs.
* the world builder takes over the game's map size and terrain generator **only** while one of its own requests is pending (up to 3 minutes); normal new worlds aren't touched.
* `F2`–`F5` can be changed (or turned off) in the settings if another mod uses them.

## for modders

Harmony patches:

* `Actor.getHit` (postfix, notes battle hotspots between kingdoms)
* `MapBox.addClearWorld`, `MapBox.setMapSize` (prefix, swaps in the builder's size while a request is pending)
* `MapGenerator.prepare` (prefix, replaces the terrain step with the continent painter while a request is pending)

how companion calls work: SuiteHub finds `<Mod>.Main` by name, reads its static `Instance`, and calls public instance methods on it by name (`GetState(string)`, `ToggleHud()`, and the actions listed in each mod's page). a method that returns a string has that string shown as a message. so any mod with a `Main.Instance` and those methods can be driven from SuiteHub, and none of them need SuiteHub to load.

## known limitations

* the bar is built once, when the first world opens: a mod switched on later shows its buttons after a restart.
* **Pangaea Plate Drift** knocks down every building in the world; it asks for a second click first (LivingWorld).
