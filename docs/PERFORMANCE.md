# performance: vanilla vs the suite

measured with the Balance Lab (`tools/balancelab`, see its README) in December 2026, on one PC (Intel Core Ultra 7 265K, Windows 11), WorldBox 0.51 with NeoModLoader. the absolute numbers are this PC's; what matters is the comparison.

## how it was measured

* **the same worlds for everyone.** a real long-played 9×9 archipelago (~3,500 units, 53 kingdoms, year 2491), four copies of it stitched into an 18×18 map (~14,000 units, 212 kingdoms), a world overrun by 24,700 wild ghosts, one with 234,000 demons and fire elementals, and fresh 4×4 templates seeded with humans, elves, orcs, dwarves and wild animals. the suite worlds were made loadable without the suite with `vanilla-copy` (its one Warden kingdom becomes human).
* **three configurations:** *vanilla* (no suite mods, only NeoModLoader and the lab's harness), *1.2.0* (the released suite) and *1.2.1* (this version), classic preset. Performance Safety off so nothing changes the speed mid-run.
* **every run in a freshly started game**, the launches interleaved (vanilla, 1.2.0, 1.2.1, next world...). vanilla plays a second world loaded in the same launch differently (its units start starving after the first load), so only first loads are compared.
* 40x speed, camera zoomed out over the whole map, 30 s warm-up, then 45 s of steady play and a 75 s scene: **war** (3 new wars between the biggest neighbouring kingdoms), **horde** (15,000 skeletons break out, then all die at once 45 s later), **fire** (400 tiles set alight every 5 s for a minute), **disaster** (10 meteorites, 2 atomic bombs, 2 earthquakes, 3 tornadoes around the biggest cities).

## results

**the archipelago**, final head-to-head: 1.2.1 against vanilla in one session, launches interleaved, five runs each (steady windows of every run pooled; scenes one run each):

| | vanilla | 1.2.1 |
|---|---|---|
| fps | 11.7 ±0.4 | **14.0 ±0.2** (+20%) |
| slowest 1% of frames | 109 ms | **93 ms** |
| frames over 100 ms per minute | 23.5 | **5.6** (−76%) |
| game years per real minute (steady scene) | 9.5 | **11.0** |
| war scene fps | 12.0 | **13.4** |
| fire scene fps / frames over 100 ms | 10.1 / 258 | **14.1 / 7** |
| disaster scene fps | 13.3 | **14.4** |
| horde scene fps / worst frame when it dies at once | 22.9 / 241 ms | 23.3 / 251 ms |

earlier sessions, steady windows pooled, for 1.2.0 too: vanilla 11.2 ±0.5 fps (11 runs), 1.2.0 12.1 ±0.5 (12 runs), 1.2.1 before a last correctness fix to the path memory 14.4 ±0.6 (5 runs). that fix (it now also watches the neighbouring map chunk at every chunk edge) cost the memory about two points of its gain.

no frame in any archipelago scene took half a second, in any configuration.

**the 18×18 map** (~14,000 units, one run each, measured before the path memory fix above):

| | vanilla | 1.2.0 | 1.2.1 |
|---|---|---|---|
| steady fps | 2.9 | 3.4 | **3.7** (+28%) |
| war / horde scene fps | 2.9 / 3.3 | 3.3 / 3.8 | **3.6 / 4.1** |
| game years per real minute | 2.5 | 2.5 | **3.0** |
| seconds lost to frames over 100 ms in the horde scene | 49 | 46 | **44** |

**runaway hordes** (these are the suite *changing* the world on purpose: the Population Guard thins wild monsters that grow far past the world's budget; kingdoms are never touched):

| | vanilla | 1.2.1 |
|---|---|---|
| 24,700 wild ghosts: fps | 1.1 (every frame over half a second) | **30** (after thinning to ~2,000 units; 4 frames over 1 s while it thins) |
| 234,000 demons and fire elementals: fps | 0.3, one frame of 138 s, 20 frames in 3 minutes | **52** (1.2.2 thins it while the world loads: 0.5 s of extra loading, then no frame over 0.7 s; 1.2.1 had three 10–15 s frames while it thinned in the first half minute) |

**fresh 4×4 worlds:** 60 fps (the frame cap) in every configuration.

**zooming in and out** (1.2.2): the camera's target zoom swings smoothly between close in on the biggest city and the whole map, 10 s per in-and-out, for a minute, after 30 s of steady play zoomed out. vanilla's frames cost the same at every zoom level (it's the simulation), so on a big world zooming moves at a few frames a second. with the suite's Smooth Camera (on by default) a frame only runs the simulation ticks that fit in 40 ms while the camera moves:

| fps while zooming | vanilla | 1.2.2, Smooth Camera off | 1.2.2, Smooth Camera on | game time while zooming |
|---|---|---|---|---|
| 18×18 map, ~14,000 units, 40x | 2.8 | 3.3 | **32.5** | - |
| 18×18 map, 60x | (no 60x) | 2.4 | **32.2** | 29% |
| archipelago, 40x | 9.8 | 11.4 | **22.6** | 69% |
| archipelago, 60x | (no 60x) | 7.9 | **33.1** | 36% |

game time is back to full speed the moment the camera is still. one run each; Smooth Camera off and on in one session (the first run of that session has no game-time samples). vanilla from an earlier session.

## where the difference comes from

* **failed path memory** (CoreScale, new in 1.2.1): on the archipelago vanilla runs ~150 path searches per simulation tick that find nothing, most of them the same units asking for the same impossible path again; that's about a third of the frame. the suite answers repeats from memory until something they looked at changes. a check mode that still ran the real search behind every remembered answer compared 1.43 million of them with no difference (1.09 million before the last fix, 338,000 after it, with wars, meteorites, earthquakes and a fire storm going on). alone it's worth about +20% fps on the archipelago (12.25 vs 10.03 fps over four 10-minute pairs before the fix, 11.55 vs 9.6 in two runs and one control after it) and +14% on the 18×18 map.
* **1.2.0's work:** the fire budget, picture-only work once per drawn frame at 40x/60x, detail tiers.
* **Smooth Speed** (opt-in) on top: one simulation tick per frame instead of two while frames are slow, ~25 fps instead of ~13 on the archipelago for about 5% less game speed.

## behaviour

the failed path memory gives the game's own answers (verified above). on the archipelago (with the build before the last fix, which only makes the memory more careful) over exactly 70 game years, three runs with it on and three with it off: 4,449 ±277 vs 4,501 ±204 units at the end, 47.7 vs 48.3 kingdoms alive, 0.19 vs 0.19 kingdoms founded and 0.08 vs 0.07 wars started per year, 20.2 vs 20.1 deaths of old age per year, 19.3 vs 18.4 births per year; deaths in battle (34.8 ±10.4 vs 26.3 ±2.9) and by fire (14.1 ±2.7 vs 11.2 ±0.5) per year sit within the run-to-run spread (one of the memory-on runs had a long war). the world plays the same; it just gets there sooner (13.1 vs 11.0 fps in those runs).

the other numbers above compare the suite as a whole to vanilla: the suite plays differently on purpose (wild species level off, runaway hordes are thinned, fire burns out sooner), so unit counts differ between vanilla and the suite.
