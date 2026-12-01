using System;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Smooth Speed (off by default): at hyper speeds the game runs two (40x) or three (60x)
    /// simulation ticks every frame. When a frame would run over the frame budget, this runs one
    /// tick fewer in it, so the picture keeps moving and game time dips for a moment instead.
    /// Nothing about how the world plays changes, only how much game time passes per real second
    /// while frames are slow. The F8 HUD shows how many ticks it held back.
    /// </summary>
    [HarmonyPatch(typeof(MapBox), "checkMainSimulationUpdate")]
    public static class SmoothSpeed
    {
        private static readonly Action<MapBox, float> UpdateSimulation = Init();
        private static readonly AccessTools.FieldRef<MapBox, float> Elapsed = InitElapsed();

        /// <summary>Ticks held back since the world loaded, and the ticks that ran.</summary>
        public static long TicksHeld { get; private set; }
        public static long TicksRun { get; private set; }

        /// <summary>Share of ticks held back over the last few seconds (0 to 1), for the HUD.</summary>
        public static float RecentHeldShare { get; private set; }

        private static int _ranLastFrame;

        private static Action<MapBox, float> Init()
        {
            try { return AccessTools.MethodDelegate<Action<MapBox, float>>(AccessTools.Method(typeof(MapBox), "updateSimulation")); }
            catch { return null; }
        }

        private static AccessTools.FieldRef<MapBox, float> InitElapsed()
        {
            try { return AccessTools.FieldRefAccess<MapBox, float>("elapsed"); }
            catch { return null; }
        }

        public static void OnWorldLoaded()
        {
            TicksHeld = TicksRun = 0;
            RecentHeldShare = 0f;
            _ranLastFrame = 0;
        }

        [HarmonyPrefix]
        private static bool Prefix(MapBox __instance)
        {
            var s = Main.Settings;
            if (s == null || !s.SmoothSpeed || UpdateSimulation == null || Elapsed == null || __instance == null) return true;
            if (ScrollWindow.isWindowActive()) return true; // vanilla runs one tick with a window open
            var asset = Config.time_scale_asset;
            int ticks = asset != null ? asset.ticks : 1;
            if (ticks <= 1)
            {
                _ranLastFrame = 0;
                return true;
            }

            // what the last frame would have cost with every tick (it may have run one fewer)
            float lastMs = Time.unscaledDeltaTime * 1000f;
            float fullMs = _ranLastFrame > 0 && _ranLastFrame < ticks ? lastMs * ticks / _ranLastFrame : lastMs;
            int run = fullMs > Mathf.Clamp(s.SmoothSpeedBudgetMs, 20f, 500f) ? ticks - 1 : ticks;

            RecentHeldShare = Mathf.Lerp(RecentHeldShare, (ticks - run) / (float)ticks, 0.02f);
            TicksRun += run;
            TicksHeld += ticks - run;
            _ranLastFrame = run;
            if (run == ticks) return true; // vanilla
            for (int i = 0; i < run; i++) UpdateSimulation(__instance, Elapsed(__instance));
            return false;
        }
    }
}
