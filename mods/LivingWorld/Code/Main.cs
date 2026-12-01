using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace LivingWorld
{
    public partial class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static LivingWorldConfig Settings { get; private set; }

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Harmony _harmony;

        private bool _showHud;
        private GuiOverlayRunner _panelRunner;
        private GuiOverlayRunner _indicatorRunner;
        private string _status = "";
        private Vector2 _scroll;
        private Rect _windowRect = new Rect(360, 200, 380, 520);
        private float _lastUpdateWarnTime = -99f;
        private static readonly Dictionary<string, float> Warned = new Dictionary<string, float>();

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            Settings = LivingWorldConfig.LoadOrCreate(_declare.FolderPath);
            LegacyImport.Run(Settings, _declare.FolderPath);
            Loc.Load(_declare.FolderPath);

            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanelGui);
            _indicatorRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _indicatorRunner.Configure(false, DrawIndicator);
            pGameObject.AddComponent<TectonicsRunner>();
            pGameObject.AddComponent<AgeOfHopeRunner>();

            try
            {
                // Tile edits and the chunk manager's parallel region rebuild don't mix (RegionPathFinder crash)
                Config.parallel_chunk_manager = false;
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                Debug.Log($"[LivingWorld] Loaded v{_declare.Version}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[LivingWorld] Init failed: {e}");
            }
        }

        public void OnUnload()
        {
            WorldStore.Reset();
            Engine.Reset();
            TectonicDriftSystem.StopSilent();
            TectonicDriftSystem.RemoveCalibrateGuard();
            _harmony?.UnpatchSelf();
            Debug.Log("[LivingWorld] Unloaded.");
        }

        public static void WarnOnce(string key, string msg)
        {
            float now = Time.unscaledTime;
            if (Warned.TryGetValue(key, out float at) && now - at < 60f) return;
            Warned[key] = now;
            Debug.LogWarning($"[LivingWorld] {msg}");
        }

        public void ToggleHud()
        {
            _showHud = !_showHud;
            if (_panelRunner != null) _panelRunner.enabled = _showHud;
        }

        private void SaveSettings()
        {
            Settings.Save(_declare.FolderPath);
        }

        // ---------------- SuiteHub companion API ----------------

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            switch (key)
            {
                case "living_world":
                    return Settings.EnableClimateCycles || Settings.EnableLandReclamation || Settings.EnableSeaReclamation || Settings.EnableArtificialIslands;
                case "climate": return Settings.EnableClimateCycles;
                case "reclamation": return Settings.EnableLandReclamation;
                case "sea": return Settings.EnableSeaReclamation;
                case "islands": return Settings.EnableArtificialIslands;
                default: return GetWorldRuleState(key);
            }
        }

        public string ToggleLivingWorld()
        {
            if (Settings == null) return "";
            bool next = !GetState("living_world");
            Settings.EnableClimateCycles = next;
            Settings.EnableLandReclamation = next;
            Settings.EnableSeaReclamation = next;
            Settings.EnableArtificialIslands = next;
            SaveSettings();
            _status = next
                ? Loc.T("lw_toggle_on", "Living World: ON (climate eras, land & sea reclamation, islands)")
                : Loc.T("lw_toggle_off", "Living World: OFF (the world keeps what changed so far)");
            return _status;
        }

        public string AdvanceClimateEra()
        {
            if (Settings == null) return "";
            if (!Settings.EnableClimateCycles) return Loc.T("lw_climate_off", "Climate cycles are off (Alt+L).");
            _status = Engine.ForceNextEra();
            return _status;
        }

        public string ReclaimNow()
        {
            _status = Engine.FundNow();
            return _status;
        }

        public string StatusLine()
        {
            MapBox world = MapBox.instance;
            WorldState s = WorldStore.Current;
            if (world == null || s == null) return Loc.T("lw_era_calm", "Temperate");
            return ClimateSystem.StatusLabel(s, Engine.YearNow);
        }

        // ---------------- update ----------------

        private void Update()
        {
            if (Settings == null) return;

            if ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(Settings.OverlayToggleKey))
            {
                ToggleHud();
            }

            bool indicator = Settings.ShowClimateIndicator && Settings.EnableClimateCycles
                && WorldStore.Current != null && WorldStore.Current.Phase != ClimatePhase.Calm;
            if (_indicatorRunner != null && _indicatorRunner.enabled != indicator) _indicatorRunner.enabled = indicator;

            try
            {
                if (MapBox.instance == null || SmoothLoader.isLoading()) return;
                Engine.Tick();
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[LivingWorld] Update tick exception: {e}");
                }
            }
        }

        // ---------------- UI ----------------

        private void DrawIndicator()
        {
            WorldState s = WorldStore.Current;
            if (s == null || s.Phase == ClimatePhase.Calm) return;
            GameUiStyle.Ensure();
            string text = ClimateSystem.StatusLabel(s, Engine.YearNow);
            float w = 300f;
            var rect = new Rect((Screen.width - w) * 0.5f, 4f, w, 22f);
            GUI.Box(rect, GUIContent.none, GameUiStyle.WindowStyle);
            GUI.Label(new Rect(rect.x + 8, rect.y + 2, rect.width - 16, rect.height - 4), text, GameUiStyle.SubtleStyle);
        }

        private void DrawPanelGui()
        {
            if (!_showHud || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GUI.Window(941431, _windowRect, DrawHud, "LivingWorld: Climate & Reclamation (Alt+L)", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949431);
        }

        private void DrawHud(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(470));

            WorldState s = WorldStore.Current;
            GameUiStyle.Label(
                $"{Loc.T("lw_ui_climate", "Climate")}: {StatusLine()}",
                "Climate Era|Ice Ages, Droughts, Volcanic Eras and Verdant Ages come and go over the centuries. Each spreads from where it naturally starts, holds, then fades and gives the land back.",
                isHeader: true);
            if (s != null)
            {
                GameUiStyle.Subtle(
                    $"Changed by climate now: {s.Climate.Count} tiles · eras so far: {s.ErasSeen}",
                    "Climate Memory|Tiles the current era changed; they return to what they were as it fades.");
                GameUiStyle.Subtle(
                    $"Reclaimed: {s.TilesReclaimed} · Sea filled: {s.SeaTilesFilled} · Sand to soil: {s.SandMatured}",
                    "Reclamation|Ruined tiles kingdoms paid to heal, shallow tiles turned into land, and new sand that has become fertile soil.");
                GameUiStyle.Subtle(
                    $"Projects: {s.Projects.Count} · Islands: {s.IslandsRaised} raised, {CountBuilding(s)} under way",
                    "Projects|Cities currently funding land reclamation, and artificial islands.");
            }
            GUILayout.Space(6);

            if (GameUiStyle.ToggleButton(
                $"Climate Cycles: {(Settings.EnableClimateCycles ? "ON" : "OFF")}",
                Settings.EnableClimateCycles,
                "Climate Cycles|Slow world-wide eras that move biomes over the centuries and then recover. Habitats move with them, so cold creatures thrive in an Ice Age.|Saved automatically"))
            {
                Settings.EnableClimateCycles = !Settings.EnableClimateCycles;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Land Reclamation: {(Settings.EnableLandReclamation ? "ON" : "OFF")}",
                Settings.EnableLandReclamation,
                "Land Reclamation|Cities with spare gold slowly heal wasteland, corruption, infernal ground, creep and climate damage in and around their land.|Saved automatically"))
            {
                Settings.EnableLandReclamation = !Settings.EnableLandReclamation;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Sea Reclamation: {(Settings.EnableSeaReclamation ? "ON" : "OFF")}",
                Settings.EnableSeaReclamation,
                "Sea Reclamation|Crowded coastal cities pay stone and wood to fill coves and shallows next to their land. Straits and channels are never cut; deep ocean is never touched.|Saved automatically"))
            {
                Settings.EnableSeaReclamation = !Settings.EnableSeaReclamation;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Artificial Islands: {(Settings.EnableArtificialIslands ? "ON" : "OFF")}",
                Settings.EnableArtificialIslands,
                "Artificial Islands|Crowded maritime kingdoms raise small islands in shallow seas near their cities, well clear of other land.|Saved automatically"))
            {
                Settings.EnableArtificialIslands = !Settings.EnableArtificialIslands;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Fire & Ice: {(Settings.EnableInfernalClimate ? "ON" : "OFF")} ({InfernalClimate.FireElementalsNow} fire elementals)",
                Settings.EnableInfernalClimate,
                "Fire & Ice|Fire elementals lose a little health and breed less on snow and ice, during an Ice Age and while the game's era brings rain or winter. A big fire elemental outbreak makes the next era likelier to be an Ice Age.|Saved automatically"))
            {
                Settings.EnableInfernalClimate = !Settings.EnableInfernalClimate;
                SaveSettings();
            }

            if (GameUiStyle.ToggleButton(
                $"Era Indicator: {(Settings.ShowClimateIndicator ? "ON" : "OFF")}",
                Settings.ShowClimateIndicator,
                "Era Indicator|A small label at the top of the screen while a climate era is under way.|Saved automatically"))
            {
                Settings.ShowClimateIndicator = !Settings.ShowClimateIndicator;
                SaveSettings();
            }

            float intensity = GameUiStyle.SliderRow(
                $"Climate Intensity: {Settings.ClimateIntensity:0.00}x",
                Settings.ClimateIntensity,
                0.25f,
                3f,
                "Climate Intensity|How much land an era changes, and how fast. Takes effect from the next era.");
            intensity = Mathf.Round(intensity * 20f) / 20f;
            if (Math.Abs(intensity - Settings.ClimateIntensity) > 0.001f)
            {
                Settings.ClimateIntensity = intensity;
                SaveSettings();
            }

            GUILayout.Space(4);
            if (GameUiStyle.Button(
                "Next Climate Era Now",
                "Advance the Climate|During an era: start its fading. Otherwise: begin the next era right away."))
            {
                AdvanceClimateEra();
            }

            if (GameUiStyle.Button(
                "Fund Reclamation Now",
                "Run a Reclamation Year|Every city takes its yearly reclamation and sea-building turn right now."))
            {
                ReclaimNow();
            }

            DrawWorldRulesSection();

            if (s != null && s.Islands.Count > 0)
            {
                GUILayout.Space(6);
                GameUiStyle.Label("Artificial Islands:", "Artificial Islands|Click Go to look at an island.", isHeader: true);
                foreach (IslandProject isl in new List<IslandProject>(s.Islands))
                {
                    GUILayout.BeginHorizontal();
                    GameUiStyle.Label($"• {isl.Name} ({isl.LandTiles}/{isl.TargetTiles}{(isl.Finished ? "" : ", rising")})", null);
                    if (GameUiStyle.Button("Go", $"Visit {isl.Name}|Center the camera on the island.", GUILayout.Width(42)))
                    {
                        WorldTile t = TileKit.TileById(MapBox.instance, isl.SeedTileId);
                        Camera cam = Camera.main;
                        if (t != null && cam != null) cam.transform.position = new Vector3(t.x, t.y, cam.transform.position.z);
                    }
                    GUILayout.EndHorizontal();
                }
            }

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(6);
                GameUiStyle.Label(_status, null, isHeader: true);
            }

            GUILayout.EndScrollView();
            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }

        private static int CountBuilding(WorldState s)
        {
            int n = 0;
            foreach (var i in s.Islands) if (!i.Finished) n++;
            return n;
        }
    }
}
