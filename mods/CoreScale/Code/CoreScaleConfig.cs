using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace CoreScale
{
    [Serializable]
    public class CoreScaleConfig
    {
        public bool EnableCustomMapSizes = true;
        public bool UnlockHyperSpeed = true;
        public bool EnableAdaptiveLOD = true;
        public bool TurboMode = false;
        public bool EnableFpsGovernor = true;
        public bool SkipAnimationsInStrategicZoom = true;
        public bool ThrottleParticlesAndFlashes = true;
        public bool UnlockParallelism = true;
        public bool ForceDisableShadows = false;
        public bool EnableBattalionCompression = true;
        public int BattalionPopThreshold = 12000;
        public int MinArmySizeForCompression = 30;
        public int SoldiersPerRegimentMerge = 5;

        // Population thresholds for progressive batch time-slicing
        public int LodTier1Population = 3000;
        public int LodTier2Population = 8000;
        public int LodTier3Population = 15000;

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

        // Fire Budget: a ceiling on how much of the world can burn at once (burning tiles are expensive)
        public bool EnableFireBudget = true; // Past the budget, new flames sputter out more and more often and the oldest fires burn out. Fire from god powers, dragons and bombs always burns
        public int FireBudgetMin = 400; // Burning tiles any map may have before flames start to sputter (range 50 to 100000)
        public float FireBudgetPer1000Tiles = 3f; // Bigger maps may burn more: burning tiles per 1000 tiles of map; a bit less at 20x to 60x speed (range 0.1 to 100)
        public bool FireRainOverBlazes = true; // While the world is over its fire budget, the game's own rain falls over the biggest blazes

        // Camera zoom bounds for massive and stitched maps
        public float ZoomOutMultiplier = 2.4f;
        public float ZoomInMin = 4.0f;

        public KeyCode OverlayToggleKey = KeyCode.F8;

        public static CoreScaleConfig LoadOrCreate(string modFolder)
        {
            string path = Path.Combine(modFolder, "corescale_config.json");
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
                string path = Path.Combine(modFolder, "corescale_config.json");
                File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoreScale] Failed to save config: {e.Message}");
            }
        }
    }
}
