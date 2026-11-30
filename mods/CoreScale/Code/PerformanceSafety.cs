using System;
using UnityEngine;

namespace CoreScale
{
    /// <summary>
    /// Last line of defense against a world that slowly grinds to a halt. If frames stay very slow
    /// for a while even with the Population Guard working, step hyper speed down one notch (the
    /// biggest single cost) and, if it's still struggling, shrink the Population Guard's budget.
    /// The player gets an in-game message each time. When the world runs smoothly again for a few
    /// minutes the budget slowly returns to normal; speed is never raised back automatically.
    /// </summary>
    public static class PerformanceSafety
    {
        private static readonly string[] SpeedSteps = { "x60", "x40", "x20", "x10" };

        public static float BudgetFactor { get; private set; } = 1f;
        public static int Interventions { get; private set; }
        public static float SmoothedFrameMs { get; private set; } = 16f;

        private static float _slowFor;
        private static float _goodFor;
        private static float _cooldown;

        public static void OnWorldLoaded()
        {
            _slowFor = 0f;
            _goodFor = 0f;
            _cooldown = 20f; // loading hitches aren't the world struggling
            SmoothedFrameMs = 16f;
        }

        public static void Tick(CoreScaleConfig s)
        {
            if (s == null || !s.EnablePerformanceSafety) { BudgetFactor = 1f; return; }
            float dt = Time.unscaledDeltaTime;
            if (MapBox.instance == null || Config.paused || SmoothLoader.isLoading() || dt <= 0f) return;

            SmoothedFrameMs = Mathf.Lerp(SmoothedFrameMs, dt * 1000f, 0.1f);
            if (_cooldown > 0f) _cooldown -= dt;
            // a thinning run makes frames slow on purpose and is already the cure; judge the world
            // once it's done and the game has caught up
            if (PopulationGuard.IsThinning || Time.unscaledTime - PopulationGuard.LastRunEndedAt < 15f)
            {
                _slowFor = 0f;
                return;
            }

            float slowMs = Mathf.Clamp(s.SafetySlowFrameMs, 50f, 2000f);
            if (SmoothedFrameMs > slowMs)
            {
                _slowFor += dt;
                _goodFor = 0f;
            }
            else
            {
                _slowFor = Mathf.Max(0f, _slowFor - dt);
                _goodFor = SmoothedFrameMs < slowMs * 0.3f ? _goodFor + dt : 0f;
            }

            if (_slowFor >= Mathf.Clamp(s.SafetySlowSeconds, 5f, 300f) && _cooldown <= 0f)
            {
                _slowFor = 0f;
                _cooldown = 30f;
                Interventions++;
                Intervene(s);
            }

            // recover the budget slowly after a few smooth minutes
            if (BudgetFactor < 1f && _goodFor >= 180f)
            {
                _goodFor = 0f;
                BudgetFactor = Mathf.Min(1f, BudgetFactor + 0.1f);
                Debug.Log($"[CoreScale] Performance Safety: running smoothly again, unit budget back to {BudgetFactor:P0}.");
            }
        }

        private static void Intervene(CoreScaleConfig s)
        {
            string msg;
            string slower = s.SafetyAutoSlowdown ? SlowerSpeed() : null;
            if (slower != null)
            {
                HyperSpeedSystem.SetSpeed(slower);
                msg = $"The world is struggling ({SmoothedFrameMs:0} ms per frame), so CoreScale slowed it to {HyperSpeedSystem.FormatSpeedLabel(slower)}.";
            }
            else
            {
                BudgetFactor = Mathf.Max(0.3f, BudgetFactor * 0.75f);
                msg = $"The world is struggling ({SmoothedFrameMs:0} ms per frame), so CoreScale lowered its unit budget to {BudgetFactor:P0}.";
            }
            Debug.Log("[CoreScale] Performance Safety: " + msg);
            try { WorldTip.showNowTop(msg, false); } catch { }
        }

        // One notch slower than the current speed, or null when it's already 10x or slower
        private static string SlowerSpeed()
        {
            string cur = HyperSpeedSystem.GetCurrentSpeedId();
            for (int i = 0; i < SpeedSteps.Length - 1; i++)
            {
                if (SpeedSteps[i] == cur) return SpeedSteps[i + 1];
            }
            if (cur == "x15") return "x10";
            return null;
        }
    }
}
