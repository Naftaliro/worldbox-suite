using System;
using System.Collections.Generic;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Land Reclamation. A city with gold to spare picks a patch of ruined land in or next to its
    /// territory (ash wastes, corruption, infernal ground, creep, or land the climate spoiled) and
    /// funds a project: a share of its spare gold goes in every year, and every time the fund
    /// covers a tile's cost one tile turns back into fertile soil. When the patch is clean the
    /// project moves on to the next ruined patch nearby, or finishes and returns what's left.
    ///
    /// Worse land costs more, bigger kingdoms pay a little more per tile, and there are caps per
    /// city, per kingdom and for the whole world per year, so it is a slow, visible effort over
    /// decades rather than an instant repaint.
    /// </summary>
    public static class ReclamationSystem
    {
        private const string Gold = "gold";

        /// <summary>Cost of healing a tile, or 0 when the tile isn't ruined (for this city).</summary>
        public static int Badness(MapBox world, WorldState s, LivingWorldConfig cfg, WorldTile t, bool ownLand)
        {
            if (t == null || !TileKit.IsSoil(t) || TileKit.IsProtected(t)) return 0;
            string b = TileKit.BiomeOf(t);
            switch (b)
            {
                case "wasteland": return ClimateSystem.HasMark(s, t.tile_id) ? 3 : 4;
                case "corruption": return 6;
                case "infernal": return ClimateSystem.HasMark(s, t.tile_id) ? 4 : 8;
                case "tumor":
                case "biomass": return cfg.ReclaimCreep ? 10 : 0;
                case "permafrost": return ownLand && ClimateSystem.HasMark(s, t.tile_id) ? 3 : 0;
                case "desert":
                    if (!ownLand) return 0;
                    if (ClimateSystem.HasMark(s, t.tile_id)) return 3;
                    if (!cfg.ReclaimDesertEdges) return 0;
                    return TileKit.CountOrthogonal(world, t, n => IsFertile(n)) >= 2 ? 3 : 0;
                case "savanna":
                    return ownLand && ClimateSystem.HasMark(s, t.tile_id) ? 2 : 0;
                default: return 0;
            }
        }

        private static bool IsFertile(WorldTile n)
        {
            string b = TileKit.BiomeOf(n);
            return b == "grass" || b == "savanna" || b == "jungle" || b == "birch" || b == "maple" || b == "flower" || b == "clover" || b == "swamp";
        }

        private static string LandName(string biome, bool climate)
        {
            switch (biome)
            {
                case "wasteland": return Loc.T("lw_land_wasteland", "Ashen Wastes");
                case "corruption": return Loc.T("lw_land_corruption", "Corrupted Lands");
                case "infernal": return Loc.T("lw_land_infernal", "Infernal Fields");
                case "tumor":
                case "biomass": return Loc.T("lw_land_creep", "Creeping Blight");
                case "permafrost": return Loc.T("lw_land_permafrost", "Frozen Fields");
                case "desert": return climate ? Loc.T("lw_land_drylands", "Parched Lands") : Loc.T("lw_land_desert", "Desert Edge");
                default: return Loc.T("lw_land_ruined", "Ruined Land");
            }
        }

        public static ReclaimProject ProjectOf(WorldState s, City city)
        {
            long id = city.id;
            for (int i = 0; i < s.Projects.Count; i++) if (s.Projects[i].CityId == id) return s.Projects[i];
            return null;
        }

        private static int SpareGold(City city, LivingWorldConfig cfg)
        {
            int gold = city.getResourcesAmount(Gold);
            int reserve = cfg.ReclaimGoldReserve + Mathf.RoundToInt(city.getPopulationPeople() * cfg.ReclaimGoldReservePerPop);
            return Math.Max(0, gold - reserve);
        }

        /// <summary>
        /// One year of reclamation for one city. Returns tiles healed. `allowed` is how many tiles
        /// the kingdom and world caps still allow this year.
        /// </summary>
        public static int YearForCity(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, Kingdom k, City city, int allowed)
        {
            if (!cfg.EnableLandReclamation || allowed <= 0) return 0;
            List<TileZone> zones = TileKit.CityZones(city);
            if (zones == null || zones.Count == 0) return 0;

            ReclaimProject p = ProjectOf(s, city);
            int spare = SpareGold(city, cfg);
            if (p == null)
            {
                if (spare < 6) return 0;
                TileZone target = Scout(world, s, cfg, rng, city, zones, out string biome, out bool climate);
                if (target == null) return 0;
                p = new ReclaimProject
                {
                    CityId = city.id,
                    KingdomId = k.id,
                    ZoneX = target.x,
                    ZoneY = target.y,
                    StartedYear = Engine.YearNow,
                };
                s.Projects.Add(p);
                Engine.Announce(Loc.F("lw_msg_reclaim_start", "{0} begins reclaiming the {1} near {2}.", k.name, LandName(biome, climate), city.name));
            }

            // fund it
            if (spare > 0)
            {
                int invest = Math.Min(Mathf.CeilToInt(spare * cfg.ReclaimSpendShare), cfg.ReclaimMaxSpendPerYear);
                if (invest > 0)
                {
                    city.takeResource(Gold, invest);
                    p.Funds += invest;
                }
            }

            float sizeMult = Mathf.Min(2.5f, 1f + cfg.KingdomSizeCostPerCity * Math.Max(0, k.countCities() - 1));
            int cap = Math.Min(allowed, cfg.ReclaimTilesPerCityPerYear);
            int healed = 0;
            int hops = 0;
            while (healed < cap && hops < 4)
            {
                TileZone zone = ZoneAt(world, p.ZoneX, p.ZoneY);
                if (zone == null || !ZoneUsable(zone, city))
                {
                    Finish(s, p, k, city, world);
                    return healed;
                }
                bool own = zone.city == city;
                bool anyLeft = false;
                // worst-first would leave ragged holes; heal tiles touching healthy land first
                WorldTile best = null;
                int bestCost = 0;
                int bestScore = int.MinValue;
                foreach (WorldTile t in zone.tiles)
                {
                    int cost = Badness(world, s, cfg, t, own);
                    if (cost <= 0) continue;
                    anyLeft = true;
                    int score = TileKit.CountOrthogonal(world, t, n => IsFertile(n)) * 4 - cost + rng.Next(3);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = t;
                        bestCost = cost;
                    }
                }
                if (!anyLeft)
                {
                    hops++;
                    p.ZonesDone++;
                    TileZone next = NextZone(world, s, cfg, rng, city, zone);
                    if (next == null || p.ZonesDone >= 8)
                    {
                        Finish(s, p, k, city, world);
                        return healed;
                    }
                    p.ZoneX = next.x;
                    p.ZoneY = next.y;
                    continue;
                }
                float price = bestCost * sizeMult;
                if (p.Funds < price) break;
                if (Heal(world, s, best))
                {
                    p.Funds -= price;
                    p.TilesDone++;
                    healed++;
                    s.TilesReclaimed++;
                }
                else
                {
                    break;
                }
            }
            return healed;
        }

        private static bool Heal(MapBox world, WorldState s, WorldTile t)
        {
            string b = TileKit.BiomeOf(t);
            TopTileType top;
            if (ClimateSystem.HasMark(s, t.tile_id) && (b == "permafrost" || b == "desert" || b == "savanna"))
            {
                // the climate took this from someone: give back what it was
                top = OriginalTop(s, t) ?? TileKit.TopFor("grass", t);
            }
            else if (b == "desert")
            {
                top = TileKit.TopFor("savanna", t);
            }
            else
            {
                top = TileKit.TopFor("grass", t);
            }
            if (top == null) return false;
            ClimateSystem.DropMark(s, t.tile_id);
            return TileKit.SetTop(t, top);
        }

        private static TopTileType OriginalTop(WorldState s, WorldTile t)
        {
            for (int i = s.Climate.Count - 1; i >= 0; i--)
            {
                if (s.Climate[i].TileId != t.tile_id) continue;
                TopTileType o = s.PaletteTop(s.Climate[i].Original);
                if (o == null) return null;
                string id = o.id ?? "";
                int cut = id.LastIndexOf('_');
                return TileKit.TopFor(cut > 0 ? id.Substring(0, cut) : id, t) ?? o;
            }
            return null;
        }

        private static TileZone ZoneAt(MapBox world, int zx, int zy)
        {
            WorldTile t = world.GetTile(zx * 8 + 4, zy * 8 + 4);
            return t?.zone;
        }

        /// <summary>The city's own zones, or unclaimed zones right next to them.</summary>
        private static bool ZoneUsable(TileZone zone, City city)
        {
            if (zone.city == city) return true;
            if (zone.city != null) return false;
            if (zone.neighbours == null) return false;
            foreach (TileZone n in zone.neighbours) if (n != null && n.city == city) return true;
            return false;
        }

        private static int CountBad(MapBox world, WorldState s, LivingWorldConfig cfg, TileZone z, bool own, out string biome, out bool climate)
        {
            int n = 0;
            biome = null;
            climate = false;
            var tally = new Dictionary<string, int>(4);
            foreach (WorldTile t in z.tiles)
            {
                if (Badness(world, s, cfg, t, own) <= 0) continue;
                n++;
                string b = TileKit.BiomeOf(t) ?? "";
                tally.TryGetValue(b, out int c);
                tally[b] = c + 1;
                if (ClimateSystem.HasMark(s, t.tile_id)) climate = true;
            }
            int best = 0;
            foreach (var kv in tally) if (kv.Value > best) { best = kv.Value; biome = kv.Key; }
            return n;
        }

        private static TileZone Scout(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, City city, List<TileZone> zones, out string biome, out bool climate)
        {
            biome = null;
            climate = false;
            TileZone best = null;
            int bestCount = 1;
            for (int i = 0; i < 4; i++)
            {
                TileZone z = zones[rng.Next(zones.Count)];
                if (z == null) continue;
                if (i == 3 && z.neighbours != null && z.neighbours.Length > 0)
                {
                    TileZone nb = z.neighbours[rng.Next(z.neighbours.Length)];
                    if (nb != null && nb.city == null) z = nb;
                }
                int c = CountBad(world, s, cfg, z, z.city == city, out string b, out bool cl);
                if (c > bestCount)
                {
                    bestCount = c;
                    best = z;
                    biome = b;
                    climate = cl;
                }
            }
            return best;
        }

        private static TileZone NextZone(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, City city, TileZone from)
        {
            if (from.neighbours == null) return null;
            TileZone best = null;
            int bestCount = 1;
            foreach (TileZone n in from.neighbours)
            {
                if (n == null || !ZoneUsable(n, city)) continue;
                int c = CountBad(world, s, cfg, n, n.city == city, out _, out _);
                if (c > bestCount)
                {
                    bestCount = c;
                    best = n;
                }
            }
            return best;
        }

        private static void Finish(WorldState s, ReclaimProject p, Kingdom k, City city, MapBox world)
        {
            s.Projects.Remove(p);
            int back = Mathf.FloorToInt(p.Funds);
            if (back > 0 && city != null && city.isAlive())
            {
                try { city.addResourcesToRandomStockpile(Gold, back); } catch { }
            }
            if (p.TilesDone >= 8 && k != null && city != null)
            {
                string line = Loc.F("lw_msg_reclaim_done", "{0} restored {1} tiles of land around {2}.", k.name, p.TilesDone, city.name);
                Engine.Announce(line);
                Companions.TvEvent(line, "land reclaimed", world?.GetTile(p.ZoneX * 8 + 4, p.ZoneY * 8 + 4), p.TilesDone >= 40 ? 50 : 35);
                if (p.TilesDone >= 40) Companions.Legend("land_reclaimed", city.name, k.name, line);
            }
        }

        /// <summary>Drops projects whose city is gone. Called once a year.</summary>
        public static void Prune(WorldState s, HashSet<long> liveCities)
        {
            s.Projects.RemoveAll(p => !liveCities.Contains(p.CityId));
        }
    }
}
