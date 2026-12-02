using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using NeoModLoader.General;
using Newtonsoft.Json;
using UnityEngine;

namespace CoreScale
{
    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static CoreScaleConfig Settings { get; private set; }
        public static int CurrentLodTier { get; private set; }
        public static int EffectiveLodTier { get; private set; }
        public static int LivePopulation { get; private set; }
        public static int CurrentFrameCount { get; private set; }

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Harmony _harmony;

        private bool _showOverlay = false;
        private GuiOverlayRunner _panelRunner;
        private float _fpsSmoothed = 60f;
        private float _statsTimer = 0f;
        private float _battalionTimer = 0f;
        private float _lastUpdateWarnTime = -99f;
        private Rect _windowRect = new Rect(18, 86, 340, 520);

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawGui);

            Settings = CoreScaleConfig.LoadOrCreate(_declare.FolderPath);

            try
            {
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());

                // If AssetManager already initialized before mod load, register sizes immediately
                if (Settings.EnableCustomMapSizes && AssetManager.map_sizes != null)
                {
                    MapSizePatches.RegisterCustomSizes(AssetManager.map_sizes);
                }

                LoadLocales(_declare.FolderPath);
                HyperSpeedSystem.EnsureRegistered();
                SimulationLodPatches.ApplyParallelSettings();
                Debug.Log($"[CoreScale] Loaded v{_declare.Version} (threads={Environment.ProcessorCount})");
            }
            catch (Exception e)
            {
                Debug.LogError($"[CoreScale] Init failed: {e}");
            }
        }

        private static void LoadLocales(string modFolder)
        {
            try
            {
                string enPath = Path.Combine(modFolder, "Locales", "en.json");
                if (!File.Exists(enPath)) return;
                var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(enPath));
                if (dict == null || dict.Count == 0) return;
                foreach (var kv in dict)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) LM.AddToCurrentLocale(kv.Key, kv.Value);
                }
                LM.ApplyLocale(false);
            }
            catch { }
        }

        public void OnUnload()
        {
            _harmony?.UnpatchSelf();
            Debug.Log("[CoreScale] Unloaded and unpatched.");
        }

        public void ToggleHud()
        {
            _showOverlay = !_showOverlay;
            if (_panelRunner != null) _panelRunner.enabled = _showOverlay;
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its button lights up while the window is open).</summary>
        public bool PanelOpen => _showOverlay;

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            switch (key)
            {
                case "lod": return Settings.EnableAdaptiveLOD;
                case "turbo": return Settings.TurboMode;
                case "anim_cull": return Settings.SkipAnimationsInStrategicZoom;
                case "no_shadows": return Settings.ForceDisableShadows;
                case "battalions": return Settings.EnableBattalionCompression;
                case "hyper_speed": return Settings.UnlockHyperSpeed;
                case "pop_guard": return Settings.EnablePopulationGuard;
                case "fire_budget": return Settings.EnableFireBudget;
                default: return false;
            }
        }

        public string TogglePopulationGuard()
        {
            if (Settings == null) return "";
            Settings.EnablePopulationGuard = !Settings.EnablePopulationGuard;
            Settings.Save(_declare.FolderPath);
            return $"Population Guard: {(Settings.EnablePopulationGuard ? "ON" : "OFF")}";
        }

        public string ToggleTurboMode()
        {
            if (Settings == null) return "";
            Settings.TurboMode = !Settings.TurboMode;
            Settings.ForceDisableShadows = Settings.TurboMode;
            Settings.Save(_declare.FolderPath);
            RefreshLodState();
            return Settings.TurboMode
                ? "CoreScale Turbo Mode: ON (detail tier 3, no shadows, very few effects, Smooth Speed)"
                : "CoreScale Turbo Mode: OFF";
        }

        public string ToggleAdaptiveLod()
        {
            if (Settings == null) return "";
            Settings.EnableAdaptiveLOD = !Settings.EnableAdaptiveLOD;
            Settings.Save(_declare.FolderPath);
            RefreshLodState();
            return $"CoreScale Adaptive LOD: {(Settings.EnableAdaptiveLOD ? "ON" : "OFF")}";
        }

        public string ToggleAnimCull()
        {
            if (Settings == null) return "";
            Settings.SkipAnimationsInStrategicZoom = !Settings.SkipAnimationsInStrategicZoom;
            Settings.Save(_declare.FolderPath);
            return $"Strategic Anim Cull: {(Settings.SkipAnimationsInStrategicZoom ? "ON" : "OFF")}";
        }

        public string ToggleShadows()
        {
            if (Settings == null) return "";
            Settings.ForceDisableShadows = !Settings.ForceDisableShadows;
            Settings.Save(_declare.FolderPath);
            return $"Shadows: {(Settings.ForceDisableShadows ? "OFF (Max FPS)" : "AUTO")}";
        }

        public string ToggleAutoBattalions()
        {
            if (Settings == null) return "";
            Settings.EnableBattalionCompression = !Settings.EnableBattalionCompression;
            Settings.Save(_declare.FolderPath);
            return $"Auto Army Battalions: {(Settings.EnableBattalionCompression ? "ON" : "OFF")}";
        }

        public string CompressArmiesNow()
        {
            int before = BattalionCompressionSystem.TotalSoldiersConsolidated;
            BattalionCompressionSystem.CompressMegaArmies(force: true);
            int delta = BattalionCompressionSystem.TotalSoldiersConsolidated - before;
            return delta > 0 ? $"Compressed {delta} soldiers into veteran champions!" : "No oversized armies needed compression.";
        }

        public string CycleHyperSpeed()
        {
            return HyperSpeedSystem.CycleHyperSpeed();
        }

        public string ToggleHyperSpeed()
        {
            if (Settings == null) return "";
            Settings.UnlockHyperSpeed = !Settings.UnlockHyperSpeed;
            Settings.Save(_declare.FolderPath);
            return $"Hourglass Hyper Speed (10x–60x): {(Settings.UnlockHyperSpeed ? "ON" : "OFF")}";
        }

        private void Update()
        {
            CurrentFrameCount = Time.frameCount;
            if (Settings == null) return;

            if (Input.GetKeyDown(Settings.OverlayToggleKey))
            {
                ToggleHud();
            }

            try
            {
                HyperSpeedSystem.EnsureRegistered();

                float dt = Time.unscaledDeltaTime;
                if (dt > 0.0001f)
                {
                    _fpsSmoothed = Mathf.Lerp(_fpsSmoothed, 1f / dt, 0.05f);
                }
                PerformanceLod.Sample(dt);

                _statsTimer += dt;
                if (_statsTimer >= 0.5f)
                {
                    _statsTimer = 0f;
                    RefreshLodState();
                }

                PopulationGuard.Tick(Settings);
                PerformanceSafety.Tick(Settings);
                if (PerformanceTip.Tick(Settings)) Settings.Save(_declare.FolderPath);
                FireBudget.Tick(Settings);

                if (Settings.EnableBattalionCompression && !Config.paused)
                {
                    _battalionTimer += Time.deltaTime;
                    if (_battalionTimer >= 25.0f)
                    {
                        _battalionTimer = 0f;
                        BattalionCompressionSystem.CompressMegaArmies(force: false);
                    }
                }
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[CoreScale] Update tick exception: {e.Message}");
                }
            }
        }

        private void RefreshLodState()
        {
            var world = MapBox.instance;
            if (world == null || world.units == null)
            {
                LivePopulation = 0;
                CurrentLodTier = 0;
                return;
            }

            LivePopulation = world.units.units_only_alive != null
                ? world.units.units_only_alive.Count
                : 0;

            // population, the Auto frame-time governor and Turbo Mode: see PerformanceLod
            EffectiveLodTier = PerformanceLod.Decide(Settings, LivePopulation);
            CurrentLodTier = PerformanceLod.PopulationTier;
        }

        public static string LodReason => PerformanceLod.Reason;

        // Tier, why, what it trims, and the three switches that drive it
        private void DrawLodSection()
        {
            int tier = EffectiveLodTier;
            const string tierHelp = "Detail Tiers|Tier 0: full detail. Tier 1: cosmetic trims (building wobble, sparkles, unit shadows, flora spread staggered). Tier 2: also staggers enemy search, new decisions and walk animations. Tier 3: also staggers behaviour updates. Population, Auto (frame time) and Turbo Mode can each raise the tier; the highest wins.";
            GameUiStyle.Label($"Detail tier {tier}: {PerformanceLod.Reason}", tierHelp, isHeader: true);
            string effects = PerformanceLod.TierEffects(tier, Settings.TurboMode);
            if (Settings.TurboMode) effects = (effects.Length > 0 ? effects + " " : "") + "Turbo: also no shadows and at most 6 effects per frame.";
            if (effects.Length > 0) GameUiStyle.Subtle(effects, tierHelp);
            GameUiStyle.Subtle(
                $"Frames {PerformanceLod.FrameMs:0} ms · Auto aims for {Settings.AutoTargetFps:0} fps ({PerformanceLod.TargetMs(Settings):0} ms)",
                "Frame Time|Smoothed over about a second. Auto steps the tier up after a couple of seconds slower than its target and back down after about ten seconds with room to spare.");

            GUILayout.BeginHorizontal();
            if (GameUiStyle.ToggleButton(
                $"Adaptive: {(Settings.EnableAdaptiveLOD ? "ON" : "OFF")}",
                Settings.EnableAdaptiveLOD,
                $"Adaptive Detail|Raises the tier as the world fills up ({Settings.LodTier1Population:N0} / {Settings.LodTier2Population:N0} / {Settings.LodTier3Population:N0} units for tiers 1 / 2 / 3) and, with Auto, when frames get slow.|Saved automatically"))
            {
                ToggleAdaptiveLod();
            }
            if (GameUiStyle.ToggleButton(
                $"Auto: {(Settings.EnableFpsGovernor ? "ON" : "OFF")}",
                Settings.EnableFpsGovernor && Settings.EnableAdaptiveLOD,
                $"Auto (Frame-Time Governor)|Watches how long frames take on this PC. Slower than {Settings.AutoTargetFps:0} fps for a couple of seconds: one tier more. Plenty of headroom for ten seconds: one tier less. Needs Adaptive on.|Saved automatically"))
            {
                Settings.EnableFpsGovernor = !Settings.EnableFpsGovernor;
                Settings.Save(_declare.FolderPath);
                RefreshLodState();
            }
            if (GameUiStyle.ToggleButton(
                $"Turbo: {(Settings.TurboMode ? "ON" : "OFF")}",
                Settings.TurboMode,
                "Turbo Mode|Always tier 3 (the most trimming), with no shadows and very few effects: the fastest hyper speed on huge worlds. Turn it off to get full detail back.|Saved automatically"))
            {
                ToggleTurboMode();
            }
            GUILayout.EndHorizontal();
        }

        private void DrawGui()
        {
            if (!_showOverlay || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GameUiStyle.Window(941203, _windowRect, DrawOverlayWindow, "CoreScale: Performance", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949002);
        }

        private Vector2 _hudScroll;

        private void DrawOverlayWindow(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            // the switches outgrow the window on smaller screens: scroll rather than cut them off
            _hudScroll = GUILayout.BeginScrollView(_hudScroll);
            string mapDims = MapBox.width > 0 ? $"{MapBox.width}x{MapBox.height} tiles" : "No map";

            GameUiStyle.Label($"FPS: {_fpsSmoothed:0.0}   |   Pop: {LivePopulation:N0}", "Live Telemetry|Smoothed frame rate and total living units currently simulated in this world.", isHeader: true);
            GameUiStyle.Label($"Map: {mapDims}", "Map Dimensions|Current world size in tiles. CoreScale unlocks giant presets up to 24x24 chunks (1536x1536 tiles).");
            DrawLodSection();
            string fireLine = Settings.EnableFireBudget
                ? $"Fires: {FireBudget.ActiveFires:N0} / {FireBudget.Budget:N0}" + (FireBudget.Active ? $"  (sputtering {FireBudget.SputterChance:P0})" : "")
                : $"Fires: {FireBudget.CountFires():N0}  (no budget)";
            GameUiStyle.Label(fireLine, "Active Fires|Tiles burning right now, and how many the Fire Budget lets burn before new flames start to sputter out and rain is called over the biggest blazes.");
            GUILayout.Space(4);

            string curSpeed = HyperSpeedSystem.GetCurrentSpeedId();
            GameUiStyle.Label($"Speed: {HyperSpeedSystem.FormatSpeedLabel(curSpeed)}", "Hyper Speed Controls|Jump directly to 1x, 5x, 10x, 20x, 40x (Sonic), or 60x (Hyper) simulation speed.", isHeader: true);
            GUILayout.BeginHorizontal();
            string[] speeds = { "x1", "x5", "x10", "x20", "x40", "x60" };
            string[] labels = { "1x", "5x", "10x", "20x", "40x", "60x" };
            for (int i = 0; i < speeds.Length; i++)
            {
                if (GameUiStyle.ToggleButton(labels[i], curSpeed == speeds[i], $"Set World Speed {labels[i]}|Switches simulation time scale to {HyperSpeedSystem.FormatSpeedLabel(speeds[i])}."))
                {
                    HyperSpeedSystem.SetSpeed(speeds[i]);
                }
            }
            GUILayout.EndHorizontal();

            if (GameUiStyle.ToggleButton(
                $"Hourglass 10x–60x Cycle: {(Settings.UnlockHyperSpeed ? "ON" : "OFF")}",
                Settings.UnlockHyperSpeed,
                "Extend Native Hourglass|Adds 10x, 20x, 40x, and 60x directly into WorldBox's bottom-bar hourglass click cycle.|Saved automatically"))
            {
                ToggleHyperSpeed();
            }

            if (GameUiStyle.ToggleButton(
                Settings.AutoSpeed
                    ? (SmoothSpeed.AutoTicks > 0
                        ? $"Auto Speed: ON ({SmoothSpeed.AutoTicks} of {Config.time_scale_asset?.ticks ?? 0} ticks: -{SmoothSpeed.AutoSpeedLoss:P0} speed, +{SmoothSpeed.AutoFpsGain:P0} fps)"
                        : "Auto Speed: ON (every tick pays off)")
                    : "Auto Speed: OFF",
                Settings.AutoSpeed,
                $"Auto Speed|At 40x and 60x the game runs two or three simulation ticks every frame, and each one moves the world on by the same game time. On a huge world one tick can cost far more than drawing the frame, so the third tick of 60x adds only a few percent of game speed while taking a third of your frame rate. Auto Speed runs the fewest ticks that keep the game speed within {Settings.AutoSpeedMaxLoss:P0} of running them all. Here one tick takes {SmoothSpeed.TickMs:0} ms and the rest of the frame {SmoothSpeed.RestMs:0} ms. The world plays exactly the same.|Saved automatically"))
            {
                Settings.AutoSpeed = !Settings.AutoSpeed;
                Settings.Save(_declare.FolderPath);
            }

            bool smoothSpeedOn = Settings.SmoothSpeed || Settings.TurboMode;
            if (GameUiStyle.ToggleButton(
                smoothSpeedOn
                    ? $"Smooth Speed: ON{(Settings.TurboMode && !Settings.SmoothSpeed ? " (Turbo)" : "")} ({SmoothSpeed.RecentHeldShare:P0} of ticks held)"
                    : "Smooth Speed: OFF",
                smoothSpeedOn,
                $"Smooth Speed|At 40x and 60x the game runs two or three simulation ticks every frame. With Smooth Speed on, a frame that would take longer than {Settings.SmoothSpeedBudgetMs:0} ms runs one tick fewer, so the picture stays smooth and game time slows down for a moment instead. The world plays exactly the same, just a little slower while it's busy. Turbo Mode turns it on too.|Saved automatically"))
            {
                Settings.SmoothSpeed = !Settings.SmoothSpeed;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                Settings.SmoothCamera
                    ? (SmoothSpeed.CameraMoving && SmoothSpeed.TickMs > Settings.SmoothCameraBudgetMs ? "Smooth Camera: ON (holding ticks)" : "Smooth Camera: ON")
                    : "Smooth Camera: OFF",
                Settings.SmoothCamera,
                $"Smooth Camera|While you zoom or pan, a frame only runs the simulation ticks that fit in {Settings.SmoothCameraBudgetMs:0} ms, so the camera stays smooth even when one tick of a huge world takes longer than that. The world waits at most {Settings.SmoothCameraMaxHoldSeconds:0.#} s at a time and runs at full speed again the moment the camera is still. Following a unit doesn't count. One tick here takes {SmoothSpeed.TickMs:0} ms.|Saved automatically"))
            {
                Settings.SmoothCamera = !Settings.SmoothCamera;
                Settings.Save(_declare.FolderPath);
            }

            GUILayout.Space(4);

            if (GameUiStyle.ToggleButton(
                $"Strategic Anim Cull: {(Settings.SkipAnimationsInStrategicZoom ? "ON" : "OFF")}",
                Settings.SkipAnimationsInStrategicZoom,
                "Strategic Animation Culling|Skips micro-sprite frame updates when zoomed far out into strategic map view to save CPU cycles.|Saved automatically"))
            {
                Settings.SkipAnimationsInStrategicZoom = !Settings.SkipAnimationsInStrategicZoom;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Shadows: {(Settings.ForceDisableShadows ? "OFF" : "AUTO")}",
                !Settings.ForceDisableShadows,
                "Unit & Building Shadows|AUTO keeps shadows at low pop and trims them at high LOD tiers. OFF forces shadows off for maximum FPS.|Saved automatically"))
            {
                Settings.ForceDisableShadows = !Settings.ForceDisableShadows;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Auto Battalions: {(Settings.EnableBattalionCompression ? "ON" : "OFF")} ({BattalionCompressionSystem.TotalSoldiersConsolidated})",
                Settings.EnableBattalionCompression,
                "Army Battalion Compression|Automatically merges massive squads into stronger veteran champions during mega-wars to cut unit count without weakening empires.|Saved automatically"))
            {
                Settings.EnableBattalionCompression = !Settings.EnableBattalionCompression;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Population Guard: {(Settings.EnablePopulationGuard ? "ON" : "OFF")} ({PopulationGuard.TotalRemoved:N0} thinned)",
                Settings.EnablePopulationGuard,
                $"Wild Population Guard|Stops runaway wild monsters (soulborne demons, fire elementals) from freezing the world: caps their births with the game's own population trait and thins the excess once the world passes {PopulationGuard.BudgetFor(Settings):N0} units. Kingdoms, cities, armies, leaders, favorites and freshly spawned units are never touched.|Saved automatically"))
            {
                TogglePopulationGuard();
            }

            if (GameUiStyle.ToggleButton(
                $"Carrying Capacity: {(Settings.EnableCarryingCapacity ? "ON" : "OFF")} ({CarryingCapacity.BirthsBlocked + CarryingCapacity.BirthsSlowed:N0} births held)",
                Settings.EnableCarryingCapacity,
                "Natural Carrying Capacity|Wild creatures slow their births as they fill their home biomes (infernal land for demons, snow for ice spirits, the wider land for fire elementals) and stop when it's full, so long worlds level off on their own. Kingdoms and god-power spawns are never limited.|Saved automatically"))
            {
                Settings.EnableCarryingCapacity = !Settings.EnableCarryingCapacity;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Fire Budget: {(Settings.EnableFireBudget ? "ON" : "OFF")} ({FireBudget.Sputtered:N0} sputtered, {FireBudget.RainsCalled:N0} rains)",
                Settings.EnableFireBudget,
                "Fire Budget|Burning tiles are expensive. Past the budget (scaled to map size, a bit lower at hyper speed), new flames sputter out more and more often, the game's own rain falls over the biggest blazes and the oldest fires burn out. Fire from god powers, dragons and bombs always burns.|Saved automatically"))
            {
                Settings.EnableFireBudget = !Settings.EnableFireBudget;
                Settings.Save(_declare.FolderPath);
            }

            if (PerformanceSafety.Interventions > 0 || PerformanceSafety.BudgetFactor < 1f)
            {
                GameUiStyle.Label($"Performance Safety: stepped in {PerformanceSafety.Interventions}x, budget {PerformanceSafety.BudgetFactor:P0}", "Performance Safety|When frames stay very slow, CoreScale slows hyper speed one notch, then lowers the unit budget, instead of letting the world freeze.");
            }

            if (GameUiStyle.Button(
                "Compress Mega-Armies Now",
                "Compress Armies Immediately|Runs a one-shot battalion compression pass on all oversized armies right now to reclaim FPS."))
            {
                BattalionCompressionSystem.CompressMegaArmies(force: true);
            }

            GUILayout.EndScrollView();
            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }
}
