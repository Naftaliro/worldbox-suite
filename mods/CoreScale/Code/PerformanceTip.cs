using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// A one-time tip: when a world plays at 40x or 60x with frames slow for a whole minute and Turbo
    /// Mode off, say once where Turbo Mode is. Most players never open the F8 HUD, and Turbo roughly
    /// doubles the frame rate on a busy world. Shown once per install (TurboTipShown), never again.
    /// </summary>
    public static class PerformanceTip
    {
        private const float SlowFps = 15f;
        private const float SlowSeconds = 60f;

        /// <summary>True once the tip has shown since the game started.</summary>
        public static bool ShownThisSession { get; private set; }

        private static float _slowFor;
        private static float _fps = 60f;

        public static void OnWorldLoaded()
        {
            _slowFor = 0f;
            _fps = 60f;
        }

        /// <returns>true when the tip was shown just now (the caller saves the settings)</returns>
        public static bool Tick(CoreScaleConfig s)
        {
            if (s == null || !s.ShowPerformanceTip || s.TurboTipShown || s.TurboMode) return false;
            float dt = Time.unscaledDeltaTime;
            if (MapBox.instance == null || Config.paused || SmoothLoader.isLoading() || dt <= 0f || ScrollWindow.isWindowActive()) return false;
            _fps = Mathf.Lerp(_fps, 1f / dt, 0.05f);
            string speed = HyperSpeedSystem.GetCurrentSpeedId();
            bool fast = speed == "x40" || speed == "x60";
            // a thinning run is slow on purpose and over soon
            if (!fast || _fps >= SlowFps || PopulationGuard.IsThinning) { _slowFor = 0f; return false; }
            _slowFor += dt;
            if (_slowFor < SlowSeconds) return false;

            s.TurboTipShown = true;
            ShownThisSession = true;
            const string msg = "Tip: this world is running slowly. Turbo Mode (F8, or the power bar) trims detail and roughly doubles the frame rate for a little game speed. This tip won't show again.";
            Debug.Log("[CoreScale] " + msg);
            try { WorldTip.showNowTop(msg, false); } catch { }
            return true;
        }
    }
}
