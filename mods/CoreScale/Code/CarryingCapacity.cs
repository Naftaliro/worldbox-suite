using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Natural carrying capacity for wild creatures, so long worlds level off on their own instead of
    /// needing the Population Guard to cull them.
    ///
    /// Every way the game makes a baby (sexual, basic and soulborne reproduction) and its natural
    /// biome spawner ask Subspecies.hasReachedPopulationLimit first. For wild (non-sapient) species we
    /// answer it with a habitat-based limit:
    ///   capacity = base + density * habitat tiles, clamped, where habitat = the tiles of every biome
    ///   that naturally spawns the species (infernal land for demons, snow for ice spirits, ...).
    ///   Species with no home biome (skeletons, things the player spawned) share the world's vegetated
    ///   land at a lower density. Fire elementals get their own, smaller share (FireElementalLandShare):
    ///   they set the land that feeds them alight, and a few hundred of them can burn a world down.
    /// Births slow down smoothly from TaperStart of capacity and stop at capacity (a logistic curve),
    /// and every capacity shrinks when wild life as a whole crowds the world. Kingdoms are untouched:
    /// sapient species already have their city and world-law limits. Units the player spawns with
    /// god powers are never blocked, and nothing is removed here; births just stop until deaths make
    /// room.
    /// </summary>
    public static class CarryingCapacity
    {
        // Replaced as a whole (never edited in place), so a reader always sees one consistent census
        private static volatile Dictionary<string, int> _wild = new Dictionary<string, int>();
        private static volatile Dictionary<string, int> _capacity = new Dictionary<string, int>();
        private static Dictionary<string, int> _habitat = new Dictionary<string, int>();
        private static int _vegetatedTiles;
        private static float _habitatAge = float.MaxValue;

        [ThreadStatic] private static System.Random _rng;

        public static int BirthsBlocked;
        public static int BirthsSlowed;
        public static float PressureFactor { get; private set; } = 1f;
        public static IReadOnlyDictionary<string, int> Capacity => _capacity;
        public static IReadOnlyDictionary<string, int> WildCounts => _wild;

        public static void OnWorldLoaded()
        {
            _wild = new Dictionary<string, int>();
            _capacity = new Dictionary<string, int>();
            _habitat = new Dictionary<string, int>();
            _habitatAge = float.MaxValue;
            PressureFactor = 1f;
        }

        /// <summary>Called by the Population Guard's scan with wild units per species.</summary>
        public static void UpdateCensus(CoreScaleConfig s, Dictionary<string, int> wildBySpecies, int wildTotal, int worldBudget, float scanInterval)
        {
            if (s == null || !s.EnableCarryingCapacity)
            {
                _capacity = new Dictionary<string, int>();
                return;
            }

            _habitatAge += scanInterval;
            if (_habitatAge >= Mathf.Max(5f, s.HabitatRefreshSeconds))
            {
                _habitatAge = 0f;
                RefreshHabitat();
            }

            // wild life as a whole may use a share of the world's unit budget
            int wildBudget = Math.Max(1, (int)(worldBudget * Mathf.Clamp(s.WildShareOfBudget, 0.05f, 1f)));
            PressureFactor = wildTotal > wildBudget ? Mathf.Max(0.1f, (float)wildBudget / wildTotal) : 1f;

            int min = Math.Max(5, s.WildCapacityMin);
            int max = Math.Max(min, Math.Min(s.WildCapacityMax, s.WildSpeciesHardCap));
            float density = Mathf.Max(0f, s.WildDensityPer100Tiles) / 100f;
            float generalist = Mathf.Clamp01(s.GeneralistLandShare);
            // the five kinds of fire elemental are separate species to the game; they share one slice of
            // land between them, so a world with all five doesn't get five times the fire
            int fireKinds = 0;
            foreach (var kv in wildBySpecies) if (IsFireElemental(kv.Key)) fireKinds++;
            float fireShare = Mathf.Clamp01(s.FireElementalLandShare) / Math.Max(1, fireKinds);

            var cap = new Dictionary<string, int>(wildBySpecies.Count);
            foreach (var kv in wildBySpecies)
            {
                float share = IsFireElemental(kv.Key) ? fireShare : generalist;
                int tiles = _habitat.TryGetValue(kv.Key, out int h) && h > 0 ? h : (int)(_vegetatedTiles * share);
                float k = s.WildCapacityBase + density * tiles;
                k = Mathf.Clamp(k, min, max) * PressureFactor;
                cap[kv.Key] = Math.Max(min / 2, (int)k);
            }
            _wild = new Dictionary<string, int>(wildBySpecies);
            _capacity = cap;
        }

        /// <summary>fire_elemental, fire_elemental_horse, _snake, _blob, _slug (and any future kind)</summary>
        public static bool IsFireElemental(string species) =>
            species != null && species.StartsWith("fire_elemental", StringComparison.Ordinal);

        // Tiles per biome from the game's own per-tile-type lists, then tiles per species from the
        // biomes that spawn it
        private static void RefreshHabitat()
        {
            var biomeTiles = new Dictionary<string, int>();
            int vegetated = 0;
            try
            {
                var tops = AssetManager.top_tiles?.list;
                if (tops != null)
                {
                    for (int i = 0; i < tops.Count; i++)
                    {
                        TopTileType t = tops[i];
                        if (t?.biome_asset == null) continue;
                        int n = t.getCurrentTiles()?.Count ?? 0;
                        if (n <= 0) continue;
                        biomeTiles.TryGetValue(t.biome_asset.id, out int cur);
                        biomeTiles[t.biome_asset.id] = cur + n;
                        vegetated += n;
                    }
                }
            }
            catch { }

            var habitat = new Dictionary<string, int>();
            try
            {
                var biomes = AssetManager.biome_library?.list;
                if (biomes != null)
                {
                    for (int i = 0; i < biomes.Count; i++)
                    {
                        BiomeAsset b = biomes[i];
                        if (b?.pot_units_spawn == null || !biomeTiles.TryGetValue(b.id, out int n)) continue;
                        // a species listed twice in one biome (spawn weighting) still only lives there once
                        var seen = new HashSet<string>();
                        foreach (string unit in b.pot_units_spawn)
                        {
                            if (string.IsNullOrEmpty(unit) || !seen.Add(unit)) continue;
                            habitat.TryGetValue(unit, out int cur);
                            habitat[unit] = cur + n;
                        }
                    }
                }
            }
            catch { }

            _habitat = habitat;
            _vegetatedTiles = vegetated;
        }

        /// <summary>True when a wild species has filled its habitat (births stop or slow).</summary>
        public static bool ShouldBlockBirth(Subspecies sub)
        {
            var settings = Main.Settings;
            if (settings == null || !settings.EnableCarryingCapacity || sub == null) return false;
            if (sub.isSapient()) return false;
            string species = sub.species_id;
            if (string.IsNullOrEmpty(species)) return false;
            var cap = _capacity;
            var wild = _wild;
            if (!cap.TryGetValue(species, out int k) || k <= 0 || !wild.TryGetValue(species, out int n)) return false;
            if (n >= k)
            {
                BirthsBlocked++;
                return true;
            }
            float start = k * Mathf.Clamp(settings.CapacityTaperStart, 0.1f, 0.95f);
            if (n <= start) return false;
            // linear taper from TaperStart to capacity: half way there, half the births happen
            double allow = (k - n) / (double)(k - start);
            if (_rng == null) _rng = new System.Random(Environment.TickCount ^ System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (_rng.NextDouble() > allow)
            {
                BirthsSlowed++;
                return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Subspecies), nameof(Subspecies.hasReachedPopulationLimit))]
    public static class CarryingCapacityPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Subspecies __instance, ref bool __result)
        {
            if (__result) return;
            try
            {
                if (CarryingCapacity.ShouldBlockBirth(__instance)) __result = true;
            }
            catch { }
        }
    }
}
