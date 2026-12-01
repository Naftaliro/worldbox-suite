using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace WorldRelics
{
    /// <summary>
    /// Continental tectonics (Pangaea Drift, Tectonic Rift, rare natural rifts) moved to LivingWorld
    /// in 1.2. WorldRelics' old entry points stay so nothing that still calls them goes quiet: they
    /// hand the call to LivingWorld when it's loaded (found by name, no reference) and otherwise say
    /// plainly that the feature needs LivingWorld now.
    /// </summary>
    internal static class TectonicsMoved
    {
        internal const string NeedsLivingWorld =
            "Tectonics (Pangaea Drift, Tectonic Rift) moved to LivingWorld in 1.2. Install or turn on LivingWorld to use them (Alt+L).";

        private static Type _type;
        private static float _retryAt = -1f;

        internal static bool LivingWorldLoaded => Resolve() != null;

        private static Type Resolve()
        {
            if (_type != null) return _type;
            if (Time.unscaledTime < _retryAt) return null;
            _type = AccessTools.TypeByName("LivingWorld.Main");
            if (_type == null) _retryAt = Time.unscaledTime + 5f;
            return _type;
        }

        private static object Instance(Type t) => t?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

        internal static string Call(string method)
        {
            try
            {
                Type t = Resolve();
                object inst = Instance(t);
                MethodInfo m = t?.GetMethod(method, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (inst == null || m == null) return NeedsLivingWorld;
                return m.Invoke(inst, null) as string ?? "";
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldRelics] LivingWorld.{method} failed: {e.Message}");
                return "";
            }
        }

        internal static bool State(string key)
        {
            try
            {
                Type t = Resolve();
                object inst = Instance(t);
                MethodInfo m = t?.GetMethod("GetState", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string) }, null);
                return inst != null && m != null && m.Invoke(inst, new object[] { key }) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        internal static void ToggleLivingWorldPanel()
        {
            try
            {
                Type t = Resolve();
                object inst = Instance(t);
                t?.GetMethod("ToggleHud", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)?.Invoke(inst, null);
            }
            catch { }
        }
    }
}
