using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VisualPolish
{
    public enum VisualPreset
    {
        Vanilla = 0,
        CrispVibrant = 1,
        GoldenHour = 2,
        MoonlitNight = 3,
        ParchmentAtlas = 4,
        MochaTwilight = 5
    }

    [Serializable]
    public class VisualPolishConfig
    {
        public VisualPreset Preset = VisualPreset.Vanilla; // Lighting preset (Vanilla, CrispVibrant, GoldenHour, MoonlitNight, ParchmentAtlas, MochaTwilight)
        public bool DynamicDayNightCycle = false; // The day/night color cycle
        public float CycleDurationSeconds = 180f; // Length of one day/night cycle in real seconds (more than 5)
        public float VignetteStrength = 0f; // Screen-edge darkening, 0 = off (range 0 to 0.65)
        public float TintStrength = 0.14f; // Strength of the preset or day/night tint (range 0 to 0.35)
        public bool UnlockCloseZoom = true; // Lets you zoom in closer than the game allows
        public float CloseZoomMin = 2.5f; // Closest zoom with UnlockCloseZoom on; the game's own limit is 10, lower is closer (range 1 to 10)
        public bool AutoDistinctKingdomColors = true; // Recolor kingdoms whose colors collide
        public bool EnhancedBorders = true; // Brighter borders, more opaque minimap
        public bool ExtendedHdZoom = true; // Keep sprites further out
        public float HdZoomMultiplier = 2.5f; // How much further out sprites stay sharp (1 to 6 on the slider; 25 or more means Always HD)
        public bool AlwaysDayClientSide = false; // Hide darkness overlays (visual only)

        public KeyCode PanelToggleKey = KeyCode.F9; // Opens the window (also a button on SuiteHub's Suite: Windows tab; None: no key)
        public KeyCode PhotoModeKey = KeyCode.F6; // Photo mode: hides the game's interface until pressed again (None: no key)

        // WorldBox TV (cinematic spectator camera)
        public KeyCode WorldTvKey = KeyCode.T; // Press with Alt to turn WorldBox TV on or off
        public KeyCode WorldTvSkipKey = KeyCode.N; // Press with Alt to skip to the next shot
        public bool WorldTvStartOnWorldLoad = false; // Turn WorldBox TV on by itself whenever a world loads
        public bool WorldTvCaptions = true; // Show the lower-third caption naming what you're watching
        public bool WorldTvHideHud = false; // Hide the game's interface while WorldBox TV runs (like F6 photo mode)
        public float WorldTvShotSeconds = 16f; // How long the camera stays on one story before moving on (range 5 to 90)
        public float WorldTvMinShotSeconds = 6f; // Shortest a shot lasts before something bigger can interrupt it (range 2 to 30)
        public float WorldTvPanSeconds = 2.5f; // How long the camera takes to glide to a new story (range 0.5 to 8)
        public float WorldTvInputPauseSeconds = 6f; // Clicking, scrolling or pressing a key hands the camera back to you for this long (range 1 to 60)
        public float WorldTvRevisitCooldownSeconds = 60f; // Don't go back to the same story within this many seconds (range 0 to 600)
        public float WorldTvBattleZoom = 20f; // Camera distance for battles and sieges; lower is closer (range 8 to 80)
        public float WorldTvEventZoom = 32f; // Camera distance for kingdoms rising and falling, disasters and dragons (range 10 to 120)
        public float WorldTvScenicZoom = 70f; // Camera distance while drifting over the land between stories (range 20 to 250)

        // Lock Age of Hope moved to LivingWorld in 1.2, which carries the value over once. Keys this
        // version doesn't know (that one, in an older file) are kept and written back untouched.
        [JsonExtensionData]
        private IDictionary<string, JToken> _otherKeys;

        public static VisualPolishConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "visualpolish_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<VisualPolishConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[VisualPolish] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new VisualPolishConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "visualpolish_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[VisualPolish] Config save failed: {e.Message}");
            }
        }
    }
}
