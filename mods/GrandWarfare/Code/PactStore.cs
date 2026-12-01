using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace GrandWarfare
{
    /// <summary>
    /// Defense pacts live in the save (MapStats.custom_data, key "grandwarfare.pacts"), the way
    /// LivingWorld keeps its world state: a reload keeps every treaty, a new world starts with
    /// none, and pacts never leak from one world into another. Kingdom ids are stable within a save.
    /// </summary>
    public static class PactStore
    {
        public const string CustomDataKey = "grandwarfare.pacts";

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static MapStats _boundStats;

        private static MapStats Stats() => MapBox.instance != null ? MapStatsField?.GetValue(MapBox.instance) as MapStats : null;

        internal static void OnWorldCleared() => _boundStats = null;

        internal static void LoadFromWorld()
        {
            MapStats stats = Stats();
            _boundStats = stats;
            if (stats?.custom_data == null) return;
            try
            {
                stats.custom_data.get(CustomDataKey, out string json, null);
                if (string.IsNullOrEmpty(json)) return;
                var pairs = JsonConvert.DeserializeObject<List<long[]>>(json);
                if (pairs == null) return;
                Main.DefensePacts.Clear();
                int n = 0;
                foreach (long[] p in pairs)
                {
                    if (p == null || p.Length < 2 || p[0] == p[1]) continue;
                    Link(p[0], p[1]);
                    n++;
                }
                if (n > 0) Debug.Log($"[GrandWarfare] Restored {n} defense pact(s) from the save.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] Saved defense pacts unreadable, starting without: {e.Message}");
            }
        }

        internal static void WriteToSave()
        {
            try
            {
                MapStats stats = Stats();
                if (stats == null || !ReferenceEquals(stats, _boundStats)) return;
                var pairs = new List<long[]>();
                foreach (var kv in Main.DefensePacts)
                {
                    if (kv.Value == null) continue;
                    foreach (long other in kv.Value)
                    {
                        if (kv.Key < other) pairs.Add(new[] { kv.Key, other });
                    }
                }
                if (pairs.Count == 0)
                {
                    if (stats.custom_data != null) stats.custom_data.set(CustomDataKey, "");
                    return;
                }
                if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
                stats.custom_data.set(CustomDataKey, JsonConvert.SerializeObject(pairs, Formatting.None));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] Could not store defense pacts in the save: {e.Message}");
            }
        }

        private static void Link(long a, long b)
        {
            if (!Main.DefensePacts.TryGetValue(a, out var sa)) Main.DefensePacts[a] = sa = new HashSet<long>();
            if (!Main.DefensePacts.TryGetValue(b, out var sb)) Main.DefensePacts[b] = sb = new HashSet<long>();
            sa.Add(b);
            sb.Add(a);
        }

        /// <summary>Drops pacts of kingdoms that no longer exist, so the save and the War Room don't count them.</summary>
        internal static void Prune(MapBox world)
        {
            if (world?.kingdoms == null || Main.DefensePacts.Count == 0) return;
            var dead = new List<long>();
            foreach (long id in Main.DefensePacts.Keys)
            {
                Kingdom k = world.kingdoms.get(id);
                if (k == null || !k.isAlive()) dead.Add(id);
            }
            foreach (long id in dead)
            {
                Main.DefensePacts.Remove(id);
                foreach (var set in Main.DefensePacts.Values) set?.Remove(id);
            }
            var empty = new List<long>();
            foreach (var kv in Main.DefensePacts) if (kv.Value == null || kv.Value.Count == 0) empty.Add(kv.Key);
            foreach (long id in empty) Main.DefensePacts.Remove(id);
        }

        public static int PactCount()
        {
            int n = 0;
            foreach (var kv in Main.DefensePacts)
                if (kv.Value != null)
                    foreach (long o in kv.Value)
                        if (kv.Key < o) n++;
            return n;
        }

        // ---------------- choosing who signs ----------------

        private static int PactsOf(Kingdom k) => Main.DefensePacts.TryGetValue(k.id, out var s) && s != null ? s.Count : 0;

        private static bool Linked(Kingdom a, Kingdom b) => Main.DefensePacts.TryGetValue(a.id, out var s) && s != null && s.Contains(b.id);

        private static List<Kingdom> Civs(MapBox world)
        {
            var civs = new List<Kingdom>();
            if (world?.kingdoms == null) return civs;
            foreach (Kingdom k in new List<Kingdom>(world.kingdoms))
            {
                if (k != null && k.isAlive() && k.isCiv()) civs.Add(k);
            }
            return civs;
        }

        private static WorldTile CapitalTile(Kingdom k)
        {
            try
            {
                if (k.capital != null && k.capital.isAlive()) return k.capital.getTile();
                if (k.cities != null)
                    foreach (City c in new List<City>(k.cities))
                        if (c != null && c.isAlive()) return c.getTile();
            }
            catch { }
            return null;
        }

        /// <summary>
        /// The best partner for <paramref name="k"/>: never an enemy or an existing partner; a member
        /// of its own alliance first, then a kingdom it thinks well of, then the closest capital, with
        /// size breaking ties.
        /// </summary>
        public static Kingdom BestPartner(MapBox world, Kingdom k)
        {
            if (k == null) return null;
            Alliance alliance = null;
            try { alliance = k.hasAlliance() ? k.getAlliance() : null; } catch { }
            WorldTile home = CapitalTile(k);
            Kingdom best = null;
            float bestScore = float.MinValue;
            foreach (Kingdom o in Civs(world))
            {
                if (o == k || o.id == k.id) continue;
                bool enemy;
                try { enemy = k.isEnemy(o); } catch { enemy = true; }
                if (enemy || Linked(k, o)) continue;
                float score = 0f;
                try { if (alliance != null && o.hasAlliance() && o.getAlliance() == alliance) score += 1000f; } catch { }
                try { if (k.isOpinionTowardsKingdomGood(o)) score += 400f; } catch { }
                WorldTile t = CapitalTile(o);
                if (home != null && t != null)
                {
                    float dx = home.x - t.x, dy = home.y - t.y;
                    score -= Mathf.Sqrt(dx * dx + dy * dy) * 0.5f;
                }
                score += Mathf.Min(200f, o.getPopulationPeople() * 0.1f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = o;
                }
            }
            return best;
        }

        /// <summary>A pact between the kingdom at (or near) the tile and its best partner.</summary>
        public static string ForgePactAtTile(WorldTile tile)
        {
            var world = MapBox.instance;
            if (world == null || tile == null) return "Click inside a kingdom to forge its defense pact.";
            Kingdom k = EspionageSystem.FindKingdomAtOrNearTile(world, tile, 20f);
            if (k == null) return "Click inside a civilized kingdom to forge its defense pact.";
            return ForgeFor(world, k);
        }

        /// <summary>
        /// Without a click: the biggest kingdom with the fewest pacts signs with its best partner, so
        /// pressing it again moves on to other kingdoms instead of renewing the same pair.
        /// </summary>
        public static string ForgeNext()
        {
            var world = MapBox.instance;
            var civs = Civs(world);
            if (civs.Count < 2) return "Not enough kingdoms for a defense pact.";
            civs.Sort((a, b) =>
            {
                int c = PactsOf(a).CompareTo(PactsOf(b));
                return c != 0 ? c : b.getPopulationPeople().CompareTo(a.getPopulationPeople());
            });
            foreach (Kingdom k in civs)
            {
                if (BestPartner(world, k) != null) return ForgeFor(world, k);
            }
            return "Every kingdom is already allied by pact with everyone it isn't at war with.";
        }

        private static string ForgeFor(MapBox world, Kingdom k)
        {
            Kingdom partner = BestPartner(world, k);
            if (partner == null) return $"{k.name} has no kingdom left to sign a pact with (everyone else is an enemy or already a partner).";
            DiplomacyPactSystem.AddDefensePact(k, partner);
            string msg = $"Defense pact forged: {k.name} and {partner.name} will defend each other.";
            if (Main.Settings != null && !Main.Settings.EnableDefensePacts) msg += " (Defense Pacts are off in the War Room, so it won't be honored until you turn them on.)";
            return msg;
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class PactStoreLoadPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.finishMakingWorld))]
        private static void FinishMakingWorldPostfix()
        {
            try { PactStore.LoadFromWorld(); }
            catch (Exception e) { Debug.LogWarning($"[GrandWarfare] Defense pacts not restored: {e.Message}"); }
        }
    }

    [HarmonyPatch(typeof(SaveManager))]
    public static class PactStoreSavePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.currentWorldToSavedMap))]
        private static void BeforeSave()
        {
            try { PactStore.Prune(MapBox.instance); } catch { }
            PactStore.WriteToSave();
        }
    }
}
