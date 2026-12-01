using System;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Decides how hard CoreScale throttles the world (the LOD tier, 0 to 3) and says why.
    ///
    /// Three things can raise the tier, and the highest one wins:
    ///  - population: the live unit count against the three LodTier*Population thresholds;
    ///  - Auto (the frame-time governor): when frames stay slower than the target frame rate for a
    ///    couple of seconds the tier goes up one step, and when there's clear headroom for a while
    ///    it comes back down one step. It reacts to what this PC actually manages, so a fast PC
    ///    keeps full detail on a big world and a slow one gets help before it bogs down;
    ///  - Turbo Mode: always tier 3, plus its own extra trims.
    /// What each tier does is listed in <see cref="TierEffects"/> (the F8 HUD shows it).
    /// </summary>
    public static class PerformanceLod
    {
        public static int PopulationTier { get; private set; }
        public static int GovernorTier { get; private set; }
        public static int Tier { get; private set; }
        /// <summary>Why the tier is what it is, for the HUD (e.g. "Auto: 52 ms frames, target 33 ms").</summary>
        public static string Reason { get; private set; } = "full detail";
        /// <summary>Frame time smoothed over about a second (unscaled, ms).</summary>
        public static float FrameMs { get; private set; } = 16f;

        private static float _over, _under;
        private static float _lastDecide = -1f;

        /// <summary>Every frame: feed the frame time.</summary>
        public static void Sample(float unscaledDt)
        {
            if (unscaledDt <= 0f || unscaledDt > 5f) return; // a load or alt-tab, not the world
            // ~1 s exponential average regardless of frame rate
            float a = Mathf.Clamp01(unscaledDt / 1f);
            FrameMs = Mathf.Lerp(FrameMs, unscaledDt * 1000f, a);
        }

        public static void OnWorldLoaded()
        {
            GovernorTier = 0;
            _over = _under = 0f;
            _lastDecide = -1f;
            FrameMs = 16f;
        }

        public static float TargetMs(CoreScaleConfig s) => 1000f / Mathf.Clamp(s.AutoTargetFps, 10f, 120f);

        /// <summary>Recomputes the tier; called a few times a second.</summary>
        public static int Decide(CoreScaleConfig s, int population)
        {
            float now = Time.unscaledTime;
            float step = _lastDecide < 0f ? 0f : Mathf.Clamp(now - _lastDecide, 0f, 2f);
            _lastDecide = now;

            if (s == null || (!s.EnableAdaptiveLOD && !s.TurboMode))
            {
                PopulationTier = GovernorTier = Tier = 0;
                _over = _under = 0f;
                Reason = "off: full detail";
                return 0;
            }

            if (population >= s.LodTier3Population) PopulationTier = 3;
            else if (population >= s.LodTier2Population) PopulationTier = 2;
            else if (population >= s.LodTier1Population) PopulationTier = 1;
            else PopulationTier = 0;

            UpdateGovernor(s, step);

            int tier = PopulationTier;
            string why = PopulationTier > 0 ? $"{population:N0} units (tier {PopulationTier} from {Threshold(s, PopulationTier):N0})" : $"{population:N0} units";
            if (GovernorTier > tier)
            {
                tier = GovernorTier;
                why = $"Auto: {FrameMs:0} ms frames, target {TargetMs(s):0} ms";
            }
            if (s.TurboMode && tier < 3)
            {
                tier = 3;
                why = "Turbo Mode keeps tier 3";
            }
            Tier = tier;
            Reason = why;
            return tier;
        }

        private static int Threshold(CoreScaleConfig s, int tier)
        {
            return tier >= 3 ? s.LodTier3Population : tier == 2 ? s.LodTier2Population : s.LodTier1Population;
        }

        // Steps up after ~2 s of slow frames and down after ~10 s of fast ones, one tier at a time.
        // Paused, loading or Population Guard thinning (slow on purpose) don't count either way.
        private static void UpdateGovernor(CoreScaleConfig s, float step)
        {
            if (!s.EnableAdaptiveLOD || !s.EnableFpsGovernor)
            {
                GovernorTier = 0;
                _over = _under = 0f;
                return;
            }
            if (Config.paused || SmoothLoader.isLoading() || PopulationGuard.IsThinning) return;

            float target = TargetMs(s);
            if (FrameMs > target * 1.15f)
            {
                _over += step;
                _under = 0f;
                if (_over >= 2f && GovernorTier < 3)
                {
                    GovernorTier++;
                    _over = 0f;
                }
            }
            else if (FrameMs < target * 0.7f)
            {
                _under += step;
                _over = 0f;
                if (_under >= 10f && GovernorTier > 0)
                {
                    GovernorTier--;
                    _under = 0f;
                }
            }
            else
            {
                _over = Mathf.Max(0f, _over - step);
                _under = Mathf.Max(0f, _under - step);
            }
        }

        /// <summary>Plain-language list of what a tier does (cumulative), for the HUD and tooltips.</summary>
        public static string TierEffects(int tier, bool turbo)
        {
            switch (tier)
            {
                case 0: return turbo ? "" : "Full detail: nothing you can see is trimmed (at 40x and 60x, picture-only work runs once per frame instead of once per tick).";
                case 1: return "Tier 1: no hit wobble, slash or status sparkles, no unit shadows; idle hovering every 2nd frame; flora spread staggered across frames (same speed); effects capped at 24 per frame.";
                case 2: return "Tier 2: tier 1, plus walk animations every 2nd frame, enemy search and new decisions every 2nd tick, no tile flashes or building shadows, hovering every 4th frame, effects capped at 12.";
                default: return "Tier 3: tier 2, plus behaviour updates every 2nd tick and new decisions every 4th.";
            }
        }
    }
}
