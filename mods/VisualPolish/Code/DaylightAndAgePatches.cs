using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace VisualPolish
{
    public static class DaylightAndAgePatches
    {
        // Lock Age of Hope lived here until 1.2; it changes the world, so it's a LivingWorld world rule now.

        internal static bool IsDarkOverlayLayer(string pID)
        {
            return pID == "night" || pID == "rain_darkness" || pID == "moon" || pID == "ash";
        }
    }

    [HarmonyPatch(typeof(WorldAgeManager))]
    public static class WorldAgeManagerPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch("getNightMod")]
        private static bool GetNightModPrefix(ref float __result)
        {
            if (Main.Settings != null && Main.Settings.AlwaysDayClientSide)
            {
                __result = 0f;
                return false;
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch("shouldShowLights")]
        private static bool ShouldShowLightsPrefix(ref bool __result)
        {
            if (Main.Settings != null && Main.Settings.AlwaysDayClientSide)
            {
                __result = false;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(WorldAgeEffects))]
    public static class WorldAgeEffectsPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch("updateLayer")]
        private static void UpdateLayerPrefix(ref bool pEnabled, string pID, float pElapsed)
        {
            if (Main.Settings != null && Main.Settings.AlwaysDayClientSide && DaylightAndAgePatches.IsDarkOverlayLayer(pID))
            {
                pEnabled = false;
            }
        }
    }
}
