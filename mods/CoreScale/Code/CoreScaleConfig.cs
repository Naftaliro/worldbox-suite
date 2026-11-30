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
        public bool CapRunawayWildSpecies = true; // A wild species past 1000 with no population limit gets the game's own Large Population trait, which stops its births at 1000
        public int PopulationGuardMinTotalUnits = 15000; // Unit budget for any map (range 2000 to 500000)
        public int PopulationGuardUnitsPer1000Tiles = 40; // Bigger maps get a bigger budget: units per 1000 tiles (range 5 to 400)
        public int WildSpeciesHardCap = 2000; // Most wild units one species may have (range 100 to 100000)
        public int WildSpeciesKeepAtLeast = 100; // Never thin a wild species below this many (range 25 to 10000)
        public int PopulationGuardRemovalsPerFrame = 250; // Fewest units to remove per frame while thinning (range 10 to 5000)
        public float PopulationGuardFrameBudgetMs = 8f; // Time per frame to spend thinning; a frozen world gets up to a quarter of its frame time (range 1 to 250)
        public float PopulationGuardIntervalSeconds = 3f; // Seconds between population checks (range 0.5 to 60)
        public float PopulationGuardGraceSeconds = 120f; // Units created in the last this-many real seconds are never removed (range 0 to 3600)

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
