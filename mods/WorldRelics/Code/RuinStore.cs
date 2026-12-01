using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace WorldRelics
{
    /// <summary>
    /// Keeps the fallen cities' ruin sites inside the save (MapStats.custom_data, key
    /// "worldrelics.ruins"), the way LivingWorld keeps its world state, so ruins go on weathering
    /// across reloads instead of being forgotten. A new world starts with none; a world saved
    /// before 1.2 simply has no sites until its next city falls.
    /// </summary>
    public static class RuinStore
    {
        public const string CustomDataKey = "worldrelics.ruins";
        private const int FormatVersion = 1;

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");

        // The world the sites in RuinsDecaySystem belong to; nothing is written into another world's save.
        private static MapStats _boundStats;

        private class Saved
        {
            public int Version = FormatVersion;
            public List<Site> Sites = new List<Site>();
        }

        private class Site
        {
            public string City;
            public string Kingdom;
            public int Fall;
            public int X;
            public int Y;
            public int Stage;
            public int[] Walls;
            public int[] Roads;
        }

        private static MapStats Stats() => MapBox.instance != null ? MapStatsField?.GetValue(MapBox.instance) as MapStats : null;

        internal static void OnWorldCleared() => _boundStats = null;

        /// <summary>After a world is loaded or made: read its ruin sites back, if it has any.</summary>
        internal static void LoadFromWorld()
        {
            MapStats stats = Stats();
            _boundStats = stats;
            if (stats?.custom_data == null) return;
            try
            {
                stats.custom_data.get(CustomDataKey, out string json, null);
                if (string.IsNullOrEmpty(json)) return;
                var saved = JsonConvert.DeserializeObject<Saved>(json);
                if (saved?.Sites == null) return;
                RuinsDecaySystem.RuinSites.Clear();
                foreach (Site s in saved.Sites)
                {
                    if (s == null) continue;
                    RuinsDecaySystem.RuinSites.Add(new FallenRuinSite
                    {
                        CityName = s.City ?? "Ancient City",
                        KingdomName = s.Kingdom ?? "Fallen Realm",
                        FallYear = s.Fall,
                        CenterX = s.X,
                        CenterY = s.Y,
                        LastWeatheredStage = s.Stage,
                        WallTiles = Unpack(s.Walls),
                        RoadTiles = Unpack(s.Roads),
                    });
                }
                Debug.Log($"[WorldRelics] Restored {RuinsDecaySystem.RuinSites.Count} ruin site(s) from the save.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldRelics] Saved ruin sites unreadable, starting without: {e.Message}");
            }
        }

        /// <summary>Right before the game serialises the world: put the ruin sites into its save.</summary>
        internal static void WriteToSave()
        {
            try
            {
                MapStats stats = Stats();
                if (stats == null || !ReferenceEquals(stats, _boundStats)) return;
                var saved = new Saved();
                foreach (FallenRuinSite r in new List<FallenRuinSite>(RuinsDecaySystem.RuinSites))
                {
                    saved.Sites.Add(new Site
                    {
                        City = r.CityName,
                        Kingdom = r.KingdomName,
                        Fall = r.FallYear,
                        X = r.CenterX,
                        Y = r.CenterY,
                        Stage = r.LastWeatheredStage,
                        Walls = Pack(r.WallTiles),
                        Roads = Pack(r.RoadTiles),
                    });
                }
                if (saved.Sites.Count == 0)
                {
                    // nothing to keep; don't leave an older list behind in this world's data either
                    if (stats.custom_data != null) stats.custom_data.set(CustomDataKey, "");
                    return;
                }
                if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
                stats.custom_data.set(CustomDataKey, JsonConvert.SerializeObject(saved, Formatting.None));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldRelics] Could not store ruin sites in the save: {e.Message}");
            }
        }

        private static int[] Pack(List<(int x, int y)> tiles)
        {
            if (tiles == null) return new int[0];
            var a = new int[tiles.Count * 2];
            for (int i = 0; i < tiles.Count; i++)
            {
                a[i * 2] = tiles[i].x;
                a[i * 2 + 1] = tiles[i].y;
            }
            return a;
        }

        private static List<(int x, int y)> Unpack(int[] a)
        {
            var list = new List<(int x, int y)>();
            if (a == null) return list;
            for (int i = 0; i + 1 < a.Length; i += 2) list.Add((a[i], a[i + 1]));
            return list;
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class RuinStoreLoadPatches
    {
        // the last step of both loading a save and generating a world
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.finishMakingWorld))]
        private static void FinishMakingWorldPostfix()
        {
            try { RuinStore.LoadFromWorld(); }
            catch (Exception e) { Debug.LogWarning($"[WorldRelics] Ruin sites not restored: {e.Message}"); }
        }
    }

    [HarmonyPatch(typeof(SaveManager))]
    public static class RuinStoreSavePatches
    {
        // every save (slots, autosaves, saving to a folder) builds its SavedMap here from the live MapStats
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.currentWorldToSavedMap))]
        private static void BeforeSave()
        {
            RuinStore.WriteToSave();
        }
    }
}
