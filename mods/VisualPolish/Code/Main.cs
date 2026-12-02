using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace VisualPolish
{
    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }

        private bool _alwaysHdPatched;

        /// <summary>Always HD's isLowRes patches go in at startup only if the settings ask for it; turned
        /// on from the panel, they go in right then.</summary>
        private void EnsureAlwaysHdPatched()
        {
            if (_alwaysHdPatched || _harmony == null || Settings == null || Settings.HdZoomMultiplier < 25f) return;
            try
            {
                ExtendedHdZoomPatches.PatchAlwaysHd(_harmony);
                _alwaysHdPatched = true;
            }
            catch (System.Exception e) { Debug.LogWarning("[VisualPolish] Always HD: " + e.Message); }
        }
        public static VisualPolishConfig Settings { get; private set; }

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Harmony _harmony;

        private bool _showPanel = false;
        private GuiOverlayRunner _fxRunner;
        private GuiOverlayRunner _panelRunner;
        private GuiOverlayRunner _tvCaptionRunner;
        private WorldTvRunner _tvRunner;
        private float _cycleTime = 0f;
        private float _lastUpdateWarnTime = -99f;
        // Slider changes are saved a moment after the last drag, so dragging doesn't write the file every frame
        private float _saveAt = -1f;
        private const float SaveDelaySeconds = 0.75f;

        private void SaveSoon() => _saveAt = Time.unscaledTime + SaveDelaySeconds;

        private void FlushPendingSave()
        {
            if (_saveAt < 0f || Settings == null) return;
            _saveAt = -1f;
            try { Settings.Save(_declare.FolderPath); } catch { }
        }

        private void OnDisable() => FlushPendingSave();
        private void OnApplicationQuit() => FlushPendingSave();
        private Rect _windowRect = new Rect(305, 86, 320, 660);

        private Texture2D _vignetteTex;
        private Texture2D _pixelTex;

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            _fxRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _fxRunner.Configure(false, DrawAtmosphereFx);
            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanelGui);
            _tvCaptionRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _tvCaptionRunner.Configure(false, WorldTv.DrawCaption);
            _tvRunner = pGameObject.AddComponent<WorldTvRunner>();
            _tvRunner.enabled = false;
            Settings = VisualPolishConfig.LoadOrCreate(_declare.FolderPath);

            try
            {
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                _alwaysHdPatched = Settings != null && Settings.HdZoomMultiplier >= 25f;
                BuildTextures();
                SyncRunners();
                Debug.Log($"[VisualPolish] Loaded v{_declare.Version} (preset={Settings.Preset})");
            }
            catch (Exception e)
            {
                Debug.LogError($"[VisualPolish] Failed to load: {e}");
            }
        }

        public void OnUnload()
        {
            _harmony?.UnpatchSelf();
            Debug.Log("[VisualPolish] Unloaded.");
        }

        private void SyncRunners()
        {
            if (Settings == null) return;
            bool needFx = Settings.DynamicDayNightCycle || Settings.Preset != VisualPreset.Vanilla || Settings.VignetteStrength > 0.01f;
            if (_fxRunner != null) _fxRunner.enabled = needFx;
            if (_panelRunner != null) _panelRunner.enabled = _showPanel;
            SyncTvRunners();
        }

        internal void SyncTvRunners()
        {
            if (_tvRunner != null) _tvRunner.enabled = WorldTv.Active;
            if (_tvCaptionRunner != null) _tvCaptionRunner.enabled = WorldTv.Active;
        }

        public string ToggleWorldTv() => WorldTv.Toggle();

        public string NextWorldTvShot() => WorldTv.Skip();

        /// <summary>For other mods (via SuiteHub's companion calls or reflection): put a story in front of WorldBox TV.</summary>
        public string ReportSpectatorEvent(string title, string subtitle, float x, float y, int priority)
        {
            WorldTv.ReportEvent(title, subtitle, x, y, priority);
            return "";
        }

        public void ToggleHud()
        {
            _showPanel = !_showPanel;
            SyncRunners();
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its button lights up while the window is open).</summary>
        public bool PanelOpen => _showPanel;

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            switch (key)
            {
                case "preset": return Settings.Preset != VisualPreset.Vanilla;
                case "daynight": return Settings.DynamicDayNightCycle;
                case "vignette": return Settings.VignetteStrength > 0.01f;
                case "photo": return Config.ui_main_hidden;
                case "always_day": return Settings.AlwaysDayClientSide;
                case "colors_borders": return Settings.AutoDistinctKingdomColors || Settings.EnhancedBorders;
                case "distinct_colors": return Settings.AutoDistinctKingdomColors;
                case "enhanced_borders": return Settings.EnhancedBorders;
                case "hd_zoom": return Settings.ExtendedHdZoom;
                case "world_tv": return WorldTv.Active;
                default: return false;
            }
        }

        public string CyclePreset()
        {
            if (Settings == null) return "";
            int count = Enum.GetValues(typeof(VisualPreset)).Length;
            Settings.Preset = (VisualPreset)(((int)Settings.Preset + 1) % count);
            Settings.DynamicDayNightCycle = false;
            Settings.Save(_declare.FolderPath);
            SyncRunners();
            return $"Lighting Preset: {Settings.Preset}";
        }

        public string ToggleDayNight()
        {
            if (Settings == null) return "";
            Settings.DynamicDayNightCycle = !Settings.DynamicDayNightCycle;
            Settings.Save(_declare.FolderPath);
            SyncRunners();
            return $"Dynamic Day/Night: {(Settings.DynamicDayNightCycle ? "ON" : "OFF")}";
        }

        public string ToggleVignette()
        {
            if (Settings == null) return "";
            Settings.VignetteStrength = Settings.VignetteStrength > 0.01f ? 0f : 0.24f;
            Settings.Save(_declare.FolderPath);
            SyncRunners();
            return $"Screen Vignette: {(Settings.VignetteStrength > 0.01f ? "ON" : "OFF")}";
        }

        private static void ShowTip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { WorldTip.showNowTop(text, false); }
            catch { Debug.Log($"[VisualPolish] {text}"); }
        }

        public string TogglePhotoMode()
        {
            Config.ui_main_hidden = !Config.ui_main_hidden;
            return $"Photo Mode (F6): {(Config.ui_main_hidden ? "HUD HIDDEN" : "NORMAL")}";
        }

        public string ToggleAlwaysDay()
        {
            if (Settings == null) return "";
            Settings.AlwaysDayClientSide = !Settings.AlwaysDayClientSide;
            Settings.Save(_declare.FolderPath);
            return $"Always Day (Visual): {(Settings.AlwaysDayClientSide ? "ON" : "OFF")}";
        }

        public string ToggleColorsAndBorders()
        {
            if (Settings == null) return "";
            bool next = !(Settings.AutoDistinctKingdomColors || Settings.EnhancedBorders);
            Settings.AutoDistinctKingdomColors = next;
            Settings.EnhancedBorders = next;
            Settings.Save(_declare.FolderPath);
            KingdomColorAndBorderSystem.ApplyNow(runColorPass: next);
            return $"Distinct Colors & Borders: {(next ? "ON" : "OFF")}";
        }

        public string ToggleAutoDistinctColors()
        {
            if (Settings == null) return "";
            Settings.AutoDistinctKingdomColors = !Settings.AutoDistinctKingdomColors;
            Settings.Save(_declare.FolderPath);
            if (Settings.AutoDistinctKingdomColors)
            {
                KingdomColorAndBorderSystem.ApplyNow(runColorPass: true);
            }
            return $"Auto Distinct Kingdom Colors: {(Settings.AutoDistinctKingdomColors ? "ON" : "OFF")}";
        }

        public string ToggleEnhancedBorders()
        {
            if (Settings == null) return "";
            Settings.EnhancedBorders = !Settings.EnhancedBorders;
            Settings.Save(_declare.FolderPath);
            KingdomColorAndBorderSystem.ApplyNow(runColorPass: false);
            return $"Enhanced Borders: {(Settings.EnhancedBorders ? "ON" : "OFF")}";
        }

        public string ToggleExtendedHdZoom()
        {
            if (Settings == null) return "";
            Settings.ExtendedHdZoom = !Settings.ExtendedHdZoom;
            Settings.Save(_declare.FolderPath);
            string detailLabel = Settings.HdZoomMultiplier >= 25f ? "Always HD" : $"{Settings.HdZoomMultiplier:0.0}x";
            return $"Extended HD Zoom ({detailLabel}): {(Settings.ExtendedHdZoom ? "ON" : "OFF")}";
        }

        private void BuildTextures()
        {
            _pixelTex = new Texture2D(1, 1);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();

            // Soft radial vignette texture (128x128)
            const int size = 128;
            _vignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _vignetteTex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float alpha = Mathf.Clamp01((dist - 0.58f) / 0.85f);
                    alpha = alpha * alpha;
                    _vignetteTex.SetPixel(x, y, new Color(0.05f, 0.05f, 0.09f, alpha));
                }
            }
            _vignetteTex.Apply();
        }

        private void Update()
        {
            if (Settings == null) return;

            if (_saveAt >= 0f && Time.unscaledTime >= _saveAt) FlushPendingSave();

            if (Input.GetKeyDown(Settings.PanelToggleKey))
            {
                ToggleHud();
            }

            if (Input.GetKeyDown(Settings.PhotoModeKey))
            {
                Config.ui_main_hidden = !Config.ui_main_hidden;
            }

            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (alt && Settings.WorldTvKey != KeyCode.None && Input.GetKeyDown(Settings.WorldTvKey))
            {
                ShowTip(WorldTv.Toggle());
            }
            else if (alt && Settings.WorldTvSkipKey != KeyCode.None && Input.GetKeyDown(Settings.WorldTvSkipKey))
            {
                ShowTip(WorldTv.Skip());
            }

            try
            {
                if (Settings.DynamicDayNightCycle && Settings.CycleDurationSeconds > 5f)
                {
                    _cycleTime = (_cycleTime + Time.unscaledDeltaTime) % Settings.CycleDurationSeconds;
                }

                KingdomColorAndBorderSystem.Tick(Time.unscaledDeltaTime);
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[VisualPolish] Update tick exception: {e.Message}");
                }
            }
        }

        private Color ComputeAtmosphereTint()
        {
            if (Settings.DynamicDayNightCycle)
            {
                float phase = (_cycleTime / Mathf.Max(10f, Settings.CycleDurationSeconds)) * Mathf.PI * 2f;
                float sun = Mathf.Sin(phase); // -1 night, 0 dawn/dusk, +1 noon
                if (sun >= 0f)
                {
                    // Warm golden dawn/dusk fading to crisp daylight
                    float dusk = 1f - sun;
                    return new Color(1.0f, 0.72f, 0.44f, dusk * Settings.TintStrength * 1.15f);
                }
                else
                {
                    // Cool twilight blue-violet night
                    float night = -sun;
                    return new Color(0.11f, 0.14f, 0.30f, night * Mathf.Clamp01(Settings.TintStrength * 2.1f));
                }
            }

            switch (Settings.Preset)
            {
                case VisualPreset.CrispVibrant:
                    return new Color(0.55f, 0.82f, 1.0f, Settings.TintStrength * 0.35f);
                case VisualPreset.GoldenHour:
                    return new Color(1.0f, 0.66f, 0.32f, Settings.TintStrength * 1.2f);
                case VisualPreset.MoonlitNight:
                    return new Color(0.10f, 0.15f, 0.32f, Settings.TintStrength * 2.0f);
                case VisualPreset.ParchmentAtlas:
                    return new Color(0.84f, 0.73f, 0.52f, Settings.TintStrength * 1.25f);
                case VisualPreset.MochaTwilight:
                    return new Color(0.45f, 0.34f, 0.65f, Settings.TintStrength * 1.0f);
                default:
                    return Color.clear;
            }
        }

        private void DrawAtmosphereFx()
        {
            if (Settings == null || Event.current.type != EventType.Repaint) return;
            Rect screen = new Rect(0, 0, Screen.width, Screen.height);
            Color tint = ComputeAtmosphereTint();
            if (tint.a > 0.002f && _pixelTex != null)
            {
                Color prev = GUI.color;
                GUI.color = tint;
                GUI.DrawTexture(screen, _pixelTex);
                GUI.color = prev;
            }

            if (Settings.VignetteStrength > 0.01f && _vignetteTex != null)
            {
                Color prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(Settings.VignetteStrength));
                GUI.DrawTexture(screen, _vignetteTex);
                GUI.color = prev;
            }
        }

        private void DrawPanelGui()
        {
            if (!_showPanel || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GameUiStyle.Window(941204, _windowRect, DrawWindow, "VisualPolish", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949003);
        }

        private void DrawWindow(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            GameUiStyle.Label($"Preset: {Settings.Preset}", "Active Lighting Preset|Current atmospheric color grade applied across the map.", isHeader: true);

            if (GameUiStyle.Button(
                "Cycle Visual Preset",
                "Cycle Lighting Preset|Switch between Vanilla, Crisp Vibrant, Golden Hour, Moonlit Night, Parchment Atlas, and Mocha Twilight.|Turns off Dynamic Day/Night"))
            {
                CyclePreset();
            }

            if (GameUiStyle.ToggleButton(
                $"Dynamic Day/Night: {(Settings.DynamicDayNightCycle ? "ON" : "OFF")}",
                Settings.DynamicDayNightCycle,
                "Dynamic Day/Night Cycle|Smoothly shifts lighting from golden dawn to bright noon, warm dusk, and cool moonlit night."))
            {
                ToggleDayNight();
            }

            if (GameUiStyle.ToggleButton(
                $"Always Day (Visual): {(Settings.AlwaysDayClientSide ? "ON" : "OFF")}",
                Settings.AlwaysDayClientSide,
                "Always Day (Client-Side)|Removes night, moon, ash, and storm darkness overlays while preserving all World Age gameplay mechanics and disasters.|Purely visual override"))
            {
                ToggleAlwaysDay();
            }

            GameUiStyle.Subtle(
                "Lock Age of Hope moved to LivingWorld.",
                "Lock Age of Hope|It changes the world (its age and the age clock), not just how it looks, so since 1.2 it's a LivingWorld world rule. Your setting was carried over.");

            if (GameUiStyle.ToggleButton(
                $"Distinct Kingdom Colors: {(Settings.AutoDistinctKingdomColors ? "ON" : "OFF")}",
                Settings.AutoDistinctKingdomColors,
                "Auto Distinct Kingdom Colors|Recolors newly colliding kingdoms when two active civs share nearly identical RGB territory colors.|Preserves already-distinct colors"))
            {
                ToggleAutoDistinctColors();
            }

            if (GameUiStyle.ToggleButton(
                $"Enhanced Borders: {(Settings.EnhancedBorders ? "ON" : "OFF")}",
                Settings.EnhancedBorders,
                "Enhanced Territory Borders|Boosts border brightness and minimap opacity so kingdom borders read cleanly at any zoom."))
            {
                ToggleEnhancedBorders();
            }

            string zoomLabel = Settings.HdZoomMultiplier >= 25f ? "Always HD" : $"{Settings.HdZoomMultiplier:0.1}x";
            if (GameUiStyle.ToggleButton(
                $"Extended HD Zoom ({zoomLabel}): {(Settings.ExtendedHdZoom ? "ON" : "OFF")}",
                Settings.ExtendedHdZoom,
                "Extended HD Zoom-Out Detail|Keeps buildings, city walls, citadels, highways, and units rendered in crisp sprite detail much further out before switching to pixelated minimap mode."))
            {
                ToggleExtendedHdZoom();
            }

            float sliderVal = Mathf.Clamp(Settings.HdZoomMultiplier, 1.0f, 6.0f);
            float nextZoomMult = GameUiStyle.SliderRow(
                Settings.HdZoomMultiplier >= 25f ? "HD Detail Range: Always HD" : $"HD Detail Range: {Settings.HdZoomMultiplier:0.0}x",
                sliderVal,
                1.0f,
                6.0f,
                "HD Zoom Multiplier|Controls how far you can zoom out while keeping full building and sprite detail (2.5x default).");
            if (Mathf.Abs(nextZoomMult - sliderVal) > 0.05f)
            {
                Settings.HdZoomMultiplier = Mathf.Round(nextZoomMult * 10f) / 10f;
                Settings.ExtendedHdZoom = true;
                SaveSoon();
            }

            GUILayout.BeginHorizontal();
            if (GameUiStyle.Button("2.5x Default", "Standard Extended HD|Balanced 2.5x zoom-out detail cutoff for smooth panning and crisp cities."))
            {
                Settings.ExtendedHdZoom = true;
                Settings.HdZoomMultiplier = 2.5f;
                Settings.Save(_declare.FolderPath);
            }
            if (GameUiStyle.ToggleButton("Always HD", Settings.ExtendedHdZoom && Settings.HdZoomMultiplier >= 25f, "Always Render HD Detail|Never flip to pixelated minimap tiles at any zoom distance (heavier GPU load on huge maps)."))
            {
                Settings.ExtendedHdZoom = true;
                Settings.HdZoomMultiplier = Settings.HdZoomMultiplier >= 25f ? 2.5f : 50f;
                Settings.Save(_declare.FolderPath);
                EnsureAlwaysHdPatched();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            float newVig = GameUiStyle.SliderRow(
                $"Vignette: {Settings.VignetteStrength:0.00}",
                Settings.VignetteStrength,
                0f,
                0.65f,
                "Screen Vignette|Adjusts the soft darkened edge framing around the screen. Set to 0.00 to disable.");
            if (Mathf.Abs(newVig - Settings.VignetteStrength) > 0.005f)
            {
                Settings.VignetteStrength = newVig;
                SyncRunners();
                SaveSoon();
            }

            float newTint = GameUiStyle.SliderRow(
                $"Atmosphere Intensity: {Settings.TintStrength:0.00}",
                Settings.TintStrength,
                0f,
                0.35f,
                "Atmosphere Strength|Controls how strong the lighting preset or day/night color tint appears over the world.");
            if (Mathf.Abs(newTint - Settings.TintStrength) > 0.005f)
            {
                Settings.TintStrength = newTint;
                SaveSoon();
            }

            GUILayout.Space(6);
            GameUiStyle.Label("WorldBox TV", "WorldBox TV|A hands-off cinematic camera: it finds battles, sieges, new and falling kingdoms, disasters and dragons, glides there and names what you're watching.|Alt+T on/off · Alt+N next shot", isHeader: true);
            GUILayout.BeginHorizontal();
            if (GameUiStyle.ToggleButton(
                WorldTv.Active ? "TV: ON" : "TV: OFF",
                WorldTv.Active,
                "WorldBox TV|Let the camera direct itself. Clicking, scrolling or any key hands control back to you for a few seconds.|Hotkey: Alt+T"))
            {
                ShowTip(WorldTv.Toggle());
            }
            if (GameUiStyle.Button("Next Shot", "Next Shot|Skip to the next most interesting thing happening.|Hotkey: Alt+N"))
            {
                ShowTip(WorldTv.Skip());
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GameUiStyle.ToggleButton(
                $"Captions: {(Settings.WorldTvCaptions ? "ON" : "OFF")}",
                Settings.WorldTvCaptions,
                "TV Captions|Show a small lower-third naming the battle, siege or event on screen."))
            {
                Settings.WorldTvCaptions = !Settings.WorldTvCaptions;
                Settings.Save(_declare.FolderPath);
            }
            if (GameUiStyle.ToggleButton(
                $"Hide HUD: {(Settings.WorldTvHideHud ? "ON" : "OFF")}",
                Settings.WorldTvHideHud,
                "Hide the Interface on TV|Hide WorldBox's interface while WorldBox TV runs, like F6 photo mode.|Applies the next time TV turns on"))
            {
                Settings.WorldTvHideHud = !Settings.WorldTvHideHud;
                Settings.Save(_declare.FolderPath);
            }
            GUILayout.EndHorizontal();
            float newShot = GameUiStyle.SliderRow(
                $"Shot Length: {Settings.WorldTvShotSeconds:0}s",
                Mathf.Clamp(Settings.WorldTvShotSeconds, 5f, 90f),
                5f,
                90f,
                "Shot Length|How long WorldBox TV stays on one story before looking for the next.");
            if (Mathf.Abs(newShot - Settings.WorldTvShotSeconds) > 0.5f)
            {
                Settings.WorldTvShotSeconds = Mathf.Round(newShot);
                SaveSoon();
            }

            GUILayout.Space(6);
            if (GameUiStyle.ToggleButton(
                $"Photo Mode (F6): {(Config.ui_main_hidden ? "HUD HIDDEN" : "NORMAL")}",
                Config.ui_main_hidden,
                "Photo Mode|Hides WorldBox's main interface for clean map screenshots.|Press F6 anytime to toggle back"))
            {
                TogglePhotoMode();
            }

            GameUiStyle.Subtle(_saveAt >= 0f ? "Saving…" : "Changes save automatically.");

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }

    /// <summary>
    /// Close zoom. The game's closest zoom is MoveCamera.ORTHOGRAPHIC_SIZE_MIN, a const (10) that the
    /// compiler copies into every method that clamps the zoom, so setting the field (what this did
    /// up to 1.1) silently changed nothing. Instead, the clamps in zoomToBounds and resetZoom read
    /// CloseZoomMin. Zooming out is untouched (CoreScale owns that).
    /// </summary>
    [HarmonyPatch(typeof(MoveCamera))]
    public static class CloseZoomPatch
    {
        private const float VanillaMin = 10f;

        public static float MinZoom()
        {
            var s = Main.Settings;
            if (s == null || !s.UnlockCloseZoom) return VanillaMin;
            return Mathf.Clamp(s.CloseZoomMin, 1f, VanillaMin);
        }

        private static readonly MethodInfo MinZoomMethod = AccessTools.Method(typeof(CloseZoomPatch), nameof(MinZoom));

        [HarmonyTranspiler]
        [HarmonyPatch("zoomToBounds")]
        private static IEnumerable<CodeInstruction> ZoomToBoundsTranspiler(IEnumerable<CodeInstruction> instructions) => SwapMin(instructions, "zoomToBounds");

        [HarmonyTranspiler]
        [HarmonyPatch("resetZoom")]
        private static IEnumerable<CodeInstruction> ResetZoomTranspiler(IEnumerable<CodeInstruction> instructions) => SwapMin(instructions, "resetZoom");

        private static IEnumerable<CodeInstruction> SwapMin(IEnumerable<CodeInstruction> instructions, string where)
        {
            int swapped = 0;
            foreach (CodeInstruction ci in instructions)
            {
                if (ci.opcode == OpCodes.Ldc_R4 && ci.operand is float f && Mathf.Approximately(f, VanillaMin))
                {
                    var call = new CodeInstruction(OpCodes.Call, MinZoomMethod);
                    call.labels.AddRange(ci.labels);
                    call.blocks.AddRange(ci.blocks);
                    swapped++;
                    yield return call;
                    continue;
                }
                yield return ci;
            }
            if (swapped == 0) Debug.LogWarning($"[VisualPolish] Close zoom: no zoom clamp found in MoveCamera.{where}; close zoom stays vanilla.");
        }
    }
}
