using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LivingWorld
{
    [Serializable]
    public class LivingWorldConfig
    {
        // Land Reclamation: kingdoms spend gold to heal ruined land in and around their cities
        public bool EnableLandReclamation = true; // Cities with spare gold slowly turn wasteland, corruption, infernal land, creep and climate damage back into fertile soil
        public bool ReclaimCreep = true; // Also clear tumor and biomass creep
        public bool ReclaimDesertEdges = true; // Also green the edges of deserts inside a city's own land (desert becomes savanna)
        public int ReclaimGoldReserve = 25; // Gold a city always keeps before it funds reclamation (range 0 to 5000)
        public float ReclaimGoldReservePerPop = 0.5f; // Extra gold kept per citizen (range 0 to 20)
        public float ReclaimSpendShare = 0.3f; // Share of a city's spare gold it puts into reclamation each year (range 0.05 to 1)
        public int ReclaimMaxSpendPerYear = 60; // Most gold one city spends on reclamation in a year (range 1 to 10000)
        public int ReclaimTilesPerCityPerYear = 6; // Most tiles one city restores in a year (range 1 to 100)
        public int ReclaimTilesPerKingdomPerYear = 30; // Most tiles one kingdom restores in a year (range 1 to 1000)
        public int ReclaimTilesWorldPerYear = 240; // Most tiles the whole world restores in a year (range 1 to 20000)
        public float KingdomSizeCostPerCity = 0.08f; // Every city beyond the first makes each tile this much dearer (range 0 to 1)

        // Sea Reclamation: crowded coastal cities build out into shallow water
        public bool EnableSeaReclamation = true; // Crowded coastal cities fill coves and shallows next to their land with sand, which later becomes soil
        public float CrowdedPopShare = 0.85f; // A city counts as crowded at this share of its housing, or when it can't claim more land (range 0.3 to 1)
        public int SeaFillTilesPerCityPerYear = 3; // Most shallow tiles one city fills in a year (range 1 to 50)
        public int SeaFillTilesWorldPerYear = 120; // Most shallow tiles the whole world fills in a year (range 1 to 5000)
        public int SeaFillStoneCost = 2; // Stone per filled tile (range 0 to 100)
        public int SeaFillWoodCost = 1; // Wood per filled tile (range 0 to 100)
        public int SandMatureYears = 8; // Years before new sand surrounded by land becomes fertile soil (range 1 to 200)

        // Artificial Islands: crowded maritime kingdoms raise small islands in nearby shallow seas
        public bool EnableArtificialIslands = true; // Crowded coastal kingdoms raise small islands in shallow seas near their cities (never in deep ocean)
        public int MaxIslandsPerKingdom = 2; // Islands one kingdom may raise (range 0 to 20)
        public int MaxIslandsPerWorld = 8; // Islands the whole world may raise (range 0 to 200)
        public int IslandMaxTiles = 20; // Largest an artificial island grows, in land tiles (range 3 to 200)
        public int IslandTilesPerYear = 3; // Tiles an island grows by in a year (range 1 to 50)
        public int IslandSearchRadius = 28; // How far from its city a kingdom looks for a spot (range 8 to 80)
        public int IslandStartStone = 40; // Stone a city needs to start an island (range 0 to 5000)
        public int IslandStartGold = 30; // Gold a city needs to start an island (range 0 to 5000)
        public int IslandTileStoneCost = 3; // Stone per island tile (range 0 to 100)
        public int IslandTileWoodCost = 1; // Wood per island tile (range 0 to 100)
        public int IslandTileGoldCost = 2; // Gold per island tile (range 0 to 100)

        // World rules and tectonics (moved here from VisualPolish and WorldRelics in 1.2; old values are carried over once)
        public bool LockAgeOfHope = false; // Keep the world in the Age of Hope: sets the current age to it and stops ages from moving on (changes the world, not just the look)
        public bool TectonicSlowGeological = false; // Tectonic events move one step every 6 seconds (geological) instead of every 0.9 seconds (cinematic)
        public int TectonicMaxDriftSteps = 14; // How wide a rift or Pangaea sea grows, about 2 tiles per step (range 6 to 24)
        public bool EnableNaturalTectonicEvents = false; // Now and then the world opens an empire-safe tectonic rift on its own (about 8% chance every 3 minutes)

        // Climate Cycles: slow world-wide eras that shift biomes over centuries, then recover
        public bool EnableClimateCycles = true; // Ice ages, droughts, volcanic eras and verdant ages roll across the world over the centuries
        public float ClimateIntensity = 1f; // How much land an era changes and how fast (range 0.25 to 3)
        public int FirstEraDelayYears = 60; // Calm years before a fresh world's first era (range 0 to 2000)
        public int CalmYearsMin = 80; // Shortest calm between eras (range 10 to 5000)
        public int CalmYearsMax = 180; // Longest calm between eras (range 10 to 5000)
        public int EraYearsMin = 60; // Shortest era (range 10 to 2000)
        public int EraYearsMax = 140; // Longest era (range 10 to 2000)
        public int RecoveryYears = 50; // Years an era takes to fade after it ends (range 5 to 1000)
        public int IceAgeWeight = 3; // How often Ice Ages come (range 0 to 20)
        public int DroughtWeight = 3; // How often Droughts come (range 0 to 20)
        public int VolcanicWeight = 2; // How often Volcanic Eras come (range 0 to 20)
        public int VerdantWeight = 2; // How often Verdant Ages come (range 0 to 20)
        public float EraLandShare = 0.08f; // Share of the world's land an era may change at full intensity (range 0.005 to 0.5)
        public int MaxClimateTiles = 40000; // Most tiles one era may change, whatever the map size (range 100 to 500000)
        public bool RespectGaiasCovenant = true; // With the Gaia's Covenant world law on, only Verdant Ages happen
        public bool ShowClimateIndicator = true; // Small era label at the top of the screen while an era is under way

        // Fire and ice: fire elementals suffer in the cold and the wet
        public bool EnableInfernalClimate = true; // Fire elementals lose a little health and breed less on snow and ice, during an Ice Age and while the game's era brings rain or winter; a big fire elemental outbreak makes the next era likelier to be an Ice Age
        public float FireElementalChillDamage = 0.05f; // Share of a fire elemental's health the cold or rain takes now and then (range 0 to 0.5)
        public float FireElementalChillBirthBlock = 0.5f; // Chance a fire elemental in the cold fails to spawn a new one; half that elsewhere in a chilly world (range 0 to 1)
        public int InfernalOutbreakSize = 300; // Fire elementals alive at once during the calm that count as an outbreak and tilt the next era toward an Ice Age (range 20 to 100000)

        // Performance
        public int MaxTileChangesPerFrame = 40; // Most tiles changed in one frame (range 1 to 2000)
        public float FrameBudgetMs = 1.5f; // Time per frame for all LivingWorld work (range 0.2 to 20)
        public float MessageCooldownSeconds = 20f; // Real seconds between LivingWorld news messages (range 0 to 600)

        public KeyCode OverlayToggleKey = KeyCode.L; // Opens the panel together with Alt

        public static LivingWorldConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "livingworld_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<LivingWorldConfig>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        loaded.Clamp();
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new LivingWorldConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        /// <summary>Keeps hand-edited values inside the ranges the systems are built for.</summary>
        public void Clamp()
        {
            ReclaimGoldReserve = Mathf.Clamp(ReclaimGoldReserve, 0, 5000);
            ReclaimGoldReservePerPop = Mathf.Clamp(ReclaimGoldReservePerPop, 0f, 20f);
            ReclaimSpendShare = Mathf.Clamp(ReclaimSpendShare, 0.05f, 1f);
            ReclaimMaxSpendPerYear = Mathf.Clamp(ReclaimMaxSpendPerYear, 1, 10000);
            ReclaimTilesPerCityPerYear = Mathf.Clamp(ReclaimTilesPerCityPerYear, 1, 100);
            ReclaimTilesPerKingdomPerYear = Mathf.Clamp(ReclaimTilesPerKingdomPerYear, 1, 1000);
            ReclaimTilesWorldPerYear = Mathf.Clamp(ReclaimTilesWorldPerYear, 1, 20000);
            KingdomSizeCostPerCity = Mathf.Clamp(KingdomSizeCostPerCity, 0f, 1f);
            CrowdedPopShare = Mathf.Clamp(CrowdedPopShare, 0.3f, 1f);
            SeaFillTilesPerCityPerYear = Mathf.Clamp(SeaFillTilesPerCityPerYear, 1, 50);
            SeaFillTilesWorldPerYear = Mathf.Clamp(SeaFillTilesWorldPerYear, 1, 5000);
            SeaFillStoneCost = Mathf.Clamp(SeaFillStoneCost, 0, 100);
            SeaFillWoodCost = Mathf.Clamp(SeaFillWoodCost, 0, 100);
            SandMatureYears = Mathf.Clamp(SandMatureYears, 1, 200);
            MaxIslandsPerKingdom = Mathf.Clamp(MaxIslandsPerKingdom, 0, 20);
            MaxIslandsPerWorld = Mathf.Clamp(MaxIslandsPerWorld, 0, 200);
            IslandMaxTiles = Mathf.Clamp(IslandMaxTiles, 3, 200);
            IslandTilesPerYear = Mathf.Clamp(IslandTilesPerYear, 1, 50);
            IslandSearchRadius = Mathf.Clamp(IslandSearchRadius, 8, 80);
            IslandStartStone = Mathf.Clamp(IslandStartStone, 0, 5000);
            IslandStartGold = Mathf.Clamp(IslandStartGold, 0, 5000);
            IslandTileStoneCost = Mathf.Clamp(IslandTileStoneCost, 0, 100);
            IslandTileWoodCost = Mathf.Clamp(IslandTileWoodCost, 0, 100);
            IslandTileGoldCost = Mathf.Clamp(IslandTileGoldCost, 0, 100);
            TectonicMaxDriftSteps = Mathf.Clamp(TectonicMaxDriftSteps, 6, 24);
            ClimateIntensity = Mathf.Clamp(ClimateIntensity, 0.25f, 3f);
            FirstEraDelayYears = Mathf.Clamp(FirstEraDelayYears, 0, 2000);
            CalmYearsMin = Mathf.Clamp(CalmYearsMin, 10, 5000);
            CalmYearsMax = Mathf.Clamp(CalmYearsMax, CalmYearsMin, 5000);
            EraYearsMin = Mathf.Clamp(EraYearsMin, 10, 2000);
            EraYearsMax = Mathf.Clamp(EraYearsMax, EraYearsMin, 2000);
            RecoveryYears = Mathf.Clamp(RecoveryYears, 5, 1000);
            IceAgeWeight = Mathf.Clamp(IceAgeWeight, 0, 20);
            DroughtWeight = Mathf.Clamp(DroughtWeight, 0, 20);
            VolcanicWeight = Mathf.Clamp(VolcanicWeight, 0, 20);
            VerdantWeight = Mathf.Clamp(VerdantWeight, 0, 20);
            EraLandShare = Mathf.Clamp(EraLandShare, 0.005f, 0.5f);
            MaxClimateTiles = Mathf.Clamp(MaxClimateTiles, 100, 500000);
            FireElementalChillDamage = Mathf.Clamp(FireElementalChillDamage, 0f, 0.5f);
            FireElementalChillBirthBlock = Mathf.Clamp(FireElementalChillBirthBlock, 0f, 1f);
            InfernalOutbreakSize = Mathf.Clamp(InfernalOutbreakSize, 20, 100000);
            MaxTileChangesPerFrame = Mathf.Clamp(MaxTileChangesPerFrame, 1, 2000);
            FrameBudgetMs = Mathf.Clamp(FrameBudgetMs, 0.2f, 20f);
            MessageCooldownSeconds = Mathf.Clamp(MessageCooldownSeconds, 0f, 600f);
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "livingworld_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Config save failed: {e.Message}");
            }
        }
    }
}
