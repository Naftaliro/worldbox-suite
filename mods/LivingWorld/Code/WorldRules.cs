using System;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// World rules and tectonics (both moved into LivingWorld in 1.2): the companion API SuiteHub
    /// calls by name, and the panel section. Kept out of Main.cs so the climate code stays apart.
    /// </summary>
    public partial class Main
    {
        // ---------------- SuiteHub companion API ----------------

        private bool GetWorldRuleState(string key)
        {
            if (Settings == null) return false;
            switch (key)
            {
                case "age_hope": return Settings.LockAgeOfHope;
                case "tectonic_slow": return Settings.TectonicSlowGeological;
                case "tectonic_natural": return Settings.EnableNaturalTectonicEvents;
                case "tectonic_active": return TectonicDriftSystem.Active;
                case "pangaea_armed": return TectonicDriftSystem.PangaeaArmed;
                default: return false;
            }
        }

        public string ToggleLockAgeOfHope()
        {
            if (Settings == null) return "";
            Settings.LockAgeOfHope = !Settings.LockAgeOfHope;
            SaveSettings();
            AgeOfHope.Apply(Settings.LockAgeOfHope);
            _status = Settings.LockAgeOfHope
                ? Loc.T("lw_age_hope_on", "Lock Age of Hope: ON (the world stays in the Age of Hope)")
                : Loc.T("lw_age_hope_off", "Lock Age of Hope: OFF (ages move on again)");
            return _status;
        }

        /// <summary>
        /// Pangaea Drift knocks down every building in the world, so the first call only explains
        /// that and arms it; a second call within a few seconds starts it. While an event runs, stops it.
        /// </summary>
        public string TriggerPangaeaDrift()
        {
            _status = TectonicDriftSystem.RequestPangaeaDrift();
            return _status;
        }

        public string TriggerTectonicRift()
        {
            TectonicDriftSystem.CancelPangaeaConfirm();
            _status = TectonicDriftSystem.StartTectonicRift();
            return _status;
        }

        public string StopTectonicEvent()
        {
            TectonicDriftSystem.CancelPangaeaConfirm();
            _status = TectonicDriftSystem.StopActiveEvent();
            return _status;
        }

        public string ToggleTectonicSpeed()
        {
            if (Settings == null) return "";
            Settings.TectonicSlowGeological = !Settings.TectonicSlowGeological;
            SaveSettings();
            _status = Settings.TectonicSlowGeological
                ? Loc.T("lw_tectonic_speed_slow", "Tectonic speed: Geological (one step every 6 seconds)")
                : Loc.T("lw_tectonic_speed_fast", "Tectonic speed: Cinematic (one step every 0.9 seconds)");
            return _status;
        }

        public string ToggleNaturalTectonics()
        {
            if (Settings == null) return "";
            Settings.EnableNaturalTectonicEvents = !Settings.EnableNaturalTectonicEvents;
            SaveSettings();
            _status = Settings.EnableNaturalTectonicEvents
                ? Loc.T("lw_natural_rifts_on", "Rare natural rifts: ON")
                : Loc.T("lw_natural_rifts_off", "Rare natural rifts: OFF");
            return _status;
        }

        public string TectonicStatus() => TectonicDriftSystem.StatusLabel();

        // ---------------- panel section ----------------

        private void DrawWorldRulesSection()
        {
            GUILayout.Space(8);
            GameUiStyle.Label(
                "World Rules",
                "World Rules|Rules that change the world itself. Lock Age of Hope moved here from VisualPolish in 1.2.",
                isHeader: true);

            if (GameUiStyle.ToggleButton(
                $"Lock Age of Hope: {(Settings.LockAgeOfHope ? "ON" : "OFF")}",
                Settings.LockAgeOfHope,
                "Lock Age of Hope|Sets the world's current age to the Age of Hope and stops ages from moving on, so the world stays sunny and peaceful. This changes the world (and what's saved with it), not just how it looks. Turn it off and ages move on again.|Saved automatically"))
            {
                ToggleLockAgeOfHope();
            }

            GUILayout.Space(6);
            GameUiStyle.Label(
                $"Tectonics: {TectonicDriftSystem.StatusLabel()}",
                "Continental Tectonics|Split continents apart with Pangaea Drift, or carve an empire-safe widening ocean strait across a populated world. Moved here from WorldRelics in 1.2.",
                isHeader: true);

            bool armed = TectonicDriftSystem.PangaeaArmed;
            if (armed)
            {
                GameUiStyle.Subtle(
                    "Pangaea Drift knocks down EVERY building in the world (all cities, trees and plants). Units survive.",
                    "Are you sure?|Every city loses all its buildings before the plates move apart. This can't be undone (keep a save if you want to go back).");
            }

            GUILayout.BeginHorizontal();
            string pangaeaLabel = TectonicDriftSystem.Active ? "Pangaea Drift" : (armed ? "Yes, Drift" : "Pangaea Drift");
            if (GameUiStyle.ToggleButton(
                pangaeaLabel,
                armed,
                "Pangaea Drift (destroys every building)|Physically slides the two halves of the land apart across open ocean, carrying living units on their plates. It first knocks down every building in the world so the plates can move. Asks for a second click to confirm.|Needs open ocean at the map edges"))
            {
                TriggerPangaeaDrift();
            }
            if (armed)
            {
                if (GameUiStyle.Button("Cancel", "Cancel|Don't start Pangaea Drift.", GUILayout.Width(62)))
                {
                    TectonicDriftSystem.CancelPangaeaConfirm();
                    _status = Loc.T("lw_pangaea_cancelled", "Pangaea Drift cancelled.");
                }
            }
            else
            {
                if (GameUiStyle.Button(
                    "Empire-Safe Rift",
                    "Widening Ocean Strait|Carves an organic sea channel across the land. Units standing in its way are moved to dry land; only buildings standing right in the new water fall.|Safe for populated worlds"))
                {
                    TriggerTectonicRift();
                }
                if (GameUiStyle.Button("Stop", "Stop Tectonic Event|Halt a running Pangaea Drift or Tectonic Rift.", GUILayout.Width(54)))
                {
                    StopTectonicEvent();
                }
            }
            GUILayout.EndHorizontal();

            if (GameUiStyle.ToggleButton(
                Settings.TectonicSlowGeological ? "Drift Speed: Geological (6.0s/step)" : "Drift Speed: Cinematic (0.9s/step)",
                Settings.TectonicSlowGeological,
                "Tectonic Drift Speed|Cinematic unfolds in about 12 to 20 seconds; Geological takes minutes, so continents drift over decades.|Saved automatically"))
            {
                ToggleTectonicSpeed();
            }

            int steps = Mathf.Clamp(Settings.TectonicMaxDriftSteps, 6, 24);
            float nextStepsFloat = GameUiStyle.SliderRow(
                $"Max Drift Steps: {steps} (~{steps * 2} tile sea)",
                steps,
                6f,
                24f,
                "Max Drift Steps|How wide the new sea grows (about 2 tiles per step). Pangaea Drift also stops early to keep a 4-tile ocean border at the map edges.");
            int nextSteps = Mathf.RoundToInt(nextStepsFloat);
            if (nextSteps != Settings.TectonicMaxDriftSteps)
            {
                Settings.TectonicMaxDriftSteps = nextSteps;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Rare Natural Rifts: {(Settings.EnableNaturalTectonicEvents ? "ON" : "OFF")}",
                Settings.EnableNaturalTectonicEvents,
                "Rare Natural Tectonic Events|Now and then the world opens an empire-safe rift on its own (about 8% chance every 3 minutes while no event runs).|Saved automatically"))
            {
                ToggleNaturalTectonics();
            }
        }
    }
}
