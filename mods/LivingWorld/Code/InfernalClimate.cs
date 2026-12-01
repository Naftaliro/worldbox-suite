using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Fire elementals and the weather. Subtle on purpose:
    ///  * a fire elemental standing on snow, permafrost, ice or frozen ground now and then loses a bit
    ///    of health to the cold (the game's own water damage), and often fails to spawn a new one;
    ///  * while an Ice Age is under way, or the game's own era brings rain or winter, the whole world is
    ///    chilly for them: smaller chances everywhere;
    ///  * a big outbreak (InfernalOutbreakSize fire elementals alive at once during the calm) makes the
    ///    next climate era more likely to be an Ice Age (and a little more likely a Verdant Age).
    /// Driven by world time like everything in LivingWorld, a few hundred fire elementals a pass at
    /// most, so it costs nothing measurable.
    /// </summary>
    public static class InfernalClimate
    {
        private static readonly string[] Kinds =
            { "fire_elemental", "fire_elemental_horse", "fire_elemental_snake", "fire_elemental_blob", "fire_elemental_slug" };
        private const float PassYears = 0.1f;
        private const int MaxPerPass = 400;

        public static int ChillHits { get; private set; }
        public static int BirthsChilled;
        public static int FireElementalsNow { get; private set; }

        private static HashSet<TopTileType> _cold;
        private static float _years;
        private static float _realTimer;
        private static int _cursor;
        // read by the birth patch: the whole world is chilly for fire elementals right now
        private static volatile bool _chilly;
        [ThreadStatic] private static System.Random _rng;

        public static void Reset()
        {
            _years = 0f;
            _realTimer = 0f;
            _cursor = 0;
            _lastCount = 0;
            _chilly = false;
            FireElementalsNow = 0;
        }

        public static bool IsFireElemental(Actor a)
        {
            string id = a?.asset?.id;
            return id != null && id.StartsWith("fire_elemental", StringComparison.Ordinal);
        }

        private static double Roll()
        {
            if (_rng == null) _rng = new System.Random(Environment.TickCount ^ System.Threading.Thread.CurrentThread.ManagedThreadId);
            return _rng.NextDouble();
        }

        public static bool IsCold(WorldTile t)
        {
            if (t == null) return false;
            if (_cold == null)
            {
                if (TopTileLibrary.permafrost_low == null) return false;
                _cold = new HashSet<TopTileType>();
                foreach (TopTileType top in new[]
                {
                    TopTileLibrary.permafrost_low, TopTileLibrary.permafrost_high, TopTileLibrary.frozen_low, TopTileLibrary.frozen_high,
                    TopTileLibrary.snow_sand, TopTileLibrary.snow_hills, TopTileLibrary.snow_block, TopTileLibrary.snow_summit, TopTileLibrary.ice
                })
                    if (top != null) _cold.Add(top);
            }
            if (t.top_type != null && _cold.Contains(t.top_type)) return true;
            try { return t.isTemporaryFrozen(); } catch { return false; }
        }

        private static bool ChillyWorld(WorldState s)
        {
            if (s != null && s.Era == ClimateEra.IceAge && (s.Phase == ClimatePhase.Advancing || s.Phase == ClimatePhase.Peak)) return true;
            try
            {
                WorldAgeAsset age = World.world_era;
                return age != null && (age.particles_rain || age.particles_snow || age.flag_winter);
            }
            catch { return false; }
        }

        /// <summary>Called every LivingWorld frame with the world years that passed.</summary>
        public static void Tick(MapBox world, WorldState s, LivingWorldConfig cfg, float years)
        {
            if (!cfg.EnableInfernalClimate)
            {
                _chilly = false;
                return;
            }
            _years += years;
            _realTimer += Time.unscaledDeltaTime;
            if (_years < PassYears || _realTimer < 0.5f) return;
            float scale = Mathf.Min(_years / PassYears, 5f);
            _years = 0f;
            _realTimer = 0f;

            bool chilly = ChillyWorld(s);
            _chilly = chilly;
            var lib = AssetManager.actor_library;
            if (lib == null) return;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Pass(lib, s, cfg, scale, chilly); }
            finally
            {
                double ms = clock.Elapsed.TotalMilliseconds;
                TotalMs += ms;
                if (ms > WorstMs) WorstMs = ms;
            }
        }

        /// <summary>Real time spent (for Balance Lab).</summary>
        public static double TotalMs { get; private set; }
        public static double WorstMs { get; private set; }
        private static int _lastCount;

        private static void Pass(ActorAssetLibrary lib, WorldState s, LivingWorldConfig cfg, float scale, bool chilly)
        {
            // variants made by cloning an asset may share one unit set: each set once
            var sets = new List<HashSet<Actor>>(Kinds.Length);
            int count = 0;
            for (int i = 0; i < Kinds.Length; i++)
            {
                var set = lib.get(Kinds[i])?.units;
                if (set == null || sets.Contains(set)) continue;
                sets.Add(set);
                count += set.Count;
            }
            FireElementalsNow = count;
            // an outbreak during the calm tilts the next era (remembered in the save); it has to last
            // two passes, so a horde that's being thinned out (dead units still listed) doesn't count
            int sustained = Math.Min(count, _lastCount);
            _lastCount = count;
            if (s.Phase == ClimatePhase.Calm && sustained > s.InfernalPeak) s.InfernalPeak = sustained;
            if (count == 0) return;

            float dmgShare = Mathf.Clamp(cfg.FireElementalChillDamage, 0f, 0.5f);
            if (dmgShare <= 0f) return;
            // a few hundred a pass at most, starting with a different kind each time; the hits are taken
            // after the walk, since a hit can kill and change the game's unit sets
            var hit = new List<Actor>();
            int visited = 0;
            _cursor = (_cursor + 1) % sets.Count;
            for (int k = 0; k < sets.Count && visited < MaxPerPass; k++)
            {
                foreach (Actor a in sets[(_cursor + k) % sets.Count])
                {
                    if (++visited > MaxPerPass) break;
                    if (a == null || !a.isAlive() || a.current_tile == null) continue;
                    bool cold = IsCold(a.current_tile);
                    if (!cold && !chilly) continue;
                    if (Roll() < (cold ? 0.25 : 0.08) * scale) hit.Add(a);
                }
            }
            for (int i = 0; i < hit.Count; i++)
            {
                Actor a = hit[i];
                try
                {
                    if (!a.isAlive()) continue;
                    float dmg = Mathf.Max(1f, a.getMaxHealth() * dmgShare);
                    a.getHit(dmg, true, AttackType.Water, null, true, false, true);
                    ChillHits++;
                }
                catch { }
            }
        }

        /// <summary>
        /// The calm ended with a big outbreak behind it: Ice Ages (and a little, Verdant Ages) get likelier.
        /// Returns the multipliers for the era weights; 1 when there was no outbreak.
        /// </summary>
        public static void OutbreakWeights(WorldState s, LivingWorldConfig cfg, out float ice, out float verdant)
        {
            ice = 1f;
            verdant = 1f;
            if (s == null || cfg == null || !cfg.EnableInfernalClimate) return;
            int size = Mathf.Clamp(cfg.InfernalOutbreakSize, 20, 100000);
            if (s.InfernalPeak < size) return;
            // twice the outbreak size or more: an Ice Age is three times as likely as usual
            float t = Mathf.Clamp01((s.InfernalPeak - size) / (float)size);
            ice = 2f + t;
            verdant = 1.5f;
        }

        /// <summary>A fire elemental in the cold (or a chilly world) often fails to spawn a new one.</summary>
        public static bool BlockBirth(Actor parent)
        {
            var cfg = Main.Settings;
            if (cfg == null || !cfg.EnableInfernalClimate || !IsFireElemental(parent)) return false;
            float block = Mathf.Clamp01(cfg.FireElementalChillBirthBlock);
            if (block <= 0f) return false;
            bool cold = IsCold(parent.current_tile);
            if (!cold && !_chilly) return false;
            if (Roll() >= (cold ? block : block * 0.5f)) return false;
            BirthsChilled++;
            return true;
        }
    }

    // Fire elementals multiply by soulborne birth (every time they hit something with a soul)
    [HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.startSoulborneBirth))]
    public static class InfernalBirthPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Actor pActor)
        {
            try { return !InfernalClimate.BlockBirth(pActor); }
            catch { return true; }
        }
    }
}
