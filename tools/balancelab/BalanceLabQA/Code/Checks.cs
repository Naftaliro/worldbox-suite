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
