# worldbox-suite

a 10-mod classic pack, an opt-in modern warfare & geopolitics expansion, and **WorldBox Studio**, a desktop app that installs, updates and manages all of it for WorldBox (Steam, saveVersion 17). built for giant multi-continent maps, bigger wars that stay playable, worlds that run for centuries, mossy ruins of fallen empires, co-op god mode, and messing with your worlds without hex editing anything.

catppuccin mocha everywhere.

## preview

<!-- app screenshots go here: docs/screenshots/app-home.png, app-mods.png, app-save-slots.png, app-world-editor.png, app-map-editor.png, app-diagnostics.png -->

**co-op from WorldBox Studio: a guest's view of the host's world, with the game's own god powers**

![WorldBox Studio co-op, joined to a friend's world](docs/screenshots/coop-studio-guest.png)

**warden sentinel species & upgraded worldbox-style toolbar art (32×32 pixel art)**

<p align="center">
  <img src="docs/screenshots/warden-and-icons.png" alt="Warden Sentinel Sprites and Toolbar Icons" width="680" />
</p>

**modernage expansion — custom 32×32 pixel-art vehicle & aircraft sprites**

<p align="center">
  <img src="docs/screenshots/modernage-vehicles.png" alt="ModernAge Vehicle Sprites" width="520" />
</p>

## install

**windows:** grab `WorldBox-Studio-Setup-x.y.z.exe` from [releases](https://github.com/Naftaliro/worldbox-suite/releases/latest) and run it. no admin, no python, nothing else to install.

heads up: the app isn't code-signed yet, so windows will probably say **"Windows protected your PC"** the first time. click **More info**, then **Run anyway**. every update after that is checked against the sha512 checksum published with its github release before it's installed.

or the one-liner in powershell (downloads the same installer and checks its checksum first):
```powershell
irm https://raw.githubusercontent.com/Naftaliro/worldbox-suite/main/scripts/install.ps1 | iex
```

**macos / linux:** the `.dmg` (`arm64` for apple silicon, `x64` for intel; not notarized yet, so right-click → Open the first time), the `.AppImage` (updates itself) or the `.deb`, same releases page.

then:
1. open WorldBox Studio and click **set up everything**. it finds WorldBox through steam, installs NeoModLoader, installs the mods and moves any old setup over.
2. in WorldBox, go to settings, turn on **Experimental Mode** and restart (first time only). NeoModLoader compiles each mod's `Code/*.cs` on startup, so you don't need .NET.
3. in a world, click the **WorldBox Suite** tab on the bottom power bar.

that's it. the app keeps itself and the mods up to date in the background, and only touches the mods while the game is closed.

**steam workshop:** each mod can also come from the Workshop on its own (subscribe to NeoModLoader too). the app sees Workshop copies and leaves them to Steam. either way, your mod settings and chronicles live in WorldBox's data folder (`mods_config/<mod id>/`, next to `saves/`), not in the mod folders, so updates and reinstalls never touch them. publishing: [docs/WORKSHOP.md](docs/WORKSHOP.md).

<details>
<summary>already have the old powershell install?</summary>

it keeps working and keeps getting mod updates. when you install the app, the home page offers to import your old Studio profiles and clean up the old scheduled updater and shortcuts (only after you say yes). the old browser Studio shows a banner pointing here.

to force the old script install instead of the app: `$env:WORLDBOX_CLASSIC_INSTALL=1` before the one-liner. from a clone: `install.bat` on windows, `./scripts/install_mods.sh` (`--modern` for ModernAge) on mac/linux.
</details>

## worldbox studio (the app)

* **home:** is the game found, is NeoModLoader there and current, are the suite mods installed and current, is experimental mode on. one big play button.
* **mods:** every suite, third-party and workshop mod with on/off switches that use NeoModLoader's own toggle, dependency & conflict warnings, the opt-in **ModernAge** expansion, profiles (*Classic Medieval*, *Modern Warfare*, or your own), **difficulty & pace presets** (*Classic*, *Peaceful Sandbox*, *Endless Wars*, *Long Chronicle*, *Chaos*) with a preview and one-click undo, a one-switch **Performance mode** (CoreScale's Turbo Mode), and a settings editor for each mod, generated from the mod's own config.
* **save slots:** all 30 slots with previews, autosave restore, copy / move / import / export, and **share with a friend** (a `.wbshare` file with the world and its mod profile). every change takes a snapshot first, so anything can be rolled back.
* **history & legends:** replay a world's borders over the centuries, its population chart, and a **hall of legends** (longest reigns, heroes who fell, fallen kingdoms, deadliest wars, dragon bonds, climate eras) from EraChronicle's per-world chronicle.
* **world editor:** rename the world, kingdoms and cities, change kingdom colors and mottos, world age and laws, make peace or start wars, remove kingdoms, bind a mod profile to a world and hit *play this world*, read its EraChronicle history, and thin out runaway creatures before they eat your frame rate.
* **map editor:** paint terrain on worlds up to 24×24 chunks (brush, rectangle, fill, replace, eyedropper, undo, minimap, overlays), **paint with life** (place kingdoms, cities, creatures and lairs), make a world **from a picture** or a procedural earth-like planet, plus the **world stitcher** for merging worlds and procedural continent templates.
* **diagnostics:** per-mod health from `Player.log`, compile errors and stack traces, a live log, freeze detection, a copyable report with your name and paths scrubbed out, and **report a problem** (a prefilled GitHub issue).

## what's in the pack

each mod also works on its own. the full guide for every mod (features, windows, every setting, what it saves, which extras light up next to which other mods) is in [`docs/mods/`](docs/mods/README.md).

### classic core pack (`mods/` — no firearms)

* **SuiteHub** (`F2`–`F5`): three native bottom tabs (**Suite: Powers**, **Suite: Rules** and **Suite: Windows**, a button for every suite window, so no keys needed) with 32×32 worldbox-style icons and tooltips, a live **War Ticker** (`F3`), a **War & Diplomacy Monitor** (`F4`) with war causes, casualties, opinion breakdowns, camera jumps and force-peace, and the in-game **Multi-Continent World Builder** (`F2`).
* **CoreScale** (`F8`): giant map presets (`12×12` up to `24×24` chunks) in the native *Create New World* screen, **10×–60× hyper speed**, wider zoom, turbo mode, fps governor, particle/flora throttling, adaptive AI throttling, battalion compression, **carrying capacity** (wild species level off as they fill their habitat, so long worlds stay playable for centuries), **performance safety** (steps hyper speed down instead of freezing), a **fire budget** (past a ceiling of burning tiles, new flames sputter out and rain falls over the biggest blazes), and the **Population Guard**, the emergency backstop that thins a runaway species (demons, fire elementals, …) gradually.
* **VisualPolish** (`F9`, `F6` photo mode): **Extended HD Zoom**, auto-distinct kingdom colors, enhanced borders, client-side always day, lock age of hope, lighting presets, vignette, closer zoom-in, a hud toggle, and **WorldBox TV** (`Alt+T`, `Alt+N` next shot): a hands-off cinematic camera for a world left running on a second monitor. it glides to the biggest battles, sieges, new and falling kingdoms (creature kingdoms too), disasters and dragons, names them in a small caption, and drifts over the land in between. any click, scroll or key hands the camera back to you for a few seconds.
* **GrandWarfare** (`F10`): geopolitics (6 governments & trade specialties), real alliance trade, **divine interventions**, **2-click espionage with physical spies** (coups, infiltration, peaceful unions, optional AI spies), naval broadsides, coastal bombardment, blockades, supply-line attrition, defense pacts and **Flamewardens** (kingdoms that keep losing to fire train fire-proof warriors and take vengeance on fire creatures).
* **LinkedContinents** (`F11`): links separate `.wbox` continents across ocean edges so fleets and expeditions cross between worlds. automatic edge transfers are opt-in and need a target world (boats carrying kings, leaders or favorites never leave).
* **EraChronicle** (`F7`): 5-tier kingdom eras (*Dawn Age* → *High Hegemony*) with milestone buffs, the **Hall of Legends** (heroes who rise and fall, kingdoms founded and fallen, great wars), and one chronicle per world (branches when you play on from an older save) that the app charts.
* **ApexFactions** (`Alt+A`): the **Warden** sentinel species (34 animated sprites, 1v30 balance, sleeping-giant grudges, anti-alien coalitions & xeno reverse-engineering) and **living kingdoms**: almost anything alive can found a kingdom. animals, demons, ice spirits (cold ones), fire skulls, ghosts, skeletons, angels, fairies, bandits, aliens and more found one when enough of them gather; lone beings like evil & white mages, necromancers, druids and plague doctors found one once they're old or strong enough and gather followers; fire elementals serve demon kingdoms, and when they and demons threaten a city, the **Order of White Mages** sends a band to fight them. realms founded by a lone caster usually stay orders and covens (a soft cap of 600 of their own kind), but now and then one is a **Legendary Ascension** with no limit at all, and the whole world hears about it. 30 animal personalities live in the **Species Manager**, and every creature has its own toggle in the **Living Kingdoms** tab and the app. plus **dragon protectors**: a wild dragon that rests near a kingdom long enough bonds as its guardian, never burns it, hunts its enemies and is mourned when it falls (**Bless Dragon** on the Powers bar bonds one right away).
* **WorldRelics** (`Alt+R`): wide imperial highways & strait bridges, fortified citadels around capitals, city walls, dense cities, tectonic events (**Pangaea Drift**, **Empire-Safe Rift**) and centuries-long mossy ruins.
* **LivingWorld** (`Alt+L`): a world that changes over the centuries. **climate eras** (ice ages creeping down from the poles, great droughts, volcanic eras, verdant ages) spread as moving fronts, hold, then fade and give the land back, and habitats move with them. fire elementals suffer in the cold and the rain, and a big outbreak of them makes an ice age likelier. kingdoms with spare gold **reclaim ruined land** (ash wastes, corruption, infernal ground, creep, climate damage) a few tiles a year, crowded coastal cities **build out into the shallows**, and crowded maritime kingdoms **raise new islands**. deep ocean, straits and channels are never touched, and everything a city built stays put.
* **CoopHost** (`Alt+C`): **co-op from WorldBox Studio**. host on Studio's Co-op page and send friends an invite code; they get a live map of your world and every god power your game has (other mods' too), with Watch / Build / Everything permissions per guest, chat, their cursors in your game, and an encrypted connection over your home network, Tailscale or (one switch, via UPnP) the internet.

### opt-in expansion (`expansions/ModernAge/` — `Alt+M`)

kept separate so melee playthroughs stay pure. turn it on in the app's mods page. rock-paper-scissors balance across 3 tech tiers with custom 32×32 sprites:

* **tier 1 (blackpowder & counters):** flintlocks, rifled muskets, blunderbusses, hand culverins **vs.** bulletproof plate, ward amulets, shock halberds and composite warbows.
* **tier 2 (industrial):** light tanks, prop fighters, early gunships and paved highways **vs.** anti-tank rifles and flak autocannons.
* **tier 3 (modern):** main battle tanks, attack helicopters, jets and capital **radar & SAM domes** **vs.** guided anti-armor launchers and SAM infantry.
* **governments & trade:** *Monarchy, Republic, Collectivist, Merchant League, Military Junta, Technocracy* and trade specialties.

## performance

measured with the repo's Balance Lab (`tools/balancelab`): the same world, speed and camera with no suite mods (vanilla, just NeoModLoader) and with the full classic pack at its default settings, each run in a freshly started game, on one PC (Intel Core Ultra 7 265K).

* **a busy 9×9 archipelago** (a real long-played world: ~3,500 units, 53 kingdoms) at 40x, every setting at its default: **12.5 fps with the suite vs 10.3 in vanilla (+21%)**, and **17% more game time per real second** (10.2 vs 8.7 game seconds). slowest 1% of frames 113 ms vs 128 ms. wars, a fire storm, a horde and a meteor/atomic-bomb burst all run faster than in vanilla too, and none of them made a frame over half a second in either.
* most of that comes from CoreScale's failed path memory: units that can't reach their target ask for the same path again and again, and vanilla runs the whole search every time. the suite answers a repeat from memory (checked against the game's own search over a million times, no difference).
* **Turbo Mode** (one switch in the game or on Studio's Mods page, off by default) runs CoreScale's most-trimmed detail tier and one simulation tick fewer while frames are slow: the same world at **22.8 fps, more than twice vanilla**, with 8% more game time per second than vanilla (a little less than the suite's defaults).
* **zooming and panning on huge worlds**: CoreScale's **Smooth Camera** runs only the simulation ticks that fit in a frame while the camera moves, so zooming around the 18×18 map at 40x runs at **32 fps instead of 3** (the archipelago at 60x: 28 instead of 9). game time slows to about half while you move the camera and is back to full speed the moment you stop.
* **60x on a slow world**: CoreScale's **Auto Speed** skips the third simulation tick of a frame when it would add almost no game speed but cost a third of the frame rate: the archipelago at 60x **12.9 fps instead of 9.2 for 5% less game speed**, the 18×18 map 3.4 instead of 2.3 for 3% less.
* **an 18×18 map with ~14,000 units** at 40x: 3.3 fps vs 2.7 (+22%) and 24% more game time per real second; with Turbo Mode 6.4 fps. busy and huge is still slow, just less so.
* **runaway hordes** (24,700 wild ghosts, or 234,000 demons and fire elementals): vanilla crawls at 1 fps or less (one frame of the 234k world took 138 seconds), while the suite's Population Guard thins the wild monsters as the world loads (233,000 of them in half a second) and the world runs at 30–50 fps without the long freezes. that's the suite changing the world on purpose, not the same world running faster.
* fresh small worlds sit at the 60 fps cap either way.

every table and how it was measured: [docs/PERFORMANCE.md](docs/PERFORMANCE.md). your PC, world and speed will give different absolute numbers.

## from source

the app lives in `app/` (electron + react + typescript + vite + tailwind + zustand). see [`app/README.md`](app/README.md) for the layout and security model.

```bash
cd app
npm ci
npm run dev          # the app with live reload
npm test             # vitest
npm run typecheck
npm run build:win    # or build:mac / build:linux, into app/release/
```

the mods and the python tools:

```bash
python -m unittest discover -s tests -v
python scripts/validate_suite.py
./scripts/build_all.sh
```

the **balance lab** (`tools/balancelab`, see its README) runs worlds at speed with the suite in the real game, measures how they play and restores your game files exactly afterwards; it's how the presets and balance numbers are tuned.

to compile-check the C# mods locally, copy `worldbox_Data/Managed/*.dll`, `NeoModLoader.dll` and `0Harmony.dll` into `local/libs/` (gitignored).

what changed in each version: [CHANGELOG.md](CHANGELOG.md).

## license

[MIT](LICENSE)

---

worldbox-suite is an unofficial, fan-made mod pack and toolkit. not affiliated with or endorsed by Maxim Karpenko or WorldBox.
