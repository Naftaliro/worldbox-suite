using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ModernAge
{
    /// <summary>
    /// Hand-ordered vehicle drops. The power bar (SuiteHub, a clicked tile) and the panel (no tile:
    /// the largest kingdom's capital) deploy the same column: 2 Main Battle Tanks + 2 Light Tanks,
    /// or 2 Supersonic Jets + 2 Attack Helicopters. A clicked drop goes to the kingdom that owns the
    /// clicked land, else the kingdom with the nearest city, else the largest. Drops respect the
    /// same per-kingdom vehicle limit the automatic deployments use (4, a Military Junta 6), so
    /// they stop when the kingdom is full instead of piling up vehicles.
    /// </summary>
    public static class Deployments
    {
        private static readonly string[] Armor = { ModernIds.MainBattleTank, ModernIds.MainBattleTank, ModernIds.LightTank, ModernIds.LightTank };
        private static readonly string[] Air = { ModernIds.SupersonicJet, ModernIds.SupersonicJet, ModernIds.AttackHeli, ModernIds.AttackHeli };

        public static string DeployArmor(WorldTile tile)
        {
            if (tile != null && (tile.Type == null || tile.Type.liquid)) return "Click on land to deploy an armored column.";
            return Deploy(tile, Armor, "Armored Column");
        }

        public static string ScrambleAir(WorldTile tile) => Deploy(tile, Air, "Air Wing");

        private static string Deploy(WorldTile tile, string[] ids, string what)
        {
            MapBox world = MapBox.instance;
            if (world == null) return "No world is open.";
            Kingdom k = tile != null ? KingdomForTile(world, tile) : null;
            if (k == null) k = Main.GetTopKingdom();
            if (k == null) return "No kingdom found yet.";
            WorldTile target = tile ?? k.capital?.getTile();
            if (target == null) return $"{k.name} has no capital to deploy at.";

            ModernAssetRegistry.RegisterAll();
            int free = GeopoliticsAndTradeSystem.FreeVehicleSlots(world, k);
            int cap = GeopoliticsAndTradeSystem.VehicleCap(GeopoliticsAndTradeSystem.GetOrCreateState(k));
            if (free <= 0) return $"{k.name} already has all the vehicles it can field ({cap}). Lose some in battle first.";

            int spawned = 0;
            for (int i = 0; i < ids.Length && spawned < free; i++)
            {
                if (GeopoliticsAndTradeSystem.SpawnVehicleForKingdom(world, k, ids[i], target) != null) spawned++;
            }
            if (spawned == 0) return $"Couldn't deploy here for {k.name}.";
            string limit = spawned < ids.Length ? $" ({spawned} of {ids.Length}: its limit is {cap} vehicles)" : "";
            return $"Deployed {what} for {k.name}{limit}!";
        }

        // City.kingdom isn't public in the game's assembly
        private static readonly AccessTools.FieldRef<City, Kingdom> CityKingdomRef = InitCityKingdomRef();

        private static AccessTools.FieldRef<City, Kingdom> InitCityKingdomRef()
        {
            try { return AccessTools.FieldRefAccess<City, Kingdom>("kingdom"); }
            catch { return null; }
        }

        private static Kingdom CityKingdom(City c)
        {
            if (c == null || CityKingdomRef == null) return null;
            try { return CityKingdomRef(c); } catch { return null; }
        }

        /// <summary>The kingdom that owns the tile, else the one with the closest city (within 40 tiles).</summary>
        private static Kingdom KingdomForTile(MapBox world, WorldTile tile)
        {
            try
            {
                City c = tile.zone?.city;
                Kingdom owner = CityKingdom(c);
                if (c != null && c.isAlive() && owner != null && owner.isAlive() && owner.isCiv()) return owner;
            }
            catch { }

            Kingdom best = null;
            float bestSq = 40f * 40f;
            if (world.cities == null) return null;
            foreach (City c in new List<City>(world.cities))
            {
                if (c == null || !c.isAlive()) continue;
                Kingdom k = CityKingdom(c);
                if (k == null || !k.isAlive() || !k.isCiv()) continue;
                WorldTile t = c.getTile();
                if (t == null) continue;
                float dx = t.x - tile.x, dy = t.y - tile.y;
                float d = dx * dx + dy * dy;
                if (d < bestSq)
                {
                    bestSq = d;
                    best = k;
                }
            }
            return best;
        }
    }
}
