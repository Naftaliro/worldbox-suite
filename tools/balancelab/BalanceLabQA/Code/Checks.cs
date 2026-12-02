using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BalanceLabQA
{
    /// <summary>A call into a suite mod at a set time of a run: "LivingWorld.Main.TriggerTectonicRift".</summary>
    public class LabAction
    {
        public float at = 15f;          // real seconds into the run
        public string call = "";        // "Namespace.Type.Member": a method on the type's Instance, or a static one
        public string arg = "";         // "" = no argument, "city" = the tile of the biggest city, "center" = the map's middle tile
        public List<string> with = new List<string>();    // only when all these suite mods are loaded (by namespace)
        public List<string> without = new List<string>(); // and none of these
    }

    /// <summary>
    /// Reflection helpers for the checks a session can ask for: actions (call a suite mod's method by
    /// name), probes (read a value by path, with ".Count" on collections) and a few hand-made world
    /// states (a unit with a trait, a ruin site) for the save-and-reload checks. Every lookup
    /// tolerates the mod being absent: the result then says "missing".
    /// </summary>
    public static class Checks
    {
        public static bool ModLoaded(string ns) => FindType(ns + ".Main") != null;

        /// <summary>Whether an action applies to the mods loaded in this launch.</summary>
        public static bool Applies(LabAction a)
        {
            foreach (string m in a.with ?? new List<string>()) if (!ModLoaded(m)) return false;
            foreach (string m in a.without ?? new List<string>()) if (ModLoaded(m)) return false;
            return true;
        }

        private static Type FindType(string fullName)
        {
            try { return AccessTools.TypeByName(fullName); } catch { return null; }
        }

        private static object InstanceOf(Type t)
        {
            var p = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return p?.GetValue(null);
        }

        private static object ArgFor(string arg)
        {
            var world = MapBox.instance;
            if (world == null) return null;
            if (arg == "center") return world.GetTile(MapBox.width / 2, MapBox.height / 2);
            if (arg == "city")
            {
                City best = null;
                foreach (City c in world.cities)
                    if (c != null && c.isAlive() && (best == null || c.getPopulationPeople() > best.getPopulationPeople())) best = c;
                return best?.getTile();
            }
            return null;
        }

        public static string Call(LabAction a)
        {
            int dot = a.call.LastIndexOf('.');
            if (dot <= 0) return "bad call";
            Type t = FindType(a.call.Substring(0, dot));
            if (t == null) return "missing type";
            string name = a.call.Substring(dot + 1);
            object arg = string.IsNullOrEmpty(a.arg) ? null : ArgFor(a.arg);
            var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)
                .Where(m => m.Name == name && m.GetParameters().Length == (arg == null ? 0 : 1)).ToList();
            if (methods.Count == 0) return "missing method";
            MethodInfo mi = methods[0];
            object target = mi.IsStatic ? null : InstanceOf(t);
            if (!mi.IsStatic && target == null) return "no instance";
            object res = mi.Invoke(target, arg == null ? null : new[] { arg });
            return res == null ? "(null)" : res.ToString();
        }

        /// <summary>Reads "Namespace.Type.Member[.Member...]"; a trailing ".Count" works on any collection.</summary>
        public static object Probe(string path)
        {
            try
            {
                string[] parts = path.Split('.');
                for (int split = parts.Length - 1; split >= 1; split--)
                {
                    Type t = FindType(string.Join(".", parts, 0, split));
                    if (t == null) continue;
                    object cur = null;
                    Type curType = t;
                    for (int i = split; i < parts.Length; i++)
                    {
                        string m = parts[i];
                        if (m == "Count" && cur is ICollection col) { cur = col.Count; curType = typeof(int); continue; }
                        const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                        var prop = curType.GetProperty(m, f);
                        if (prop != null) { cur = prop.GetValue(prop.GetGetMethod(true).IsStatic ? null : cur); curType = cur?.GetType() ?? prop.PropertyType; continue; }
                        var field = curType.GetField(m, f);
                        if (field != null) { cur = field.GetValue(field.IsStatic ? null : cur); curType = cur?.GetType() ?? field.FieldType; continue; }
                        return "missing member " + m;
                    }
                    return cur is ICollection c2 && !(cur is string) ? (object)("count=" + c2.Count) : cur;
                }
                return "missing type";
            }
            catch (Exception e)
            {
                return "error: " + (e.InnerException ?? e).Message;
            }
        }

        /// <summary>The world's own custom data keys (what the mods put into the save).</summary>
        public static List<string> CustomDataKeys()
        {
            var keys = new List<string>();
            try
            {
                var stats = MapBox.instance?.map_stats;
                object cd = stats?.custom_data;
                if (cd == null) return keys;
                for (Type t = cd.GetType(); t != null && t != typeof(object); t = t.BaseType)
                {
                    foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                    {
                        if (f.GetValue(cd) is IDictionary d && d.Count > 0)
                            foreach (var k in d.Keys)
                            {
                                object v = d[k];
                                if (v is string s && s.Length == 0) continue;
                                keys.Add(f.Name + ":" + k);
                            }
                    }
                }
            }
            catch (Exception e) { keys.Add("error: " + e.Message); }
            return keys;
        }

        /// <summary>How many living units carry a trait id (by their saved trait ids, so unknown traits count too).</summary>
        public static int UnitsWithTrait(string traitId)
        {
            int n = 0;
            var alive = MapBox.instance?.units?.units_only_alive;
            if (alive == null) return 0;
            foreach (Actor a in alive.ToList())
            {
                try { if (a != null && a.hasTrait(traitId)) n++; } catch { }
            }
            return n;
        }

        /// <summary>Gives a few civilized units a trait (e.g. GrandWarfare's suite_spy), when the trait exists.</summary>
        public static int GiveTrait(string traitId, int count)
        {
            if (AssetManager.traits == null || !AssetManager.traits.has(traitId)) return -1;
            int n = 0;
            foreach (Actor a in MapBox.instance.units.units_only_alive.ToList())
            {
                if (n >= count) break;
                if (a == null || !a.isAlive() || a.kingdom == null || !a.kingdom.isCiv()) continue;
                try { a.addTrait(traitId); n++; } catch { }
            }
            return n;
        }

        /// <summary>Puts a made-up fallen-city ruin site into WorldRelics, so its save-and-reload can be checked.</summary>
        public static string AddRuinSite()
        {
            Type siteT = FindType("WorldRelics.FallenRuinSite");
            Type sysT = FindType("WorldRelics.RuinsDecaySystem");
            if (siteT == null || sysT == null) return "missing";
            object site = Activator.CreateInstance(siteT);
            siteT.GetField("CityName").SetValue(site, "Lab Ruin");
            siteT.GetField("KingdomName").SetValue(site, "Lab Realm");
            siteT.GetField("FallYear").SetValue(site, MapBox.instance.map_stats.history_current_year - 50);
            siteT.GetField("CenterX").SetValue(site, MapBox.width / 2);
            siteT.GetField("CenterY").SetValue(site, MapBox.height / 2);
            var walls = siteT.GetField("WallTiles").GetValue(site);
            var add = walls.GetType().GetMethod("Add");
            for (int i = 0; i < 8; i++) add.Invoke(walls, new object[] { ValueTuple.Create(MapBox.width / 2 + i, MapBox.height / 2) });
            var list = (IList)sysT.GetField("RuinSites").GetValue(null);
            list.Add(site);
            return "ok, sites=" + list.Count;
        }

        /// <summary>Asks the game's camera to zoom right in and reports how close it really got (vanilla stops at 10).</summary>
        public static string ZoomIn()
        {
            var cam = UnityEngine.Object.FindObjectOfType<MoveCamera>();
            if (cam == null) return "no camera";
            AccessTools.Method(typeof(MoveCamera), "forceZoom")?.Invoke(cam, new object[] { 1f });
            return "orthographicSize=" + Camera.main.orthographicSize.ToString("0.00");
        }

        /// <summary>SuiteHub's world builder: pick a size preset by index and generate right away (replaces the open world).</summary>
        public static string WorldBuilder(int sizeIdx)
        {
            Type t = FindType("SuiteHub.MultiContinentGenerator");
            if (t == null) return "missing";
            t.GetField("_sizeIdx", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, sizeIdx);
            t.GetMethod("GenerateNow", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, null);
            return (t.GetField("_statusMsg", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as string) ?? "requested";
        }

        /// <summary>Sum of ModernAge tech tiers over all kingdoms (0 without ModernAge).</summary>
        public static object ModernTiers()
        {
            Type t = FindType("ModernAge.GeopoliticsAndTradeSystem");
            if (t == null) return "missing";
            var states = t.GetField("States")?.GetValue(null) as IDictionary;
            if (states == null) return "missing";
            int sum = 0;
            foreach (var v in states.Values)
                if (v?.GetType().GetField("TechTier")?.GetValue(v) is int tier) sum += tier;
            return sum;
        }

        // ---------- intensity scenes (vanilla game calls only, so they run the same with and without the suite) ----------

        private static readonly System.Random SceneRng = new System.Random(4242);

        private static List<Kingdom> CivKingdomsBySize()
        {
            return MapBox.instance.kingdoms.ToList()
                .Where(k => k != null && k.isAlive() && k.isCiv())
                .OrderByDescending(k => k.getPopulationPeople()).ThenBy(k => k.id).ToList();
        }

        /// <summary>Starts up to n wars between the biggest kingdoms that aren't fighting each other yet (biggest first).</summary>
        public static string StartWars(int n)
        {
            var world = MapBox.instance;
            var ks = CivKingdomsBySize();
            var started = new List<string>();
            // first pass: neighbours whose capitals stand on the same island (they can actually march);
            // second pass: anyone, biggest first
            for (int pass = 0; pass < 2 && started.Count < n; pass++)
                for (int i = 0; i < ks.Count && started.Count < n; i++)
                    for (int j = i + 1; j < ks.Count && started.Count < n; j++)
                    {
                        if (world.wars.isInWarWith(ks[i], ks[j])) continue;
                        if (pass == 0)
                        {
                            WorldTile a = ks[i].capital?.getTile(), b = ks[j].capital?.getTile();
                            if (a == null || b == null || !a.isSameIsland(b)) continue;
                        }
                        War w = world.diplomacy.startWar(ks[i], ks[j], WarTypeLibrary.normal, true);
                        if (w != null) started.Add($"{ks[i].name}({ks[i].getPopulationPeople()}) vs {ks[j].name}({ks[j].getPopulationPeople()}){(pass == 0 ? " same island" : "")}");
                    }
            return "wars=" + started.Count + ": " + string.Join("; ", started);
        }

        private static WorldTile RandomLand(int tries = 200)
        {
            var world = MapBox.instance;
            for (int i = 0; i < tries; i++)
            {
                WorldTile t = world.GetTile(SceneRng.Next(MapBox.width), SceneRng.Next(MapBox.height));
                if (t?.Type != null && t.Type.ground && !t.Type.liquid && !t.Type.block) return t;
            }
            return null;
        }

        /// <summary>Spawns n wild units of an asset in packs of 50 on random land, like a horde breaking out.</summary>
        public static string SpawnHorde(string asset, int n)
        {
            var world = MapBox.instance;
            if (AssetManager.actor_library == null || !AssetManager.actor_library.has(asset)) return "no asset " + asset;
            int made = 0;
            WorldTile centre = null;
            for (int i = 0; i < n; i++)
            {
                if (i % 50 == 0) centre = RandomLand();
                if (centre == null) continue;
                WorldTile t = world.GetTile(centre.x + SceneRng.Next(-4, 5), centre.y + SceneRng.Next(-4, 5));
                if (t?.Type == null || t.Type.liquid || !t.Type.ground) t = centre;
                if (world.units.spawnNewUnit(asset, t, false, false, 0f, null, false, true) != null) made++;
            }
            return "spawned=" + made;
        }

        /// <summary>Every living unit of an asset dies at once: "kill" through the game's own damage path
        /// (full-health hit, divine), "remove" straight away (dieAndDestroy, what a population cap does).</summary>
        public static string KillAll(string asset, bool remove)
        {
            int n = 0;
            foreach (Actor a in MapBox.instance.units.units_only_alive.ToList())
            {
                if (a == null || !a.isAlive() || a.asset == null || a.asset.id != asset) continue;
                try
                {
                    if (remove) a.dieAndDestroy(AttackType.None);
                    else a.getHitFullHealth(AttackType.Divine);
                    n++;
                }
                catch { }
            }
            return (remove ? "removed=" : "killed=") + n;
        }

        /// <summary>Uses a god power (its click action) n times: on random tiles of the biggest cities when
        /// there are any, else on random land.</summary>
        public static string UsePower(string powerId, int n)
        {
            GodPower p = AssetManager.powers?.get(powerId);
            if (p == null) return "no power " + powerId;
            var action = p.click_action ?? p.click_special_action;
            // bombs and other drops have no click action: the power drops its drop_id where it's used
            if (action == null && !string.IsNullOrEmpty(p.drop_id)) action = (tile, id) => AssetManager.powers.spawnDrops(tile, p);
            if (action == null) return "power has no click action";
            var cities = MapBox.instance.cities.ToList().Where(c => c != null && c.isAlive()).OrderByDescending(c => c.getPopulationPeople()).ThenBy(c => c.id).Take(8).ToList();
            int ok = 0;
            for (int i = 0; i < n; i++)
            {
                WorldTile t = null;
                if (cities.Count > 0)
                {
                    WorldTile c = cities[i % cities.Count].getTile();
                    if (c != null) t = MapBox.instance.GetTile(c.x + SceneRng.Next(-12, 13), c.y + SceneRng.Next(-12, 13));
                }
                t = t ?? RandomLand();
                if (t == null) continue;
                try { if (action(t, powerId)) ok++; } catch { }
            }
            return powerId + " used=" + ok + "/" + n;
        }

        /// <summary>Every numeric field of the world's statistics (births, deaths by cause, wars, kingdoms...).</summary>
        public static Dictionary<string, double> MapStatsSnapshot()
        {
            var d = new Dictionary<string, double>();
            var s = MapBox.instance?.map_stats;
            if (s == null) return d;
            void Put(string name, object v)
            {
                if (name.StartsWith("id_") || d.ContainsKey(name)) return;
                if (v is int i) d[name] = i;
                else if (v is long l) d[name] = l;
                else if (v is double db) d[name] = Math.Round(db, 3);
                else if (v is float fl) d[name] = Math.Round(fl, 3);
            }
            foreach (var f in s.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                try { Put(f.Name, f.GetValue(s)); } catch { }
            }
            foreach (var p in s.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                try { Put(p.Name, p.GetValue(s)); } catch { }
            }
            return d;
        }

        // ---------- saving the lab's own world copy ----------

        private static readonly MethodInfo SaveToCurrentPath = AccessTools.Method(typeof(SaveManager), "saveToCurrentPath");

        /// <summary>Saves the open world to the current path, which the harness set to the run's lab copy.</summary>
        public static string SaveLabCopy(string folder)
        {
            string current = SaveManager.currentSavePath ?? "";
            if (string.IsNullOrEmpty(folder) || Norm(current) != Norm(folder))
                return "refused: current path " + current + " isn't the lab copy " + folder;
            // static in some game versions, an instance method on MapBox.save_manager in others
            object target = SaveToCurrentPath.IsStatic ? null : MapBox.instance.save_manager;
            SaveToCurrentPath.Invoke(target, null);
            return "saved";
        }

        private static string Norm(string p) => (p ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
    }
}
