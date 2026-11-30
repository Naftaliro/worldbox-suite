using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ApexFactions
{
    /// <summary>
    /// Realms founded by lone ascension (mages, necromancers, druids, plague doctors). In vanilla these
    /// species are never sapient, so any sapient subspecies of theirs is an ascended realm.
    ///
    /// Most of them are orders and covens: births slow down from 80% of AscendedRealmMaxPopulation and
    /// stop at it (counted for the realm's own species), and start again when deaths make room. Nothing
    /// is ever removed, and the realm can still conquer, ally and fight.
    ///
    /// But every ascension also rolls AscendedLegendaryChance for a Legendary Ascension: no cap at all,
    /// announced in-game, written into the Hall of Legends and put on WorldBox TV. That's the necromancer
    /// who breeds an empire covering 95% of the world (Balance Lab saw exactly that on a fresh Pangaea):
    /// rare, and a celebrated event when it happens. The mark lives in the subspecies' own save data,
    /// so a legendary realm stays legendary across saves.
    ///
    /// Checked where the parent is asked whether it can have a baby (Actor.canProduceBabies, which city
    /// births also go through) and at the subspecies limit CoreScale's carrying capacity uses; every
    /// patch only ever turns "yes" into "no", so they stack with CoreScale's.
    /// </summary>
    public static class AscendedRealms
    {
        private const string LegendaryKey = "apex_legendary_ascension";
        private const float TaperStart = 0.8f;

        // Replaced as a whole every census, so a reader on any thread sees one consistent count
        private static volatile Dictionary<long, int> _counts = new Dictionary<long, int>();
        private static volatile HashSet<long> _legendary = new HashSet<long>();

        [ThreadStatic] private static System.Random _rng;

        public static int BirthsBlocked;
        public static int BirthsSlowed;
        public static int RealmCount => _counts.Count;
        public static int LegendaryCount => _legendary.Count;

        /// <summary>The biggest capped ascended species right now (for the panel), 0 when there is none</summary>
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
            _legendary = new HashSet<long>();
            BirthsBlocked = 0;
            BirthsSlowed = 0;
        }

        public static bool IsLegendary(Subspecies sub)
        {
            if (sub?.data == null) return false;
            try
            {
                sub.data.get(LegendaryKey, out bool legendary, false);
                return legendary;
            }
            catch { return false; }
        }

        /// <summary>Called right after a lone being founded its realm: roll for a Legendary Ascension.</summary>
        public static void OnAscended(Actor founder, Subspecies sub, Kingdom kingdom, string speciesId)
        {
            var settings = Main.Settings;
            if (settings == null || sub == null || kingdom == null) return;
            float chance = Mathf.Clamp01(settings.AscendedLegendaryChance);
            if (_rng == null) _rng = new System.Random(Environment.TickCount);
            if (chance <= 0f || _rng.NextDouble() >= chance) return;
            MarkLegendary(founder, sub, kingdom, speciesId);
        }

        public static void MarkLegendary(Actor founder, Subspecies sub, Kingdom kingdom, string speciesId)
        {
            try { sub.data.set(LegendaryKey, true); } catch { return; }
            var set = new HashSet<long>(_legendary) { sub.id };
            _legendary = set;

            string who = SafeName(founder) ?? "A lone " + LivingKingdomsSystem.PrettyName(speciesId);
            string what = LivingKingdomsSystem.PrettyName(speciesId);
            string line = $"Legendary Ascension! {who} the {what} founds {kingdom.name}, and no law of the world will bind it.";
            Debug.Log($"[ApexFactions] {line}");
            try { WorldTip.showNowTop(line, false); } catch { }
            Legend("legendary_ascension", who, what, kingdom.name, line);
            WorldTile at = founder?.current_tile;
            if (at != null) Tv($"Legendary Ascension: {kingdom.name}", $"{who} the {what} rises, and knows no bounds", at.x, at.y, 95);
        }

        /// <summary>Count every capped sapient subspecies of a solitary species; a few hundred units at most</summary>
        public static void Census()
        {
            var settings = Main.Settings;
            var lib = AssetManager.actor_library;
            if (settings == null || lib == null) return;
            var counts = new Dictionary<long, int>();
            var legendary = new HashSet<long>();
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
                        if (legendary.Contains(key)) continue;
                        if (!counts.ContainsKey(key) && IsLegendary(sub)) { legendary.Add(key); continue; }
                        counts.TryGetValue(key, out int n);
                        counts[key] = n + 1;
                    }
                    catch { }
                }
            }
            _counts = counts;
            _legendary = legendary;
        }

        /// <summary>Hard check at the moment a baby would be made: the realm is at (or over) its cap</summary>
        public static bool AtCap(Subspecies sub)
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

        public static bool ShouldBlockBirth(Subspecies sub)
        {
            var settings = Main.Settings;
            if (settings == null || sub == null) return false;
            int cap = settings.AscendedRealmMaxPopulation;
            if (cap <= 0) return false; // no cap at all (the Chaos preset)
            var counts = _counts;
            if (counts.Count == 0 || !counts.TryGetValue(sub.id, out int n)) return false;
            if (n >= cap)
            {
                BirthsBlocked++;
                return true;
            }
            float start = cap * TaperStart;
            if (n <= start) return false;
            // soft cap: from 80% of the cap, fewer and fewer births get through
            double allow = (cap - n) / (double)(cap - start);
            if (_rng == null) _rng = new System.Random(Environment.TickCount ^ System.Threading.Thread.CurrentThread.ManagedThreadId);
            if (_rng.NextDouble() > allow)
            {
                BirthsSlowed++;
                return true;
            }
            return false;
        }

        private static string SafeName(Actor a)
        {
            try { return a?.getName(); } catch { return null; }
        }

        // ── Optional links to EraChronicle and VisualPolish (found once by reflection, never required) ──

        private static MethodInfo _legendMethod, _tvMethod;
        private static int _legendTries, _tvTries;
        private static float _legendNext, _tvNext;

        private static MethodInfo Find(string type, string method, ref MethodInfo cache, ref int tries, ref float next)
        {
            if (cache != null) return cache;
            // walking every loaded assembly is slow in this game: back off and stop after a few tries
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

    // Births in a sapient city don't go through the subspecies limit (Balance Lab: a realm capped at
    // 120 still bred to 252), but every way of making a baby asks the parent canProduceBabies first
    [HarmonyPatch(typeof(Actor), nameof(Actor.canProduceBabies))]
    public static class AscendedRealmParentPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Actor __instance, ref bool __result)
        {
            if (!__result) return;
            try
            {
                if (AscendedRealms.ShouldBlockBirth(__instance.subspecies)) __result = false;
            }
            catch { }
        }
    }

    // And where babies are actually made: a realm already at its cap kept growing to ~1.5x through
    // pregnancies started earlier and births that skip the checks above (Balance Lab: cap 120, 185).
    // Only the methods that return nothing are gated, so no caller is ever handed a missing baby; a
    // skipped pregnancy simply ends without one.
    [HarmonyPatch]
    public static class AscendedRealmBirthGate
    {
        private static bool Allow(Actor parent)
        {
            try { return parent == null || !AscendedRealms.AtCap(parent.subspecies); }
            catch { return true; }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.makeBabiesViaSexual))]
        private static bool Sexual(Actor pParentA) => Allow(pParentA);

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.makeBabyFromPregnancy))]
        private static bool Pregnancy(Actor pActor) => Allow(pActor);

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.makeBabyViaParthenogenesis))]
        private static bool Parthenogenesis(Actor pActor) => Allow(pActor);

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.startSoulborneBirth))]
        private static bool Soulborne(Actor pActor) => Allow(pActor);

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.startMiracleBirth))]
        private static bool Miracle(Actor pActor) => Allow(pActor);

        [HarmonyPrefix, HarmonyPatch(typeof(BabyMaker), nameof(BabyMaker.spawnBabyFromSpore))]
        private static bool Spore(Actor pActor) => Allow(pActor);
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
