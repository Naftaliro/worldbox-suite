using System;
using System.Collections.Generic;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Sea Reclamation and Artificial Islands.
    ///
    /// A crowded coastal city (near its housing limit, or with nowhere left to grow) pays stone
    /// and wood to fill shallow water next to its own land: coves first, a few tiles a year. New
    /// land starts as sand and turns into fertile soil once land surrounds it. A crowded maritime
    /// kingdom can also raise a small island in a shallow sea near one of its cities.
    ///
    /// Hard rules, never broken:
    ///  - deep ocean is never touched; coastal filling only turns shallow water into sand,
    ///    islands also raise open water to shallows first;
    ///  - a tile is only filled when the water around it stays one connected sea, so a strait,
    ///    a river mouth or a one-tile channel is never cut, whoever's sea access it is;
    ///  - never next to another kingdom's land, never under or beside boats, units or buildings;
    ///  - every change goes through MapAction.terraform, like WorldRelics' sea bridges.
    /// </summary>
    public static class SeaReclamationSystem
    {
        public static bool IsCrowded(City city, LivingWorldConfig cfg)
        {
            int max = city.getPopulationMaximum();
            int pop = city.getPopulationPeople();
            if (max > 0 && pop >= max * cfg.CrowdedPopShare) return true;
            try { return pop >= 12 && !city.canGrowZones(); } catch { return false; }
        }

        private static bool CanPay(City city, int stone, int wood, int gold)
        {
            return city.getResourcesAmount("stone") >= stone
                && city.getResourcesAmount("wood") >= wood
                && city.getResourcesAmount("gold") >= gold;
        }

        private static void Pay(City city, int stone, int wood, int gold)
        {
            if (stone > 0) city.takeResource("stone", stone);
            if (wood > 0) city.takeResource("wood", wood);
            if (gold > 0) city.takeResource("gold", gold);
        }

        // ---------------- coastal fill ----------------

        /// <summary>One year of coastal filling for one crowded city. Returns tiles filled.</summary>
        public static int YearForCity(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, Kingdom k, City city, int allowed)
        {
            if (!cfg.EnableSeaReclamation || allowed <= 0 || !IsCrowded(city, cfg)) return 0;
            List<TileZone> zones = TileKit.CityZones(city);
            if (zones == null || zones.Count == 0) return 0;

            int cap = Math.Min(allowed, cfg.SeaFillTilesPerCityPerYear);
            int filled = 0;
            var candidates = new List<WorldTile>(32);
            for (int tries = 0; tries < 6 && candidates.Count < cap * 3; tries++)
            {
                TileZone z = zones[rng.Next(zones.Count)];
                if (z == null || z.tiles_with_liquid <= 0) continue;
                foreach (WorldTile t in z.tiles)
                {
                    if (CanFill(world, k, city, t)) candidates.Add(t);
                }
            }
            if (candidates.Count == 0) return 0;

            // fill the most enclosed tiles first so coastlines grow smoothly
            candidates.Sort((a, b) => TileKit.CountRing(world, b, TileKit.IsLand).CompareTo(TileKit.CountRing(world, a, TileKit.IsLand)));
            foreach (WorldTile t in candidates)
            {
                if (filled >= cap) break;
                if (!CanPay(city, cfg.SeaFillStoneCost, cfg.SeaFillWoodCost, 0)) break;
                if (!CanFill(world, k, city, t)) continue; // an earlier fill may have changed things
                Pay(city, cfg.SeaFillStoneCost, cfg.SeaFillWoodCost, 0);
                if (TileKit.SetMain(t, TileLibrary.sand))
                {
                    s.Sea.Add(new SeaMark { TileId = t.tile_id, Year = Engine.YearNow, Island = 0 });
                    s.SeaTilesFilled++;
                    filled++;
                }
            }
            if (filled > 0 && rng.NextDouble() < 0.15)
            {
                Engine.Announce(Loc.F("lw_msg_sea_fill", "{0} is building new land out into the sea at {1}.", k.name, city.name));
            }
            return filled;
        }

        private static bool CanFill(MapBox world, Kingdom k, City city, WorldTile t)
        {
            if (t == null || !TileKit.IsShallow(t) || t.building != null) return false;
            if (TileKit.NearMapEdge(t, 3)) return false;
            TileZone z = t.zone;
            if (z == null || (z.city != null && z.city != city)) return false;
            if (TileKit.CountOrthogonal(world, t, TileKit.IsLand) < 2) return false;
            if (TileKit.CountRing(world, t, TileKit.IsLand) < 4) return false;
            if (!TileKit.FillKeepsWaterConnected(world, t)) return false;
            if (TileKit.AnyUnitsAround(world, t, 1)) return false;
            if (ForeignLandNear(world, k, t, 2)) return false;
            return OpensToSea(world, t);
        }

        private static readonly int[] RayX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        private static readonly int[] RayY = { 0, 1, 1, 1, 0, -1, -1, -1 };

        /// <summary>
        /// Building out "into the sea" means the sea: open water (close or deep ocean) within a few
        /// tiles. Inland lakes and ponds are only shallow water, so they are left alone.
        /// </summary>
        private static bool OpensToSea(MapBox world, WorldTile t)
        {
            for (int d = 0; d < 8; d++)
            {
                for (int step = 2; step <= 8; step += 2)
                {
                    WorldTile n = world.GetTile(t.x + RayX[d] * step, t.y + RayY[d] * step);
                    if (n == null) break;
                    if (TileKit.IsCloseOcean(n) || TileKit.IsDeepOcean(n)) return true;
                    if (!TileKit.IsOcean(n)) break; // the ray hit land
                }
            }
            return false;
        }

        private static bool ForeignLandNear(MapBox world, Kingdom k, WorldTile t, int r)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    WorldTile n = world.GetTile(t.x + dx, t.y + dy);
                    City c = n?.zone?.city;
                    if (c == null) continue;
                    if (TileKit.CityKingdom(c) != k) return true;
                }
            }
            return false;
        }

        // ---------------- maturing sand ----------------

        /// <summary>Sand the cities made turns into soil once land surrounds it. Returns tiles changed.</summary>
        public static int Mature(MapBox world, WorldState s, LivingWorldConfig cfg, int budget, ref int cursor)
        {
            int changed = 0;
            int year = Engine.YearNow;
            int checks = 0;
            while (cursor < s.Sea.Count && changed < budget && checks < budget * 8)
            {
                checks++;
                SeaMark m = s.Sea[cursor];
                int age = year - m.Year;
                if (age < cfg.SandMatureYears)
                {
                    cursor++;
                    continue;
                }
                WorldTile t = TileKit.TileById(world, m.TileId);
                if (t == null || t.main_type != TileLibrary.sand)
                {
                    s.Sea.RemoveAt(cursor); // the land changed since (or became water again)
                    continue;
                }
                bool inland = TileKit.CountOrthogonal(world, t, TileKit.IsLand) == 4;
                if (inland && t.building == null && !t.hasUnits())
                {
                    TileKit.SetMain(t, TileLibrary.soil_low);
                    TopTileType grass = TileKit.TopFor("grass", t);
                    if (grass != null) TileKit.SetTop(t, grass);
                    s.SandMatured++;
                    s.Sea.RemoveAt(cursor);
                    changed++;
                    continue;
                }
                if (age > cfg.SandMatureYears * 4 && !inland)
                {
                    s.Sea.RemoveAt(cursor); // stays a beach
                    continue;
                }
                cursor++;
            }
            return changed;
        }

        // ---------------- artificial islands ----------------

        public static int IslandsOf(WorldState s, long kingdomId)
        {
            int n = 0;
            foreach (var i in s.Islands) if (i.KingdomId == kingdomId) n++;
            return n;
        }

        /// <summary>A crowded coastal kingdom may start one island a year.</summary>
        public static bool TryStartIsland(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, Kingdom k, City city)
        {
            if (!cfg.EnableArtificialIslands) return false;
            if (s.Islands.Count >= cfg.MaxIslandsPerWorld || IslandsOf(s, k.id) >= cfg.MaxIslandsPerKingdom) return false;
            foreach (var isl in s.Islands) if (!isl.Finished && isl.KingdomId == k.id) return false; // one at a time
            if (!IsCrowded(city, cfg) || !CanPay(city, cfg.IslandStartStone, 0, cfg.IslandStartGold)) return false;
            WorldTile center = city.getTile(false);
            if (center == null) return false;

            int r = cfg.IslandSearchRadius;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                WorldTile seed = world.GetTile(center.x + rng.Next(-r, r + 1), center.y + rng.Next(-r, r + 1));
                if (!GoodSeed(world, seed)) continue;
                var isl = new IslandProject
                {
                    Id = s.NextIslandId++,
                    CityId = city.id,
                    KingdomId = k.id,
                    Name = UniqueIslandName(s, Loc.F("lw_island_name", "{0} Isle", city.name)),
                    SeedTileId = seed.tile_id,
                    TargetTiles = rng.Next(Math.Min(6, cfg.IslandMaxTiles), cfg.IslandMaxTiles + 1),
                    StartedYear = Engine.YearNow,
                };
                s.Islands.Add(isl);
                Pay(city, cfg.IslandStartStone / 2, 0, cfg.IslandStartGold / 2);
                Engine.Announce(Loc.F("lw_msg_island_start", "{0} begins raising {1} from the sea.", k.name, isl.Name), force: true);
                return true;
            }
            return false;
        }

        private static string UniqueIslandName(WorldState s, string name)
        {
            string[] numerals = { "", " II", " III", " IV", " V", " VI", " VII", " VIII", " IX", " X" };
            for (int i = 0; i < numerals.Length; i++)
            {
                string candidate = name + numerals[i];
                bool taken = false;
                foreach (var isl in s.Islands) if (isl.Name == candidate) { taken = true; break; }
                if (!taken) return candidate;
            }
            return name + " " + s.NextIslandId;
        }

        private static bool GoodSeed(MapBox world, WorldTile seed)
        {
            if (seed == null || TileKit.NearMapEdge(seed, 8)) return false;
            if (!(TileKit.IsShallow(seed) || TileKit.IsCloseOcean(seed))) return false;
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    WorldTile n = world.GetTile(seed.x + dx, seed.y + dy);
                    if (n == null || !TileKit.IsOcean(n)) return false; // keep well clear of any land
                    if (n.hasUnits() || n.building != null) return false;
                    if (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2 && TileKit.IsDeepOcean(n)) return false;
                }
            }
            return true;
        }

        /// <summary>One year of growth for every island under construction. Returns tiles changed.</summary>
        public static int GrowIslands(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, Dictionary<long, City> cities, int budget)
        {
            int changed = 0;
            // islands that stalled before they were more than a sandbar don't count as islands
            s.Islands.RemoveAll(i => i.Finished && i.LandTiles < 3);
            foreach (IslandProject isl in s.Islands)
            {
                if (isl.Finished || changed >= budget) continue;
                if (!cities.TryGetValue(isl.CityId, out City city) || city == null || !city.isAlive())
                {
                    isl.Finished = true; // its builders are gone: it stays as far as it got
                    continue;
                }
                int grown = 0;
                for (int step = 0; step < cfg.IslandTilesPerYear * 3 && grown < cfg.IslandTilesPerYear && changed < budget; step++)
                {
                    if (!CanPay(city, cfg.IslandTileStoneCost, cfg.IslandTileWoodCost, cfg.IslandTileGoldCost)) break;
                    int r = GrowOnce(world, s, rng, isl);
                    if (r == 0) continue;
                    Pay(city, cfg.IslandTileStoneCost, cfg.IslandTileWoodCost, cfg.IslandTileGoldCost);
                    changed++;
                    if (r == 2) grown++;
                }
                if (isl.LandTiles >= isl.TargetTiles)
                {
                    isl.Finished = true;
                    s.IslandsRaised++;
                    Engine.Announce(Loc.F("lw_msg_island_done", "{0} has risen from the sea ({1} tiles).", isl.Name, isl.LandTiles), force: true);
                    string islandLine = Loc.F("lw_msg_island_done", "{0} has risen from the sea ({1} tiles).", isl.Name, isl.LandTiles);
                    string builder = city.kingdom != null ? city.kingdom.name : "";
                    Companions.TvEvent(islandLine, string.IsNullOrEmpty(builder) ? "" : $"raised by {builder}", TileKit.TileById(world, isl.SeedTileId), 65);
                    Companions.Legend("island_raised", isl.Name, builder, islandLine);
                }
                else if (Engine.YearNow - isl.StartedYear > 80 && grown == 0)
                {
                    isl.Finished = true; // stuck (boats keep crossing, or no room): leave it as it is
                }
            }
            return changed;
        }

        /// <summary>1 = raised water to shallows, 2 = new land tile, 0 = nothing this try.</summary>
        private static int GrowOnce(MapBox world, WorldState s, System.Random rng, IslandProject isl)
        {
            WorldTile t;
            if (isl.Tiles.Count == 0)
            {
                t = TileKit.TileById(world, isl.SeedTileId);
            }
            else
            {
                WorldTile from = TileKit.TileById(world, isl.Tiles[rng.Next(isl.Tiles.Count)]);
                if (from == null) return 0;
                int d = rng.Next(4);
                t = world.GetTile(from.x + (d == 0 ? 1 : d == 1 ? -1 : 0), from.y + (d == 2 ? 1 : d == 3 ? -1 : 0));
            }
            if (t == null || TileKit.NearMapEdge(t, 6) || t.building != null) return 0;
            if (TileKit.IsDeepOcean(t)) return 0;
            if (!TileKit.IsOcean(t)) return 0;
            if (TileKit.AnyUnitsAround(world, t, 1)) return 0;
            if (!ClearOfOtherLand(world, isl, t)) return 0;
            if (isl.Tiles.Count > 0 && !TileKit.FillKeepsWaterConnected(world, t)) return 0;

            if (TileKit.IsCloseOcean(t))
            {
                return TileKit.SetMain(t, TileLibrary.shallow_waters) ? 1 : 0;
            }
            if (!TileKit.IsShallow(t)) return 0;
            if (!TileKit.SetMain(t, TileLibrary.sand)) return 0;
            isl.Tiles.Add(t.tile_id);
            isl.LandTiles++;
            s.Sea.Add(new SeaMark { TileId = t.tile_id, Year = Engine.YearNow, Island = 1 });
            s.SeaTilesFilled++;
            return 2;
        }

        /// <summary>No land within two tiles except the island itself, so it never joins a coast.</summary>
        private static bool ClearOfOtherLand(MapBox world, IslandProject isl, WorldTile t)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    WorldTile n = world.GetTile(t.x + dx, t.y + dy);
                    if (n == null) return false;
                    if (TileKit.IsOcean(n)) continue;
                    if (!isl.Tiles.Contains(n.tile_id)) return false;
                }
            }
            return true;
        }
    }
}
