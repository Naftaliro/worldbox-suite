# performance: vanilla vs the suite

measured with the Balance Lab (`tools/balancelab`, see its README) in December 2026, on one PC (Intel Core Ultra 7 265K, Windows 11), WorldBox 0.51 with NeoModLoader. the absolute numbers are this PC's; what matters is the comparison.

## how it was measured

* **the same worlds for everyone.** a real long-played 9×9 archipelago (~3,500 units, 53 kingdoms, year 2491), four copies of it stitched into an 18×18 map (~14,000 units, 212 kingdoms), a world overrun by 24,700 wild ghosts, one with 234,000 demons and fire elementals, and fresh 4×4 templates seeded with humans, elves, orcs, dwarves and wild animals. the suite worlds were made loadable without the suite with `vanilla-copy` (its one Warden kingdom becomes human).
* **three configurations:** *vanilla* (no suite mods, only NeoModLoader and the lab's harness), *1.2.0* (the released suite) and *1.2.1* (this version), classic preset. since 1.2.3 every mod starts from its default settings (before that the lab kept the PC's own settings, which had Turbo Mode on; see the correction below). Performance Safety off so nothing changes the speed mid-run.
* **every run in a freshly started game**, the launches interleaved (vanilla, 1.2.0, 1.2.1, next world...). vanilla plays a second world loaded in the same launch differently (its units start starving after the first load), so only first loads are compared.
* 40x speed, camera zoomed out over the whole map, 30 s warm-up, then 45 s of steady play and a 75 s scene: **war** (3 new wars between the biggest neighbouring kingdoms), **horde** (15,000 skeletons break out, then all die at once 45 s later), **fire** (400 tiles set alight every 5 s for a minute), **disaster** (10 meteorites, 2 atomic bombs, 2 earthquakes, 3 tornadoes around the biggest cities).

## results

> **a correction (1.2.3).** the lab used to leave each mod's settings as the player had them, and the PC's CoreScale settings had **Turbo Mode on**, so every suite number published with 1.2.1 and 1.2.2 was measured with Turbo. the lab now starts every mod from its defaults for each test (the player's own settings are restored afterwards, exactly). measured again with the defaults, the gain over vanilla came out the same (+21%, against the +20% published). the older tables below are kept and labelled; the path-memory on/off pairs compared runs with the same settings, so they stand.

**the archipelago, default settings** (1.2.3): vanilla, the suite at its defaults and the suite with Turbo Mode on (which now also runs Smooth Speed), in one session, launches interleaved, five runs each (steady windows of every run pooled; scenes one run each). another heavy program was running on the PC during this session, so every configuration's absolute fps is lower than in the older sessions; compare within the table.

| | vanilla | suite, defaults | suite, Turbo Mode |
|---|---|---|---|
| fps | 10.3 ±0.5 | **12.5 ±0.7** (+21%) | **22.8 ±1.0** (+121%) |
| game seconds per real second (mean of the 5 runs) | 8.7 | **10.2** (+17%) | 9.5 (+8%) |
| slowest 1% of frames | 128 ms | 113 ms | **63 ms** |
| frames over 100 ms per minute | 176 ±94 | 28 ±32 | **2.7** |
| war scene fps | 10.6 | 12.9 | **22.5** |
| fire scene fps / frames over 100 ms | 10.6 / 146 | 11.5 / 66 | **20.5 / 6** |
| disaster scene fps | 12.2 | 12.6 | **24.0** |
| horde scene fps / worst frame | 18.6 / 319 ms | 21.8 / 221 ms | **26.8 / 189 ms** |

Turbo Mode gives up a little game speed against the defaults (Smooth Speed runs one simulation tick instead of two while frames are slow) for almost twice the frame rate, and still runs ahead of vanilla.

**the archipelago, 1.2.1 against vanilla** (measured with Turbo Mode on, before Turbo included Smooth Speed), one session, launches interleaved, five runs each:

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

earlier sessions (suite runs with Turbo Mode on), steady windows pooled, for 1.2.0 too: vanilla 11.2 ±0.5 fps (11 runs), 1.2.0 12.1 ±0.5 (12 runs), 1.2.1 before a last correctness fix to the path memory 14.4 ±0.6 (5 runs). that fix (it now also watches the neighbouring map chunk at every chunk edge) cost the memory about two points of its gain.

no frame in any archipelago scene took half a second, in any configuration.

**the 18×18 map, default settings** (1.2.3; ~14,000 units, one run each, same conditions as the default-settings archipelago table):

| | vanilla | suite, defaults | suite, Turbo Mode |
|---|---|---|---|
| steady fps | 2.7 | **3.3** (+22%) | **6.4** (+137%) |
| game seconds per real second (steady) | 2.14 | **2.66** (+24%) | 2.57 (+20%) |
| war scene fps / game s per s | 2.7 / 2.21 | 3.4 / **2.74** | **6.1** / 2.47 |
| horde scene fps | 3.0 | 3.8 | **7.1** |
| seconds lost to frames over 100 ms in the horde scene | 48.6 | 40.7 | **19.4** |

the older measurement, with Turbo Mode on (before Turbo included Smooth Speed) and before the path memory fix above:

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

**60x on a slow world: Auto Speed** (1.2.3, on by default). at 60x the game runs three simulation ticks per frame. every tick moves the world on by the same game time, so when one tick costs far more than drawing the frame, the third tick adds only a few percent of game speed but a third of the frame time. Auto Speed measures both and runs the fewest ticks that keep the game speed within `AutoSpeedMaxLoss` (5%) of running them all. default settings, camera zoomed out, 40 s warm-up, 110 s measured, one run each:

| 60x | Auto Speed off | Auto Speed on | game speed |
|---|---|---|---|
| archipelago | 9.2 fps | **12.9 fps** (+40%) | 11.0 → 10.4 game s/s (−5%) |
| 18×18 map | 2.3 fps | **3.4 fps** (+48%) | 2.77 → 2.68 game s/s (−3%) |

at 40x on these worlds Auto Speed keeps both ticks (one fewer would cost a quarter of the game speed), and on a fast world it never steps in.

**zooming in and out** (1.2.2): the camera's target zoom swings smoothly between close in on the biggest city and the whole map, 10 s per in-and-out, for a minute, after 30 s of steady play zoomed out. vanilla's frames cost the same at every zoom level (it's the simulation), so on a big world zooming moves at a few frames a second. with the suite's Smooth Camera (on by default) a frame only runs the simulation ticks that fit in 40 ms while the camera moves:

| fps while zooming, default settings (1.2.3) | vanilla | Smooth Camera off | Smooth Camera on | game time while zooming |
|---|---|---|---|---|
| 18×18 map, ~14,000 units, 40x | 2.8 | 3.2 | **32.0** | 43% |
| 18×18 map, 60x | (no 60x) | - | **31.2** | 43% |
| archipelago, 40x | 9.8 | - | **33.1** | 48% |
| archipelago, 60x | (no 60x) | 9.4 | **27.8** | 63% |

game time is back to full speed the moment the camera is still. one run each, Smooth Camera off and on in one session; at 60x "off" still has Auto Speed on (its default). vanilla from an earlier session. the 1.2.2 measurement (with Turbo Mode on) gave 32.5, 32.2, 22.6 and 33.1 fps.

## where the difference comes from

* **failed path memory** (CoreScale, new in 1.2.1): on the archipelago vanilla runs ~150 path searches per simulation tick that find nothing, most of them the same units asking for the same impossible path again; that's about a third of the frame. the suite answers repeats from memory until something they looked at changes. a check mode that still ran the real search behind every remembered answer compared 1.43 million of them with no difference (1.09 million before the last fix, 338,000 after it, with wars, meteorites, earthquakes and a fire storm going on). alone it's worth about +20% fps on the archipelago (12.25 vs 10.03 fps over four 10-minute pairs before the fix, 11.55 vs 9.6 in two runs and one control after it) and +14% on the 18×18 map.
* **1.2.0's work:** the fire budget, picture-only work once per drawn frame at 40x/60x, detail tiers.
* **Smooth Speed** (opt-in, and part of Turbo Mode since 1.2.3) on top: one simulation tick per frame instead of two while frames are slow; with Turbo Mode 22.8 fps instead of 12.5 on the archipelago for 7% less game speed than the defaults.

## behaviour

the failed path memory gives the game's own answers (verified above). on the archipelago (with the build before the last fix, which only makes the memory more careful) over exactly 70 game years, three runs with it on and three with it off: 4,449 ±277 vs 4,501 ±204 units at the end, 47.7 vs 48.3 kingdoms alive, 0.19 vs 0.19 kingdoms founded and 0.08 vs 0.07 wars started per year, 20.2 vs 20.1 deaths of old age per year, 19.3 vs 18.4 births per year; deaths in battle (34.8 ±10.4 vs 26.3 ±2.9) and by fire (14.1 ±2.7 vs 11.2 ±0.5) per year sit within the run-to-run spread (one of the memory-on runs had a long war). the world plays the same; it just gets there sooner (13.1 vs 11.0 fps in those runs).

the other numbers above compare the suite as a whole to vanilla: the suite plays differently on purpose (wild species level off, runaway hordes are thinned, fire burns out sooner), so unit counts differ between vanilla and the suite.
