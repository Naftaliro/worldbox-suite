# balance lab

runs WorldBox worlds with the suite at speed and measures how they play: how many kingdoms rise and fall (and of what species), how long wars last and who wins, how often spies merge realms, how fast ModernAge tiers climb, whether creature kingdoms take over, and what it all costs in frame time. it's how the suite's defaults and the app's difficulty & pace presets get tuned with numbers instead of vibes.

pure python (no pip installs) plus a small temporary harness mod, `BalanceLabQA`, that the lab drops into the game's `Mods/` for one session and removes again.

## what a session does

1. takes the **game lock** (a folder; only one session at a time on a PC), waiting if someone else has it. with the lock free, a running WorldBox means you're playing, so the session refuses to start.
2. **backs up** everything a session can touch, with a sha256 manifest: `saves/`, `autosaves/`, `Player.log`, `Player-prev.log`, `mods_config/` (where the suite mods keep their settings and chronicles since 1.2, one folder per mod UID), the game's `Mods/`, NeoModLoader's `mod_compile_records.json` and its `CompiledMods/` cache.
3. pauses the old PowerShell install's scheduled updater, if there is one.
4. copies each run's world into the lab's own folder (or generates a fresh one from a template and seeds it with life). **save slots are never written.**
5. deploys the repo's suite mods, switches ModernAge on or off with NeoModLoader's own flag (the profile), writes the preset's settings (into each mod's `mods_config/<UID>/` folder), and drops in the harness with its request.
6. starts WorldBox through Steam. the harness blocks autosaves, loads each world copy by path, runs it at the requested speed for N minutes (or N game years), samples it every few seconds, writes `lab_result.json` + one `lab_<run>.csv` per world, and quits the game.
7. collects the results, **restores everything exactly** and verifies it against the manifest. if anything still differs, the lab keeps the lock and says where the backup is, so nobody starts the game on top of a mess. a clean restore deletes the backup (autosaves are big).

## running it

```bash
python -m tools.balancelab presets                 # list the presets
python -m tools.balancelab --lock-dir <dir> run tools/balancelab/sessions/example.json --out local/balancelab --wait-lock 60
python -m tools.balancelab report local/balancelab/2026*-* --html report.html --md report.md
```

`--game-dir` and `--user-dir` override where WorldBox and its data folder are (found through Steam by default). the lock folder defaults to `$WB_GAME_LOCK` or `local/GAME_LOCK`. `--no-deploy` tests the mods that are installed instead of the repo's.

emergency only: `python -m tools.balancelab restore <backup-folder>` puts the game files back from a backup, `verify <backup-folder>` just compares.

## session files

```json
{
  "label": "classic-baseline",
  "profile": "classic",            // "classic" = ModernAge off, "modern" = on
  "preset": "classic",             // any id from app/shared/mods/presets.json
  "overrides": {},                 // extra settings on top: { "GrandWarfare": { "grandwarfare_config.json": { ... } } }
  "sampleSeconds": 20,
  "runs": [
    { "name": "old-world", "world": "C:/copies/save3", "minutes": 8, "speed": "x60" },
    { "name": "fresh", "template": "template:continents", "minutes": 6, "speed": "x40", "seed": "default" }
  ]
}
```

a run can also carry `"settings": { "CoreScale": { "TurboMode": true } }` (set on that mod's live settings for this run only and put back afterwards, so one session can compare Turbo off / on / adaptive on the same world), `"zoom": "far"` (whole map), `"near"` (close on the biggest city) or a number (the camera size over the biggest city), and `"warmup": 30` (seconds after loading left out of the frame-time summary). `"profile_timing": true` at the top level times the game's own Bench sections, every actor/building batch job and every suite patch and Update method; it costs a little fps, so compare fps from runs without it. `"profile_methods": ["ActorMove.goTo"]` times extra game methods (every overload).

### one mod at a time

`modSets` runs several game launches under one lock and one backup, each with only the listed suite mods on (they're deployed from the repo; every other installed suite mod is switched off with NeoModLoader's flag). `probePanels` makes the harness open each running mod's panels (every `_show*` switch its hotkey flips) for 6 seconds, 10 seconds into each run, and count the log errors meanwhile. `lab_result.json` then has `suite_mods_loaded` / `suite_mods_missing`, and each run `panels_opened` and `panel_errors`. Results land in one folder per launch.

```json
{
  "label": "standalone",
  "probePanels": true,
  "modSets": ["CoreScale", "EraChronicle", { "name": "hub+warfare", "mods": ["SuiteHub", "GrandWarfare"] }],
  "runs": [{ "name": "tick", "template": "template:continents", "minutes": 1.5, "speed": "x20", "seed": "default" }]
}
```

### checks: actions, probes, save and reload

a run can also check what the mods do:

```json
{
  "name": "w", "template": "template:continents", "seed": "default", "minutes": 1.5,
  "actions": [
    { "at": 15, "call": "GrandWarfare.Main.ForgeDefensePactAtTile", "arg": "city" },
    { "at": 20, "call": "lab.giveTrait:suite_spy:5", "with": ["GrandWarfare"] },
    { "at": 50, "call": "lab.worldBuilder:6", "with": ["SuiteHub"], "without": ["CoreScale"] }
  ],
  "probes": ["GrandWarfare.Main.DefensePacts.Count", "WorldRelics.RuinsDecaySystem.RuinSites.Count", "lab:modernTiers"],
  "traits": ["suite_spy"],
  "saveReload": true
}
```

* `actions` call a method by `Namespace.Type.Member` at `at` real seconds (on the type's `Instance`, or a static one); `arg` is empty, `"city"` (the biggest city's tile) or `"center"`. `with` / `without` list suite mods that must or must not be loaded, so one session can run different actions per `modSets` launch. built-ins: `lab.addRuinSite`, `lab.giveTrait:<id>:<n>`, `lab.zoomIn` (reports how close the camera got), `lab.worldBuilder:<size index>` (SuiteHub's builder, generates right away). each call and its answer goes into the run's `actions`. `lab.zoomSweep:<seconds>:<count>` swings the camera between close in and the whole map like a mouse wheel (every frame's zoom goes into `zoom_frames`), `lab.zoomFar` / `lab.zoomNear` jump there.

every session starts each suite mod from its default settings (its settings files are set aside like the rest of the player's files and restored afterwards); `"defaultSettings": false` at the top level keeps the player's own settings instead. a mod set's `overrides` and a run's `settings` apply on top of the defaults.
* `probes` read values by path at the end (a trailing `.Count` works on collections; `lab:modernTiers` sums ModernAge's tech tiers), `traits` counts living units with each trait id, and the world's custom-data keys are listed too: `checks_end`.
* `saveReload` saves the run's own world copy (the lab's folder, never a slot; the harness refuses any other path), loads it back and reads everything again: `checks_after_reload`. the copy is shared by every launch of a `modSets` session, so a later launch loads what an earlier one saved (that's how a save made with a mod is checked without it).

`world` is a folder holding `map.wbox` (a slot) or `map.wbax` (an autosave); the lab copies it first. `template` makes a fresh world with `tools.wbox`, and `"seed": "default"` drops in humans, elves, orcs, dwarves, demon/ice-spirit/skeleton/bandit packs, lone mages, animals, fire elementals and a Warden colony so every system has something to do. `years` stops a run early once that many game years have passed. `"ignite": 150` (with `"igniteSeconds": 10`) is a fire stress test: that many random burnable tiles are set alight every few seconds, the same load in every run, so the fire budget can be measured on and off.

### vanilla vs suite benchmarks

a `modSets` entry with no mods (`{ "name": "vanilla", "mods": [] }`) is the game with only NeoModLoader and the harness, so one session can measure vanilla and the full suite on the same worlds, speeds and camera. add `"launchPerRun": true` to give every run its own freshly started game: vanilla plays a second world loaded in one launch differently (its units start starving after the first load), so a benchmark should only ever measure the first world of a launch. the launches go run by run, each set in turn, so whatever drifts over a long session hits every set alike. the player's worlds usually don't load without the suite (a Warden kingdom is enough), so `python -m tools.balancelab vanilla-copy <world folder> <new folder>` makes a copy both can load: Wardens become humans, the suite's own traits are dropped, everything else stays. `python -m tools.wbox stitch --layout grid --mode full ...` puts copies side by side for a bigger map.

a `modSets` entry can also say `"root": "<folder>"` to deploy its mods from another checkout (a folder with `mods/`, e.g. an older release from `git archive`) and `"overrides": { ... }` for settings on top of the preset in that launch only, so one session can line up vanilla, the last release and the new code, and the new code with a switch off.

intensity scenes are actions too, all plain game calls so vanilla and the suite get the same load:

* `lab.war:<n>` starts n wars between the biggest kingdoms not fighting yet,
* `lab.spawn:<asset>:<n>` drops n wild units in packs of 50 on random land; `lab.kill:<asset>` kills every one of them at once through the game's own damage (a full-health divine hit), `lab.remove:<asset>` removes them outright,
* `lab.power:<id>:<n>` uses a god power n times around the biggest cities (`meteorite`, `earthquake`, `tornado`; bombs like `atomic_bomb` drop where they're used),
* `lab.ignite:<n>` sets n random burnable tiles alight once,
* `lab.mark` does nothing but mark where a scene starts.

`"frame_log": true` keeps every frame's time per run (`frames_ms`; the frame after a sample is negative, it carries the harness's own counting) and the world's statistics at the start and end (`stats_start` / `stats_end`: births, deaths by cause, wars, kingdoms, ...). name runs `<world>.<scene>.<variant>.<repeat>` and:

* `python -m tools.balancelab bench <result folders>` splits each run into its steady part (after the warm-up, before the first action) and its scene (from `lab.mark`, else the first action): fps, p50/p95/p99, the worst frame, frames over 100 and 500 ms and the seconds lost in them, years per minute, garbage collections; mean ± spread over the repeats, one row per world, scene and launch (+ variant),
* `python -m tools.balancelab equiv <result folders>` lists what happened in the worlds per variant (per game year), with the run-to-run spread, to check that an optimization doesn't change how worlds play.

two more breakdowns (measurement only; they cost time, so take fps from runs without them): `"path_stats": true` puts every unit pathfinding request in a bucket by unit kind, same or other island and outcome, with the time in it and in the A* search, the A* nodes, and how often a unit asks for the same target again (after a failure, too); `"dirty_stats": true` counts which game methods mark units' stats for recalculation and how many recalculate per tick.

the presets come from `app/shared/mods/presets.json`, the same file the app's Mods page uses, so every preset the app offers can be measured here.

## what gets measured

per sample (`lab_<run>.csv`): year, units (in kingdoms / wild), fps and worst frame, kingdoms (classic / creature / Warden), creature share of all people, the largest kingdom's share, active wars, wars started/ended, alliances, spy missions, coups and peaceful takeovers, living kingdoms founded, ModernAge tiers and vehicles, EraChronicle eras, governments, and the CoreScale guard's counters.

per run (`lab_result.json`): a steady-state `perf` summary after the warm-up (fps, mean/p50/p95/p99/worst frame, frames over 100, 250, 500 and 1000 ms, game years per real minute, units, GC collections and managed memory, CoreScale's LOD tier share), the `profile` table when timing is on, every war (start, end, attacker/defender and their species, winner, deaths, Warden or creature involvement), every kingdom (species, birth, fall, peak size), and the mods' own counters.

`report` turns result folders into one table and a card per run with small charts, plus flags for things worth a look: one kingdom holding most people (**dominance**), **creature takeover**, **collapse**, long stretches with **no war at all**, **war spam**, espionage merging too many realms, a **tier 3 sweep**, Wardens losing most of their wars, low fps and logged errors.
