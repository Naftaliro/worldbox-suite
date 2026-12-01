using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace ModernAge
{
    /// <summary>
    /// Each kingdom's tech tier lives in the save (MapStats.custom_data, key "modernage.tiers"), the
    /// way LivingWorld keeps its world state: a kingdom advanced by hand (or by the ladder) keeps its
    /// tier after a reload, and a new world starts everyone at tier 0.
    /// </summary>
    public static class TierStore
    {
        public const string CustomDataKey = "modernage.tiers";

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static MapStats _boundStats;

        private static MapStats Stats() => MapBox.instance != null ? MapStatsField?.GetValue(MapBox.instance) as MapStats : null;

        internal static void OnWorldCleared() => _boundStats = null;

        internal static void LoadFromWorld()
        {
            MapBox world = MapBox.instance;
            MapStats stats = Stats();
            _boundStats = stats;
            if (stats?.custom_data == null || world?.kingdoms == null) return;
            try
            {
                stats.custom_data.get(CustomDataKey, out string json, null);
                if (string.IsNullOrEmpty(json)) return;
                var tiers = JsonConvert.DeserializeObject<Dictionary<long, int>>(json);
                if (tiers == null) return;
                int n = 0;
                foreach (var kv in tiers)
                {
                    Kingdom k = world.kingdoms.get(kv.Key);
                    if (k == null || !k.isAlive()) continue;
                    var st = GeopoliticsAndTradeSystem.GetOrCreateState(k);
                    if (st == null) continue;
                    st.TechTier = Mathf.Clamp(kv.Value, 0, 3);
                    n++;
                }
                if (n > 0) Debug.Log($"[ModernAge] Restored tech tiers of {n} kingdom(s) from the save.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ModernAge] Saved tech tiers unreadable, starting from tier 0: {e.Message}");
            }
        }

        internal static void WriteToSave()
        {
            try
            {
                MapStats stats = Stats();
                if (stats == null || !ReferenceEquals(stats, _boundStats)) return;
                var tiers = new Dictionary<long, int>();
                foreach (var kv in GeopoliticsAndTradeSystem.States)
                {
                    if (kv.Value != null && kv.Value.TechTier > 0) tiers[kv.Key] = kv.Value.TechTier;
                }
                if (tiers.Count == 0)
                {
                    if (stats.custom_data != null) stats.custom_data.set(CustomDataKey, "");
                    return;
                }
                if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
                stats.custom_data.set(CustomDataKey, JsonConvert.SerializeObject(tiers, Formatting.None));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ModernAge] Could not store tech tiers in the save: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class TierStoreWorldPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.clearWorld))]
        private static void ClearWorldPostfix() => TierStore.OnWorldCleared();

        // the last step of both loading a save and generating a world
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.finishMakingWorld))]
        private static void FinishMakingWorldPostfix()
        {
            try { TierStore.LoadFromWorld(); }
            catch (Exception e) { Debug.LogWarning($"[ModernAge] Tech tiers not restored: {e.Message}"); }
        }
    }

    [HarmonyPatch(typeof(SaveManager))]
    public static class TierStoreSavePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.currentWorldToSavedMap))]
        private static void BeforeSave() => TierStore.WriteToSave();
    }
}
