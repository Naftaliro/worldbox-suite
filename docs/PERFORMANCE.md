# performance: vanilla vs the suite

measured with the Balance Lab (`tools/balancelab`, see its README) in December 2026, on one PC (Intel Core Ultra 7 265K, Windows 11), WorldBox 0.51 with NeoModLoader. the absolute numbers are this PC's; what matters is the comparison.

## how it was measured

* **the same worlds for everyone.** the player's own long-played 9×9 archipelago (~3,500 units, 53 kingdoms, year 2491), four copies of it stitched into an 18×18 map (~14,000 units, 212 kingdoms), a world overrun by 24,700 wild ghosts, one with 234,000 demons and fire elementals, and fresh 4×4 templates seeded with humans, elves, orcs, dwarves and wild animals. the suite worlds were made loadable without the suite with `vanilla-copy` (its one Warden kingdom becomes human).
* **three configurations:** *vanilla* (no suite mods, only NeoModLoader and the lab's harness), *1.2.0* (the released suite) and *1.2.1* (this version), classic preset. Performance Safety off so nothing changes the speed mid-run.
* **every run in a freshly started game**, the launches interleaved (vanilla, 1.2.0, 1.2.1, next world...). vanilla plays a second world loaded in the same launch differently (its units start starving after the first load), so only first loads are compared.
* 40x speed, camera zoomed out over the whole map, 30 s warm-up, then 45 s of steady play and a 75 s scene: **war** (3 new wars between the biggest neighbouring kingdoms), **horde** (15,000 skeletons break out, then all die at once 45 s later), **fire** (400 tiles set alight every 5 s for a minute), **disaster** (10 meteorites, 2 atomic bombs, 2 earthquakes, 3 tornadoes around the biggest cities).

## results

**the archipelago** (steady windows of every run pooled; scene numbers are per scene, 1–3 runs each):

| | vanilla (11 runs) | 1.2.0 (12 runs) | 1.2.1 (5 runs) |
|---|---|---|---|
| fps | 11.2 ±0.5 | 12.1 ±0.5 | **14.4 ±0.6** (+29%) |
| slowest 1% of frames | 116 ms | 106 ms | **92 ms** |
| frames over 100 ms per minute | 54 | 18 | **5** (−91%) |
| game years per real minute (steady scene) | 8.8 | 9.3 | **11.0** |
| war scene fps | 12.2 | 11.2 | **14.1** |
| fire scene fps / frames over 100 ms | 10.7 / 156 | 11.0 / 77 | **13.9 / 8** |
| disaster scene fps | 12.3 | 12.7 | **16.2** |
| horde dies at once: worst frame | 269 ms | 246 ms | **239 ms** |

no frame in any archipelago scene took half a second, in any configuration.

**the 18×18 map** (~14,000 units, one run each):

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
| 234,000 demons and fire elementals: fps | 0.3, one frame of 138 s, 20 frames in 3 minutes | **52** (after three 10–15 s frames while it thins, in the first half minute) |

**fresh 4×4 worlds:** 60 fps (the frame cap) in every configuration.

## where the difference comes from

* **failed path memory** (CoreScale, new in 1.2.1): on the archipelago vanilla runs ~150 path searches per simulation tick that find nothing, most of them the same units asking for the same impossible path again; that's about a third of the frame. the suite answers repeats from memory until something they looked at changes. a check mode that still ran the real search behind every remembered answer compared 1.09 million of them with no difference. alone it's worth +22% fps on the archipelago (12.25 vs 10.03 fps over four 10-minute pairs) and +14% on the 18×18 map.
* **1.2.0's work:** the fire budget, picture-only work once per drawn frame at 40x/60x, detail tiers.
* **Smooth Speed** (opt-in) on top: one simulation tick per frame instead of two while frames are slow, ~25 fps instead of ~13 on the archipelago for about 5% less game speed.

## behaviour

the failed path memory gives the game's own answers (verified above). on the archipelago over exactly 70 game years, three runs with it on and three with it off: 4,449 ±277 vs 4,501 ±204 units at the end, 47.7 vs 48.3 kingdoms alive, 0.19 vs 0.19 kingdoms founded and 0.08 vs 0.07 wars started per year, 20.2 vs 20.1 deaths of old age per year, 19.3 vs 18.4 births per year; deaths in battle (34.8 ±10.4 vs 26.3 ±2.9) and by fire (14.1 ±2.7 vs 11.2 ±0.5) per year sit within the run-to-run spread (one of the memory-on runs had a long war). the world plays the same; it just gets there sooner (13.1 vs 11.0 fps in those runs).

the other numbers above compare the suite as a whole to vanilla: the suite plays differently on purpose (wild species level off, runaway hordes are thinned, fire burns out sooner), so unit counts differ between vanilla and the suite.
