using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ApexFactions
{
    /// <summary>
    /// The Order of White Mages, a Living Kingdoms order that answers when the infernal comes.
    ///
    /// Every few seconds the order looks at where fire elementals and demons are (wild ones, and those of
    /// kingdoms at war with the city's kingdom), bucketed into a coarse grid, and how much of each city
    /// is on fire (the game keeps a fire count per zone). A city with enough of them around it is
    /// seriously threatened, and a small band of white mages appears at the edge of town, warded
    /// against fire, and goes for the nearest infernal creature. They keep hunting while there is
    /// anything infernal near them; when the threat is gone for a while they leave the order's
    /// service and are ordinary white mages again.
    ///
    /// They are wild white mages, so the existing Living Kingdoms rules apply to them: a mage who has
    /// slain enough (SolitaryAscensionKills) and walks onto free land may found a white mage realm of
    /// its own. Limits: one band at a time, a cooldown for each kingdom and for the world, and a cap on
    /// how many of the order serve at once. Demon kingdoms (and white mage realms, which answer for
    /// themselves) are never helped.
    /// </summary>
    public static class WhiteMageOrder
    {
        private const string MageId = "white_mage";
        private const string OrderFlag = "apex_white_order";
        private const float WorldSecondsPerYear = 60f;
        private const int Cell = 16;
        private const float ThreatRadius = 28f;
        private const float HuntRadius = 60f;
        private const float DutyEndsAfterYears = 10f;

        private static readonly string[] Infernal =
            { "fire_elemental", "fire_elemental_horse", "fire_elemental_snake", "fire_elemental_blob", "fire_elemental_slug", "demon" };

        public static int BandsCalled { get; private set; }
        public static int MagesCalled { get; private set; }
        public static int MagesAlive { get; private set; }
        public static int InfernalsSlain;

        private static readonly Dictionary<long, double> KingdomCalledAt = new Dictionary<long, double>();
        private static readonly Dictionary<long, double> MageLastSawThreat = new Dictionary<long, double>();
        private static readonly Dictionary<long, List<Actor>> Grid = new Dictionary<long, List<Actor>>();
        private static double _worldCalledAt = double.MinValue;
        private static float _scanTimer, _huntTimer;

        public static void ResetWorldState()
        {
            KingdomCalledAt.Clear();
            MageLastSawThreat.Clear();
            Grid.Clear();
            _worldCalledAt = double.MinValue;
            _scanTimer = 0f;
            _huntTimer = 0f;
            MagesAlive = 0;
        }

        public static bool IsInfernal(Actor a)
        {
            string id = a?.asset?.id;
            return id != null && (id.StartsWith("fire_elemental", StringComparison.Ordinal) || id == "demon");
        }

        public static bool IsOrderMage(Actor a)
        {
            try { return a?.data != null && a.data.hasFlag(OrderFlag); } catch { return false; }
        }

        public static void Tick(float dt)
        {
            var settings = Main.Settings;
            var world = MapBox.instance;
            if (settings == null || world == null || !settings.EnableWhiteMageOrder) return;
            _scanTimer += dt;
            _huntTimer += dt;
            if (_scanTimer < 5f && _huntTimer < 2f) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (_scanTimer >= 5f)
            {
                _scanTimer = 0f;
                BuildGrid();
                try { CallIfThreatened(world, settings); } catch (Exception e) { Debug.LogWarning($"[ApexFactions] White mage order skipped a scan: {e.Message}"); }
            }
            if (_huntTimer >= 2f)
            {
                _huntTimer = 0f;
                try { Hunt(world); } catch { }
            }
            double ms = clock.Elapsed.TotalMilliseconds;
            TotalMs += ms;
            if (ms > WorstMs) WorstMs = ms;
        }

        /// <summary>Real time the order has spent (for Balance Lab).</summary>
        public static double TotalMs { get; private set; }
        public static double WorstMs { get; private set; }

        private static long Key(int cx, int cy) => ((long)cx << 32) | (uint)cy;

        // Every living fire elemental and demon, bucketed into 16x16-tile cells
        private static void BuildGrid()
        {
            Grid.Clear();
            var lib = AssetManager.actor_library;
            if (lib == null) return;
            // variants made by cloning an asset may share one unit set: count each set once
            var sets = new HashSet<object>();
            for (int i = 0; i < Infernal.Length; i++)
            {
                ActorAsset asset = lib.get(Infernal[i]);
                if (asset?.units == null || !sets.Add(asset.units)) continue;
                int seen = 0;
                foreach (Actor u in asset.units)
                {
                    // a world drowning in a horde is the population guard's job; a sample is plenty here
                    if (++seen > 4000) break;
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    long key = Key(u.current_tile.x / Cell, u.current_tile.y / Cell);
                    if (!Grid.TryGetValue(key, out var list)) { list = new List<Actor>(8); Grid[key] = list; }
                    list.Add(u);
                }
            }
        }

        // Infernal creatures within the radius that threaten this kingdom: wild ones, or ones of a kingdom at
        // war with it. Without a kingdom (a hunting mage) only wild ones: the order doesn't raid demon cities.
        private static int CountThreats(WorldTile at, float radius, Kingdom k, ref Actor nearest)
        {
            int r = Mathf.CeilToInt(radius / Cell);
            int cx = at.x / Cell, cy = at.y / Cell;
            float radSq = radius * radius, best = float.MaxValue;
            int n = 0;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (!Grid.TryGetValue(Key(cx + dx, cy + dy), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Actor u = list[i];
                        if (u == null || !u.isAlive() || u.current_tile == null) continue;
                        if (u.kingdom != null && u.kingdom.isCiv())
                        {
                            if (k == null || u.kingdom == k) continue;
                            bool enemy;
                            try { enemy = u.kingdom.isEnemy(k); } catch { enemy = false; }
                            if (!enemy) continue;
                        }
                        float ddx = u.current_tile.x - at.x, ddy = u.current_tile.y - at.y;
                        float d = ddx * ddx + ddy * ddy;
                        if (d > radSq) continue;
                        n++;
                        if (d < best) { best = d; nearest = u; }
                    }
                }
            return n;
        }

        private static void CallIfThreatened(MapBox world, ApexFactionsConfig s)
        {
            if (Grid.Count == 0 || world.kingdoms == null) return;
            double now = world.getCurWorldTime();
            if (now - _worldCalledAt < Mathf.Clamp(s.WhiteMageWorldCooldownYears, 0f, 500f) * WorldSecondsPerYear) return;
            int band = Mathf.Clamp(s.WhiteMageBandSize, 1, 12);
            if (CountServing() + band > Mathf.Clamp(s.WhiteMageMaxServing, 1, 200)) return;
            if (AssetManager.actor_library?.get(MageId) == null) return;
            int needed = Mathf.Clamp(s.WhiteMageThreat, 2, 500);
            float kingdomCooldown = Mathf.Clamp(s.WhiteMageKingdomCooldownYears, 0f, 1000f) * WorldSecondsPerYear;

            City bestCity = null;
            Actor bestTarget = null;
            float bestThreat = 0f;
            foreach (Kingdom k in new List<Kingdom>(world.kingdoms))
            {
                if (k == null || !k.isAlive() || !k.isCiv() || k.cities == null) continue;
                string sp = k.data?.original_actor_asset;
                if (sp == MageId || sp == "demon" || (sp != null && sp.StartsWith("fire_elemental", StringComparison.Ordinal))) continue;
                if (KingdomCalledAt.TryGetValue(k.id, out double at) && now - at < kingdomCooldown) continue;
                foreach (City c in new List<City>(k.cities))
                {
                    if (c == null || !c.isAlive()) continue;
                    WorldTile ct = c.getTile();
                    if (ct == null) continue;
                    Actor nearest = null;
                    int creatures = CountThreats(ct, ThreatRadius, k, ref nearest);
                    if (nearest == null) continue; // fire alone is the Fire Budget's business; the order fights creatures
                    int fires = 0;
                    if (c.zones != null)
                        for (int i = 0; i < c.zones.Count; i++) if (c.zones[i] != null) fires += WorldBehaviourActionFire.countFires(c.zones[i]);
                    float threat = creatures + fires / 8f;
                    if (threat >= needed && threat > bestThreat)
                    {
                        bestThreat = threat;
                        bestCity = c;
                        bestTarget = nearest;
                    }
                }
            }
            if (bestCity == null) return;
            Summon(world, bestCity, bestTarget, band, now, Mathf.RoundToInt(bestThreat));
        }

        private static int CountServing()
        {
            int n = 0;
            var units = AssetManager.actor_library?.get(MageId)?.units;
            if (units != null)
                foreach (Actor u in units)
                    if (u != null && u.isAlive() && IsOrderMage(u)) n++;
            MagesAlive = n;
            return n;
        }

        private static void Summon(MapBox world, City city, Actor target, int band, double now, int threat)
        {
            Kingdom k = city.kingdom;
            WorldTile ct = city.getTile();
            WorldTile tt = target.current_tile ?? ct;
            // at the edge of town, on the side the fire comes from
            WorldTile spot = world.GetTile(ct.x + (tt.x - ct.x) / 3, ct.y + (tt.y - ct.y) / 3);
            if (!Walkable(spot)) spot = ct;
            if (!Walkable(spot)) return;

            var mages = new List<Actor>(band);
            for (int i = 0; i < band; i++)
            {
                WorldTile t = world.GetTile(spot.x + (i % 3) - 1, spot.y + (i / 3) - 1);
                if (!Walkable(t)) t = spot;
                try
                {
                    Actor m = world.units.spawnNewUnit(MageId, t, true, false, 6f, null, false, true);
                    if (m == null) continue;
                    m.data.addFlag(OrderFlag);
                    // the order comes warded against the flames it fights
                    if (AssetManager.traits != null && AssetManager.traits.has("fire_proof") && !m.hasTrait("fire_proof")) m.addTrait("fire_proof", false);
                    MageLastSawThreat[m.getID()] = now;
                    mages.Add(m);
                }
                catch { }
            }
            if (mages.Count == 0) return;
            for (int i = 0; i < mages.Count; i++) SetOn(mages[i], target);

            BandsCalled++;
            MagesCalled += mages.Count;
            MagesAlive += mages.Count;
            _worldCalledAt = now;
            if (k != null) KingdomCalledAt[k.id] = now;

            string kname = k?.name ?? city.name;
            string line = $"The Order of White Mages answers {kname}'s call: {mages.Count} mages ride against the fire at {city.name}";
            Debug.Log($"[ApexFactions] {line} (threat {threat}).");
            try { WorldTip.showNowTop(line, false); } catch { }
            Tv($"White mages answer {kname}'s call", $"{mages.Count} mages against the fire at {city.name}", ct.x, ct.y, 70);
            Legend("white_mage_order", "Order of White Mages", "White mage", kname, $"The Order of White Mages answered {kname}'s call and fought the infernal fire at {city.name}.");
        }

        private static bool Walkable(WorldTile t) => t?.Type != null && t.Type.ground && !t.Type.liquid && !t.Type.lava;

        private static void SetOn(Actor mage, Actor target)
        {
            if (mage == null || target == null || !target.isAlive()) return;
            try
            {
                mage.addAggro(target);
                mage.setAttackTarget(target);
                if (target.current_tile != null && mage.current_tile != null)
                {
                    int dx = target.current_tile.x - mage.current_tile.x, dy = target.current_tile.y - mage.current_tile.y;
                    if (dx * dx + dy * dy > 64) mage.goTo(target.current_tile);
                }
            }
            catch { }
        }

        // Keep every serving mage on the nearest infernal creature; let it go once the threat is gone for a while
        private static void Hunt(MapBox world)
        {
            var units = AssetManager.actor_library?.get(MageId)?.units;
            if (units == null || units.Count == 0) { MagesAlive = 0; return; }
            double now = world.getCurWorldTime();
            var serving = new List<Actor>();
            foreach (Actor u in units)
                if (u != null && u.isAlive() && IsOrderMage(u)) serving.Add(u);
            MagesAlive = serving.Count;
            for (int i = 0; i < serving.Count; i++)
            {
                Actor m = serving[i];
                long id = m.getID();
                // a mage who founded its own realm (or joined one) serves that realm now
                if (m.kingdom != null && m.kingdom.isCiv()) { Release(m, id); continue; }
                if (m.current_tile == null) continue;
                Actor nearest = null;
                CountThreats(m.current_tile, HuntRadius, null, ref nearest);
                if (nearest != null)
                {
                    MageLastSawThreat[id] = now;
                    bool busy = m.has_attack_target && m.attack_target != null && m.attack_target.isAlive();
                    if (!busy) SetOn(m, nearest);
                }
                else if (!MageLastSawThreat.TryGetValue(id, out double seen) || now - seen > DutyEndsAfterYears * WorldSecondsPerYear)
                {
                    Release(m, id);
                }
            }
        }

        private static void Release(Actor m, long id)
        {
            try { m.data.removeFlag(OrderFlag); } catch { }
            MageLastSawThreat.Remove(id);
        }

        // ── Optional links to EraChronicle and VisualPolish (found once by reflection, never required) ──

        private static MethodInfo _legendMethod, _tvMethod;
        private static int _legendTries, _tvTries;
        private static float _legendNext, _tvNext;

        private static MethodInfo Find(string type, string method, ref MethodInfo cache, ref int tries, ref float next)
        {
            if (cache != null) return cache;
            if (tries >= 4 || Time.unscaledTime < next) return null;
            tries++;
            next = Time.unscaledTime + 60f;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try { t = asm.GetType(type, false); } catch { continue; }
                var m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
                if (m != null) { cache = m; break; }
            }
            return cache;
        }

        private static void Legend(string kind, string name, string species, string kingdom, string text)
        {
            try { Find("EraChronicle.Main", "RecordLegendEvent", ref _legendMethod, ref _legendTries, ref _legendNext)?.Invoke(null, new object[] { kind, name, species, kingdom, text }); }
            catch { }
        }

        private static void Tv(string title, string subtitle, float x, float y, int priority)
        {
            try { Find("VisualPolish.WorldTv", "ReportEvent", ref _tvMethod, ref _tvTries, ref _tvNext)?.Invoke(null, new object[] { title, subtitle, x, y, priority }); }
            catch { }
        }
    }

    // Order mages slaying the infernal (counted for the panel and Balance Lab)
    [HarmonyPatch(typeof(Actor), "newKillAction")]
    public static class WhiteMageOrderKillPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Actor __instance, Actor pDeadUnit)
        {
            try
            {
                if (pDeadUnit != null && __instance?.asset?.id == "white_mage" && WhiteMageOrder.IsInfernal(pDeadUnit) && WhiteMageOrder.IsOrderMage(__instance)) WhiteMageOrder.InfernalsSlain++;
            }
            catch { }
        }
    }
}