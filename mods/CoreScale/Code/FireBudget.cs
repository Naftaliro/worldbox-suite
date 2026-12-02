using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Keeps fire from eating the frame.
    ///
    /// Every burning tile is visited by the game's fire update (WorldBehaviourActionFire.updateFire)
    /// once per world tick, tries to spread to its 8 neighbours, and leaves a burned tile behind that is
    /// redrawn for a while afterwards. At hyper speed that update runs up to three times a frame, so a
    /// world with a few hundred fire elementals (each one sets its own tile and every neighbour alight
    /// with every step) and dry land around them spends most of its frame on fire.
    ///
    /// The game already keeps the set of burning tiles and a count per zone, so counting costs nothing:
    /// no map scan. When the world burns past its budget (scaled to map size, a bit lower at hyper
    /// speed and while frames are slow):
    ///  1. new ignitions sputter out, with a chance that rises from 0 at three quarters of the budget
    ///     to every one at one and three quarters of it. Only spreading flames and burning feet: fire a
    ///     god power, a dragon, a bomb or lava starts is never stopped.
    ///  2. the game's own rain falls over the biggest blazes: a rain cloud drifts in and rain drops
    ///     land on the burning tiles (they put the fire out and hurt fire elementals, exactly like the
    ///     Rain power).
    ///  3. far past the budget (three times) the oldest fires burn out a few hundred a frame, so a
    ///     loaded world that is already ablaze recovers in seconds.
    /// Fire elementals stay as dangerous as ever up close; there is just a ceiling on how much of the
    /// world can be on fire at once.
    /// </summary>
    public static class FireBudget
    {
        public static int ActiveFires { get; private set; }
        public static int Budget { get; private set; }
        public static int PeakFires { get; private set; }
        public static int RainsCalled { get; private set; }
        public static int FiresDoused { get; private set; }
        public static long Sputtered;
        /// <summary>Chance (0 to 1) that a new ignition sputters out right now; 0 when under budget.</summary>
        public static float SputterChance { get; private set; }
        public static bool Active => SputterChance > 0f;

        private static readonly FieldInfo TilesField = AccessTools.Field(typeof(WorldBehaviourActionFire), "_tiles");
        private static readonly Dictionary<int, float> ZoneRainedAt = new Dictionary<int, float>();
        private static readonly List<WorldTile> Scratch = new List<WorldTile>(512);
        private static float _countTimer;
        private static float _rainTimer;
        private static float _frameMs = 16f;
        private static bool _loggedOver;

        [ThreadStatic] private static System.Random _rng;

        public static void OnWorldLoaded()
        {
            ActiveFires = 0;
            PeakFires = 0;
            SputterChance = 0f;
            ZoneRainedAt.Clear();
            _countTimer = 0f;
            _rainTimer = 0f;
            _frameMs = 16f;
            _loggedOver = false;
        }

        /// <summary>Burning tiles right now, from the game's own set (no scan).</summary>
        public static int CountFires()
        {
            try
            {
                if (TilesField?.GetValue(null) is ICollection<WorldTile> set) return set.Count;
            }
            catch { }
            try
            {
                int[] zones = WorldBehaviourActionFire.getFires();
                if (zones == null) return 0;
                int n = 0;
                for (int i = 0; i < zones.Length; i++) n += zones[i];
                return n;
            }
            catch { return 0; }
        }

        /// <summary>Burning tiles the world may have before ignitions start to sputter.</summary>
        public static int BudgetFor(CoreScaleConfig s)
        {
            long tiles = (long)Math.Max(0, MapBox.width) * Math.Max(0, MapBox.height);
            float b = Mathf.Max(Mathf.Clamp(s.FireBudgetMin, 50, 100000), tiles * Mathf.Clamp(s.FireBudgetPer1000Tiles, 0.1f, 100f) / 1000f);
            b *= SpeedFactor();
            // slow frames get a smaller budget (never under half), so fire never adds to a struggling world
            b *= Mathf.Clamp(60f / Mathf.Max(1f, _frameMs), 0.5f, 1f);
            b *= PerformanceSafety.BudgetFactor;
            return Math.Max(50, (int)b);
        }

        // Hyper speed runs the fire update up to three times a frame
        private static float SpeedFactor()
        {
            switch (HyperSpeedSystem.GetCurrentSpeedId())
            {
                case "x20": return 0.85f;
                case "x40": return 0.7f;
                case "x60": return 0.6f;
                default: return 1f;
            }
        }

        /// <summary>Called by the ignition patches: true when this ignition should sputter out.</summary>
        public static bool Sputter()
        {
            float p = SputterChance;
            if (p <= 0f) return false;
            if (_rng == null) _rng = new System.Random(Environment.TickCount ^ System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (p < 1f && _rng.NextDouble() >= p) return false;
            Sputtered++;
            return true;
        }

        /// <summary>Per-frame tick from Main.Update.</summary>
        public static void Tick(CoreScaleConfig s)
        {
            if (s == null || !s.EnableFireBudget)
            {
                SputterChance = 0f;
                return;
            }
            var world = MapBox.instance;
            float dt = Time.unscaledDeltaTime;
            if (world == null || SmoothLoader.isLoading() || dt <= 0f) return;
            _frameMs = Mathf.Lerp(_frameMs, dt * 1000f, 0.05f);
            if (Config.paused) return;

            _countTimer += dt;
            _rainTimer += dt;
            if (_countTimer < 0.25f) return;
            _countTimer = 0f;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Check(world, s); }
            finally
            {
                double ms = clock.Elapsed.TotalMilliseconds;
                TotalMs += ms;
                if (ms > WorstMs) WorstMs = ms;
            }
        }

        /// <summary>Real time the budget itself has spent (for Balance Lab).</summary>
        public static double TotalMs { get; private set; }
        public static double WorstMs { get; private set; }

        private static void Check(MapBox world, CoreScaleConfig s)
        {

            int n = CountFires();
            int budget = BudgetFor(s);
            ActiveFires = n;
            Budget = budget;
            if (n > PeakFires) PeakFires = n;

            float start = budget * 0.75f;
            SputterChance = n <= start ? 0f : Mathf.Clamp01((n - start) / budget);
            if (SputterChance > 0f && !_loggedOver)
            {
                _loggedOver = true;
                Debug.Log($"[CoreScale] Fire Budget: {n:N0} tiles burning (budget {budget:N0}); new flames start to sputter out" + (s.FireRainOverBlazes ? " and rain is called over the biggest blazes." : "."));
            }
            else if (n < budget * 0.5f)
            {
                _loggedOver = false;
            }

            if (n > budget * 3) DouseOldest(world, Math.Min(n - budget * 3, 400));

            // no rain while a horde is being thinned or the world is far over its unit budget: rain hits
            // every unit on the tiles it lands on, and on a world packed with fire elementals (hundreds
            // per tile) each drop kills dozens, their fire blood spills new fires and those call more
            // rain, which cost up to 11 s a frame on a 234k-unit world. Sputtering and dousing still work.
            if (s.FireRainOverBlazes && n > budget && _rainTimer >= 3f && !Overcrowded(world, s))
            {
                _rainTimer = 0f;
                int blazes = n > budget * 2 ? 3 : (n > budget * 1.5f ? 2 : 1);
                try { CallRain(world, blazes); } catch { }
            }
        }

        private static bool Overcrowded(MapBox world, CoreScaleConfig s)
        {
            if (PopulationGuard.IsThinning) return true;
            var alive = world.units?.units_only_alive;
            return alive != null && alive.Count > 2L * PopulationGuard.BudgetFor(s);
        }

        // The set enumerates roughly in the order fires were added, so the first ones are the oldest
        private static void DouseOldest(MapBox world, int count)
        {
            if (count <= 0 || !(TilesField?.GetValue(null) is ICollection<WorldTile> set)) return;
            Scratch.Clear();
            foreach (WorldTile t in set)
            {
                if (Scratch.Count >= count) break;
                Scratch.Add(t);
            }
            int done = 0;
            for (int i = 0; i < Scratch.Count; i++)
            {
                try
                {
                    // stopFire directly: burning out this way doesn't roll for a new fire elemental
                    Scratch[i].stopFire();
                    done++;
                }
                catch { }
            }
            Scratch.Clear();
            FiresDoused += done;
        }

        // Rain over the zones with the most burning tiles: a rain cloud for the look, and rain drops on
        // the burning tiles themselves (each drop puts out a 3x3 patch, like the Rain power)
        private static void CallRain(MapBox world, int blazes)
        {
            int[] fires = WorldBehaviourActionFire.getFires();
            var calc = world.zone_calculator;
            if (fires == null || calc == null) return;
            float now = Time.unscaledTime;

            var picked = new List<int>(blazes);
            for (int b = 0; b < blazes; b++)
            {
                int best = -1, bestN = 5; // a few burning tiles aren't a blaze
                for (int i = 0; i < fires.Length; i++)
                {
                    int f = fires[i];
                    if (f <= bestN || picked.Contains(i)) continue;
                    if (ZoneRainedAt.TryGetValue(i, out float at) && now - at < 12f) continue;
                    best = i;
                    bestN = f;
                }
                if (best < 0) break;
                picked.Add(best);
            }

            for (int p = 0; p < picked.Count; p++)
            {
                TileZone zone = calc.getZoneByID(picked[p]);
                if (zone == null) continue;
                ZoneRainedAt[picked[p]] = now;
                int drops = RainOnZone(world, zone, 0);
                if (zone.neighbours != null)
                {
                    for (int z = 0; z < zone.neighbours.Length && drops < 160; z++)
                    {
                        TileZone nz = zone.neighbours[z];
                        if (nz == null || WorldBehaviourActionFire.countFires(nz) == 0) continue;
                        ZoneRainedAt[nz.id] = now;
                        drops = RainOnZone(world, nz, drops);
                    }
                }
                // a rain cloud for the look, a little upwind (clouds drift east), gone again in a while
                // like the ones a rain plot summons, so it doesn't rain across half the map
                WorldTile center = zone.centerTile;
                WorldTile from = center != null ? world.GetTile(Math.Max(0, center.x - 8), center.y) ?? center : null;
                if (from != null)
                {
                    try
                    {
                        if (EffectsLibrary.spawn("fx_cloud", from, "cloud_rain", null, 0f, -1f, -1f, null) is Cloud cloud)
                            cloud.setLifespan(20f + (float)(_rng?.NextDouble() ?? 0.5) * 20f);
                    }
                    catch { }
                }
                RainsCalled++;
            }
            if (ZoneRainedAt.Count > 4096) ZoneRainedAt.Clear();
        }

        private static int RainOnZone(MapBox world, TileZone zone, int drops)
        {
            WorldTile[] tiles = zone.tiles;
            if (tiles == null || world.drop_manager == null) return drops;
            if (_rng == null) _rng = new System.Random(Environment.TickCount);
            for (int i = 0; i < tiles.Length && drops < 160; i++)
            {
                WorldTile t = tiles[i];
                if (t == null || !t.isOnFire()) continue;
                // a drop puts out a 3x3 patch, so not every burning tile needs its own
                if (_rng.NextDouble() > 0.55) continue;
                try
                {
                    world.drop_manager.spawn(t, "rain", 10f, -1f, -1L);
                    drops++;
                }
                catch { }
            }
            return drops;
        }
    }

    /// <summary>Flames spreading on their own (and lava, heat) sputter out while the world is over its fire budget.</summary>
    [HarmonyPatch(typeof(WorldTile), "startFire")]
    public static class FireIgnitionPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(WorldTile __instance, bool pForce, ref bool __result)
        {
            // forced fire (god powers, dragons, napalm, bombs) always burns
            if (pForce || !FireBudget.Active) return true;
            try
            {
                TileTypeBase type = __instance.Type;
                // the game says no to these on its own; an explodable tile still explodes
                if (type == null || !type.burnable || type.explodable || __instance.isOnFire()) return true;
            }
            catch { return true; }
            if (!FireBudget.Sputter()) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>A fire elemental's burning feet sputter out too: its step doesn't set the ground alight.</summary>
    [HarmonyPatch(typeof(ActionLibrary), nameof(ActionLibrary.burningFeetEffect))]
    public static class BurningFeetPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(ref bool __result)
        {
            if (!FireBudget.Active || !FireBudget.Sputter()) return true;
            __result = false;
            return false;
        }
    }
}
