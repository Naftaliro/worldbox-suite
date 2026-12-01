// Optional pathfinding breakdown for a lab session ("path_stats": true in the session file).
// Every ActorMove.goTo call is put in a bucket by the unit's kind (land, water, boat, flying),
// whether the target is on its own island, and how it ended (refused, no path, a path cut at the
// 4th region, a full path), with the time spent in goTo and in the A* search (MapBox.calcPath) and
// the A* nodes it closed. It also counts calls that repeat a unit's previous target, after a
// refusal or an empty path, which is what a cache could save. Measurement only: nothing changes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;

namespace BalanceLabQA
{
    public static class PathStats
    {
        public static bool Installed;

        private class Bucket
        {
            public long Calls, Ticks, AStarTicks, AStarCalls, Nodes;
        }

        private class Last
        {
            public int Tile, Tick;
            public bool Failed;
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Bucket> Buckets = new Dictionary<string, Bucket>();
        private static readonly Dictionary<long, Last> LastByActor = new Dictionary<long, Last>();
        private static readonly long[] NodeHist = new long[6], NodeHistTicks = new long[6];
        private static long _repeatSame, _repeatSameTicks, _repeatFailed, _repeatFailedTicks, _ticksSeen;
        private static int _tick;
        private static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

        [ThreadStatic] private static long _astarTicks, _astarCalls, _nodes;
        [ThreadStatic] private static int _depth;

        public static void Install()
        {
            if (Installed) return;
            Installed = true;
            var h = new Harmony("dev.3hz.worldbox.balancelabqa.pathstats");
            h.Patch(AccessTools.Method(typeof(ActorMove), "goTo"),
                prefix: new HarmonyMethod(typeof(PathStats), nameof(GoToPre)),
                postfix: new HarmonyMethod(typeof(PathStats), nameof(GoToPost)));
            h.Patch(AccessTools.Method(typeof(MapBox), "calcPath"),
                prefix: new HarmonyMethod(typeof(PathStats), nameof(CalcPre)),
                postfix: new HarmonyMethod(typeof(PathStats), nameof(CalcPost)));
            h.Patch(AccessTools.Method(typeof(MapBox), "updateSimulation"),
                prefix: new HarmonyMethod(typeof(PathStats), nameof(TickPre)));
        }

        public static void Reset()
        {
            lock (Gate)
            {
                Buckets.Clear(); LastByActor.Clear();
                Array.Clear(NodeHist, 0, NodeHist.Length); Array.Clear(NodeHistTicks, 0, NodeHistTicks.Length);
                _repeatSame = _repeatSameTicks = _repeatFailed = _repeatFailedTicks = _ticksSeen = 0;
            }
        }

        private static void TickPre() { _tick++; _ticksSeen++; }

        public struct GoState
        {
            public long Start;
            public bool Same;
        }

        private static void GoToPre(Actor pActor, WorldTile pTileTarget, out GoState __state)
        {
            __state = new GoState { Start = Stopwatch.GetTimestamp() };
            _depth++;
            _astarTicks = 0; _astarCalls = 0; _nodes = 0;
            try { __state.Same = pActor?.current_tile != null && pTileTarget != null && pActor.current_tile.isSameIsland(pTileTarget); } catch { }
        }

        private static void GoToPost(Actor pActor, WorldTile pTileTarget, ai.ExecuteEvent __result, GoState __state)
        {
            _depth--;
            long d = Stopwatch.GetTimestamp() - __state.Start;
            if (pActor == null) return;
            string kind;
            try
            {
                kind = pActor.asset != null && pActor.asset.is_boat ? "boat"
                    : pActor.isFlying() ? "fly"
                    : pActor.isWaterCreature() ? "water" : "land";
            }
            catch { kind = "?"; }
            string outcome;
            if ((int)__result != 0) outcome = "refused";
            else if (_astarCalls == 0) outcome = "noAStar";
            else if (pActor.current_path == null || pActor.current_path.Count == 0) outcome = "empty";
            else if (EpPathFinding.cs.AStarFinder.result_split_path) outcome = "split";
            else outcome = "ok";
            string key = kind + "|" + (__state.Same ? "same" : "other") + "|" + outcome;
            bool failed = outcome == "refused" || outcome == "empty";
            lock (Gate)
            {
                if (!Buckets.TryGetValue(key, out var b)) Buckets[key] = b = new Bucket();
                b.Calls++; b.Ticks += d; b.AStarTicks += _astarTicks; b.AStarCalls += _astarCalls; b.Nodes += _nodes;
                if (_astarCalls > 0)
                {
                    int h = _nodes < 50 ? 0 : _nodes < 200 ? 1 : _nodes < 1000 ? 2 : _nodes < 5000 ? 3 : _nodes < 20000 ? 4 : 5;
                    NodeHist[h]++; NodeHistTicks[h] += _astarTicks;
                }
                int tile = pTileTarget != null ? pTileTarget.tile_id : -1;
                if (LastByActor.TryGetValue(pActor.data.id, out var last))
                {
                    if (last.Tile == tile)
                    {
                        _repeatSame++; _repeatSameTicks += d;
                        if (last.Failed) { _repeatFailed++; _repeatFailedTicks += d; }
                    }
                }
                else LastByActor[pActor.data.id] = last = new Last();
                last.Tile = tile; last.Tick = _tick; last.Failed = failed;
            }
        }

        private static void CalcPre(out long __state) { __state = Stopwatch.GetTimestamp(); }

        private static void CalcPost(MapBox __instance, long __state)
        {
            _astarTicks += Stopwatch.GetTimestamp() - __state;
            _astarCalls++;
            try { _nodes += __instance._search_grid_ground.closed_list_count; } catch { }
        }

        public static Dictionary<string, object> Results()
        {
            lock (Gate)
            {
                double ticks = Math.Max(1, _ticksSeen);
                var rows = Buckets.OrderByDescending(kv => kv.Value.Ticks).Select(kv => new Dictionary<string, object>
                {
                    { "bucket", kv.Key }, { "calls", kv.Value.Calls },
                    { "calls_per_tick", Math.Round(kv.Value.Calls / ticks, 2) },
                    { "ms_per_tick", Math.Round(kv.Value.Ticks * TickMs / ticks, 3) },
                    { "astar_ms_per_tick", Math.Round(kv.Value.AStarTicks * TickMs / ticks, 3) },
                    { "nodes_per_call", kv.Value.AStarCalls > 0 ? Math.Round((double)kv.Value.Nodes / kv.Value.AStarCalls, 1) : 0 },
                }).ToList();
                var hist = new List<Dictionary<string, object>>();
                string[] names = { "<50", "50-199", "200-999", "1000-4999", "5000-19999", ">=20000" };
                for (int i = 0; i < NodeHist.Length; i++)
                    hist.Add(new Dictionary<string, object> { { "nodes", names[i] }, { "searches", NodeHist[i] }, { "ms_per_tick", Math.Round(NodeHistTicks[i] * TickMs / ticks, 3) } });
                return new Dictionary<string, object>
                {
                    { "ticks", _ticksSeen }, { "buckets", rows }, { "astar_nodes", hist },
                    { "repeat_same_target", _repeatSame }, { "repeat_same_target_ms_per_tick", Math.Round(_repeatSameTicks * TickMs / ticks, 3) },
                    { "repeat_after_failure", _repeatFailed }, { "repeat_after_failure_ms_per_tick", Math.Round(_repeatFailedTicks * TickMs / ticks, 3) },
                };
            }
        }
    }
}
