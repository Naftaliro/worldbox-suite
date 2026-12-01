using System;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Saving never fails because of one broken plot. A plot whose asset doesn't check its target
    /// city (or kingdom, war, ...) keeps pointing at it after it's gone; once the game recycles
    /// the dead object its data is null and Plot.save throws, which aborts the whole save: the
    /// autosave is lost ("error while auto saving") and a manual save fails too. Long worlds with
    /// many fallen cities hit this sooner or later. For the save only, a target without data is
    /// written as "none" (what loading would make of it anyway); the live plot is left exactly as
    /// it was.
    /// </summary>
    [HarmonyPatch(typeof(Plot), nameof(Plot.save))]
    public static class PlotSaveGuard
    {
        public static int Repaired { get; private set; }
        private static bool _warned;

        private sealed class Saved
        {
            public Actor Actor; public City City; public Kingdom Kingdom; public Alliance Alliance; public War War;
        }

        [HarmonyPrefix]
        private static void Prefix(Plot __instance, out Saved __state)
        {
            __state = null;
            if (__instance == null) return;
            try
            {
                bool actor = __instance.target_actor != null && __instance.target_actor.data == null;
                bool city = __instance.target_city != null && __instance.target_city.data == null;
                bool kingdom = __instance.target_kingdom != null && __instance.target_kingdom.data == null;
                bool alliance = __instance.target_alliance != null && __instance.target_alliance.data == null;
                bool war = __instance.target_war != null && __instance.target_war.data == null;
                if (!(actor || city || kingdom || alliance || war)) return;
                __state = new Saved
                {
                    Actor = __instance.target_actor, City = __instance.target_city, Kingdom = __instance.target_kingdom,
                    Alliance = __instance.target_alliance, War = __instance.target_war,
                };
                if (actor) __instance.target_actor = null;
                if (city) __instance.target_city = null;
                if (kingdom) __instance.target_kingdom = null;
                if (alliance) __instance.target_alliance = null;
                if (war) __instance.target_war = null;
                Repaired++;
            }
            catch { }
        }

        // Always runs: put the live plot back, and never let one plot abort the whole save
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception, Plot __instance, Saved __state)
        {
            if (__state != null && __instance != null)
            {
                __instance.target_actor = __state.Actor;
                __instance.target_city = __state.City;
                __instance.target_kingdom = __state.Kingdom;
                __instance.target_alliance = __state.Alliance;
                __instance.target_war = __state.War;
            }
            if (__exception != null && !_warned)
            {
                _warned = true;
                Debug.LogWarning($"[CoreScale] A plot could not be saved ({__exception.GetType().Name}); saved the rest of the world without it.");
            }
            return null;
        }
    }

    /// <summary>
    /// Unity's InputField draws its caret through its text's canvas. When that canvas is switched
    /// off while the field still has focus (the game disables its main UI canvas while a world
    /// loads, and some windows close that way), every caret blink throws a NullReferenceException
    /// in InputField.GenerateCaret, the game's error console pops open, and the log fills up.
    /// No caret is drawn without a canvas anyway, so skip it then.
    /// </summary>
    [HarmonyPatch(typeof(UnityEngine.UI.InputField), "GenerateCaret")]
    public static class InputCaretGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(UnityEngine.UI.InputField __instance)
        {
            try
            {
                var text = __instance != null ? __instance.textComponent : null;
                return text != null && text.canvas != null;
            }
            catch { return false; }
        }

        // Any other half-built state (text generator not ready yet): no caret this frame instead of an error
        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            return __exception is NullReferenceException ? null : __exception;
        }
    }
}
