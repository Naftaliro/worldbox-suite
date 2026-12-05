using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace SuiteHub
{
    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static SuiteHubConfig Settings { get; private set; }

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Harmony _harmony;
        private GuiOverlayRunner _panelRunner;
        private GuiOverlayRunner _tickerRunner;

        private bool _showHub = false;
        private bool _showWarMatrix = false;
        private bool _showWorldBuilder = false;
        private bool _bottomBarTried = false;
        private float _initDelay = 0f;
        private float _pruneTimer = 0f;
        private float _lastUpdateWarnTime = -99f;

        private Rect _hubRect = new Rect(20, 76, 335, 545);

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;

            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanelsGui);
            _tickerRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _tickerRunner.Configure(true, DrawTickerGui);
            Settings = SuiteHubConfig.LoadOrCreate(_declare.FolderPath);

            try
            {
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                SyncRunners();
                Debug.Log($"[SuiteHub] Loaded v{_declare.Version}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[SuiteHub] Failed to initialize Harmony patches: {e}");
            }
        }

        public void OnUnload()
        {
            _harmony?.UnpatchSelf();
            Debug.Log("[SuiteHub] Unloaded.");
        }

        private void SyncRunners()
        {
            if (_panelRunner != null)
            {
                _panelRunner.enabled = _showHub || _showWarMatrix || _showWorldBuilder;
            }
            if (_tickerRunner != null)
            {
                _tickerRunner.enabled = WarTickerOverlay.Visible
                    && !Config.ui_main_hidden
                    && WarTickerOverlay.CountActiveWars() > 0;
            }
        }

        public void ToggleHub() { _showHub = !_showHub; SyncRunners(); }
        public void ToggleWarMatrix() { _showWarMatrix = !_showWarMatrix; SyncRunners(); }
        public void ToggleWorldBuilder() { _showWorldBuilder = !_showWorldBuilder; SyncRunners(); }

        public string ToggleWarTicker()
        {
            WarTickerOverlay.Visible = !WarTickerOverlay.Visible;
            if (WarTickerOverlay.Visible) WarTickerOverlay.Collapsed = false;
            SyncRunners();
            return $"Live War Ticker: {(WarTickerOverlay.Visible ? "ON" : "OFF")}";
        }

        public static void ShowToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            try
            {
                WorldTip.showNowTop(message, false);
            }
            catch
            {
                Debug.Log($"[SuiteHub] {message}");
            }
        }

        private static readonly Dictionary<string, Type> CompanionTypeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> CompanionMissRetryAt = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<Type, PropertyInfo> CompanionInstancePropCache = new Dictionary<Type, PropertyInfo>();
        private static readonly Dictionary<(Type, string), MethodInfo> CompanionMethodCache = new Dictionary<(Type, string), MethodInfo>();

        private static Type ResolveCompanionType(string mainTypeName)
        {
            if (string.IsNullOrEmpty(mainTypeName)) return null;
            if (CompanionTypeCache.TryGetValue(mainTypeName, out Type cached)) return cached;

            float now = Time.unscaledTime;
            if (CompanionMissRetryAt.TryGetValue(mainTypeName, out float retryAt) && now < retryAt)
            {
                return null;
            }

            Type resolved = AccessTools.TypeByName(mainTypeName);
            if (resolved != null)
            {
                CompanionTypeCache[mainTypeName] = resolved;
                CompanionMissRetryAt.Remove(mainTypeName);
            }
            else
            {
                CompanionMissRetryAt[mainTypeName] = now + 5f;
            }
            return resolved;
        }

        private static object ResolveCompanionInstance(Type t)
        {
            if (t == null) return null;
            if (!CompanionInstancePropCache.TryGetValue(t, out PropertyInfo prop))
            {
                prop = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                CompanionInstancePropCache[t] = prop;
            }
            return prop?.GetValue(null);
        }

        private static MethodInfo ResolveCompanionMethod(Type t, string methodName)
        {
            if (t == null || string.IsNullOrEmpty(methodName)) return null;
            var key = (t, methodName);
            if (!CompanionMethodCache.TryGetValue(key, out MethodInfo method))
            {
                method = t.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
                CompanionMethodCache[key] = method;
            }
            return method;
        }

        public static bool IsCompanionLoaded(string mainTypeName)
        {
            return ResolveCompanionType(mainTypeName) != null;
        }

        public void ToggleCompanionHud(string mainTypeName)
        {
            try
            {
                Type t = ResolveCompanionType(mainTypeName);
                object inst = ResolveCompanionInstance(t);
                if (t == null || inst == null) return;
                ResolveCompanionMethod(t, "ToggleHud")?.Invoke(inst, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Companion module {mainTypeName} not loaded: {e.Message}");
            }
        }

        public static string InvokeCompanionAction(string mainTypeName, string methodName, params object[] args)
        {
            try
            {
                Type t = ResolveCompanionType(mainTypeName);
                object inst = ResolveCompanionInstance(t);
                if (t == null || inst == null) return NeedsMod(mainTypeName);
                MethodInfo m = ResolveCompanionMethod(t, methodName);
                if (m == null) return "";
                object res = m.Invoke(inst, args);
                return res as string ?? "";
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Action {mainTypeName}.{methodName} failed: {e.Message}");
                return "";
            }
        }

        /// <summary>What a button says when the mod it belongs to isn't there.</summary>
        public static string NeedsMod(string mainTypeName)
        {
            string mod = string.IsNullOrEmpty(mainTypeName) ? "another suite mod" : mainTypeName.Split('.')[0];
            return $"This needs {mod}, which isn't installed or is switched off.";
        }

        /// <summary>
        /// Tectonics moved from WorldRelics to LivingWorld in 1.2. Pangaea Drift asks LivingWorld for
        /// its second-click confirmation; without LivingWorld the buttons say where tectonics went.
        /// </summary>
        public static string InvokeTectonics(string methodName)
        {
            if (IsCompanionLoaded("LivingWorld.Main")) return InvokeCompanionAction("LivingWorld.Main", methodName);
            return "Tectonics (Pangaea Drift, Tectonic Rift) moved to LivingWorld in 1.2: this needs LivingWorld, which isn't installed or is switched off.";
        }

        public static string InvokeFirstCompanionAction(string mainTypeName, string[] methodNames, params object[] args)
        {
            try
            {
                Type t = ResolveCompanionType(mainTypeName);
                object inst = ResolveCompanionInstance(t);
                if (t == null || inst == null) return NeedsMod(mainTypeName);
                if (methodNames != null)
                {
                    for (int i = 0; i < methodNames.Length; i++)
                    {
                        MethodInfo m = ResolveCompanionMethod(t, methodNames[i]);
                        if (m != null)
                        {
                            object res = m.Invoke(inst, args);
                            return res as string ?? "";
                        }
                    }
                }
                return "";
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Companion action on {mainTypeName} failed: {e.Message}");
                return "";
            }
        }

        public static bool GetCompanionState(string mainTypeName, string key)
        {
            try
            {
                Type t = ResolveCompanionType(mainTypeName);
                object inst = ResolveCompanionInstance(t);
                if (t == null || inst == null) return false;
                MethodInfo m = ResolveCompanionMethod(t, "GetState");
                if (m == null) return false;
                return m.Invoke(inst, new object[] { key }) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        private static readonly Dictionary<(Type, string), PropertyInfo> CompanionPropCache = new Dictionary<(Type, string), PropertyInfo>();

        /// <summary>A companion's public bool property (PanelOpen, LegendsOpen); false when the mod or the property (older versions) is missing.</summary>
        public static bool GetCompanionFlag(string mainTypeName, string property)
        {
            try
            {
                Type t = ResolveCompanionType(mainTypeName);
                object inst = ResolveCompanionInstance(t);
                if (t == null || inst == null) return false;
                var key = (t, property);
                if (!CompanionPropCache.TryGetValue(key, out PropertyInfo prop))
                {
                    prop = t.GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
                    CompanionPropCache[key] = prop;
                }
                return prop != null && prop.GetValue(inst) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        public bool HubOpen => _showHub;
        public bool WarMonitorOpen => _showWarMatrix;
        public bool WorldBuilderOpen => _showWorldBuilder;

        public static bool GetAnyCompanionState(string mainTypeName, params string[] keys)
        {
            if (keys == null || keys.Length == 0) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (GetCompanionState(mainTypeName, keys[i])) return true;
            }
            return false;
        }

        public static string JumpToActiveBattle()
        {
            for (int i = BattleRadarSystem.Hotspots.Count - 1; i >= 0; i--)
            {
                var h = BattleRadarSystem.Hotspots[i];
                if (h.Hits >= 2)
                {
                    DiplomacyWarOverlay.JumpCameraToCoords(h.X, h.Y);
                    return $"Jumped to clash: {h.SideA} vs {h.SideB} ({h.Hits} hits)";
                }
            }

            var world = MapBox.instance;
            if (world?.wars != null)
            {
                var activeWars = world.wars.getActiveWars();
                if (activeWars != null)
                {
                    var warsSnapshot = new List<War>(activeWars);
                    foreach (var w in warsSnapshot)
                    {
                        if (w != null && DiplomacyWarOverlay.JumpToWar(w))
                        {
                            return $"Jumped to active war: {w.name}";
                        }
                    }
                }
            }
            return "No active battles or wars right now.";
        }

        private void Update()
        {
            if (Settings != null)
            {
                if (KeyDown(Settings.HubKey)) ToggleHub();
                if (KeyDown(Settings.WarMonitorKey)) ToggleWarMatrix();
                if (KeyDown(Settings.WarTickerKey)) ShowToast(ToggleWarTicker());
                if (KeyDown(Settings.WorldBuilderKey)) ToggleWorldBuilder();
            }

            try
            {
                // Defer bottom-bar tab registration slightly so WorldBox's Canvas & PowerTabs are fully ready
                if (!_bottomBarTried)
                {
                    _initDelay += Time.unscaledDeltaTime;
                    if (_initDelay >= 1.5f && MapBox.instance != null)
                    {
                        _bottomBarTried = true;
                        BottomBarIntegration.RegisterBottomTabs(_declare.FolderPath);
                    }
                }

                MultiContinentGenerator.Tick();
                BottomBarIntegration.TickWindowButtons();

                _pruneTimer += Time.unscaledDeltaTime;
                if (_pruneTimer >= 1.0f)
                {
                    _pruneTimer = 0f;
                    BattleRadarSystem.PruneExpired();
                    SyncRunners();
                }
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[SuiteHub] Update tick exception: {e.Message}");
                }
            }
        }

        private static bool KeyDown(KeyCode key) => key != KeyCode.None && Input.GetKeyDown(key);

        private static string KeyName(KeyCode key) => key == KeyCode.None ? "no key" : key.ToString();

        // One row of the hub's module list: a button when the mod is loaded, otherwise a quiet line saying so.
        private void ModuleButton(string mainType, string label, string tooltip)
        {
            if (IsCompanionLoaded(mainType))
            {
                if (GameUiStyle.Button(label, tooltip)) ToggleCompanionHud(mainType);
            }
            else
            {
                string mod = mainType.Split('.')[0];
                GameUiStyle.Subtle($"{mod}: not installed", $"{mod}|This panel needs {mod}, which isn't installed or is switched off. Every suite mod works on its own; install it to get its panel here.");
            }
        }

        private void DrawPanelsGui()
        {
            if (!_showHub && !_showWarMatrix && !_showWorldBuilder) return;
            GameUiStyle.BeginFrame();

            if (_showHub)
            {
                _hubRect = GameUiStyle.Window(941209, _hubRect, DrawHubWindow, "WorldBox Suite Hub", GameUiStyle.WindowStyle);
            }
            if (_showWarMatrix)
            {
                DiplomacyWarOverlay.Draw(() => { _showWarMatrix = false; SyncRunners(); });
            }
            if (_showWorldBuilder)
            {
                MultiContinentGenerator.Draw(() => { _showWorldBuilder = false; SyncRunners(); });
            }

            if (_tickerRunner == null || !_tickerRunner.enabled || Config.ui_main_hidden)
            {
                GameUiStyle.DrawTooltip(949001);
            }
        }

        private void DrawTickerGui()
        {
            if (!WarTickerOverlay.Visible || Config.ui_main_hidden) return;
            if (_panelRunner == null || !_panelRunner.enabled)
            {
                GameUiStyle.BeginFrame();
            }

            WarTickerOverlay.Draw(
                onOpenMonitor: () => { _showWarMatrix = true; SyncRunners(); },
                onHide: () => { WarTickerOverlay.Visible = false; SyncRunners(); }
            );

            GameUiStyle.DrawTooltip(949001);
        }

        private void DrawHubWindow(int id)
        {
            GameUiStyle.DrawCloseButton(_hubRect, ToggleHub);

            GameUiStyle.Label("Suite Controls & Tools", "Master Controls|Every window is also a button on the Suite: Windows tab, and the actions and switches are on the Suite: Powers and Suite: Rules tabs.", isHeader: true);
            GameUiStyle.Subtle("Every suite window is also a button on the Suite: Windows tab.");
            GUILayout.Space(6);

            if (GameUiStyle.ToggleButton(
                $"War & Diplomacy Monitor: {(_showWarMatrix ? "OPEN" : "CLOSED")}",
                _showWarMatrix,
                "War & Diplomacy Monitor|View all active wars, war reasons, opinion drivers, casualties, and kingdom relations with Jump and Force Peace controls."))
                ToggleWarMatrix();

            if (GameUiStyle.ToggleButton(
                $"Live War Ticker: {(WarTickerOverlay.Visible ? "ON" : "OFF")}",
                WarTickerOverlay.Visible,
                "Live War Ticker|Compact collapsible top-right feed showing active wars, causes, casualties, and instant Go jump buttons. Zero overhead when at peace or hidden."))
                ShowToast(ToggleWarTicker());

            if (GameUiStyle.ToggleButton(
                $"Multi-Continent World Builder: {(_showWorldBuilder ? "OPEN" : "CLOSED")}",
                _showWorldBuilder,
                "Multi-Continent World Builder|Sculpt a brand-new multi-continent world right in-game with custom sizes, biomes, and ocean divides."))
                ToggleWorldBuilder();

            GUILayout.Space(6);
            GameUiStyle.Label($"Updates: {AutoUpdateSystem.StatusLabel(_declare?.FolderPath)}", AutoUpdateSystem.StatusTooltip(_declare?.FolderPath), isHeader: true);

            GUILayout.Space(8);
            GameUiStyle.Label("Detailed Module Panels:", "Optional Detail Panels|Open a mod's full settings panel if you want fine-grained sliders or live logs.", isHeader: true);

            ModuleButton("CoreScale.Main", "CoreScale Perf & Battalions", "CoreScale Details|Open FPS telemetry and LOD status.");
            ModuleButton("VisualPolish.Main", "VisualPolish Lighting & Camera", "VisualPolish Details|Open Always Day, lighting presets, vignette, HD zoom and WorldBox TV controls.");
            ModuleButton("GrandWarfare.Main", "GrandWarfare War Room", "GrandWarfare Details|Naval combat, supply, pacts, spies, governments, and its divine interventions.");
            ModuleButton("LinkedContinents.Main", "LinkedContinents Portal", "LinkedContinents Details|Set target continent name and outbound edge.");
            ModuleButton("EraChronicle.Main", "EraChronicle History", "EraChronicle Details|Inspect recent era milestones.");
            ModuleButton("ApexFactions.Main", "ApexFactions Species & Wardens", "ApexFactions Details|Open the Species Kingdom Manager, Sentinel Wardens, and Snake Mode controls.");
            ModuleButton("WorldRelics.Main", "WorldRelics Walls, Bridges & Ruins", "WorldRelics Details|Browse fallen city ruin sites with Go buttons.");
            ModuleButton("LivingWorld.Main", "LivingWorld Climate, Tectonics & Rules", "LivingWorld Details|Climate eras, reclamation, artificial islands, tectonics (Pangaea Drift, rifts) and Lock Age of Hope.");
            ModuleButton("CoopHost.Main", "CoopHost Co-op", "CoopHost Details|Who is in your world, hosting on/off (through Kestrel's Nest or WorldBox Studio) and recent co-op activity.");
            if (IsCompanionLoaded("ModernAge.Main"))
            {
                if (GameUiStyle.Button("ModernAge Expansion", "ModernAge Details|Inspect governments, trade specialties, and counter stats.")) ToggleCompanionHud("ModernAge.Main");
            }

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }
}
