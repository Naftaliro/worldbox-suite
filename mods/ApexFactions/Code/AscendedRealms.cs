using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ApexFactions
{
    /// <summary>
    /// Realms founded by lone ascension (mages, necromancers, druids, plague doctors) are orders and
    /// covens, not empires. In vanilla these species are never sapient, so any sapient subspecies of
    /// theirs is an ascended realm. Balance Lab watched a lone necromancer's realm breed from 5 to
    /// 1,222 people (95% of everyone) on a fresh Pangaea; this keeps such a realm's own species under
    /// AscendedRealmMaxPopulation. Births stop at the cap and start again when deaths make room, so
    /// nothing is ever removed, and the realm can still conquer, ally and fight.
    ///
    /// Uses the same birth check CoreScale's carrying capacity uses (Subspecies.hasReachedPopulationLimit);
    /// both are postfixes that only ever turn "not at the limit" into "at the limit", so they stack.
    /// </summary>
    public static class AscendedRealms
    {
        // Replaced as a whole every census, so a reader on any thread sees one consistent count
        private static volatile Dictionary<long, int> _counts = new Dictionary<long, int>();

        public static int BirthsBlocked;
        public static int RealmCount => _counts.Count;

        /// <summary>The biggest ascended species right now (for the panel), 0 when there is none</summary>
        public static int LargestRealm
        {
            get
            {
                int max = 0;
                foreach (var kv in _counts) if (kv.Value > max) max = kv.Value;
                return max;
            }
        }

        public static void ResetWorldState()
        {
            _counts = new Dictionary<long, int>();
            BirthsBlocked = 0;
        }

        /// <summary>Count every sapient subspecies of a solitary species; a few hundred units at most</summary>
        public static void Census()
        {
            var settings = Main.Settings;
            if (settings == null || settings.AscendedRealmMaxPopulation <= 0)
            {
                if (_counts.Count > 0) _counts = new Dictionary<long, int>();
                return;
            }
            var counts = new Dictionary<long, int>();
            var lib = AssetManager.actor_library;
            if (lib == null) return;
            foreach (string id in LivingKingdomsSystem.SolitarySpecies)
            {
                ActorAsset asset = lib.get(id);
                if (asset?.units == null) continue;
                foreach (Actor a in asset.units)
                {
                    try
                    {
                        if (a == null || !a.isAlive()) continue;
                        Subspecies sub = a.subspecies;
                        if (sub == null || !sub.isSapient()) continue;
                        long key = sub.id;
                        counts.TryGetValue(key, out int n);
                        counts[key] = n + 1;
                    }
                    catch { }
                }
            }
            _counts = counts;
        }

        public static bool ShouldBlockBirth(Subspecies sub)
        {
            var settings = Main.Settings;
            if (settings == null || sub == null) return false;
            int cap = settings.AscendedRealmMaxPopulation;
            if (cap <= 0) return false;
            var counts = _counts;
            if (counts.Count == 0 || !counts.TryGetValue(sub.id, out int n) || n < cap) return false;
            BirthsBlocked++;
            return true;
        }
    }

    [HarmonyPatch(typeof(Subspecies), nameof(Subspecies.hasReachedPopulationLimit))]
    public static class AscendedRealmBirthPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Subspecies __instance, ref bool __result)
        {
            if (__result) return;
            try
            {
                if (AscendedRealms.ShouldBlockBirth(__instance)) __result = true;
            }
            catch { }
        }
    }
}
