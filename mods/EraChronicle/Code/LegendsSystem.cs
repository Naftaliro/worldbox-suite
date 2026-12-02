using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EraChronicle
{
    /// <summary>
    /// Feeds the Hall of Legends: heroes who rise to fame and fall, kingdoms founded and fallen, and the
    /// great wars once they end. Heroes come from Harmony hooks on the game's own kill, renown and death
    /// calls (cheap checks, no scanning of units); kingdoms and wars are compared every couple of seconds.
    /// A unit that has been written up as risen carries a flag in its own save data, so reloading a world
    /// doesn't announce the same hero twice.
    /// </summary>
    [HarmonyPatch]
    public static class LegendsSystem
    {
        private const string RoseFlag = "erachronicle_legend";
        private static readonly HashSet<string> ClassicCivs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "human", "elf", "orc", "dwarf" };

        private class KingdomInfo { public string Name; public string Species; public int FoundedYear; public string King; }
        private class WarInfo { public string Name; public string Attacker; public string Defender; public int StartYear; public long Deaths; }

        private static readonly Dictionary<long, KingdomInfo> Kingdoms = new Dictionary<long, KingdomInfo>();
        private static readonly Dictionary<long, WarInfo> Wars = new Dictionary<long, WarInfo>();
        private static bool _seeded;
        // MapBox.clearWorld empties the world; nothing that dies or vanishes during it is history
        private static bool _clearing;

        // year and world time for hook callbacks, kept fresh by Main's poll
        public static int CurrentYear = -1;
        public static double CurrentWorldTime;

        public static void ResetWorld()
        {
            Kingdoms.Clear();
            Wars.Clear();
            _seeded = false;
        }

        private static bool Enabled => Main.Settings != null && Main.Settings.EnableLegends && !_clearing
            && CurrentYear >= 0 && ChronicleStore.CurrentPath != null;

        // ── Heroes ──────────────────────────────────────────────────────────────────────────────

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapBox), "clearWorld")]
        private static void BeforeClearWorld() { _clearing = true; }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapBox), "clearWorld")]
        private static void AfterClearWorld() { _clearing = false; ResetWorld(); }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Actor), "increaseKills")]
        private static void AfterKill(Actor __instance) { try { CheckRise(__instance); } catch { } }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Actor), "addRenown", new[] { typeof(int) })]
        private static void AfterRenown(Actor __instance) { try { CheckRise(__instance); } catch { } }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Actor), "addRenown", new[] { typeof(int), typeof(float) })]
        private static void AfterRenownPercent(Actor __instance) { try { CheckRise(__instance); } catch { } }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Actor), "die")]
        private static void BeforeDie(Actor __instance)
        {
            try
            {
                if (!Enabled || __instance == null || !__instance.isAlive()) return;
                if (!IsNotable(__instance) || !IsHero(__instance)) return;
                var e = FromActor(__instance, "hero_died");
                string role = SafeRole(__instance);
                e.Text = e.Kills > 0
                    ? $"{e.Name}, {Article(e.Species)}{role} of {Or(e.Kingdom, "no kingdom")}, fell after {Kills(e.Kills)}"
                    : $"{e.Name}, {Article(e.Species)}{role} of {Or(e.Kingdom, "no kingdom")}, died (renown {e.Renown})";
                ChronicleStore.AddLegend(e);
            }
            catch { }
        }

        private static void CheckRise(Actor a)
        {
            if (!Enabled || a == null || a.data == null || !IsHero(a) || !IsNotable(a)) return;
            a.data.get(RoseFlag, out bool rose, false);
            if (rose) return;
            a.data.set(RoseFlag, true);
            var e = FromActor(a, "hero_rose");
            e.Text = $"{e.Name} of {Or(e.Kingdom, "no kingdom")} became a legend ({Kills(e.Kills)}, renown {e.Renown})";
            ChronicleStore.AddLegend(e);
        }

        /// <summary>
        /// A legend: enough kills, or enough renown. Renown alone comes easily to long-lived leaders of small
        /// orders (a druid circle's elder passes 100 without ever fighting), so without the kills it takes a
        /// king or city leader at the renown bar, or anyone at two and a half times it.
        /// </summary>
        private static bool IsHero(Actor a)
        {
            var s = Main.Settings;
            if (a.data == null) return false;
            if (a.data.kills >= s.LegendHeroKills) return true;
            if (a.data.renown < s.LegendHeroRenown) return false;
            if (a.data.renown >= s.LegendHeroRenown * 5 / 2) return true;
            try { return a.isKing() || a.isCityLeader(); } catch { return false; }
        }

        private static string Kills(int n) => n == 1 ? "1 kill" : $"{n} kills";

        private static string SafeRole(Actor a)
        {
            try { return a.isKing() ? " king" : a.isCityLeader() ? " city leader" : ""; } catch { return ""; }
        }

        /// <summary>Members of a real kingdom (classic or creature), not wild beasts or boats</summary>
        private static bool IsNotable(Actor a)
        {
            if (a.asset == null || a.asset.is_boat) return false;
            var k = a.kingdom;
            return k != null && k.isCiv();
        }

        private static LegendEntry FromActor(Actor a, string kind)
        {
            string name = "";
            try { name = a.getName(); } catch { }
            return new LegendEntry
            {
                Year = CurrentYear,
                WorldTime = CurrentWorldTime,
                Kind = kind,
                Name = string.IsNullOrEmpty(name) ? "An unnamed hero" : name,
                Species = a.asset?.id ?? "",
                Kingdom = a.kingdom != null ? a.kingdom.name : "",
                Kills = a.data?.kills ?? 0,
                Renown = a.data?.renown ?? 0,
                Level = a.data?.level ?? 0,
            };
        }

        // ── Kingdoms and wars (Main calls this every couple of seconds) ─────────────────────────

        public static void Poll(MapBox world, int year, double worldTime)
        {
            CurrentYear = year;
            CurrentWorldTime = worldTime;
            if (!Enabled || world == null) return;
            bool seeding = !_seeded;
            _seeded = true;
            PollKingdoms(world, year, seeding);
            PollWars(world, year, seeding);
        }

        private static void PollKingdoms(MapBox world, int year, bool seeding)
        {
            if (world.kingdoms == null) return;
            var alive = new HashSet<long>();
            var list = new List<Kingdom>(world.kingdoms);
            for (int i = 0; i < list.Count; i++)
            {
                Kingdom k = list[i];
                if (k == null || !k.isCiv() || !k.isAlive()) continue;
                alive.Add(k.id);
                string king = k.king != null && k.king.isAlive() ? SafeName(k.king) : null;
                if (Kingdoms.TryGetValue(k.id, out var known))
                {
                    known.Name = k.name;
                    if (king != null) known.King = king;
                    continue;
                }
                int age = 0;
                try { age = Math.Max(0, k.getAge()); } catch { }
                string species = "";
                try { species = k.getSpecies() ?? ""; } catch { }
                Kingdoms[k.id] = new KingdomInfo { Name = k.name, Species = species, FoundedYear = year - age, King = king };
                if (seeding) continue;
                bool creature = species.Length > 0 && !ClassicCivs.Contains(species);
                ChronicleStore.AddLegend(new LegendEntry
                {
                    Year = year,
                    WorldTime = CurrentWorldTime,
                    Kind = "kingdom_founded",
                    Name = k.name,
                    Species = species,
                    Kingdom = k.name,
                    Text = creature
                        ? $"{k.name} was founded, a kingdom of {Pretty(species)}{(king != null ? $" led by {king}" : "")}"
                        : $"{k.name} was founded{(king != null ? $" by {king}" : "")}",
                });
            }

            if (Kingdoms.Count == alive.Count) return;
            var gone = new List<long>();
            foreach (var kv in Kingdoms) if (!alive.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (long id in gone)
            {
                var info = Kingdoms[id];
                Kingdoms.Remove(id);
                if (seeding) continue;
                int age = Math.Max(0, year - info.FoundedYear);
                ChronicleStore.AddLegend(new LegendEntry
                {
                    Year = year,
                    WorldTime = CurrentWorldTime,
                    Kind = "kingdom_fell",
                    Name = info.Name,
                    Species = info.Species,
                    Kingdom = info.Name,
                    Age = age,
                    Text = $"{info.Name} fell after {age} year{(age == 1 ? "" : "s")}{(info.King != null ? $"; its last ruler was {info.King}" : "")}",
                });
            }
        }

        private static void PollWars(MapBox world, int year, bool seeding)
        {
            if (world.wars == null) return;
            var active = world.wars.getActiveWars();
            var seen = new HashSet<long>();
            if (active != null)
            {
                foreach (War w in new List<War>(active))
                {
                    if (w == null) continue;
                    seen.Add(w.id);
                    long deaths = 0;
                    try { deaths = (long)w.getDeadAttackers() + w.getDeadDefenders(); } catch { }
                    if (Wars.TryGetValue(w.id, out var known))
                    {
                        known.Deaths = deaths;
                        continue;
                    }
                    int started = year;
                    try { started = w.getYearStarted(); } catch { }
                    Wars[w.id] = new WarInfo
                    {
                        Name = w.name,
                        Attacker = w.main_attacker != null ? w.main_attacker.name : "",
                        Defender = w.main_defender != null ? w.main_defender.name : "",
                        StartYear = started,
                        Deaths = deaths,
                    };
                }
            }
            if (Wars.Count == seen.Count) return;
            var ended = new List<long>();
            foreach (var kv in Wars) if (!seen.Contains(kv.Key)) ended.Add(kv.Key);
            foreach (long id in ended)
            {
                var info = Wars[id];
                Wars.Remove(id);
                if (seeding || info.Deaths < Main.Settings.LegendGreatWarDeaths) continue;
                int years = Math.Max(0, year - info.StartYear);
                ChronicleStore.AddLegend(new LegendEntry
                {
                    Year = year,
                    WorldTime = CurrentWorldTime,
                    Kind = "great_war",
                    Name = info.Name,
                    Kingdom = info.Attacker,
                    Age = years,
                    Deaths = info.Deaths,
                    Text = $"{info.Name} ({Or(info.Attacker, "?")} against {Or(info.Defender, "?")}) ended after {years} year{(years == 1 ? "" : "s")} and {info.Deaths:N0} dead",
                });
            }
        }

        // ── For other mods (via Main.RecordLegendEvent) ─────────────────────────────────────────

        public static void RecordExternal(string kind, string name, string species, string kingdom, string text)
        {
            if (!Enabled || string.IsNullOrEmpty(kind)) return;
            ChronicleStore.AddLegend(new LegendEntry
            {
                Year = CurrentYear,
                WorldTime = CurrentWorldTime,
                Kind = Clip(kind, 40),
                Name = Clip(name, 120),
                Species = Clip(species, 60),
                Kingdom = Clip(kingdom, 120),
                Text = Clip(text, 300),
            });
        }

        // ── Words ───────────────────────────────────────────────────────────────────────────────

        private static string SafeName(Actor a) { try { return a.getName(); } catch { return null; } }
        private static string Or(string s, string fallback) => string.IsNullOrEmpty(s) ? fallback : s;
        private static string Clip(string s, int n) => s == null ? "" : (s.Length > n ? s.Substring(0, n) : s);
        private static string Pretty(string id) => string.IsNullOrEmpty(id) ? "creatures" : id.Replace('_', ' ');
        private static string Article(string id)
        {
            string p = Pretty(id);
            return ("aeiou".IndexOf(char.ToLowerInvariant(p[0])) >= 0 ? "an " : "a ") + p;
        }
    }
}
