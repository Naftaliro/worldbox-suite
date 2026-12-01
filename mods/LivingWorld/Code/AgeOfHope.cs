using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Lock Age of Hope (moved here from VisualPolish in 1.2: it changes the world, not the picture).
    /// While it's on, the world's current age is set to the Age of Hope and the age clock is paused,
    /// and the game is never allowed to start the next age. Turning it off lets ages move on again.
    /// </summary>
    public static class AgeOfHope
    {
        private const string HopeId = "age_hope";

        private static readonly FieldInfo EraManagerField =
            AccessTools.Field(typeof(MapBox), "era_manager");

        private static readonly MethodInfo SetCurrentAgeMethod =
            AccessTools.Method(typeof(WorldAgeManager), "setCurrentAge", new[] { typeof(WorldAgeAsset), typeof(bool) });

        public static bool Locked => Main.Settings != null && Main.Settings.LockAgeOfHope;

        private static WorldAgeManager EraManager()
        {
            if (MapBox.instance == null || EraManagerField == null) return null;
            return EraManagerField.GetValue(MapBox.instance) as WorldAgeManager;
        }

        /// <summary>Puts the open world into the Age of Hope and pauses the age clock (locked), or lets it run again.</summary>
        public static void Apply(bool locked)
        {
            try
            {
                WorldAgeManager ages = EraManager();
                if (ages == null) return;
                if (!locked)
                {
                    ages.togglePlay(true);
                    return;
                }
                Enforce(ages);
            }
            catch (Exception e)
            {
                Main.WarnOnce("age_hope_apply", $"Age of Hope lock update skipped: {e.Message}");
            }
        }

        /// <summary>Re-applies the lock (cheap when nothing changed); a loaded world may come in another age.</summary>
        public static void EnforceIfLocked()
        {
            if (!Locked) return;
            try
            {
                WorldAgeManager ages = EraManager();
                if (ages != null) Enforce(ages);
            }
            catch (Exception e)
            {
                Main.WarnOnce("age_hope_enforce", $"Age of Hope enforcement failed: {e.Message}");
            }
        }

        private static void Enforce(WorldAgeManager ages)
        {
            WorldAgeAsset hope = AssetManager.era_library?.get(HopeId);
            if (hope == null) return;
            WorldAgeAsset cur = ages.getCurrentAge();
            if (cur == null || cur.id != HopeId)
            {
                ages.setAgeToSlot(hope, ages.getCurrentSlotIndex());
                SetCurrentAgeMethod?.Invoke(ages, new object[] { hope, true });
            }
            if (!ages.isPaused()) ages.togglePlay(false);
        }
    }

    public class AgeOfHopeRunner : MonoBehaviour
    {
        private float _timer;

        private void Update()
        {
            if (!AgeOfHope.Locked) return;
            _timer += Time.unscaledDeltaTime;
            if (_timer < 2f) return;
            _timer = 0f;
            if (MapBox.instance == null || SmoothLoader.isLoading() || !WorldStore.WorldReady) return;
            AgeOfHope.EnforceIfLocked();
        }
    }

    [HarmonyPatch(typeof(WorldAgeManager))]
    public static class AgeOfHopePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch("startNextAge")]
        private static bool StartNextAgePrefix()
        {
            return !AgeOfHope.Locked;
        }
    }
}
