using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CoopHost
{
    /// <summary>
    /// What Studio shows the guests: the world's own map picture (the same pixels the game draws when
    /// zoomed out) and its kingdom borders, sent as the 32x32 blocks that changed since last time,
    /// plus a few times a second the year, kingdoms, cities, wars, a sample of units and where the
    /// host's camera is. Nothing is gathered while Studio isn't connected.
    /// </summary>
    public class WorldStream
    {
        private const int Block = 32;

        private readonly Bridge _bridge;
        private readonly uint[][] _shadow = new uint[2][];
        private int _w, _h;
        private object _worldStats;
        private float _mapTimer, _stateTimer;
        private int _mapBusy;

        public WorldStream(Bridge bridge) { _bridge = bridge; }

        /// <summary>The next update sends every block again (a new world, or Studio asked).</summary>
        public void Resync()
        {
            _shadow[0] = null;
            _shadow[1] = null;
        }

        /// <summary>True when the loaded world is not the one Studio was last told about.</summary>
        public bool WorldChanged()
        {
            MapBox world = MapBox.instance;
            if (world == null) return false;
            object stats = world.map_stats;
            if (MapBox.width == _w && MapBox.height == _h && ReferenceEquals(stats, _worldStats)) return false;
            _w = MapBox.width;
            _h = MapBox.height;
            _worldStats = stats;
            Resync();
            return true;
        }

        public void Tick(float dt, int maxUnits)
        {
            if (!_bridge.Connected || MapBox.instance == null || SmoothLoader.isLoading()) return;
            _mapTimer += dt;
            _stateTimer += dt;
            if (_mapTimer >= 0.4f)
            {
                _mapTimer = 0f;
                SendLayer(0, MapBox.instance.world_layer);
                SendLayer(1, MapBox.instance.zone_calculator);
            }
            if (_stateTimer >= 0.35f)
            {
                _stateTimer = 0f;
                SendState(maxUnits);
            }
        }

        private void SendLayer(int layer, MapLayer src)
        {
            if (src == null || src.pixels == null || Volatile.Read(ref _mapBusy) > 2) return;
            Color32[] px = src.pixels;
            int w = src.textureWidth > 0 ? src.textureWidth : MapBox.width;
            int h = src.textureHeight > 0 ? src.textureHeight : MapBox.height;
            if (w <= 0 || h <= 0 || px.Length < w * h) return;
            uint[] shadow = _shadow[layer];
            bool full = shadow == null || shadow.Length != w * h;
            if (full) shadow = _shadow[layer] = new uint[w * h];

            // copy the changed blocks on the main thread (cheap), pack them off it
            var blocks = new List<int[]>();
            var data = new List<byte[]>();
            for (int by = 0; by < h; by += Block)
            {
                for (int bx = 0; bx < w; bx += Block)
                {
                    int bw = Math.Min(Block, w - bx), bh = Math.Min(Block, h - by);
                    bool changed = full;
                    for (int y = by; y < by + bh && !changed; y++)
                    {
                        int row = y * w;
                        for (int x = bx; x < bx + bw; x++)
                        {
                            Color32 c = px[row + x];
                            if (shadow[row + x] != Pack(c)) { changed = true; break; }
                        }
                    }
                    if (!changed) continue;
                    var bytes = new byte[bw * bh * 4];
                    int o = 0;
                    for (int y = by; y < by + bh; y++)
                    {
                        int row = y * w;
                        for (int x = bx; x < bx + bw; x++)
                        {
                            Color32 c = px[row + x];
                            shadow[row + x] = Pack(c);
                            bytes[o++] = c.r; bytes[o++] = c.g; bytes[o++] = c.b; bytes[o++] = c.a;
                        }
                    }
                    blocks.Add(new[] { bx, by, bw, bh });
                    data.Add(bytes);
                }
            }
            if (blocks.Count == 0) return;

            Interlocked.Increment(ref _mapBusy);
            Task.Run(() =>
            {
                try
                {
                    using (var ms = new MemoryStream())
                    {
                        using (var z = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Fastest, true))
                        using (var bw = new BinaryWriter(z))
                        {
                            bw.Write((byte)layer);
                            bw.Write((ushort)w);
                            bw.Write((ushort)h);
                            bw.Write((ushort)blocks.Count);
                            for (int i = 0; i < blocks.Count; i++)
                            {
                                bw.Write((ushort)blocks[i][0]);
                                bw.Write((ushort)blocks[i][1]);
                                bw.Write((byte)blocks[i][2]);
                                bw.Write((byte)blocks[i][3]);
                                bw.Write(data[i]);
                            }
                        }
                        // never skipped: the blocks are already marked as sent
                        _bridge.Send(Bridge.KindMap, ms.ToArray(), droppable: false);
                    }
                }
                catch (Exception e) { Debug.LogWarning("[CoopHost] map update: " + e.Message); }
                finally { Interlocked.Decrement(ref _mapBusy); }
            });
        }

        private static uint Pack(Color32 c) => (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24) | 0u;

        private void SendState(int maxUnits)
        {
            MapBox world = MapBox.instance;
            var kingdoms = new JArray();
            var kIndex = new Dictionary<long, int>();
            if (world.kingdoms != null)
            {
                foreach (Kingdom k in world.kingdoms)
                {
                    if (k == null || !k.isAlive() || !k.isCiv()) continue;
                    Color32 col = k.getColor() != null ? k.getColor().getColorMain32() : new Color32(203, 166, 247, 255);
                    kIndex[k.id] = kingdoms.Count;
                    kingdoms.Add(new JObject
                    {
                        ["name"] = k.name,
                        ["color"] = $"#{col.r:X2}{col.g:X2}{col.b:X2}",
                        ["pop"] = k.getPopulationPeople(),
                        ["cities"] = k.cities?.Count ?? 0,
                        ["war"] = k.hasEnemies(),
                    });
                }
            }

            var cities = new JArray();
            if (world.cities != null)
            {
                foreach (City c in world.cities)
                {
                    if (c == null || !c.isAlive()) continue;
                    WorldTile t = c.getTile();
                    if (t == null) continue;
                    int ki = c.kingdom != null && kIndex.TryGetValue(c.kingdom.id, out int i) ? i : -1;
                    cities.Add(new JArray(c.name, t.x, t.y, ki, c.getPopulationPeople()));
                }
            }

            var wars = new JArray();
            try
            {
                foreach (War w in world.wars.getActiveWars())
                {
                    if (w == null) continue;
                    wars.Add(new JObject { ["name"] = w.name, ["a"] = w.getMainAttacker()?.name ?? "?", ["d"] = w.getMainDefender()?.name ?? "?", ["dead"] = w.getDeadAttackers() + w.getDeadDefenders() });
                }
            }
            catch { }

            // units: x, y, kingdom (index or -1), species (index into the list below), flags (1 king, 2 soldier, 4 boat)
            var species = new List<string>();
            var sIndex = new Dictionary<string, int>();
            var units = new List<int>();
            int total = 0;
            List<Actor> alive = world.units?.units_only_alive;
            if (alive != null)
            {
                total = alive.Count;
                int max = Math.Max(200, maxUnits);
                int stride = Math.Max(1, alive.Count / max);
                for (int i = 0; i < alive.Count; i += stride)
                {
                    Actor a = alive[i];
                    if (a == null || !a.isAlive() || a.current_tile == null) continue;
                    string sid = a.asset?.id ?? "?";
                    if (!sIndex.TryGetValue(sid, out int si)) { si = species.Count; sIndex[sid] = si; species.Add(sid); }
                    int ki = a.kingdom != null && kIndex.TryGetValue(a.kingdom.id, out int k2) ? k2 : -1;
                    int flags = (a.isKing() ? 1 : 0) | (a.army != null ? 2 : 0) | (a.asset != null && a.asset.is_boat ? 4 : 0);
                    units.Add(a.current_tile.x);
                    units.Add(a.current_tile.y);
                    units.Add(ki);
                    units.Add(si);
                    units.Add(flags);
                }
            }

            var cam = new JObject();
            try
            {
                Camera c = Camera.main;
                if (c != null)
                {
                    cam["x"] = Math.Round(c.transform.position.x, 1);
                    cam["y"] = Math.Round(c.transform.position.y, 1);
                    cam["size"] = Math.Round(c.orthographicSize, 1);
                }
            }
            catch { }

            var msg = new JObject
            {
                ["t"] = "state",
                ["name"] = world.map_stats?.name ?? "",
                ["year"] = world.map_stats?.history_current_year ?? 0,
                ["paused"] = Config.paused,
                ["speed"] = Config.time_scale_asset?.id ?? "",
                ["population"] = total,
                ["kingdoms"] = kingdoms,
                ["cities"] = cities,
                ["wars"] = wars,
                ["species"] = new JArray(species),
                ["units"] = new JArray(units),
                ["cam"] = cam,
            };
            _bridge.SendJson(msg, droppable: true);
        }
    }
}
