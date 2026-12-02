# the mods, one by one

every mod in worldbox-suite is a separate NeoModLoader mod. each one works on its own; when other suite mods are installed too, a few extras light up (they find each other by name at runtime, so none of them is a hard requirement of another). each page below lists what the mod does in play, its windows (and their keys), every setting with its default, what it saves and where, which extras appear next to which other mods, and the game methods it patches.

| mod | in one line | pack | works alone |
|---|---|---|---|
| [SuiteHub](SuiteHub.md) | two bottom power-bar tabs for the suite mods you have, a live war ticker, a war & diplomacy monitor and an in-game multi-continent world builder | core | yes (each other mod adds its own buttons) |
| [CoreScale](CoreScale.md) | giant map sizes, 10x–60x speed, readable detail tiers, a fire budget, and everything that keeps huge, fast, crowded worlds from freezing | core | yes |
| [VisualPolish](VisualPolish.md) | sharp zoom-out detail, a closer zoom-in, distinct kingdom colors, clear borders, lighting moods, photo mode and WorldBox TV, a self-directing camera | core | yes |
| [GrandWarfare](GrandWarfare.md) | naval combat, supply lines, defense pacts, governments and alliance trade, physical spies who can stage coups, Flamewardens, and four war powers | core | yes |
| [LinkedContinents](LinkedContinents.md) | send soldiers and fleets between separate saves across an ocean edge | core | yes |
| [EraChronicle](EraChronicle.md) | 5-tier kingdom eras and a per-world history and Hall of Legends (read in WorldBox Studio) | core | yes |
| [ApexFactions](ApexFactions.md) | the Warden sentinel species, animal and creature kingdoms, dragons that adopt a kingdom, and the Order of White Mages | core | yes |
| [WorldRelics](WorldRelics.md) | city walls, citadels, highways, sea bridges, ruins that weather for centuries, and dense cities | core | yes |
| [LivingWorld](LivingWorld.md) | climate eras that move biomes and fade, kingdoms that reclaim ruined land and build into the sea, tectonic rifts and Pangaea Drift, and Lock Age of Hope | core | yes |
| [CoopHost](CoopHost.md) | friends join your world from their WorldBox Studio with every god power, as far as you allow them | core | yes |
| [ModernAge](ModernAge.md) | opt-in firearms expansion: 3 tech tiers from muskets to jets, with counters for each | optional expansion | yes |

**core** mods are the classic medieval pack (no firearms). **ModernAge** lives in `expansions/` and is off unless you turn it on.

all of them need [NeoModLoader](https://steamcommunity.com/sharedfiles/filedetails/?id=3080294469). to see every extra, install the whole pack; [WorldBox Studio](../../README.md) does that in one click.

## windows at a glance

with SuiteHub, every window is a button on the **Suite: Windows** tab of the power bar, so you never need a key. the keys are there for people who like them (each is a setting; `None` turns it off), and without SuiteHub they're how you open a mod's window.

| key | opens | mod |
|---|---|---|
| `F2` | Multi-Continent World Builder | SuiteHub |
| `F3` | Live War Ticker on/off | SuiteHub |
| `F4` | War & Diplomacy Monitor | SuiteHub |
| `F5` | Suite hub | SuiteHub |
| `F6` | photo mode | VisualPolish |
| `F7` | EraChronicle | EraChronicle |
| `F8` | Perf HUD | CoreScale |
| `F9` | VisualPolish panel | VisualPolish |
| `F10` | War Room | GrandWarfare |
| `F11` | Ocean Portal | LinkedContinents |
| `Alt+A` | Species & Wardens | ApexFactions |
| `Alt+T` / `Alt+N` | WorldBox TV on/off / next shot | VisualPolish |
| `Alt+R` | WorldRelics | WorldRelics |
| `Alt+L` | LivingWorld | LivingWorld |
| `Alt+C` | CoopHost | CoopHost |
| `Alt+M` | ModernAge | ModernAge |

no two suite mods share a key. ApexFactions moved off `F12` (Steam's default screenshot key) to `Alt+A` in 1.2. every key is a setting since 1.2.3 (WorldRelics, CoopHost and ModernAge were fixed before). `F6` (photo mode) and WorldBox TV's `Alt+T` / `Alt+N` are actions, not windows, so they stay keys.

since 1.2 every mod keeps your settings (and EraChronicle its chronicles, LinkedContinents its portal queue) in WorldBox's data folder, `mods_config/<mod id>/` next to your saves, not in the mod folder, so Workshop updates and reinstalls never touch them. each page's *what's saved where* has the details.

the owner's notes on whether each feature lives in the right mod are in [FEATURE-PLACEMENT.md](FEATURE-PLACEMENT.md).
