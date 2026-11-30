using System;
using HarmonyLib;
using UnityEngine;

namespace LivingWorld
{
    [HarmonyPatch(typeof(MapBox))]
    public static class WorldResetPatches
    {
        // Loading a save and generating a world both go through MapBox.clearWorld. Fronts,
        // projects and the yearly round all point at the old world's tiles and ids.
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.clearWorld))]
        private static void ClearWorldPostfix()
        {
            try
            {
                WorldStore.WorldReady = false;
                WorldStore.Reset();
                Engine.Reset();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] World reset skipped: {e.Message}");
            }
        }

        // The last step of both loading a save and generating a world
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.finishMakingWorld))]
        private static void FinishMakingWorldPostfix()
        {
            WorldStore.Reset();
            WorldStore.WorldReady = true;
        }
    }

    [HarmonyPatch(typeof(SaveManager))]
    public static class SavePatches
    {
        // Every save (slots, autosaves, saving to a folder) builds its SavedMap here, from the
        // live MapStats: put the world's LivingWorld state into MapStats.custom_data first.
        [HarmonyPrefix]
        [HarmonyPatch(nameof(SaveManager.currentWorldToSavedMap))]
        private static void BeforeSave()
        {
            WorldStore.WriteToSave();
        }
    }
}
