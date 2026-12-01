// Optional frame-time breakdown for a lab session ("profile_timing": true in the session file).
// Three sources, all reset at the start of every run:
//  - the game's own Bench sections (MapBox.Update, simulation, actors, buildings, zones, ...),
//    switched on for the session and collected from Bench.benchEnd;
//  - every actor/building batch job (b6_updateAI, b5_checkPathMovement, ...) and the big
//    MapBox update steps, timed with a Stopwatch prefix/postfix;
//  - every suite patch method and every suite MonoBehaviour Update/LateUpdate/OnGUI.
// The timing itself costs a little, so fps comparisons should come from runs without it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BalanceLabQA
{
    public static class Profiler
    {
        private static readonly string[] SuiteNs = { "SuiteHub", "CoreScale", "VisualPolish", "GrandWarfare", "LinkedContinents", "EraChronicle", "ApexFactions", "WorldRelics", "CoopHost", "ModernAge", "LivingWorld" };
        private static readonly string[] MapBoxSteps =
        {
            "Update", "updateSimulation", "updateActors", "updateBuildings", "updateCities", "updateWorldBehaviours",
            "updateDirtyMetaContainersAndCleanup", "checkObjectsToDestroy", "updateObjectAge", "renderStuff",
            "calculateVisibleObjects", "updateDynamicSprites", "updateMapLayers", "checkEventUnitsDestroy",
            "updateMetaHistory", "checkMainSimulationUpdate", "updateTimerNutrition", "checkDirtyUnits",
        };

        public static bool Installed;
        private static Harmony _h;
        private static readonly List<string> Names = new List<string>();
        private static readonly Dictionary<string, int> ByName = new Dictionary<string, int>();
        private static readonly Dictionary<MethodBase, int> Index = new Dictionary<MethodBase, int>();
        private static long[] _total = new long[1024], _frame = new long[1024], _worst = new long[1024], _calls = new long[1024];
        private static int _frames;
        private static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

        private static int Bucket(string name)
        {
            if (ByName.TryGetValue(name, out int i)) return i;
            i = Names.Count;
            Names.Add(name);
            ByName[name] = i;
            if (i >= _total.Length)
            {
                Array.Resize(ref _total, i * 2); Array.Resize(ref _frame, i * 2);
                Array.Resize(ref _worst, i * 2); Array.Resize(ref _calls, i * 2);
            }
            return i;
        }

        public static void Pre(MethodBase __originalMethod, out long __state) { __state = Stopwatch.GetTimestamp(); }

        public static void Post(MethodBase __originalMethod, long __state)
        {
            long d = Stopwatch.GetTimestamp() - __state;
            if (Index.TryGetValue(__originalMethod, out int i)) { _frame[i] += d; _calls[i]++; }
        }

        // Bench.benchEnd returns the section's elapsed seconds
        public static void BenchPost(string pID, string pGroupID, double __result)
        {
            if (__result <= 0 || pID == null) return;
            int i = Bucket("bench:" + (string.IsNullOrEmpty(pGroupID) ? "" : pGroupID + "/") + pID);
            _frame[i] += (long)(__result * Stopwatch.Frequency);
            _calls[i]++;
        }

        private static string ModOf(Type t)
        {
            string ns = t?.Namespace ?? "";
            foreach (var x in SuiteNs) if (ns == x || ns.StartsWith(x + ".")) return x;
            return null;
        }

        public static void Install(List<string> extra = null)
        {
            if (Installed) return;
            Installed = true;
            _h = new Harmony("dev.3hz.worldbox.balancelabqa.profiler");
            var pre = new HarmonyMethod(typeof(Profiler), nameof(Pre));
            var post = new HarmonyMethod(typeof(Profiler), nameof(Post));
            int n = 0, fail = 0;
            void Add(MethodBase m, string name)
            {
                if (m == null || Index.ContainsKey(m) || m.IsGenericMethod || m.ContainsGenericParameters || m.IsAbstract) return;
                if (m.DeclaringType != null && m.DeclaringType.ContainsGenericParameters) return;
                try { Index[m] = Bucket(name); _h.Patch(m, prefix: pre, postfix: post); n++; }
                catch { Index.Remove(m); fail++; }
            }

            // suite patches first (before we add our own to the patched-method list)
            var suitePatches = new List<KeyValuePair<MethodBase, string>>();
            foreach (var orig in Harmony.GetAllPatchedMethods().ToList())
            {
                var info = Harmony.GetPatchInfo(orig);
                if (info == null) continue;
                foreach (var p in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers))
                {
                    string mod = ModOf(p.PatchMethod?.DeclaringType);
                    if (mod != null) suitePatches.Add(new KeyValuePair<MethodBase, string>(p.PatchMethod, $"{mod}:patch {orig.DeclaringType?.Name}.{orig.Name}"));
                }
            }
            foreach (var kv in suitePatches) Add(kv.Key, kv.Value);

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); } catch { continue; }
                foreach (var t in types)
                {
                    if (ModOf(t) == null || !typeof(MonoBehaviour).IsAssignableFrom(t)) continue;
                    foreach (var mname in new[] { "Update", "LateUpdate", "FixedUpdate", "OnGUI" })
                    {
                        var m = t.GetMethod(mname, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                        if (m != null) Add(m, $"{ModOf(t)}:{t.Name}.{mname}");
                    }
                }
            }

            // the game's batch jobs and big update steps
            foreach (var t in new[] { typeof(BatchActors), typeof(BatchBuildings) })
            {
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.ReturnType != typeof(void) || m.GetParameters().Length != 0) continue;
                    if (!System.Text.RegularExpressions.Regex.IsMatch(m.Name, "^(u\\d|b\\d|update)")) continue;
                    Add(m, $"job:{t.Name}.{m.Name}");
                }
            }
            foreach (var name in MapBoxSteps)
            {
                foreach (var m in typeof(MapBox).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (m.Name == name) Add(m, $"game:MapBox.{name}");
            }

            // extra game methods named in the request ("Actor.goTo"): every overload
            foreach (var spec in extra ?? new List<string>())
            {
                int dot = spec.LastIndexOf('.');
                if (dot <= 0) continue;
                var t = AccessTools.TypeByName(spec.Substring(0, dot));
                if (t == null) continue;
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (m.Name == spec.Substring(dot + 1)) Add(m, "extra:" + spec + "(" + m.GetParameters().Length + ")");
            }

            // the game's own benchmark sections
            try
            {
                var benchEnd = AccessTools.Method(typeof(Bench), "benchEnd");
                _h.Patch(benchEnd, postfix: new HarmonyMethod(typeof(Profiler), nameof(BenchPost)));
                Bench.bench_enabled = true;
            }
            catch (Exception e) { Debug.LogWarning("[BalanceLabQA] Bench hook failed: " + e.Message); }
            Debug.Log($"[BalanceLabQA] profiler timing {n} methods ({fail} failed)");
        }

        public static void Reset()
        {
            Array.Clear(_total, 0, _total.Length); Array.Clear(_frame, 0, _frame.Length);
            Array.Clear(_worst, 0, _worst.Length); Array.Clear(_calls, 0, _calls.Length);
            _frames = 0;
        }

        // once per frame, from the harness's LateUpdate
        public static void EndFrame(bool count)
        {
            int n = Names.Count;
            for (int i = 0; i < n; i++)
            {
                long f = _frame[i];
                if (f == 0) continue;
                _frame[i] = 0;
                if (!count) continue;
                _total[i] += f;
                if (f > _worst[i]) _worst[i] = f;
            }
            if (count) _frames++;
        }

        public static List<Dictionary<string, object>> Results(int top = 90)
        {
            var rows = new List<Dictionary<string, object>>();
            int frames = Math.Max(1, _frames);
            for (int i = 0; i < Names.Count; i++)
            {
                if (_total[i] == 0) continue;
                rows.Add(new Dictionary<string, object>
                {
                    { "name", Names[i] },
                    { "total_ms", Math.Round(_total[i] * TickMs, 1) },
                    { "ms_per_frame", Math.Round(_total[i] * TickMs / frames, 3) },
                    { "worst_frame_ms", Math.Round(_worst[i] * TickMs, 2) },
                    { "calls", _calls[i] },
                });
            }
            return rows.OrderByDescending(r => (double)r["total_ms"]).Take(top).ToList();
        }

        public static int Frames => _frames;
    }
}
