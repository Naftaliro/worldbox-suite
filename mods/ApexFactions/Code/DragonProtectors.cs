using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.General;
using Newtonsoft.Json;
using UnityEngine;

namespace ApexFactions
{
    [Serializable]
    public class DragonProtectorConfig
    {
        // Dragons can't become a people of their own, so instead one can adopt a kingdom as its protector
        public bool EnableDragonProtectors = true; // Dragons can bond (turning it off frees every protector)
        public int BondAfterYears = 5; // range 1..300: years a wild dragon must spend resting near the same kingdom, left in peace, before it adopts it
        public float BondRadiusTiles = 30f; // range 10..80: how close to one of that kingdom's cities counts as "near"
        public int MaxProtectorsPerKingdom = 1; // range 1..5
        public float DefendRadiusTiles = 24f; // range 8..60: enemies this close to the kingdom's cities draw the dragon
        public bool RaidEnemyCities = false; // also fly off to burn the cities of kingdoms its kingdom is at war with
        public int ProtectorOpinionBonus = 20; // range 0..100: how much more other kingdoms think twice before crossing a dragon's kingdom

        public void EnsureDefaults()
        {
            BondAfterYears = Mathf.Clamp(BondAfterYears, 1, 300);
            BondRadiusTiles = Mathf.Clamp(BondRadiusTiles, 10f, 80f);
            MaxProtectorsPerKingdom = Mathf.Clamp(MaxProtectorsPerKingdom, 1, 5);
            DefendRadiusTiles = Mathf.Clamp(DefendRadiusTiles, 8f, 60f);
            ProtectorOpinionBonus = Mathf.Clamp(ProtectorOpinionBonus, 0, 100);
        }

        public static DragonProtectorConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "apexfactions_dragons_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<DragonProtectorConfig>(File.ReadAllText(path));
                    if (loaded != null) { loaded.EnsureDefaults(); return loaded; }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Dragon config load failed, using defaults: {e.Message}");
            }
            var cfg = new DragonProtectorConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(SuiteData.WritePath(modFolder, "apexfactions_dragons_config.json"), JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Dragon config save failed: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Dragon protectors. A wild dragon that settles near one kingdom picks it: while it courts that kingdom it
    /// spares it, and every year it spends resting nearby (asleep or idle) with that kingdom leaving it in peace
    /// counts. Attack it and it holds a grudge for a while instead. After enough peaceful years (or when the
    /// player blesses it) it bonds with the kingdom: it joins that kingdom, so its people stop fighting it and its enemies become its
    /// enemies; it never burns its own kingdom's land or buildings; it hunts enemies that come near its
    /// kingdom's cities; other kingdoms think twice before crossing it. When it dies its kingdom mourns.
    /// The bond is kept in the dragon's own save data (apex_protector_of), so a world saved with a bond
    /// loads fine without this mod and picks the bond back up with it.
    /// </summary>
    [HarmonyPatch]
    public static class DragonProtectors
    {
        public const string BondKey = "apex_protector_of";
        public const string OpinionId = "suite_dragon_protector";
        private const float SecondsPerYear = 60f;

        public static DragonProtectorConfig Config { get; private set; } = new DragonProtectorConfig();
        private static string _folder;

        private class Bond { public Actor Dragon; public Kingdom Kingdom; public string DragonName; }
        private class Courtship { public Kingdom Kingdom; public long KingdomId; public double LastCheck; public double Peaceful; }

        // dragon actor id -> its bond; a handful of entries at most, looked up from the dragon's hooks
        private static readonly Dictionary<long, Bond> Bonds = new Dictionary<long, Bond>();
        private static readonly Dictionary<long, Courtship> Near = new Dictionary<long, Courtship>();
        // kingdom id -> how many dragons protect it (for the opinion, which the game asks for often)
        private static readonly Dictionary<long, int> ProtectedKingdoms = new Dictionary<long, int>();
        // "dragon:kingdom" -> world time until which that dragon won't court that kingdom (it was attacked by it)
        private static readonly Dictionary<string, double> Grudges = new Dictionary<string, double>();
        private const double GrudgeYears = 10;
        private static bool _restored;
        private static bool _opinionRegistered;
        private static bool _localesRegistered;

        public static int ActiveBonds => Bonds.Count;

        public static void Load(string modFolder)
        {
            _folder = modFolder;
            Config = DragonProtectorConfig.LoadOrCreate(modFolder);
        }

        public static void SaveConfig()
        {
            if (_folder != null) Config.Save(_folder);
        }

        public static void ResetWorldState()
        {
            Bonds.Clear();
            Near.Clear();
            ProtectedKingdoms.Clear();
            Grudges.Clear();
            _restored = false;
        }

        // ── Tick (every few seconds from Main) ──────────────────────────────────────────────────

        public static void Tick()
        {
            EnsureOpinionRegistered();
            var world = MapBox.instance;
            if (world == null) return;
            var dragons = DragonActorAsset()?.units;
            if (!Config.EnableDragonProtectors)
            {
                if (Bonds.Count > 0) ReleaseAll("Dragon protectors are off");
                return;
            }
            if (dragons == null) return;
            double now = world.getCurWorldTime();

            // after a world loads: pick up the bonds its dragons carry in their save data
            if (!_restored)
            {
                _restored = true;
                foreach (Actor d in new List<Actor>(dragons))
                {
                    if (d == null || !d.isAlive() || d.data == null) continue;
                    d.data.get(BondKey, out long kid, -1L);
                    if (kid < 0) continue;
                    Kingdom k = FindKingdom(world, kid);
                    if (k != null && k.isAlive() && k.isCiv()) MakeBond(d, k, announce: false);
                    else d.data.removeLong(BondKey);
                }
            }

            UpkeepBonds(world);

            // wild dragons courting a kingdom: peaceful years resting near it count toward the bond
            var alive = new HashSet<long>();
            foreach (Actor d in new List<Actor>(dragons))
            {
                if (!IsWildDragon(d)) continue;
                long id = d.data.id;
                alive.Add(id);
                City city = NearestCity(world, d.current_tile, Config.BondRadiusTiles);
                Kingdom k = city?.kingdom;
                if (k == null || !k.isAlive() || !k.isCiv() || CountProtectors(k) >= Config.MaxProtectorsPerKingdom || HoldsGrudge(id, k.id, now))
                {
                    Near.Remove(id);
                    continue;
                }
                if (!Near.TryGetValue(id, out var c) || c.KingdomId != k.id)
                {
                    Near[id] = new Courtship { Kingdom = k, KingdomId = k.id, LastCheck = now };
                    ForgetGrudgesAgainst(d, k);
                    continue;
                }
                if (IsResting(d)) c.Peaceful += Math.Max(0, now - c.LastCheck);
                c.LastCheck = now;
                if (c.Peaceful >= Config.BondAfterYears * SecondsPerYear)
                {
                    Near.Remove(id);
                    MakeBond(d, k, announce: true);
                }
            }
            // forget dragons that died or flew away while courting
            if (Near.Count > 0)
            {
                foreach (long gone in Near.Keys.Where(x => !alive.Contains(x)).ToList()) Near.Remove(gone);
            }
            if (Grudges.Count > 256) Grudges.Clear();
        }

        private static void UpkeepBonds(MapBox world)
        {
            if (Bonds.Count == 0) return;
            foreach (var kv in Bonds.ToList())
            {
                Bond b = kv.Value;
                Actor d = b.Dragon;
                // dead actors are pooled and reused: the same object can come back as another unit
                if (!IsSameLivingDragon(d, kv.Key))
                {
                    Bonds.Remove(kv.Key);
                    Recount();
                    Mourn(b);
                    continue;
                }
                Kingdom k = b.Kingdom;
                if (k == null || !k.isAlive() || !k.isCiv())
                {
                    Release(kv.Key, b, $"{b.DragonName} flies free: the kingdom it guarded is gone.");
                    continue;
                }
                // something (a load, another mod) put it back among the wild dragons: rejoin
                if (d.kingdom != k) d.setKingdom(k);
                ForgetGrudgesAgainst(d, k);
                Defend(world, d, k);
            }
        }

        // ── Bonding ─────────────────────────────────────────────────────────────────────────────

        private static void MakeBond(Actor dragon, Kingdom k, bool announce)
        {
            long id = dragon.data.id;
            string name = SafeName(dragon, "A dragon");
            dragon.data.set(BondKey, (long)k.id);
            if (dragon.kingdom != k) dragon.setKingdom(k);
            ForgetGrudgesAgainst(dragon, k);
            Bonds[id] = new Bond { Dragon = dragon, Kingdom = k, DragonName = name };
            Recount();
            if (!announce) return;
            string msg = $"{name} has made {k.name} its home and now guards its cities!";
            Toast(msg);
            Debug.Log($"[ApexFactions] {msg}");
            Legend("dragon_bond", name, k.name, msg);
        }

        private static void Release(long id, Bond b, string why)
        {
            Bonds.Remove(id);
            Recount();
            Actor d = b.Dragon;
            if (d != null && d.isAlive())
            {
                d.data?.removeLong(BondKey);
                Kingdom wild = WildDragons();
                if (wild != null && d.kingdom != wild) d.setKingdom(wild);
            }
            if (!string.IsNullOrEmpty(why)) Toast(why);
        }

        private static void ReleaseAll(string why)
        {
            foreach (var kv in Bonds.ToList()) Release(kv.Key, kv.Value, null);
            Debug.Log($"[ApexFactions] {why}: every dragon protector is wild again.");
        }

        private static void Mourn(Bond b)
        {
            Kingdom k = b.Kingdom;
            string kname = k != null ? k.name : "its kingdom";
            string msg = k != null && k.isAlive()
                ? $"{b.DragonName}, protector of {kname}, has fallen. {kname} mourns its dragon."
                : $"{b.DragonName}, the last protector of {kname}, has fallen.";
            Toast(msg);
            Debug.Log($"[ApexFactions] {msg}");
            Legend("dragon_fell", b.DragonName, kname, msg);
        }

        /// <summary>Bond every wild dragon to the kingdom of the nearest city within reach (panel button)</summary>
        public static int BondAllNow()
        {
            var world = MapBox.instance;
            var dragons = DragonActorAsset()?.units;
            if (world == null || dragons == null || !Config.EnableDragonProtectors) return 0;
            int n = 0;
            foreach (Actor d in new List<Actor>(dragons))
            {
                if (!IsWildDragon(d)) continue;
                City c = NearestCity(world, d.current_tile, 9999f);
                Kingdom k = c?.kingdom;
                if (k == null || !k.isAlive() || !k.isCiv() || CountProtectors(k) >= Config.MaxProtectorsPerKingdom) continue;
                MakeBond(d, k, announce: true);
                n++;
            }
            return n;
        }

        /// <summary>The player's blessing: the wild dragon nearest the tile bonds with the nearest kingdom (for a god power)</summary>
        public static string BlessDragonAtTile(WorldTile tile)
        {
            var world = MapBox.instance;
            var dragons = DragonActorAsset()?.units;
            if (world == null || tile == null || dragons == null) return "Click near a dragon.";
            if (!Config.EnableDragonProtectors) return "Dragon protectors are off (ApexFactions panel, Alt+A).";
            Actor best = null;
            float bestD = 20f * 20f;
            foreach (Actor d in new List<Actor>(dragons))
            {
                if (!IsWildDragon(d) || d.current_tile == null) continue;
                float dx = d.current_tile.x - tile.x, dy = d.current_tile.y - tile.y;
                float dd = dx * dx + dy * dy;
                if (dd < bestD) { bestD = dd; best = d; }
            }
            if (best == null) return "No wild dragon near there.";
            City c = NearestCity(world, best.current_tile, 9999f);
            Kingdom k = c?.kingdom;
            if (k == null || !k.isAlive() || !k.isCiv()) return "There's no kingdom for it to protect.";
            if (CountProtectors(k) >= Config.MaxProtectorsPerKingdom) return $"{k.name} already has its dragon.";
            MakeBond(best, k, announce: true);
            return $"{SafeName(best, "The dragon")} now protects {k.name}!";
        }

        // ── Defending ───────────────────────────────────────────────────────────────────────────

        private static void Defend(MapBox world, Actor dragon, Kingdom k)
        {
            Dragon comp = DragonOf(dragon);
            if (comp == null || k.cities == null || k.cities.Count == 0) return;

            // city centers of the kingdom (a few are plenty: the dragon can only be in one place)
            var centers = new List<WorldTile>();
            foreach (City c in k.cities)
            {
                WorldTile t = CityTile(c);
                if (t != null) centers.Add(t);
                if (centers.Count >= 16) break;
            }
            float r2 = Config.DefendRadiusTiles * Config.DefendRadiusTiles;
            var enemies = EnemiesOf(world, k);
            PruneStaleTargets(comp, enemies, centers, r2 * 4f);
            if (enemies.Count == 0) return;
            var threats = new List<(Actor a, float d)>();
            int checkedUnits = 0;
            foreach (Kingdom e in enemies)
            {
                foreach (Actor u in e.getUnits())
                {
                    if (++checkedUnits > 4000) break;
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    float best = float.MaxValue;
                    foreach (WorldTile ct in centers)
                    {
                        float dx = u.current_tile.x - ct.x, dy = u.current_tile.y - ct.y;
                        float dd = dx * dx + dy * dy;
                        if (dd < best) best = dd;
                    }
                    if (best <= r2) threats.Add((u, best));
                }
            }
            if (threats.Count > 0)
            {
                threats.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < threats.Count && comp.aggroTargets.Count < 6; i++) comp.aggroTargets.Add(threats[i].a);
                WakeUp(dragon);
                return;
            }
            dragon.data.get("cityToAttack", out long pending, -1L);
            if (Config.RaidEnemyCities && pending < 0)
            {
                City target = NearestEnemyCity(enemies, dragon.current_tile);
                if (target != null)
                {
                    dragon.data.set("cityToAttack", target.data.id);
                    dragon.data.set("attacksForCity", 4);
                    WakeUp(dragon);
                }
            }
        }

        /// <summary>
        /// A protector only chases what threatens its kingdom: targets that died, made peace or wandered
        /// far from its cities are dropped, or it hovers over them for good (seen in-game: after the
        /// raiders were gone it hung in the air over three unreachable leftovers for a minute).
        /// </summary>
        private static void PruneStaleTargets(Dragon comp, List<Kingdom> enemies, List<WorldTile> centers, float maxDist2)
        {
            var targets = comp?.aggroTargets;
            if (targets == null || targets.Count == 0) return;
            targets.RemoveWhere(t =>
            {
                if (t == null || !t.isAlive() || t.current_tile == null) return true;
                // other kingdoms only while at war with it; wild monsters near its cities stay fair game
                if (t.kingdom != null && t.kingdom.isCiv() && !enemies.Contains(t.kingdom)) return true;
                foreach (WorldTile ct in centers)
                {
                    float dx = t.current_tile.x - ct.x, dy = t.current_tile.y - ct.y;
                    if (dx * dx + dy * dy <= maxDist2) return false;
                }
                return true;
            });
        }

        /// <summary>A sleeping dragon doesn't look at its targets: the game's own wake-up (it only acts when asleep)</summary>
        private static void WakeUp(Actor dragon)
        {
            try { Dragon.clickToWakeup(dragon, dragon.current_tile); } catch { }
        }

        private static List<Kingdom> EnemiesOf(MapBox world, Kingdom k)
        {
            var list = new List<Kingdom>();
            var wars = world.wars?.getActiveWars();
            if (wars == null) return list;
            foreach (War w in new List<War>(wars))
            {
                if (w == null) continue;
                IEnumerable<Kingdom> other = null;
                if (w.isAttacker(k)) other = w.getDefenders();
                else if (w.isDefender(k)) other = w.getAttackers();
                if (other == null) continue;
                foreach (Kingdom e in other) if (e != null && e != k && e.isAlive() && !list.Contains(e)) list.Add(e);
            }
            return list;
        }

        private static City NearestEnemyCity(List<Kingdom> enemies, WorldTile from)
        {
            if (from == null) return null;
            City best = null;
            float bestD = float.MaxValue;
            foreach (Kingdom e in enemies)
            {
                if (e.cities == null) continue;
                foreach (City c in e.cities)
                {
                    WorldTile t = CityTile(c);
                    if (t == null || c.buildings == null || c.buildings.Count == 0) continue;
                    float dx = t.x - from.x, dy = t.y - from.y;
                    float dd = dx * dx + dy * dy;
                    if (dd < bestD) { bestD = dd; best = c; }
                }
            }
            return best;
        }

        /// <summary>Drop any of its own kingdom's people from the dragon's targets, and any order to burn one of its cities</summary>
        private static void ForgetGrudgesAgainst(Actor dragon, Kingdom k)
        {
            Dragon comp = DragonOf(dragon);
            comp?.aggroTargets?.RemoveWhere(a => a == null || !a.isAlive() || a.kingdom == k);
            if (dragon.data == null) return;
            dragon.data.get("cityToAttack", out long cityId, -1L);
            if (cityId < 0) return;
            City c = MapBox.instance?.cities?.get(cityId);
            if (c == null || c.kingdom == k)
            {
                dragon.data.removeLong("cityToAttack");
                dragon.data.removeInt("attacksForCity");
            }
        }

        // ── Hooks on the game's dragon code ─────────────────────────────────────────────────────

        private static Bond BondOf(Actor a)
        {
            if (a == null || Bonds.Count == 0 || a.data == null) return null;
            return Bonds.TryGetValue(a.data.id, out var b) ? b : null;
        }

        /// <summary>The kingdom this dragon spares: the one it protects, or the one it's courting</summary>
        private static Kingdom SparedKingdom(Actor a)
        {
            if (a?.data == null) return null;
            if (Bonds.Count > 0 && Bonds.TryGetValue(a.data.id, out var b)) return b.Kingdom;
            if (Near.Count > 0 && Near.TryGetValue(a.data.id, out var c) && c.Kingdom != null && c.Kingdom.isAlive()) return c.Kingdom;
            return null;
        }

        private static bool HoldsGrudge(long dragonId, long kingdomId, double now)
            => Grudges.TryGetValue(dragonId + ":" + kingdomId, out double until) && now < until;

        private static bool IsResting(Actor d)
        {
            var st = DragonOf(d)?.state;
            return st == DragonState.SleepStart || st == DragonState.SleepLoop || st == DragonState.SleepUp || st == DragonState.Idle;
        }

        private static bool OwnedBy(WorldTile t, Kingdom k)
        {
            if (t == null || k == null) return false;
            if (t.zone?.city != null && t.zone.city.kingdom == k) return true;
            return t.building != null && t.building.kingdom == k;
        }

        // Its own kingdom's people are the ones it ignores, instead of other dragons
        [HarmonyPostfix]
        [HarmonyPatch(typeof(Dragon), nameof(Dragon.getIgnoredKingdom))]
        private static void IgnoreOwnKingdom(Actor pActor, ref Kingdom __result)
        {
            Kingdom k = SparedKingdom(pActor);
            if (k != null && k.isAlive()) __result = k;
        }

        // Its own kingdom's land and buildings aren't targets
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Dragon), nameof(Dragon.hasTarget))]
        private static bool NoTargetsAtHome(WorldTile tTile, Actor pActor, ref bool __result)
        {
            Kingdom k = SparedKingdom(pActor);
            if (k == null || !OwnedBy(tTile, k)) return true;
            __result = false;
            return false;
        }

        // ...and never burned, even when an attack's spread reaches them
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Dragon), nameof(Dragon.attackTile))]
        private static bool DontBurnHome(Dragon __instance, WorldTile pTile)
        {
            Kingdom k = SparedKingdom(__instance?.actor);
            return k == null || !OwnedBy(pTile, k);
        }

        // A stray hit from its own kingdom doesn't turn it against them. A kingdom it was courting that attacks
        // it ends the courtship: the dragon holds a grudge for a while and answers as dragons do.
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Dragon), nameof(Dragon.getHit))]
        private static bool ShrugOffFriendlyHits(BaseSimObject pSelf, BaseSimObject pAttackedBy, ref bool __result)
        {
            Actor d = pSelf?.a;
            if (d?.data == null || pAttackedBy == null) return true;
            var b = BondOf(d);
            if (b != null)
            {
                if (pAttackedBy.kingdom != b.Kingdom) return true;
                __result = true;
                return false;
            }
            if (Near.Count > 0 && Near.TryGetValue(d.data.id, out var c) && pAttackedBy.kingdom != null && pAttackedBy.kingdom.id == c.KingdomId)
            {
                Near.Remove(d.data.id);
                double now = MapBox.instance != null ? MapBox.instance.getCurWorldTime() : 0;
                Grudges[d.data.id + ":" + c.KingdomId] = now + GrudgeYears * SecondsPerYear;
            }
            return true;
        }

        // ── Opinion: kingdoms think twice before crossing a dragon's kingdom ───────────────────

        public static void EnsureOpinionRegistered()
        {
            if (!_localesRegistered && LocalizedTextManager.instance != null)
            {
                try
                {
                    LM.AddToCurrentLocale("opinion_suite_dragon_protector", "Fears their dragon protector");
                    LM.AddToCurrentLocale("opinion_suite_dragon_protector_neg", "Resents their dragon");
                    if (LocalizedTextManager.stringExists("opinion_suite_dragon_protector")) _localesRegistered = true;
                }
                catch { }
            }
            if (_opinionRegistered) return;
            var lib = AssetManager.opinion_library;
            if (lib == null || !lib.has("opinion_king")) return;
            try
            {
                if (!lib.has(OpinionId))
                {
                    lib.add(new OpinionAsset
                    {
                        id = OpinionId,
                        translation_key = "opinion_suite_dragon_protector",
                        translation_key_negative = "opinion_suite_dragon_protector_neg",
                        calc = (pMain, pTarget) =>
                        {
                            if (pMain == null || pTarget == null || !Config.EnableDragonProtectors || ProtectedKingdoms.Count == 0) return 0;
                            return ProtectedKingdoms.ContainsKey(pTarget.id) && !ProtectedKingdoms.ContainsKey(pMain.id) ? Config.ProtectorOpinionBonus : 0;
                        }
                    });
                }
                _opinionRegistered = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Dragon opinion not registered: {e.Message}");
                _opinionRegistered = true;
            }
        }

        // ── Panel ───────────────────────────────────────────────────────────────────────────────

        public static void DrawPanelSection(Action<string> setStatus)
        {
            GUILayout.Space(6);
            GameUiStyle.Label(
                $"Dragon Protectors ({Bonds.Count} bonded)",
                "Dragon Protectors|Dragons can't found kingdoms, but one that lives near a kingdom long enough adopts it: it guards its cities, never burns its land, and its death is mourned.",
                isHeader: true);
            if (GameUiStyle.ToggleButton(
                $"Dragons Adopt Kingdoms: {(Config.EnableDragonProtectors ? "ON" : "OFF")}",
                Config.EnableDragonProtectors,
                $"Dragon Protectors|A wild dragon that settles within {Config.BondRadiusTiles:0} tiles of a kingdom's cities spares it, and after {Config.BondAfterYears} peaceful years resting there adopts it (at most {Config.MaxProtectorsPerKingdom} per kingdom). Attacking a courting dragon ends it."))
            {
                Config.EnableDragonProtectors = !Config.EnableDragonProtectors;
                SaveConfig();
                setStatus($"Dragon Protectors: {(Config.EnableDragonProtectors ? "ON" : "OFF")}");
            }
            if (GameUiStyle.ToggleButton(
                $"Protectors Raid Enemy Cities: {(Config.RaidEnemyCities ? "ON" : "OFF")}",
                Config.RaidEnemyCities,
                "Dragon Raids|When no enemy is near home, a protector flies off to burn the nearest city of a kingdom its kingdom is at war with."))
            {
                Config.RaidEnemyCities = !Config.RaidEnemyCities;
                SaveConfig();
            }
            if (GameUiStyle.Button(
                "Bless Wild Dragons (bond to nearest kingdom)",
                "Bless the Dragons|Every wild dragon bonds right away with the kingdom of the nearest city, if that kingdom has room for a protector."))
            {
                int n = BondAllNow();
                setStatus(n > 0 ? $"{n} dragon{(n == 1 ? "" : "s")} now protect a kingdom." : "No wild dragon could bond (none, or every kingdom near one already has its dragon).");
            }
            foreach (var b in Bonds.Values.Take(4))
            {
                GameUiStyle.Subtle($"• {b.DragonName} guards {(b.Kingdom != null ? b.Kingdom.name : "?")}");
            }
        }

        // ── Helpers ─────────────────────────────────────────────────────────────────────────────

        private static ActorAsset DragonActorAsset() => AssetManager.actor_library?.get("dragon");

        private static Kingdom WildDragons()
        {
            try { return MapBox.instance?.kingdoms_wild?.get("dragons"); } catch { return null; }
        }

        private static bool IsSameLivingDragon(Actor d, long id)
            => d != null && d.isAlive() && d.data != null && d.data.id == id && d.asset != null && d.asset.id == "dragon";

        private static bool IsWildDragon(Actor d)
        {
            if (d == null || !d.isAlive() || d.data == null || d.current_tile == null) return false;
            if (d.hasTrait("zombie")) return false;
            if (Bonds.ContainsKey(d.data.id)) return false;
            return d.kingdom == null || d.kingdom.wild;
        }

        private static Dragon DragonOf(Actor a)
        {
            if (a?.children_special == null) return null;
            foreach (var c in a.children_special) if (c is Dragon dc) return dc;
            return null;
        }

        private static WorldTile CityTile(City c)
        {
            if (c == null || !c.isAlive()) return null;
            try { return c.getTile(false); } catch { return null; }
        }

        private static City NearestCity(MapBox world, WorldTile from, float radius)
        {
            if (from == null || world.cities == null) return null;
            float r2 = radius * radius;
            City best = null;
            float bestD = r2;
            foreach (City c in world.cities)
            {
                if (c?.kingdom == null || !c.kingdom.isCiv()) continue;
                WorldTile t = CityTile(c);
                if (t == null) continue;
                float dx = t.x - from.x, dy = t.y - from.y;
                float dd = dx * dx + dy * dy;
                if (dd <= bestD) { bestD = dd; best = c; }
            }
            return best;
        }

        private static Kingdom FindKingdom(MapBox world, long id)
        {
            try { return world.kingdoms?.get(id); } catch { return null; }
        }

        private static int CountProtectors(Kingdom k) => k != null && ProtectedKingdoms.TryGetValue(k.id, out int n) ? n : 0;

        private static void Recount()
        {
            ProtectedKingdoms.Clear();
            foreach (var b in Bonds.Values)
            {
                if (b.Kingdom == null) continue;
                ProtectedKingdoms.TryGetValue(b.Kingdom.id, out int n);
                ProtectedKingdoms[b.Kingdom.id] = n + 1;
            }
        }

        private static string SafeName(Actor a, string fallback)
        {
            try { string n = a.getName(); return string.IsNullOrEmpty(n) ? fallback : n; } catch { return fallback; }
        }

        private static void Toast(string msg)
        {
            try { WorldTip.showNowTop(msg, false); } catch { }
        }

        // EraChronicle's Hall of Legends, if it's installed: found by reflection once, never required
        private static MethodInfo _legendMethod;
        private static int _legendLookups;
        private static float _nextLegendLookup;

        private static void Legend(string kind, string name, string kingdom, string text)
        {
            try
            {
                if (_legendMethod == null)
                {
                    // finding another mod's type walks every loaded assembly, which is slow: back off, stop after a few tries
                    if (_legendLookups >= 4 || Time.unscaledTime < _nextLegendLookup) return;
                    _legendLookups++;
                    _nextLegendLookup = Time.unscaledTime + 60f;
                    foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var t = asm.GetType("EraChronicle.Main", false);
                        var m = t?.GetMethod("RecordLegendEvent", BindingFlags.Public | BindingFlags.Static);
                        if (m != null) { _legendMethod = m; break; }
                    }
                    if (_legendMethod == null) return;
                }
                _legendMethod.Invoke(null, new object[] { kind, name, "dragon", kingdom, text });
            }
            catch { }
        }
    }
}
