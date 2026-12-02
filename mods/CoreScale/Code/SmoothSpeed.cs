using System;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Smooth Speed and Smooth Camera: both decide how many simulation ticks a frame runs; neither
    /// changes what a tick does, so the world plays exactly the same, only how much game time passes
    /// per real second changes for a moment.
    ///
    /// Smooth Speed (off by default): at hyper speeds the game runs two (40x) or three (60x)
    /// simulation ticks every frame. When a frame would run over the frame budget, this runs one
    /// tick fewer in it, so the picture keeps moving and game time dips for a moment instead.
    ///
    /// Smooth Camera (on by default): while you zoom or pan, a frame only runs the ticks that fit in
    /// its budget (none if one tick alone is slower, but never holding the world for more than a
    /// moment), so the camera moves smoothly even on a huge world at 60x. The moment the camera is
    /// still again the world runs at full speed. Following a unit doesn't count as moving.
    ///
    /// The F8 HUD shows how many ticks each held back.
    /// </summary>
    [HarmonyPatch(typeof(MapBox), "checkMainSimulationUpdate")]
    public static class SmoothSpeed
    {
        private static readonly Action<MapBox, float> UpdateSimulation = Init();
        private static readonly AccessTools.FieldRef<MapBox, float> Elapsed = InitElapsed();

        /// <summary>Ticks held back since the world loaded, and the ticks that ran.</summary>
        public static long TicksHeld { get; private set; }
        public static long TicksRun { get; private set; }
        /// <summary>Ticks Smooth Camera held back while the camera moved (part of TicksHeld).</summary>
        public static long TicksHeldForCamera { get; private set; }

        /// <summary>Share of ticks held back over the last few seconds (0 to 1), for the HUD.</summary>
        public static float RecentHeldShare { get; private set; }

        /// <summary>Real time one simulation tick takes on this world lately, in ms.</summary>
        public static float TickMs { get; private set; }

        /// <summary>True when this frame ran no tick at all (the game's delayed actions wait too).</summary>
        internal static bool HeldWholeFrame;

        private static int _ranLastFrame;
        private static float _lastTickAt;
        private static Vector3 _camPos;
        private static float _camSize, _movedAt = -99f;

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
            TicksHeld = TicksRun = TicksHeldForCamera = 0;
            RecentHeldShare = 0f;
            TickMs = 0f;
            _ranLastFrame = 0;
            _movedAt = -99f;
            HeldWholeFrame = false;
        }

        /// <summary>The player is zooming or panning: the camera moved within the last quarter second,
        /// not because it follows a unit.</summary>
        public static bool CameraMoving { get; private set; }

        private static void TrackCamera()
        {
            var cam = Camera.main;
            if (cam == null) { CameraMoving = false; return; }
            Vector3 pos = cam.transform.position;
            float size = cam.orthographicSize;
            float now = Time.unscaledTime;
            bool following = false;
            try { following = MoveCamera.hasFocusUnit() || MoveCamera.inSpectatorMode(); } catch { }
            if (!following && ((pos - _camPos).sqrMagnitude > 1e-4f || Mathf.Abs(size - _camSize) > 1e-3f)) _movedAt = now;
            _camPos = pos;
            _camSize = size;
            CameraMoving = now - _movedAt < 0.25f;
        }

        [HarmonyPrefix]
        private static bool Prefix(MapBox __instance)
        {
            HeldWholeFrame = false;
            var s = Main.Settings;
            if (s == null || (!s.SmoothSpeed && !s.SmoothCamera) || UpdateSimulation == null || Elapsed == null || __instance == null) return true;
            TrackCamera();
            if (ScrollWindow.isWindowActive()) return true; // vanilla runs one tick with a window open
            var asset = Config.time_scale_asset;
            int ticks = asset != null ? asset.ticks : 1;
            int run = ticks;

            if (s.SmoothSpeed && ticks > 1)
            {
                // what the last frame would have cost with every tick (it may have run fewer)
                float lastMs = Time.unscaledDeltaTime * 1000f;
                float fullMs = _ranLastFrame > 0 && _ranLastFrame < ticks ? lastMs * ticks / _ranLastFrame : lastMs;
                if (fullMs > Mathf.Clamp(s.SmoothSpeedBudgetMs, 20f, 500f)) run = ticks - 1;
            }

            int heldForCamera = 0;
            if (s.SmoothCamera && CameraMoving && TickMs > 0f)
            {
                float budget = Mathf.Clamp(s.SmoothCameraBudgetMs, 10f, 200f);
                int fit = (int)(budget / TickMs);
                if (fit < run)
                {
                    int before = run;
                    run = Math.Max(0, fit);
                    // never hold the world for long: one tick at least every so often
                    if (run == 0 && Time.unscaledTime - _lastTickAt > Mathf.Clamp(s.SmoothCameraMaxHoldSeconds, 0.1f, 5f)) run = 1;
                    heldForCamera = before - run;
                }
            }

            RecentHeldShare = Mathf.Lerp(RecentHeldShare, (ticks - run) / (float)ticks, 0.02f);
            TicksRun += run;
            TicksHeld += ticks - run;
            TicksHeldForCamera += heldForCamera;
            _ranLastFrame = run;

            // the same loop as the game's own, timed so Smooth Camera knows what a tick costs
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < run; i++) UpdateSimulation(__instance, Elapsed(__instance));
            if (run > 0)
            {
                float ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000f / System.Diagnostics.Stopwatch.Frequency / run;
                TickMs = TickMs <= 0f ? ms : Mathf.Lerp(TickMs, ms, 0.2f);
                _lastTickAt = Time.unscaledTime;
            }
            else HeldWholeFrame = true;
            return false;
        }

        /// <summary>Right after the ticks the game advances its delayed actions (the stages of an
        /// earthquake, a nuke...) by the frame's game time; in a frame that ran no tick the world
        /// stood still, so they wait too (actions on real time still run).</summary>
        [HarmonyPatch(typeof(DelayedActionsManager), "update")]
        private static class DelayedActionsPatch
        {
            [HarmonyPrefix]
            private static void Prefix(ref float __0)
            {
                if (HeldWholeFrame) __0 = 0f;
            }
        }
    }
}
