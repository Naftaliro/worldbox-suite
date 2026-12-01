using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace GrandWarfare
{
    /// <summary>
    /// Flamewardens: kingdoms learn to fight fire.
    ///
    /// Every person a kingdom loses to fire (burned to death, or killed by a fire elemental or a demon)
    /// adds to its grief, and so does each of its cities that catches fire badly. Grief fades over a
    /// few decades. A kingdom that keeps losing to fire crosses a threshold and announces it once: "The
    /// kingdom of X trains Flamewardens". From then on, a few of its warriors at a time who are fighting
    /// near fire or on infernal land are trained: they get the game's own fire_proof trait. It's slow on
    /// purpose, so a kingdom adapts over years instead of turning immune overnight, and a fire elemental
    /// horde stays a real threat to everyone else.
    ///
    /// Once the fire is long gone (grief well below the threshold and decades after it began) the order
    /// stands down and its trained warriors lose the trait again. Keeping it forever would leave whole
    /// realms immune to dragons and napalm for good after one bad century; standing down keeps
    /// it a readable answer to a threat that's there. Babies who inherited fire_proof the game's
    /// own way keep it.
    ///
    /// Vengeance: a kingdom whose city burned hunts fire creatures with extra fury for a while
    /// (VengeanceDamageBonus more damage from its people to fire elementals and demons).
    ///
    /// Grief and vengeance live in the kingdom's own save data, the trained mark in each warrior's, so a
    /// reloaded world carries on where it was. Demon and fire elemental kingdoms never train.
    /// </summary>
    public static class Flamewardens
    {
        private const string FireProof = "fire_proof";
        private const string GriefKey = "gw_fire_grief";
        private const string TrainingKey = "gw_flamewardens_since";
        private const string VengeanceKey = "gw_fire_vengeance_until";
        private const string TrainedFlag = "gw_flamewarden";
        private const float WorldSecondsPerYear = 60f;
        private const float GriefHalfLifeYears = 25f;
        private const float CityBurnGrief = 5f;
        private const int CityBurnFires = 10;
        private const float CityBurnCooldownYears = 8f;
        private const float StandDownYears = 40f;

        public static int KingdomsTraining { get; private set; }
        public static int KingdomsAdopted { get; private set; }
        public static int TotalTrained { get; private set; }
        public static int TotalStoodDown { get; private set; }
        public static int VengeanceHits;
        /// <summary>The most grief any kingdom has carried this session (for Balance Lab).</summary>
        public static float MaxGrief { get; private set; }

        private sealed class State
        {
            public float Grief;
            public double TrainingSince = -1; // world time, -1 = not training
            public double VengeanceUntil = -1;
            public bool Stored; // written into the kingdom's save data at least once
        }

        private static readonly Dictionary<long, State> States = new Dictionary<long, State>();
        private static readonly Dictionary<long, float> Pending = new Dictionary<long, float>();
        private static readonly Dictionary<long, double> CityBurnedAt = new Dictionary<long, double>();
        private static readonly object PendingLock = new object();
        // read by the damage patch on any thread; replaced as a whole
        private static volatile HashSet<long> _vengeful = new HashSet<long>();
        private static float _timer;
        private static double _lastTick = -1;

        public static void ResetWorldState()
        {
            States.Clear();
            CityBurnedAt.Clear();
            lock (PendingLock) Pending.Clear();
            _vengeful = new HashSet<long>();
            _timer = 0f;
            _lastTick = -1;
            KingdomsTraining = 0;
        }

        public static bool IsFireCreature(Actor a)
        {
            string id = a?.asset?.id;
            return id != null && (id.StartsWith("fire_elemental", StringComparison.Ordinal) || id == "demon");
        }

        private static bool IsFireKingdom(Kingdom k)
        {
            string sp = k?.data?.original_actor_asset;
            return sp != null && (sp.StartsWith("fire_elemental", StringComparison.Ordinal) || sp == "demon");
        }

        /// <summary>A person of this kingdom was lost to fire (from the death patches; any thread).</summary>
        public static void NoteLoss(Kingdom k, float weight)
        {
            if (k == null || Main.Settings == null || !Main.Settings.EnableFlamewardens) return;
            long id;
            try
            {
                if (!k.isCiv()) return;
                id = k.id;
            }
            catch { return; }
            lock (PendingLock)
            {
                Pending.TryGetValue(id, out float cur);
                Pending[id] = cur + weight;
            }
        }

        /// <summary>Extra damage for a vengeful kingdom's people hitting a fire creature.</summary>
        public static float VengeanceMultiplier(Actor target, BaseSimObject attacker)
        {
            var vengeful = _vengeful;
            if (vengeful.Count == 0) return 1f;
            if (!(attacker is Actor a) || a.kingdom == null || !vengeful.Contains(a.kingdom.id)) return 1f;
            if (!IsFireCreature(target)) return 1f;
            VengeanceHits++;
            return 1f + Mathf.Clamp(Main.Settings?.VengeanceDamageBonus ?? 0f, 0f, 3f);
        }

        public static void Tick(float dt)
        {
            var settings = Main.Settings;
            var world = MapBox.instance;
            if (settings == null || world?.kingdoms == null) return;
            if (!settings.EnableFlamewardens)
            {
                if (_vengeful.Count > 0) _vengeful = new HashSet<long>();
                KingdomsTraining = 0;
                return;
            }
            _timer += dt;
            if (_timer < 6f) return;
            _timer = 0f;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { Check(world, settings); }
            finally
            {
                double ms = clock.Elapsed.TotalMilliseconds;
                TotalMs += ms;
                if (ms > WorstMs) WorstMs = ms;
            }
        }

        /// <summary>Real time spent on the checks (for Balance Lab).</summary>
        public static double TotalMs { get; private set; }
        public static double WorstMs { get; private set; }

        private static void Check(MapBox world, GrandWarfareConfig settings)
        {
            double now = world.getCurWorldTime();
            float years = _lastTick < 0 || now < _lastTick ? 0f : (float)((now - _lastTick) / WorldSecondsPerYear);
            _lastTick = now;
            float decay = years > 0f ? Mathf.Pow(0.5f, Mathf.Min(years, 200f) / GriefHalfLifeYears) : 1f;

            Dictionary<long, float> pending;
            lock (PendingLock)
            {
                pending = new Dictionary<long, float>(Pending);
                Pending.Clear();
            }

            float threshold = Mathf.Clamp(settings.FlamewardenGriefThreshold, 5f, 500f);
            int perCheck = Mathf.Clamp(settings.FlamewardensPerCheck, 1, 20);
            var vengeful = new HashSet<long>();
            var live = new HashSet<long>();
            int training = 0;

            foreach (Kingdom k in new List<Kingdom>(world.kingdoms))
            {
                if (k == null || !k.isAlive() || !k.isCiv() || IsFireKingdom(k)) continue;
                live.Add(k.id);
                State st = GetState(k);
                st.Grief *= decay;
                if (pending.TryGetValue(k.id, out float lost)) st.Grief += lost;
                if (st.Grief > MaxGrief) MaxGrief = st.Grief;

                if (CitiesBurning(k, now, out City burned))
                {
                    st.Grief += CityBurnGrief;
                    bool wasVengeful = st.VengeanceUntil > now;
                    float vy = Mathf.Clamp(settings.VengeanceYears, 0f, 200f);
                    if (vy > 0f)
                    {
                        st.VengeanceUntil = now + vy * WorldSecondsPerYear;
                        if (!wasVengeful)
                        {
                            Debug.Log($"[GrandWarfare] {k.name}'s city {burned.name} burned: its people hunt fire creatures with vengeance for {vy:0} years.");
                            Companions.TvEvent($"{burned.name} burns", $"{k.name} swears vengeance on the fire", burned.getTile(), 60);
                        }
                    }
                }

                if (st.TrainingSince < 0 && st.Grief >= threshold)
                {
                    st.TrainingSince = now;
                    KingdomsAdopted++;
                    Announce(k);
                }
                else if (st.TrainingSince >= 0 && st.Grief < threshold * 0.25f && now - st.TrainingSince > StandDownYears * WorldSecondsPerYear)
                {
                    st.TrainingSince = -1;
                    StandDown(k);
                }

                if (st.TrainingSince >= 0)
                {
                    training++;
                    // deeper grief trains a little faster
                    Train(k, perCheck + (int)Mathf.Clamp(st.Grief / threshold - 1f, 0f, 3f));
                }
                if (st.VengeanceUntil > now) vengeful.Add(k.id);
                Persist(k, st);
            }

            // forget kingdoms that fell
            if (States.Count > live.Count)
            {
                var gone = new List<long>();
                foreach (var id in States.Keys) if (!live.Contains(id)) gone.Add(id);
                foreach (var id in gone) States.Remove(id);
            }
            if (CityBurnedAt.Count > 2048) CityBurnedAt.Clear();
            _vengeful = vengeful;
            KingdomsTraining = training;
        }

        private static State GetState(Kingdom k)
        {
            if (States.TryGetValue(k.id, out State st)) return st;
            st = new State();
            try
            {
                k.data.get(GriefKey, out float grief, 0f);
                k.data.get(TrainingKey, out float since, -1f);
                k.data.get(VengeanceKey, out float until, -1f);
                st.Grief = Mathf.Max(0f, grief);
                st.TrainingSince = since;
                st.VengeanceUntil = until;
                st.Stored = st.Grief > 0f || since >= 0f || until >= 0f;
            }
            catch { }
            States[k.id] = st;
            return st;
        }

        private static void Persist(Kingdom k, State st)
        {
            // a kingdom fire never touched keeps a clean save
            if (!st.Stored && st.Grief < 0.01f && st.TrainingSince < 0 && st.VengeanceUntil < 0) return;
            st.Stored = true;
            try
            {
                k.data.set(GriefKey, st.Grief);
                k.data.set(TrainingKey, (float)st.TrainingSince);
                k.data.set(VengeanceKey, (float)st.VengeanceUntil);
            }
            catch { }
        }

        // A city with a real fire in its own zones (the game keeps a fire count per zone)
        private static bool CitiesBurning(Kingdom k, double now, out City burned)
        {
            burned = null;
            if (k.cities == null) return false;
            bool any = false;
            foreach (City c in new List<City>(k.cities))
            {
                if (c?.zones == null || !c.isAlive()) continue;
                int fires = 0;
                for (int i = 0; i < c.zones.Count && fires < CityBurnFires; i++)
                {
                    TileZone z = c.zones[i];
                    if (z != null) fires += WorldBehaviourActionFire.countFires(z);
                }
                if (fires < CityBurnFires) continue;
                if (CityBurnedAt.TryGetValue(c.id, out double at) && now - at < CityBurnCooldownYears * WorldSecondsPerYear) continue;
                CityBurnedAt[c.id] = now;
                if (!any) burned = c;
                any = true;
            }
            return any;
        }

        private static void Announce(Kingdom k)
        {
            string line = $"The kingdom of {k.name} trains Flamewardens";
            Debug.Log($"[GrandWarfare] {line}: it has lost too many to fire.");
            try { WorldTip.showNowTop(line, false); } catch { }
            WorldTile at = null;
            try { at = k.capital != null && k.capital.isAlive() ? k.capital.getTile() : null; } catch { }
            Companions.TvEvent(line, "warriors who fight the fire learn to walk through it", at, 65);
            Companions.Legend("flamewardens", k.name, k.data?.original_actor_asset ?? "", k.name, $"{k.name} lost so many to fire that it began training Flamewardens.");
        }

        // Warriors fighting near fire or on infernal land learn to bear it, a few at a time
        private static void Train(Kingdom k, int count)
        {
            if (count <= 0 || AssetManager.traits == null || !AssetManager.traits.has(FireProof)) return;
            List<Actor> units = k.units;
            if (units == null) return;
            int done = 0;
            for (int i = 0; i < units.Count && done < count; i++)
            {
                Actor a = units[i];
                try
                {
                    if (a == null || !a.isAlive() || a.current_tile == null) continue;
                    if (!a.isWarrior() && a.army == null) continue;
                    if (a.hasTrait(FireProof) || !NearFire(a)) continue;
                    if (!a.addTrait(FireProof, false)) continue;
                    a.data.addFlag(TrainedFlag);
                    done++;
                }
                catch { }
            }
            TotalTrained += done;
        }

        private static bool NearFire(Actor a)
        {
            WorldTile t = a.current_tile;
            if (t.top_type != null && (t.top_type == TopTileLibrary.infernal_low || t.top_type == TopTileLibrary.infernal_high)) return true;
            TileZone z = t.zone;
            if (z == null) return false;
            if (WorldBehaviourActionFire.countFires(z) > 0) return true;
            if (z.neighbours != null)
            {
                for (int i = 0; i < z.neighbours.Length; i++)
                {
                    if (z.neighbours[i] != null && WorldBehaviourActionFire.countFires(z.neighbours[i]) > 0) return true;
                }
            }
            return a.has_attack_target && a.attack_target is Actor target && IsFireCreature(target);
        }

        // The threat is long gone: the order disbands and its warriors lose their training
        private static void StandDown(Kingdom k)
        {
            int n = 0;
            List<Actor> units = k.units;
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    Actor a = units[i];
                    try
                    {
                        if (a?.data == null || !a.data.hasFlag(TrainedFlag)) continue;
                        a.data.removeFlag(TrainedFlag);
                        if (a.hasTrait(FireProof)) a.removeTrait(FireProof);
                        n++;
                    }
                    catch { }
                }
            }
            TotalStoodDown += n;
            Debug.Log($"[GrandWarfare] The fire is long gone: {k.name}'s Flamewardens stand down ({n} warriors).");
        }
    }

    /// <summary>Deaths and damage that feed the Flamewardens.</summary>
    [HarmonyPatch(typeof(Actor))]
    public static class FlamewardenPatches
    {
        // burned to death
        [HarmonyPrefix]
        [HarmonyPatch("die")]
        private static void DiePrefix(Actor __instance, AttackType pType)
        {
            if (pType != AttackType.Fire) return;
            try
            {
                if (__instance.kingdom != null && !Flamewardens.IsFireCreature(__instance)) Flamewardens.NoteLoss(__instance.kingdom, 1f);
            }
            catch { }
        }

        // killed by a fire elemental or a demon (a burning death is counted above)
        [HarmonyPostfix]
        [HarmonyPatch("newKillAction")]
        private static void KillPostfix(Actor __instance, Kingdom pPrevKingdom, AttackType pAttackType)
        {
            if (pAttackType == AttackType.Fire || pPrevKingdom == null) return;
            try
            {
                if (Flamewardens.IsFireCreature(__instance)) Flamewardens.NoteLoss(pPrevKingdom, 1f);
            }
            catch { }
        }

        [HarmonyPrefix]
        [HarmonyPatch("getHit")]
        private static void GetHitPrefix(Actor __instance, ref float pDamage, BaseSimObject pAttacker)
        {
            if (pAttacker == null) return;
            try { pDamage *= Flamewardens.VengeanceMultiplier(__instance, pAttacker); }
            catch { }
        }
    }
}
