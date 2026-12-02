using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace CoreScale
{
    [Serializable]
    public class CoreScaleConfig
    {
        public bool EnableCustomMapSizes = true; // Adds the 12x12–24x24 presets
        public bool UnlockHyperSpeed = true; // 10x–60x on the game's hourglass button
        public bool EnableAdaptiveLOD = true; // Trims detail in steps (tiers 1 to 3) as the world gets crowded or frames get slow; the F8 HUD shows the tier, why, and what it trims
        public bool TurboMode = false; // Always tier 3, plus extra trims (fewer effects, no shadows) and Smooth Speed for the fastest hyper speed on huge worlds
        public bool EnableFpsGovernor = true; // Auto: raises the tier one step when frames stay slower than the target frame rate and lowers it again when there's headroom
        public float AutoTargetFps = 30f; // Frame rate Auto tries to hold before trimming more (range 15 to 60)
        public bool SkipAnimationsInStrategicZoom = true; // No walk animations, building wobble, sparkles or tile flashes while zoomed far out, where they're too small to see
        public bool ThrottleParticlesAndFlashes = true; // Lets the tiers cap particles, slash effects and tile flashes
        public bool ShortGcSlices = true; // Gives the garbage collector short 2 ms slices instead of the game's 3 ms, so its work is spread thinner across frames. Was called KeepParallelJobsOff (up to 1.2.0) and UnlockParallelism (up to 1.1)
        public bool ForceParallelJobsOff = false; // Troubleshooting only: runs the game's unit and building updates on one thread (the game itself spreads them over all cores, like vanilla). Turn on only if a crash log points at parallel jobs; costs a few ms a frame
        public bool ForceDisableShadows = false; // Unit and building shadows always off
        public bool RememberFailedPathSearches = true; // Units that can't reach their target ask for the same path again and again; a search that found no path is remembered and answered the same way until something it looked at changes (same answers as the game's own search, much less work on busy worlds)
        public bool SmoothSpeed = false; // At 40x and 60x: when a frame would run over the budget below, run one simulation tick fewer in it, so the picture stays smooth and game time dips for a moment instead (the F8 HUD shows how much)
        public float SmoothSpeedBudgetMs = 50f; // Frame time Smooth Speed tries to stay under, in milliseconds (range 20 to 500)
        public bool AutoSpeed = true; // At 40x and 60x, runs fewer simulation ticks per frame when the extra ones add almost no game speed (on huge worlds where one tick costs far more than drawing the frame), never giving up more than the share below. The world plays exactly the same
        public float AutoSpeedMaxLoss = 0.05f; // Most game speed Auto Speed may give up for a smoother frame rate, as a share (range 0 to 0.5)
        public bool SmoothCamera = true; // While you zoom or pan, a frame runs only the simulation ticks that fit in the budget below, so the camera stays smooth on huge worlds at high speed; full speed again the moment the camera is still. The world plays exactly the same
        public float SmoothCameraBudgetMs = 40f; // Simulation time per frame while the camera moves, in milliseconds (range 10 to 200)
        public float SmoothCameraMaxHoldSeconds = 0.5f; // Longest the world waits while you keep moving the camera before it runs a tick anyway (range 0.1 to 5)
        public bool EnableBattalionCompression = true; // Merge oversized armies
        public int BattalionPopThreshold = 12000; // Kingdom population before automatic merging starts
        public int MinArmySizeForCompression = 30; // Smallest army that gets merged (12 or more)
        public int SoldiersPerRegimentMerge = 5; // Soldiers folded into the captain per pass (2 or more)

        // Population thresholds for progressive batch time-slicing
        public int LodTier1Population = 3000; // Live units for tier 1: cosmetic trims only (range 500 to 500000)
        public int LodTier2Population = 8000; // Live units for tier 2: also staggers enemy search, new decisions and walk animations (range 1000 to 500000)
        public int LodTier3Population = 15000; // Live units for tier 3: also staggers behaviour updates (range 2000 to 1000000)

        // Population Guard: stops runaway wild monsters (demons, fire elementals) from freezing big worlds
        public bool EnablePopulationGuard = true; // Thins out wild monsters when the world gets too crowded. Never touches kingdoms, cities, armies, leaders, favorites or boats
        public bool CapRunawayWildSpecies = true; // With Carrying Capacity off: a wild species past 1000 with no population limit gets the game's own Large Population trait, which stops its births at 1000
        public int PopulationGuardMinTotalUnits = 15000; // Unit budget for any map (range 2000 to 500000)
        public int PopulationGuardUnitsPer1000Tiles = 40; // Bigger maps get a bigger budget: units per 1000 tiles (range 5 to 400)
        public int WildSpeciesHardCap = 2000; // Most wild units one species may have (range 100 to 100000)
        public int WildSpeciesKeepAtLeast = 100; // Never thin a wild species below this many (range 25 to 10000)
        public int PopulationGuardRemovalsPerFrame = 250; // Fewest units to remove per frame while thinning (range 10 to 5000)
        public float PopulationGuardFrameBudgetMs = 8f; // Time per frame to spend thinning; a frozen world gets up to a quarter of its frame time (range 1 to 250)
        public float PopulationGuardIntervalSeconds = 3f; // Seconds between population checks (range 0.5 to 60)
        public float PopulationGuardGraceSeconds = 120f; // Units created in the last this-many real seconds are never removed (range 0 to 3600)

        // Natural carrying capacity: wild creatures level off on their own instead of exploding
        public bool EnableCarryingCapacity = true; // Wild species slow their births as they fill their home biomes and stop when full. Kingdoms and god-power spawns are never limited
        public float WildDensityPer100Tiles = 2f; // Wild units of one species each 100 tiles of its home biome can feed (range 0 to 50)
        public int WildCapacityBase = 60; // Room every wild species gets regardless of habitat size (range 0 to 5000)
        public int WildCapacityMin = 40; // Smallest population limit any wild species gets (range 5 to 5000)
        public int WildCapacityMax = 1600; // Largest population limit any wild species gets (range 50 to 100000)
        public float GeneralistLandShare = 0.25f; // Species without a home biome (skeletons, things you spawned) live off this share of the world's land (range 0 to 1)
        public float FireElementalLandShare = 0.08f; // All kinds of fire elemental together live off this share of the world's land instead: they burn what feeds them (range 0 to 1)
        public float CapacityTaperStart = 0.6f; // Births start slowing at this fraction of the limit (range 0.1 to 0.95)
        public float WildShareOfBudget = 0.5f; // Share of the world's unit budget all wild life together may use before every limit shrinks (range 0.05 to 1)
        public float HabitatRefreshSeconds = 30f; // Seconds between re-measuring biome sizes (range 5 to 600)
        public float ThinAboveCapacityMultiple = 2f; // With the Population Guard on, a wild species more than this many times its limit is thinned back to it; 0 turns this off (range 0 to 20)

        // Performance Safety: steps in before a struggling world freezes
        public bool EnablePerformanceSafety = true; // When frames stay very slow, slow hyper speed one notch, then lower the unit budget, with an in-game message
        public bool SafetyAutoSlowdown = true; // Allow Performance Safety to lower hyper speed (it never raises it again)
        public float SafetySlowFrameMs = 250f; // A frame slower than this many milliseconds counts as struggling (range 50 to 2000)
        public float SafetySlowSeconds = 20f; // Seconds of struggling before Performance Safety steps in (range 5 to 300)
        public bool ShowPerformanceTip = true; // Once, when a world at 40x or 60x stays slow for a minute with Turbo Mode off, say where Turbo Mode is
        public bool TurboTipShown = false; // Set once the Turbo Mode tip has been shown, so it never shows again

        // Fire Budget: a ceiling on how much of the world can burn at once (burning tiles are expensive)
        public bool EnableFireBudget = true; // Past the budget, new flames sputter out more and more often and the oldest fires burn out. Fire from god powers, dragons and bombs always burns
        public int FireBudgetMin = 400; // Burning tiles any map may have before flames start to sputter (range 50 to 100000)
        public float FireBudgetPer1000Tiles = 3f; // Bigger maps may burn more: burning tiles per 1000 tiles of map; a bit less at 20x to 60x speed (range 0.1 to 100)
        public bool FireRainOverBlazes = true; // While the world is over its fire budget, the game's own rain falls over the biggest blazes

        // Camera zoom bounds for massive and stitched maps
        public float ZoomOutMultiplier = 2.4f; // How much further than vanilla you can zoom out on big maps (range 0.5 to 20). Zooming in closer is VisualPolish's CloseZoomMin

        public KeyCode OverlayToggleKey = KeyCode.F8; // Opens the window (also a button on SuiteHub's Suite: Windows tab; None: no key)

        // Up to 1.2.0 ShortGcSlices was called KeepParallelJobsOff, and up to 1.1 UnlockParallelism.
        // Both said they kept the game's parallel updates off, but the game sets that flag again
        // from its own debug option every frame, so they never did: their one lasting effect was the
        // garbage collector's slice. An older file's value is read into the new name. ZoomInMin was
        // never used and is dropped (an old file's key is simply ignored).
        [JsonProperty("KeepParallelJobsOff")]
        private bool LegacyKeepParallelJobsOff { set => ShortGcSlices = value; }

        [JsonProperty("UnlockParallelism")]
        private bool LegacyUnlockParallelism { set => ShortGcSlices = value; }

        public static CoreScaleConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "corescale_config.json");
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var loaded = JsonConvert.DeserializeObject<CoreScaleConfig>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoreScale] Failed to read config, using defaults: {e.Message}");
            }

            var cfg = new CoreScaleConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                string path = SuiteData.WritePath(modFolder, "corescale_config.json");
                File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoreScale] Failed to save config: {e.Message}");
            }
        }
    }
}
