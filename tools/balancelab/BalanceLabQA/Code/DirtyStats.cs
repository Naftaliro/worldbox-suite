// Optional stat-refresh breakdown for a lab session ("dirty_stats": true in the session file).
// Counts who marks units' stats dirty (the calling game method, and whether the unit was clean
// before, i.e. the call caused a recalculation) and how many units recalculate per tick, with the
// time it takes. Finding the caller walks the stack, which is slow: compare fps from runs without
// it. Measurement only: nothing changes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

namespace BalanceLabQA
{
    public static class DirtyStats
    {
        public static bool Installed;
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, long[]> ByCaller = new Dictionary<string, long[]>(); // calls, made dirty
        private static long _recalcs, _recalcTicks, _ticks;
        private static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

        public static void Install()
        {
            if (Installed) return;
            Installed = true;
            var h = new Harmony("dev.3hz.worldbox.balancelabqa.dirtystats");
            h.Patch(AccessTools.Method(typeof(BaseSimObject), "setStatsDirty"),
                prefix: new HarmonyMethod(typeof(DirtyStats), nameof(DirtyPre)));
            h.Patch(AccessTools.Method(typeof(Actor), "updateStats"),
                prefix: new HarmonyMethod(typeof(DirtyStats), nameof(StatsPre)),
                postfix: new HarmonyMethod(typeof(DirtyStats), nameof(StatsPost)));
            h.Patch(AccessTools.Method(typeof(MapBox), "updateSimulation"),
                prefix: new HarmonyMethod(typeof(DirtyStats), nameof(TickPre)));
        }

        public static void Reset()
        {
            lock (Gate) { ByCaller.Clear(); _recalcs = _recalcTicks = _ticks = 0; }
        }

        private static void TickPre() { _ticks++; }

        private static void DirtyPre(BaseSimObject __instance)
        {
            if (!(__instance is Actor)) return;
            bool wasClean;
            try { wasClean = !__instance.isStatsDirty(); } catch { wasClean = false; }
            string caller = "?";
            try
            {
                // 0 = this prefix, 1 = the patched setStatsDirty, 2+ = callers (skip Actor.setStatsDirty's own forwarding)
                var st = new StackTrace(2, false);
                for (int i = 0; i < Math.Min(st.FrameCount, 4); i++)
                {
                    var m = st.GetFrame(i)?.GetMethod();
                    if (m == null) continue;
                    if (m.Name == "setStatsDirty" || m.Name.StartsWith("DMD<")) continue;
                    caller = (m.DeclaringType?.Name ?? "") + "." + m.Name;
                    break;
                }
            }
            catch { }
            lock (Gate)
            {
                if (!ByCaller.TryGetValue(caller, out var c)) ByCaller[caller] = c = new long[2];
                c[0]++;
                if (wasClean) c[1]++;
            }
        }

        private static void StatsPre(Actor __instance, out long __state)
        {
            __state = 0;
            try { if (__instance.isStatsDirty()) __state = Stopwatch.GetTimestamp(); } catch { }
        }

        private static void StatsPost(long __state)
        {
            if (__state == 0) return;
            long d = Stopwatch.GetTimestamp() - __state;
            lock (Gate) { _recalcs++; _recalcTicks += d; }
        }

        public static Dictionary<string, object> Results()
        {
            lock (Gate)
            {
                double t = Math.Max(1, _ticks);
                return new Dictionary<string, object>
                {
                    { "ticks", _ticks },
                    { "recalcs_per_tick", Math.Round(_recalcs / t, 1) },
                    { "recalc_ms_per_tick", Math.Round(_recalcTicks * TickMs / t, 3) },
                    { "us_per_recalc", _recalcs > 0 ? Math.Round(_recalcTicks * TickMs * 1000 / _recalcs, 1) : 0 },
                    { "callers", ByCaller.OrderByDescending(kv => kv.Value[1]).Take(40).Select(kv => new Dictionary<string, object>
                        { { "caller", kv.Key }, { "calls_per_tick", Math.Round(kv.Value[0] / t, 2) }, { "made_dirty_per_tick", Math.Round(kv.Value[1] / t, 2) } }).ToList() },
                };
            }
        }
    }
}
