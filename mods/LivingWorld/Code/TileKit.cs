using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Tile helpers shared by every LivingWorld system: which tiles count as ruined, which biomes
    /// the climate may move, the low/high variant of a biome for a tile's height, and the one safe
    /// way to change a tile (MapAction.terraform*, the same path WorldRelics' sea bridges use, so
    /// regions, islands, city zones and redraws stay consistent).
    /// </summary>
    public static class TileKit
    {
        private static readonly FieldInfo CityZonesField = AccessTools.Field(typeof(City), "zones");
        private static readonly FieldInfo CityKingdomField = AccessTools.Field(typeof(City), "kingdom");
        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static readonly FieldInfo WorldLawsField = AccessTools.Field(typeof(MapBox), "world_laws");

        // biome name -> (top on soil_low, top on soil_high)
        private static readonly Dictionary<string, KeyValuePair<TopTileType, TopTileType>> Biomes =
            new Dictionary<string, KeyValuePair<TopTileType, TopTileType>>(StringComparer.Ordinal);
        private static readonly Dictionary<TopTileType, string> BiomeOfTop = new Dictionary<TopTileType, string>();
        private static bool _ready;

        /// <summary>Natural biomes the climate may push around (special and magic biomes are left alone).</summary>
        public static readonly string[] TemperateBiomes = { "grass", "savanna", "jungle", "birch", "maple", "flower", "clover", "swamp" };

        public static bool EnsureReady()
        {
            if (_ready) return true;
            try
            {
                if (TopTileLibrary.grass_low == null || TileLibrary.soil_low == null) return false;
                AddBiome("grass", TopTileLibrary.grass_low, TopTileLibrary.grass_high);
                AddBiome("savanna", TopTileLibrary.savanna_low, TopTileLibrary.savanna_high);
                AddBiome("jungle", TopTileLibrary.jungle_low, TopTileLibrary.jungle_high);
                AddBiome("birch", TopTileLibrary.birch_low, TopTileLibrary.birch_high);
                AddBiome("maple", TopTileLibrary.maple_low, TopTileLibrary.maple_high);
                AddBiome("flower", TopTileLibrary.flower_low, TopTileLibrary.flower_high);
                AddBiome("clover", TopTileLibrary.clover_low, TopTileLibrary.clover_high);
                AddBiome("swamp", TopTileLibrary.swamp_low, TopTileLibrary.swamp_high);
                AddBiome("desert", TopTileLibrary.desert_low, TopTileLibrary.desert_high);
                AddBiome("permafrost", TopTileLibrary.permafrost_low, TopTileLibrary.permafrost_high);
                AddBiome("infernal", TopTileLibrary.infernal_low, TopTileLibrary.infernal_high);
                AddBiome("wasteland", TopTileLibrary.wasteland_low, TopTileLibrary.wasteland_high);
                AddBiome("corruption", TopTileLibrary.corruption_low, TopTileLibrary.corruption_high);
                AddBiome("tumor", TopTileLibrary.tumor_low, TopTileLibrary.tumor_high);
                AddBiome("biomass", TopTileLibrary.biomass_low, TopTileLibrary.biomass_high);
                _ready = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Tile library not ready: {e.Message}");
            }
            return _ready;
        }

        private static void AddBiome(string name, TopTileType low, TopTileType high)
        {
            if (low == null || high == null) return;
            Biomes[name] = new KeyValuePair<TopTileType, TopTileType>(low, high);
            BiomeOfTop[low] = name;
            BiomeOfTop[high] = name;
        }

        /// <summary>The biome a top tile belongs to ("grass", "infernal", ...), or null.</summary>
        public static string BiomeOf(WorldTile t)
        {
            if (t?.top_type == null) return null;
            return BiomeOfTop.TryGetValue(t.top_type, out string b) ? b : null;
        }

        public static bool IsSoil(WorldTile t)
        {
            return t != null && (t.main_type == TileLibrary.soil_low || t.main_type == TileLibrary.soil_high);
        }

        /// <summary>The biome's top for this tile's height, or null when the tile isn't soil.</summary>
        public static TopTileType TopFor(string biome, WorldTile t)
        {
            if (t == null || biome == null || !Biomes.TryGetValue(biome, out var pair)) return null;
            if (t.main_type == TileLibrary.soil_high) return pair.Value;
            if (t.main_type == TileLibrary.soil_low) return pair.Key;
            return null;
        }

        public static bool IsOcean(WorldTile t) => t?.Type != null && t.Type.ocean;
        public static bool IsShallow(WorldTile t) => t != null && t.main_type == TileLibrary.shallow_waters;
        public static bool IsCloseOcean(WorldTile t) => t != null && t.main_type == TileLibrary.close_ocean;
        public static bool IsDeepOcean(WorldTile t) => t != null && t.main_type == TileLibrary.deep_ocean;

        /// <summary>Solid ground that isn't lava, mountain or summit.</summary>
        public static bool IsPlainLand(WorldTile t)
        {
            TileTypeBase ty = t?.Type;
            return ty != null && !ty.ocean && !ty.liquid && !ty.lava && !ty.mountains && !ty.summit;
        }

        public static bool IsLand(WorldTile t)
        {
            TileTypeBase ty = t?.Type;
            return ty != null && !ty.ocean && !ty.liquid;
        }

        /// <summary>Tiles a city has built on stay as they are (houses, farms, walls, roads).</summary>
        public static bool IsProtected(WorldTile t)
        {
            if (t == null) return true;
            Building b = t.building;
            if (b != null && (b.city != null || b.isCiv())) return true;
            TopTileType top = t.top_type;
            if (top == null) return false;
            if (top == TopTileLibrary.road || top == TopTileLibrary.field) return true;
            return top == TopTileLibrary.wall_order || top == TopTileLibrary.wall_iron || top == TopTileLibrary.wall_ancient
                || top == TopTileLibrary.wall_green || top == TopTileLibrary.wall_wild || top == TopTileLibrary.wall_evil
                || top == TopTileLibrary.wall_light;
        }

        public static bool AnyUnitsAround(MapBox world, WorldTile t, int radius)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    WorldTile n = world.GetTile(t.x + dx, t.y + dy);
                    if (n != null && n.hasUnits()) return true;
                }
            }
            return false;
        }

        public static bool NearMapEdge(WorldTile t, int margin)
        {
            return t.x < margin || t.y < margin || t.x >= MapBox.width - margin || t.y >= MapBox.height - margin;
        }

        public static WorldTile TileById(MapBox world, int id)
        {
            int w = MapBox.width;
            if (w <= 0 || id < 0) return null;
            WorldTile t = world.GetTile(id % w, id / w);
            return t != null && t.tile_id == id ? t : null;
        }

        // 8 neighbours in ring order, starting east, counter-clockwise
        private static readonly int[] RingX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        private static readonly int[] RingY = { 0, 1, 1, 1, 0, -1, -1, -1 };

        /// <summary>
        /// Turning this water tile into land keeps the surrounding sea connected: going round its 8
        /// neighbours there is exactly one run of water. Filling a one-tile channel or a strait's
        /// narrowest point would split that run in two, so those are never filled.
        /// </summary>
        public static bool FillKeepsWaterConnected(MapBox world, WorldTile t)
        {
            bool first = IsOcean(world.GetTile(t.x + RingX[7], t.y + RingY[7]));
            bool prev = first;
            int runs = 0, water = 0;
            for (int i = 0; i < 8; i++)
            {
                bool w = IsOcean(world.GetTile(t.x + RingX[i], t.y + RingY[i]));
                if (w) water++;
                if (w && !prev) runs++;
                prev = w;
            }
            if (water == 8) return true; // open water all round
            if (water == 0) return true; // a lake tile completely enclosed
            return runs == 1;
        }

        public static int CountOrthogonal(MapBox world, WorldTile t, Func<WorldTile, bool> pred)
        {
            int n = 0;
            if (pred(world.GetTile(t.x + 1, t.y))) n++;
            if (pred(world.GetTile(t.x - 1, t.y))) n++;
            if (pred(world.GetTile(t.x, t.y + 1))) n++;
            if (pred(world.GetTile(t.x, t.y - 1))) n++;
            return n;
        }

        public static int CountRing(MapBox world, WorldTile t, Func<WorldTile, bool> pred)
        {
            int n = 0;
            for (int i = 0; i < 8; i++)
            {
                if (pred(world.GetTile(t.x + RingX[i], t.y + RingY[i]))) n++;
            }
            return n;
        }

        public static WorldTile RandomNeighbour(MapBox world, WorldTile t, System.Random rng, int reach = 1)
        {
            int dx = rng.Next(-reach, reach + 1);
            int dy = rng.Next(-reach, reach + 1);
            if (dx == 0 && dy == 0) dx = rng.Next(2) == 0 ? -1 : 1;
            return world.GetTile(t.x + dx, t.y + dy);
        }

        private static TerraformOptions Quiet => TerraformLibrary.nothing ?? TerraformLibrary.flash;

        /// <summary>Change only the top layer (biome) of a tile. Null clears the top to bare soil.</summary>
        public static bool SetTop(WorldTile t, TopTileType top)
        {
            if (t == null || t.top_type == top) return false;
            TerraformOptions opts = Quiet;
            if (top == null)
            {
                if (opts != null) MapAction.terraformMain(t, t.main_type, opts, false);
                else MapAction.terraformMain(t, t.main_type, false);
            }
            else
            {
                if (opts != null) MapAction.terraformTop(t, top, opts, false);
                else MapAction.terraformTop(t, top, false);
            }
            return true;
        }

        /// <summary>Change the ground itself (water to sand, sand to soil, deeper water to shallows).</summary>
        public static bool SetMain(WorldTile t, TileType main)
        {
            if (t == null || main == null || t.main_type == main) return false;
            TerraformOptions opts = Quiet;
            if (opts != null) MapAction.terraformMain(t, main, opts, false);
            else MapAction.terraformMain(t, main, false);
            return true;
        }

        public static List<TileZone> CityZones(City city)
        {
            return city != null ? CityZonesField?.GetValue(city) as List<TileZone> : null;
        }

        public static Kingdom CityKingdom(City city)
        {
            return city != null ? CityKingdomField?.GetValue(city) as Kingdom : null;
        }

        public static MapStats Stats(MapBox world)
        {
            return world != null ? MapStatsField?.GetValue(world) as MapStats : null;
        }

        public static int CurrentYear(MapBox world)
        {
            MapStats s = Stats(world);
            return s != null ? s.history_current_year : 0;
        }

        public static bool LawEnabled(MapBox world, string lawId)
        {
            try
            {
                return WorldLawsField?.GetValue(world) is WorldLaws laws && laws.isEnabled(lawId);
            }
            catch
            {
                return false;
            }
        }
    }
}
