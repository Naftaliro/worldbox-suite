# VisualPolish

**core pack · works on its own · window: Suite: Windows tab or `F9` · keys `F6`, `Alt+T`, `Alt+N`**

VisualPolish makes the map easier and nicer to look at: buildings and units stay sharp much further out before the game flips to its pixel map, neighbouring kingdoms get colors you can tell apart, borders read clearly, and there are a few lighting moods, a vignette, a photo mode and an always-day switch. it also has **WorldBox TV**, a hands-off camera that goes looking for the most interesting thing happening and follows it, for a world left running on a second monitor.

## what it does

### extended HD zoom
* the game switches from sprites to its blocky pixel map when you zoom out. VisualPolish pushes that switch out by `HdZoomMultiplier` (2.5x by default, slider 1x–6x), so cities, walls, highways and units stay detailed further out.
* **Always HD** never switches to the pixel map at all (heavier on the GPU on huge maps).

### kingdom colors & borders
* **Distinct Kingdom Colors:** every 6 seconds, the 64 biggest kingdoms (by cities, then population) are checked; when a smaller or newer kingdom's color is too close to a bigger or older one's, it's given the game palette color that stands out most. colors that are already distinct are left alone.
* **Enhanced Borders:** brighter territory borders and a slightly more opaque minimap layer, so borders read at any zoom.

### lighting & atmosphere
* **lighting presets:** Vanilla, Crisp Vibrant, Golden Hour, Moonlit Night, Parchment Atlas and Mocha Twilight, a color wash over the screen. `TintStrength` sets how strong it is.
* **Dynamic Day/Night:** a cycle from golden dawn through noon and dusk to a blue night, `CycleDurationSeconds` long. picking a preset turns it off.
* **Vignette:** soft darkened screen edges (0 = off).
* **Always Day (visual):** hides the night, moon, ash and storm-darkness overlays and city lights on your screen. world ages and their effects keep running; only the look changes.
* **Lock Age of Hope** moved to [LivingWorld](LivingWorld.md) in 1.2: it changes the world, not the picture. LivingWorld carries your setting over once; the VisualPolish window says where it went.
* **closer zoom-in:** lets the camera zoom in further than vanilla (`CloseZoomMin`, 2.5; the game stops at 10). the game's limit is a constant copied into its zoom code, so up to 1.1 this setting quietly did nothing; since 1.2 VisualPolish rewrites the camera's zoom clamps (`MoveCamera.zoomToBounds`, `resetZoom`) to use it. zooming out is CoreScale's.

### photo mode
`F6` hides the game's interface for clean screenshots (SuiteHub's War Ticker hides with it). press it again to bring it back.

### WorldBox TV
a cinematic auto-director:

* it scores what's going on every second and glides the camera to the best story: **battles** (from the game's own battle tracker, bigger ones score higher), **sieges** (cities being taken), **new kingdoms** (creature kingdoms named as such), **fallen kingdoms and cities**, **new wars**, **murdered kings**, **revolts**, **shattered and fractured kingdoms**, **disasters**, and **dragons** (and zombie dragons) in the sky.
* a small lower-third caption names what you're watching.
* when nothing is happening, it drifts slowly over the land.
* each shot lasts `WorldTvShotSeconds` (16 s), but something bigger can cut in after `WorldTvMinShotSeconds`. it won't return to the same story within `WorldTvRevisitCooldownSeconds`.
* **any click, scroll, key press, followed unit or open game window hands the camera back to you** for `WorldTvInputPauseSeconds` (6 s). plain mouse movement doesn't, so you can watch on a second screen. `Alt` combinations don't pause it either.
* `Alt+T` turns it on and off, `Alt+N` skips to the next shot.
* **Hide HUD** hides the game's interface while TV runs (like `F6`), and gives it back when TV stops.
* other mods can hand it their own events (see *pairs well with*).

## windows & keys

* **VisualPolish window** (**Suite: Windows → VisualPolish** with SuiteHub, or `F9`) with every switch above, the HD range slider (2.5x default / Always HD buttons), vignette and atmosphere sliders, and a WorldBox TV section (on/off, next shot, captions, hide HUD, shot length). changes save on their own; sliders save a moment after you let go.
* `F6`: photo mode.
* `Alt+T`: WorldBox TV on/off. `Alt+N`: next shot.
* all four keys can be changed in the settings (`PanelToggleKey`, `PhotoModeKey`, `WorldTvKey`, `WorldTvSkipKey`; the TV keys are always pressed with `Alt`, and `None` turns one off).

## suite bar buttons (with SuiteHub)

all on **Suite: Rules**:
* **Always Day (Visual)**
* **Distinct Kingdom Colors & Sharp Borders** (both at once)
* **Extended HD Zoom Detail**
* **WorldBox TV**

SuiteHub's `F5` hub also has a button that opens the `F9` panel.

## settings

in `visualpolish_config.json` and WorldBox Studio's settings editor. ranges are the panel sliders or the code comments.

| setting | default | range | what it does |
|---|---|---|---|
| `Preset` | Vanilla | Vanilla, CrispVibrant, GoldenHour, MoonlitNight, ParchmentAtlas, MochaTwilight | lighting preset |
| `DynamicDayNightCycle` | off | | the day/night color cycle |
| `CycleDurationSeconds` | 180 | more than 5 | length of one day/night cycle, real seconds |
| `VignetteStrength` | 0 | 0–0.65 | screen-edge darkening, 0 = off |
| `TintStrength` | 0.14 | 0–0.35 | strength of the preset or day/night tint |
| `UnlockCloseZoom` | on | | allow a closer zoom-in |
| `CloseZoomMin` | 2.5 | 1–10 | closest camera zoom (the game's own limit is 10; lower is closer) |
| `AutoDistinctKingdomColors` | on | | recolor kingdoms whose colors collide |
| `EnhancedBorders` | on | | brighter borders, more opaque minimap |
| `ExtendedHdZoom` | on | | keep sprites further out |
| `HdZoomMultiplier` | 2.5 | 1–6 on the slider; 25+ means Always HD | how much further out |
| `AlwaysDayClientSide` | off | | hide darkness overlays (visual only) |
| `PanelToggleKey` | `F9` | | opens the panel |
| `PhotoModeKey` | `F6` | | photo mode |
| `WorldTvKey` | `T` | | with Alt: TV on/off |
| `WorldTvSkipKey` | `N` | | with Alt: next shot |
| `WorldTvStartOnWorldLoad` | off | | turn TV on whenever a world loads |
| `WorldTvCaptions` | on | | show the caption |
| `WorldTvHideHud` | off | | hide the interface while TV runs |
| `WorldTvShotSeconds` | 16 | 5–90 | how long one story is shown |
| `WorldTvMinShotSeconds` | 6 | 2–30 | shortest shot before something bigger can cut in |
| `WorldTvPanSeconds` | 2.5 | 0.5–8 | glide time to a new story |
| `WorldTvInputPauseSeconds` | 6 | 1–60 | how long your input takes the camera back |
| `WorldTvRevisitCooldownSeconds` | 60 | 0–600 | don't revisit the same story within this |
| `WorldTvBattleZoom` | 20 | 8–80 | camera distance for battles and sieges (lower is closer) |
| `WorldTvEventZoom` | 32 | 10–120 | camera distance for kingdoms, disasters, dragons |
| `WorldTvScenicZoom` | 70 | 20–250 | camera distance while drifting |

## what's saved where

* **settings:** `visualpolish_config.json` in `mods_config/DEV_3HZ_WORLDBOX_VISUALPOLISH/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_VISUALPOLISH\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** kingdom colors changed by *Distinct Kingdom Colors* are real kingdom colors, so they stay in the save. everything else is on your screen only.
* `StrategicBorderBoost` (never used) is gone and `LockAgeOfHope` moved to LivingWorld; an older file that still has them keeps the keys untouched.

## new in 1.2

* Lock Age of Hope moved to LivingWorld (value carried over once), so VisualPolish only changes how things look, apart from Distinct Kingdom Colors.
* close zoom-in works: `CloseZoomMin` now really sets how far in you can zoom.
* the unused `StrategicBorderBoost` setting is gone.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_VISUALPOLISH/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **SuiteHub:** the four Suite: Rules buttons above.
* **LivingWorld:** climate eras, new islands and finished land reclamations show up as WorldBox TV shots.
* **ApexFactions:** a Legendary Ascension (a lone necromancer, mage, druid or plague doctor whose realm has no cap) shows up as a WorldBox TV shot.
* any mod can feed WorldBox TV: find the type `VisualPolish.WorldTv` and call its static `ReportEvent(string title, string subtitle, float x, float y, int priority)` (x/y in tiles, priority 0–100), or call `ReportSpectatorEvent` with the same arguments on `VisualPolish.Main.Instance`. events are ignored while TV is off.

## compatibility

* other mods that change the camera's zoom limits or the sprite/pixel-map switch (`QualityChanger`) may fight over the same numbers.
* mods that recolor kingdoms on their own will be "corrected" by Distinct Kingdom Colors every 6 seconds; turn it off if you use one.

## for modders

Harmony patches:

* `QualityChanger.getZoomRateBoundLow` (postfix); `isLowRes`, `shouldRenderBuildings` (postfix, only put in when Always HD is on: the game asks isLowRes thousands of times a frame)
* `WorldAgeManager.getNightMod`, `shouldShowLights` (prefix)
* `WorldAgeEffects.updateLayer` (prefix)
* `ZoneCalculator.create` (postfix)
* `MoveCamera.zoomToBounds`, `MoveCamera.resetZoom` (transpiler: the closest-zoom clamp reads `CloseZoomMin`)
* `WorldLog.logNewKingdom`, `logKingdomDestroyed`, `logCityDestroyed`, `logDisaster`, `logNewWar`, `logKingMurder`, `logCityRevolt`, `logShatteredCrown`, `logFracturedKingdom` (postfix, feeds WorldBox TV)
* `MapBox.clearWorld` (postfix, forgets the old world's TV stories)

public methods on `VisualPolish.Main.Instance` for companion mods: `GetState(key)` (`preset`, `daynight`, `vignette`, `photo`, `always_day`, `colors_borders`, `distinct_colors`, `enhanced_borders`, `hd_zoom`, `world_tv`), `ToggleAlwaysDay`, `ToggleColorsAndBorders`, `ToggleAutoDistinctColors`, `ToggleEnhancedBorders`, `ToggleExtendedHdZoom`, `ToggleWorldTv`, `NextWorldTvShot`, `CyclePreset`, `ToggleDayNight`, `ToggleVignette`, `TogglePhotoMode`, `ReportSpectatorEvent`, `ToggleHud`.

## known limitations

* Distinct Kingdom Colors only keeps the 64 biggest kingdoms apart; on worlds with hundreds of kingdoms small ones may still share colors.
* Extended HD Zoom moves the game's pixel-map switch, which CoreScale also uses to decide when you're "zoomed out": with both installed, CoreScale's strategic-zoom culling kicks in later (or never with Always HD).
* WorldBox TV only listens to other mods' events while it's on; events from before you turned it on aren't kept.
