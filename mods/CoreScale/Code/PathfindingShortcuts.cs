using System;
using System.Collections.Generic;
using EpPathFinding.cs;
using HarmonyLib;

namespace CoreScale
{
    /// <summary>
    /// Failed path memory: a unit that can't reach its target asks for the same path again and
    /// again (it waits a moment, then asks again, until its task gives up). Vanilla runs the whole
    /// A* search every time, a few hundred tiles, and finds nothing again. On a busy archipelago
    /// that's around a hundred wasted searches every simulation tick, a third of the frame.
    ///
    /// When a search finds no path, this remembers it: the start and end tile, the search's
    /// settings, the regions it was allowed to cross (in order), and which map chunks it looked at
    /// (every tile it stepped on and their neighbours). The next identical search is answered with
    /// the same "no path" without running, as long as nothing it looked at has changed: no tile type
    /// and no region in those chunks, and the same route of regions. The A* search reads nothing
    /// else, so its answer would be exactly the same. Any change in those chunks (a road, a field,
    /// terraforming, a new region) forgets the memory and the search runs again as in vanilla.
    /// Everything around the search (the route through the regions, the unit's target, its waiting)
    /// runs as in vanilla.
    /// </summary>
    [HarmonyPatch]
    public static class PathfindingShortcuts
    {
        /// <summary>Since the world loaded: searches answered from memory, failed searches remembered,
        /// memories found out of date (for the lab and the HUD).</summary>
        public static long Hits { get; private set; }
        public static long Stored { get; private set; }
        public static long Stale { get; private set; }

        /// <summary>Check mode for the Balance Lab: every answer from memory still runs the real search
        /// and counts it in Verified, or in Mismatches if the real search found a path after all.</summary>
        public static bool Verify;
        public static long Verified { get; private set; }
        public static long Mismatches { get; private set; }

        public static string EnableVerify()
        {
            Verify = true;
            return "verifying";
        }

        private static bool _expectEmpty;

        private const int MaxEntries = 20000;

        private sealed class Entry
        {
            public int Bits;
            public MapRegion[] Route = new MapRegion[8];
            public int RouteLen; // -1: the search ran without a region lock
            public int[] Chunks = new int[8], Epochs = new int[8];
            public int ChunkCount;
        }

        private static readonly Dictionary<long, Entry> Memory = new Dictionary<long, Entry>();

        // a change counter per map chunk: bumped whenever a tile's type or the chunk's regions change
        private static int[] _epoch = new int[256];

        // the regions locked for the search that's about to run (vanilla locks them just before it,
        // numbered along the route, and unlocks them right after)
        private static List<MapRegion> _route;

        private static bool _skipped;
        private static readonly HashSet<int> ChunkScratch = new HashSet<int>();

        public static void OnWorldLoaded()
        {
            Memory.Clear();
            Array.Clear(_epoch, 0, _epoch.Length);
            Hits = Stored = Stale = 0;
            _route = null;
        }

        private static bool On => Main.Settings != null && Main.Settings.RememberFailedPathSearches;

        private static int Epoch(int chunk) => chunk >= 0 && chunk < _epoch.Length ? _epoch[chunk] : 0;

        private static void Bump(MapChunk chunk)
        {
            if (chunk == null || chunk.id < 0) return;
            if (chunk.id >= _epoch.Length) Array.Resize(ref _epoch, Math.Max(chunk.id + 1, _epoch.Length * 2));
            _epoch[chunk.id]++;
        }

        // ---------- what changes the map under a search ----------

        // a tile's type (what A* reads) only changes in WorldTile.updateStats
        [HarmonyPrefix]
        [HarmonyPatch(typeof(WorldTile), "updateStats")]
        private static void TileStatsPrefix(WorldTile __instance, out TileTypeBase __state)
        {
            __state = __instance?.cur_tile_type;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(WorldTile), "updateStats")]
        private static void TileStatsPostfix(WorldTile __instance, TileTypeBase __state)
        {
            if (__instance != null && !ReferenceEquals(__instance.cur_tile_type, __state)) Bump(__instance.chunk);
        }

        // a chunk's regions are rebuilt here (tiles get new region objects)
        [HarmonyPostfix]
        [HarmonyPatch(typeof(MapChunk), nameof(MapChunk.calculateRegions))]
        private static void RegionsPostfix(MapChunk __instance)
        {
            Bump(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ActorMove), "lockRegionsForAStarSearch")]
        private static void LockPostfix(Actor pActor)
        {
            _route = pActor?.current_path_global;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ActorMove), "cleanRegionSearch")]
        private static void CleanPostfix()
        {
            _route = null;
        }

        // ---------- the search ----------

        private static int BitsOf(AStarParam p)
        {
            int b = 0;
            if (p.block) b |= 1;
            if (p.lava) b |= 2;
            if (p.ground) b |= 4;
            if (p.ocean) b |= 8;
            if (p.boat) b |= 16;
            if (p.roads) b |= 32;
            if (p.end_to_start_path) b |= 64;
            if (p.use_global_path_lock) b |= 128;
            b |= ((int)p.DiagonalMovement & 7) << 8;
            return b;
        }

        private static long KeyOf(AStarParam p)
        {
            WorldTile a = p.StartNode?.tile, b = p.EndNode?.tile;
            if (a == null || b == null) return -1;
            return ((long)a.tile_id << 32) | (uint)b.tile_id;
        }

        // the regions the search may cross: vanilla locks the route it found, or, without one, just
        // the start region; with no lock at all, none
        private static int RouteOf(AStarParam p, out List<MapRegion> route, out MapRegion single)
        {
            route = null;
            single = null;
            if (!p.use_global_path_lock) return -1;
            if (_route != null)
            {
                route = _route;
                return _route.Count;
            }
            WorldTile start = p.StartNode?.tile;
            single = start?.region;
            // vanilla locks only the start region when it found no route; nothing locked at all is its own case
            return single != null && single.used_by_path_lock ? 1 : 0;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AStarFinder), nameof(AStarFinder.FindPath))]
        private static bool FindPathPrefix(AStarParam pParam)
        {
            _skipped = false;
            _expectEmpty = false;
            if (!On || pParam == null) return true;
            try
            {
                long key = KeyOf(pParam);
                if (key < 0 || !Memory.TryGetValue(key, out Entry e)) return true;
                if (e.Bits != BitsOf(pParam) || !SameRoute(e, pParam) || !ChunksUnchanged(e))
                {
                    Memory.Remove(key);
                    Stale++;
                    return true;
                }
            }
            catch
            {
                return true;
            }
            Hits++;
            if (Verify)
            {
                _expectEmpty = true;
                return true;
            }
            // exactly what vanilla's search leaves behind when it finds nothing: no path, not split
            AStarFinder.result_split_path = false;
            _skipped = true;
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AStarFinder), nameof(AStarFinder.FindPath))]
        private static void FindPathPostfix(AStarParam pParam, List<WorldTile> pSavePath)
        {
            if (_skipped)
            {
                _skipped = false;
                return;
            }
            if (_expectEmpty)
            {
                _expectEmpty = false;
                if ((pSavePath != null && pSavePath.Count > 0) || AStarFinder.result_split_path)
                {
                    Mismatches++;
                    if (Mismatches <= 5) UnityEngine.Debug.LogWarning("[CoreScale] path memory mismatch: the search found a path it remembered as failed");
                }
                else Verified++;
            }
            if (!On || pParam == null || pSavePath == null || pSavePath.Count > 0 || AStarFinder.result_split_path) return;
            try { Remember(pParam); } catch { }
        }

        private static bool SameRoute(Entry e, AStarParam p)
        {
            int n = RouteOf(p, out var route, out var single);
            if (n != e.RouteLen) return false;
            if (n <= 0) return true;
            if (route == null) return ReferenceEquals(e.Route[0], single);
            for (int i = 0; i < n; i++)
                if (!ReferenceEquals(e.Route[i], route[i])) return false;
            return true;
        }

        private static bool ChunksUnchanged(Entry e)
        {
            for (int i = 0; i < e.ChunkCount; i++)
                if (Epoch(e.Chunks[i]) != e.Epochs[i]) return false;
            return true;
        }

        private static void Remember(AStarParam p)
        {
            long key = KeyOf(p);
            if (key < 0) return;
            var grid = p.SearchGrid;
            if (grid?.closedList == null) return;

            // every chunk the search looked at: the tiles it stepped on and, at a chunk's edge, their neighbours
            ChunkScratch.Clear();
            var closed = grid.closedList;
            int count = Math.Min(closed.Count, grid.closed_list_count);
            int size = Config.CHUNK_SIZE, last = size - 1;
            for (int i = 0; i < count; i++)
            {
                WorldTile t = closed[i]?.tile;
                if (t?.chunk == null) return; // something unexpected: don't remember this one
                ChunkScratch.Add(t.chunk.id);
                int lx = t.x % size, ly = t.y % size;
                if (lx == 0 || lx == last || ly == 0 || ly == last)
                {
                    var around = t.neighboursAll;
                    for (int k = 0; k < around.Length; k++)
                        if (around[k]?.chunk != null) ChunkScratch.Add(around[k].chunk.id);
                }
            }
            // the end tile and its neighbours too (it may never have been reached)
            AddTileAndAround(p.EndNode?.tile);
            AddTileAndAround(p.StartNode?.tile);

            if (Memory.Count >= MaxEntries) Memory.Clear();
            if (!Memory.TryGetValue(key, out Entry e))
            {
                e = new Entry();
                Memory[key] = e;
            }
            e.Bits = BitsOf(p);
            int n = RouteOf(p, out var route, out var single);
            e.RouteLen = n;
            if (n > 0)
            {
                if (e.Route.Length < n) e.Route = new MapRegion[Math.Max(n, e.Route.Length * 2)];
                if (route == null) e.Route[0] = single;
                else for (int i = 0; i < n; i++) e.Route[i] = route[i];
            }
            if (e.Chunks.Length < ChunkScratch.Count)
            {
                e.Chunks = new int[ChunkScratch.Count * 2];
                e.Epochs = new int[ChunkScratch.Count * 2];
            }
            int c = 0;
            foreach (int id in ChunkScratch)
            {
                e.Chunks[c] = id;
                e.Epochs[c] = Epoch(id);
                c++;
            }
            e.ChunkCount = c;
            Stored++;
        }

        private static void AddTileAndAround(WorldTile t)
        {
            if (t?.chunk == null) return;
            ChunkScratch.Add(t.chunk.id);
            var around = t.neighboursAll;
            if (around == null) return;
            for (int k = 0; k < around.Length; k++)
                if (around[k]?.chunk != null) ChunkScratch.Add(around[k].chunk.id);
        }
    }
}
