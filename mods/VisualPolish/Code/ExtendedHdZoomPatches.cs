using HarmonyLib;
using UnityEngine;

namespace VisualPolish
{
    [HarmonyPatch(typeof(QualityChanger))]
    public static class ExtendedHdZoomPatches
    {
        private const float AlwaysHdThreshold = 25f;

        [HarmonyPostfix]
        [HarmonyPatch(nameof(QualityChanger.getZoomRateBoundLow))]
        private static void GetZoomRateBoundLowPostfix(ref float __result)
        {
            try
            {
                var settings = Main.Settings;
                if (settings == null || !settings.ExtendedHdZoom) return;

                float mult = Mathf.Max(1f, settings.HdZoomMultiplier);
                if (mult > 1.001f)
                {
                    __result *= mult;
                }
            }
            catch { }
        }

        /// <summary>"Always HD" (HdZoomMultiplier 25 or more, only reachable in the settings file; the
        /// slider stops at 6) keeps units drawn as sprites at every zoom. The game asks isLowRes
        /// thousands of times a frame, so these two patches are only put in when the settings file
        /// asks for Always HD at startup, instead of costing every player a wrapper on every call.</summary>
        internal static void PatchAlwaysHd(Harmony harmony) => harmony.CreateClassProcessor(typeof(AlwaysHdPatches)).Patch();

        [HarmonyPatch(typeof(QualityChanger))]
        private static class AlwaysHdPatches
        {
            private static bool Prepare()
            {
                var s = Main.Settings;
                return s != null && s.HdZoomMultiplier >= AlwaysHdThreshold;
            }

            [HarmonyPostfix]
            [HarmonyPatch(nameof(QualityChanger.isLowRes))]
            private static void IsLowResPostfix(ref bool __result)
            {
                var settings = Main.Settings;
                if (settings != null && settings.ExtendedHdZoom && settings.HdZoomMultiplier >= AlwaysHdThreshold) __result = false;
            }

            [HarmonyPostfix]
            [HarmonyPatch(nameof(QualityChanger.shouldRenderBuildings))]
            private static void ShouldRenderBuildingsPostfix(ref bool __result)
            {
                var settings = Main.Settings;
                if (settings != null && settings.ExtendedHdZoom && settings.HdZoomMultiplier >= AlwaysHdThreshold) __result = true;
            }
        }
    }
}
