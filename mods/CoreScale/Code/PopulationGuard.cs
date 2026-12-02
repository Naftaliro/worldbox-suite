using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Keeps wild monsters from swallowing a world.
    ///
    /// WorldBox's soulborne species (demons, fire elementals, ...) give birth every time they
    /// attack anything with a soul, and wild ones have no city and no population trait, so nothing
    /// ever caps them. Left at hyper speed for a few hours a 16x4 world reached 234k units and the
    /// game stopped responding. Two steps, both only for wild units:
    ///  1. Prevent: a wild, non-sapient subspecies past 1000 units with no population limit gets the
    ///     game's own "population_large" trait, so the game itself stops its births at 1000.
    ///  2. Cure: when the world is over its unit budget (scaled to map size), or one wild species is
    ///     over its cap, the excess of the most crowded wild species is removed a few hundred units
    ///     per frame, so there's no hitch.
    /// Never touched: anything in a kingdom with a civilization, city members, armies, kings and
    /// leaders, favorites, boats, sapient species, units inside boats or buildings, and anything
    /// created in the last few real minutes (so units the player just spawned are safe).
    /// </summary>
    public static class PopulationGuard
    {
        private const string CapTrait = "population_large";
        private const int CapTraitLimit = 1000;

        public static int TotalRemoved { get; private set; }
        public static int SubspeciesCapped { get; private set; }
        public static int LastBudget { get; private set; }
        public static float LastRunEndedAt { get; private set; } = -999f;

        /// <summary>True while a thinning run is in progress (frames are slow on purpose).</summary>
        public static bool IsThinning => _removalQueue.Count > 0;

        private static int CountAlive(List<Actor> alive)
        {
            int n = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor a = alive[i];
                if (a != null && a.isAlive()) n++;
            }
            return n;
        }

        private static readonly Queue<Actor> _removalQueue = new Queue<Actor>(1024);
        private static readonly List<KeyValuePair<float, double>> _timeSamples = new List<KeyValuePair<float, double>>(64);
        private static float _scanTimer;
        private static int _removedThisRun;
        private static string _runSummary = "";
        private static bool _running;

        /// <summary>Called when a world finishes loading: drop anything queued for the old one.</summary>
        public static void OnWorldLoaded()
        {
            _removalQueue.Clear();
            _timeSamples.Clear();
            _scanTimer = 0f;
            _running = false;
            _removedThisRun = 0;
            LastRunEndedAt = -999f;
        }

        /// <summary>Right after a world loads, before its first simulation tick: a world far over its
        /// budget (a save made without the guard, overrun by a horde) is thinned at once, while the
        /// loading screen is still up. Left to the running game, a 234k-unit horde fought on for ~45 s
        /// of 10-16 s frames before the per-frame thinning was through (most of it the horde's own
        /// fire attacks landing on tiles with hundreds of units); this way it's a few seconds more
        /// loading. Same rules as the running guard: only wild units, oldest of each species kept.</summary>
        public static void ThinOnLoad(CoreScaleConfig settings)
        {
            if (settings == null || !settings.EnablePopulationGuard) return;
            var world = MapBox.instance;
            var alive = world?.units?.units_only_alive;
            if (alive == null) return;
            int budget = BudgetFor(settings);
            if (CountAlive(alive) <= budget + budget / 2) return; // a little over: the running guard handles it smoothly
            var clock = System.Diagnostics.Stopwatch.StartNew();
            RecordTime(world);
            Scan(world, settings, Mathf.Max(0.5f, settings.PopulationGuardIntervalSeconds));
            int done = 0;
            while (_removalQueue.Count > 0)
            {
                Actor a = _removalQueue.Dequeue();
                if (!IsWild(a)) continue;
                try
                {
                    a.cancelAllBeh();
                    a.dieAndDestroy(AttackType.None);
                    done++;
                }
                catch { }
            }
            _removedThisRun = 0;
            _running = false;
            _scanTimer = 0f;
            TotalRemoved += done;
            LastRunEndedAt = Time.unscaledTime;
            if (done > 0) Debug.Log($"[CoreScale] Population Guard: removed {done:N0} wild units while the world loaded ({_runSummary}) in {clock.Elapsed.TotalSeconds:0.0} s.");
        }

        /// <summary>Per-frame tick from Main.Update.</summary>
        public static void Tick(CoreScaleConfig settings)
        {
            if (settings == null) return;
            var world = MapBox.instance;
            if (world?.units?.units_only_alive == null || Config.paused) return;
            bool guard = settings.EnablePopulationGuard;
            if (!guard) _removalQueue.Clear();

            RecordTime(world);
            if (guard) DrainQueue(settings);

            _scanTimer += Time.unscaledDeltaTime;
            float interval = Mathf.Max(0.5f, settings.PopulationGuardIntervalSeconds);
            if (_scanTimer < interval) return;
            _scanTimer = 0f;
            // the carrying capacity works on its own, with or without the guard
            if (guard && _removalQueue.Count == 0) Scan(world, settings, interval);
            else UpdateCapacity(world, settings, interval);
        }

        // Wild units per species for the carrying capacity: everything outside a civilization whose
        // subspecies isn't sapient (favorites and leaders included: they still take up room)
        private static Dictionary<string, int> WildCensus(List<Actor> alive, out int wildTotal)
        {
            var bySpecies = new Dictionary<string, int>();
            var sapient = new Dictionary<Subspecies, bool>();
            wildTotal = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor a = alive[i];
                if (a == null || !a.isAlive() || a.asset == null || a.asset.is_boat || a.subspecies == null) continue;
                if (a.kingdom != null && a.kingdom.isCiv()) continue;
                if (!sapient.TryGetValue(a.subspecies, out bool isSapient))
                {
                    isSapient = a.subspecies.isSapient();
                    sapient[a.subspecies] = isSapient;
                }
                if (isSapient) continue;
                string id = a.subspecies.species_id ?? a.asset.id ?? "";
                bySpecies.TryGetValue(id, out int n);
                bySpecies[id] = n + 1;
                wildTotal++;
            }
            return bySpecies;
        }

        private static void UpdateCapacity(MapBox world, CoreScaleConfig settings, float interval)
        {
            if (!settings.EnableCarryingCapacity) { CarryingCapacity.UpdateCensus(settings, null, 0, 0, interval); return; }
            var census = WildCensus(world.units.units_only_alive, out int wildTotal);
            CarryingCapacity.UpdateCensus(settings, census, wildTotal, BudgetFor(settings), interval);
        }

        // (real time, world time) pairs, so "created in the last N real seconds" works at any speed
        private static void RecordTime(MapBox world)
        {
            float now = Time.unscaledTime;
            if (_timeSamples.Count > 0 && now - _timeSamples[_timeSamples.Count - 1].Key < 1f) return;
            _timeSamples.Add(new KeyValuePair<float, double>(now, world.getCurWorldTime()));
            while (_timeSamples.Count > 2 && now - _timeSamples[1].Key > 3600f) _timeSamples.RemoveAt(0);
        }

        // World time at (now - grace) real seconds. Units created after it are protected.
        private static double ProtectedSince(float graceSeconds)
        {
            if (_timeSamples.Count == 0) return double.MaxValue;
            float cutoff = Time.unscaledTime - Mathf.Max(0f, graceSeconds);
            // first sample is the load (or guard start): everything older than that counts as old
            double since = _timeSamples[0].Value;
            for (int i = 0; i < _timeSamples.Count; i++)
            {
                if (_timeSamples[i].Key <= cutoff) since = _timeSamples[i].Value;
                else break;
            }
            return since;
        }

        public static int BudgetFor(CoreScaleConfig settings)
        {
            long tiles = (long)Math.Max(0, MapBox.width) * Math.Max(0, MapBox.height);
            long scaled = tiles * Math.Max(1, settings.PopulationGuardUnitsPer1000Tiles) / 1000;
            long budget = Math.Max(settings.PopulationGuardMinTotalUnits, scaled);
            // Performance Safety shrinks the budget while the world can't keep up
            return (int)Math.Min(int.MaxValue, Math.Max(1000L, (long)(budget * PerformanceSafety.BudgetFactor)));
        }

        private static bool IsWild(Actor a)
        {
            if (a == null || !a.isAlive() || a.asset == null || a.data == null) return false;
            if (a.asset.is_boat || a.asset.civ) return false;
            if (a.isFavorite() || a.isKing() || a.isCityLeader()) return false;
            if (a.hasCity() || a.army != null || a.is_inside_boat || a.isInsideSomething()) return false;
            if (a.kingdom != null && a.kingdom.isCiv()) return false;
            if (a.isSapient()) return false;
            return true;
        }

        private static void Scan(MapBox world, CoreScaleConfig settings, float interval)
        {
            var alive = world.units.units_only_alive;
            UpdateCapacity(world, settings, interval);
            // units_only_alive still lists units destroyed this frame or the last; counting them made a
            // second pass right after a big cull think the world was still over budget and cut every
            // wild species down to its minimum
            int total = CountAlive(alive);
            int budget = BudgetFor(settings);
            LastBudget = budget;
            int hardCap = Math.Max(50, settings.WildSpeciesHardCap);
            double protectedSince = ProtectedSince(settings.PopulationGuardGraceSeconds);

            // Wild units per species (asset id) and per subspecies, oldest first within a species
            var bySpecies = new Dictionary<string, List<Actor>>();
            var bySubspecies = new Dictionary<Subspecies, int>();
            int wildTotal = 0;
            for (int i = 0; i < alive.Count; i++)
            {
                Actor a = alive[i];
                if (!IsWild(a)) continue;
                wildTotal++;
                if (a.subspecies != null)
                {
                    bySubspecies.TryGetValue(a.subspecies, out int n);
                    bySubspecies[a.subspecies] = n + 1;
                }
                if (a.data.created_time > protectedSince) continue;
                string id = a.asset.id ?? "";
                if (!bySpecies.TryGetValue(id, out var list))
                {
                    list = new List<Actor>(256);
                    bySpecies[id] = list;
                }
                list.Add(a);
            }

            // 1. Prevent: let the game's own population limit stop runaway wild births
            int cappedNow = 0;
            // The carrying capacity already holds births back (softly, and without changing the save), so the
            // permanent trait is only the fallback for players who turned the capacity off
            if (settings.CapRunawayWildSpecies && !settings.EnableCarryingCapacity)
            {
                foreach (var kv in bySubspecies)
                {
                    Subspecies s = kv.Key;
                    if (kv.Value <= CapTraitLimit) continue;
                    try
                    {
                        if (s == null || s.isSapient() || s.hasPopulationLimit()) continue;
                        if (s.addTrait(CapTrait, false)) cappedNow++;
                    }
                    catch { }
                }
                SubspeciesCapped += cappedNow;
            }

            // 2. Cure: how many wild units each species has to lose
            var excess = new Dictionary<string, int>();
            var capacity = CarryingCapacity.Capacity;
            float multiple = settings.EnableCarryingCapacity ? settings.ThinAboveCapacityMultiple : 0f;
            int keepMin = Math.Max(25, settings.WildSpeciesKeepAtLeast);
            foreach (var kv in bySpecies)
            {
                // A species far over what its habitat feeds (a world loaded with a horde, or births that
                // were already under way) is brought back to a multiple of its capacity instead of
                // waiting decades for natural deaths
                int cap = hardCap;
                if (multiple >= 1f && capacity.TryGetValue(kv.Key, out int k) && k > 0)
                    cap = Math.Min(hardCap, Math.Max(keepMin, (int)(k * multiple)));
                int over = kv.Value.Count - cap;
                if (over > 0) excess[kv.Key] = over;
            }
            int alreadyGoing = 0;
            foreach (var v in excess.Values) alreadyGoing += v;
            int overBudget = total - alreadyGoing - budget;
            if (overBudget > 0)
            {
                // take the rest from the most crowded wild species, keeping a small herd of each
                var order = new List<KeyValuePair<string, List<Actor>>>(bySpecies);
                order.Sort((x, y) => y.Value.Count.CompareTo(x.Value.Count));
                int keep = Math.Max(25, settings.WildSpeciesKeepAtLeast);
                bool any = true;
                while (overBudget > 0 && any)
                {
                    any = false;
                    for (int i = 0; i < order.Count && overBudget > 0; i++)
                    {
                        string id = order[i].Key;
                        int have = order[i].Value.Count - (excess.TryGetValue(id, out int e) ? e : 0);
                        if (have <= keep) continue;
                        // trim in slices so the load is spread across the crowded species
                        int take = Math.Min(overBudget, Math.Max(1, Math.Min(have - keep, (have - keep + 1) / 2)));
                        excess[id] = (excess.TryGetValue(id, out int cur) ? cur : 0) + take;
                        overBudget -= take;
                        any = true;
                    }
                }
            }

            int queued = 0;
            var parts = new List<string>();
            foreach (var kv in excess)
            {
                if (kv.Value <= 0 || !bySpecies.TryGetValue(kv.Key, out var list)) continue;
                // newest first, so the oldest of each species (the ones the world grew up with) stay
                list.Sort((x, y) => y.data.created_time.CompareTo(x.data.created_time));
                int n = Math.Min(kv.Value, list.Count);
                for (int i = 0; i < n; i++) _removalQueue.Enqueue(list[i]);
                queued += n;
                parts.Add($"{kv.Key} {list.Count:N0}->{list.Count - n:N0}");
            }

            if (queued > 0)
            {
                _running = true;
                _removedThisRun = 0;
                _runSummary = string.Join(", ", parts);
                Debug.Log($"[CoreScale] Population Guard: {total:N0} units (budget {budget:N0}, {wildTotal:N0} wild); thinning {queued:N0} wild: {_runSummary}" + (cappedNow > 0 ? $"; capped births of {cappedNow} wild subspecies" : ""));
            }
            else if (cappedNow > 0)
            {
                Debug.Log($"[CoreScale] Population Guard: capped births of {cappedNow} runaway wild subspecies at {CapTraitLimit} (game trait {CapTrait}).");
            }
        }

        private static void DrainQueue(CoreScaleConfig settings)
        {
            if (_removalQueue.Count == 0) return;
            // At least the configured count, then keep going within a time budget. A world drowning in
            // units already takes hundreds of ms per frame; it gets up to a quarter of that, so it
            // recovers in seconds instead of minutes.
            int atLeast = Mathf.Clamp(settings.PopulationGuardRemovalsPerFrame, 10, 5000);
            float frameMs = Time.unscaledDeltaTime * 1000f;
            float budgetMs = Mathf.Clamp(Mathf.Max(settings.PopulationGuardFrameBudgetMs, frameMs * 0.25f), 1f, 250f);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int done = 0;
            while (_removalQueue.Count > 0 && done < 50000 && (done < atLeast || clock.Elapsed.TotalMilliseconds < budgetMs))
            {
                Actor a = _removalQueue.Dequeue();
                // re-check: it may have joined a kingdom, been favorited or died since the scan
                if (!IsWild(a)) continue;
                try
                {
                    a.cancelAllBeh();
                    a.dieAndDestroy(AttackType.None);
                    done++;
                }
                catch { }
            }
            _removedThisRun += done;
            TotalRemoved += done;
            if (_removalQueue.Count == 0 && _running)
            {
                _running = false;
                // give the game a full interval to clear out the dead before the next check
                _scanTimer = 0f;
                LastRunEndedAt = Time.unscaledTime;
                var list = MapBox.instance?.units?.units_only_alive;
                int left = list != null ? CountAlive(list) : 0;
                Debug.Log($"[CoreScale] Population Guard: removed {_removedThisRun:N0} wild units ({_runSummary}); {left:N0} units now.");
            }
        }
    }
}
