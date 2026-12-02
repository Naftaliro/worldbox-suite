using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using UnityEngine;

namespace GrandWarfare
{
    public partial class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static GrandWarfareConfig Settings { get; private set; }

        public static int NavalVolleysFired { get; internal set; }
        public static int ShipsSunk { get; internal set; }
        public static int AttritionTicksApplied { get; internal set; }
        public static readonly List<string> ActiveBlockades = new List<string>();

        // Defense pacts: kingdomId -> set of allied defender kingdomIds
        public static readonly Dictionary<long, HashSet<long>> DefensePacts = new Dictionary<long, HashSet<long>>();

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Harmony _harmony;

        private bool _showWarRoom = false;
        private GuiOverlayRunner _panelRunner;
        private int _warRoomTab = 0; // 0 = Warfare & Logistics, 1 = Intelligence & Spies, 2 = Geopolitics & Trade
        private Vector2 _intelScroll;
        private Vector2 _geoScroll;
        private float _supplyTimer = 0f;
        private float _navalTimer = 0f;
        private float _blockadeTimer = 0f;
        private float _lastUpdateWarnTime = -99f;
        private Rect _windowRect = new Rect(590, 86, 405, 505);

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
            Settings = GrandWarfareConfig.LoadOrCreate(_declare.FolderPath);

            try
            {
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                Debug.Log($"[GrandWarfare] Loaded v{_declare.Version}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[GrandWarfare] Init failed: {e}");
            }
        }

        public void OnUnload()
        {
            _harmony?.UnpatchSelf();
            Debug.Log("[GrandWarfare] Unloaded.");
        }

        public void ToggleHud()
        {
            _showWarRoom = !_showWarRoom;
            if (_panelRunner != null) _panelRunner.enabled = _showWarRoom;
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its button lights up while the window is open).</summary>
        public bool PanelOpen => _showWarRoom;

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            switch (key)
            {
                case "naval": return Settings.EnableNavalCombat;
                case "coastal": return Settings.EnableCoastalBombardment;
                case "blockades": return Settings.EnableNavalBlockades;
                case "supply": return Settings.EnableSupplyAttrition;
                case "pacts": return Settings.EnableDefensePacts;
                case "espionage": return Settings.EnableEspionage;
                case "auto_espionage": return Settings.EnableAutoEspionage;
                case "espionage_chaotic": return Settings.ChaoticEspionageMode;
                case "geopolitics": return Settings.EnableGeopoliticsAndTrade;
                case "flamewardens": return Settings.EnableFlamewardens;
                // the bundle switch flips all seven, so it reads as on while any of them is
                case "warfare_suite":
                    return Settings.EnableEspionage || Settings.EnableGeopoliticsAndTrade || Settings.EnableNavalCombat
                        || Settings.EnableCoastalBombardment || Settings.EnableNavalBlockades || Settings.EnableSupplyAttrition
                        || Settings.EnableDefensePacts;
                default: return false;
            }
        }

        public string ToggleNavalCombat()
        {
            if (Settings == null) return "";
            Settings.EnableNavalCombat = !Settings.EnableNavalCombat;
            Settings.Save(_declare.FolderPath);
            return $"Naval Broadsides: {(Settings.EnableNavalCombat ? "ON" : "OFF")}";
        }

        public string ToggleCoastalBombardment()
        {
            if (Settings == null) return "";
            Settings.EnableCoastalBombardment = !Settings.EnableCoastalBombardment;
            Settings.Save(_declare.FolderPath);
            return $"Coastal Bombardment: {(Settings.EnableCoastalBombardment ? "ON" : "OFF")}";
        }

        public string ToggleNavalBlockades()
        {
            if (Settings == null) return "";
            Settings.EnableNavalBlockades = !Settings.EnableNavalBlockades;
            Settings.Save(_declare.FolderPath);
            return $"Naval Port Blockades: {(Settings.EnableNavalBlockades ? "ON" : "OFF")}";
        }

        public string ToggleSupplyAttrition()
        {
            if (Settings == null) return "";
            Settings.EnableSupplyAttrition = !Settings.EnableSupplyAttrition;
            Settings.Save(_declare.FolderPath);
            return $"Supply Line Attrition: {(Settings.EnableSupplyAttrition ? "ON" : "OFF")}";
        }

        public string ToggleDefensePacts()
        {
            if (Settings == null) return "";
            Settings.EnableDefensePacts = !Settings.EnableDefensePacts;
            Settings.Save(_declare.FolderPath);
            return $"Mutual Defense Pacts: {(Settings.EnableDefensePacts ? "ON" : "OFF")}";
        }

        public string ToggleEspionage()
        {
            if (Settings == null) return "";
            Settings.EnableEspionage = !Settings.EnableEspionage;
            Settings.Save(_declare.FolderPath);
            return $"Kingdom Espionage & Counter-Intel: {(Settings.EnableEspionage ? "ON" : "OFF")}";
        }

        public string ToggleEspionageIntensity()
        {
            if (Settings == null) return "";
            Settings.ChaoticEspionageMode = !Settings.ChaoticEspionageMode;
            Settings.Save(_declare.FolderPath);
            return $"Espionage Intensity: {(Settings.ChaoticEspionageMode ? "Active / Chaotic" : "Rare / Balanced")}";
        }

        public string ToggleAutoEspionage()
        {
            if (Settings == null) return "";
            Settings.EnableAutoEspionage = !Settings.EnableAutoEspionage;
            Settings.Save(_declare.FolderPath);
            return $"AI Auto-Spies: {(Settings.EnableAutoEspionage ? "ON" : "OFF (Manual 2-Click Only)")}";
        }

        public string SelectSpyKingdomAtTile(WorldTile tile)
        {
            return EspionageSystem.SelectSpyKingdomAtTile(tile);
        }

        public string DispatchSpyNow()
        {
            return EspionageSystem.DispatchSpyNow();
        }

        public string ToggleGeopoliticsAndTrade()
        {
            if (Settings == null) return "";
            Settings.EnableGeopoliticsAndTrade = !Settings.EnableGeopoliticsAndTrade;
            Settings.Save(_declare.FolderPath);
            return $"Geopolitics & Alliance Trade: {(Settings.EnableGeopoliticsAndTrade ? "ON" : "OFF")}";
        }

        public string ToggleWarfareAndIntelBundle()
        {
            if (Settings == null) return "";
            bool next = !GetState("warfare_suite");
            Settings.EnableEspionage = next;
            Settings.EnableGeopoliticsAndTrade = next;
            Settings.EnableNavalCombat = next;
            Settings.EnableCoastalBombardment = next;
            Settings.EnableNavalBlockades = next;
            Settings.EnableSupplyAttrition = next;
            Settings.EnableDefensePacts = next;
            Settings.Save(_declare.FolderPath);
            return $"Warfare, Geopolitics & Intel: {(next ? "ON" : "OFF")}";
        }

        public string ArmoryBlessingAtTile(WorldTile tile)
        {
            return DivineInterventionSystem.ArmoryBlessingAtTile(tile);
        }

        public string AnointWarHeroAtTile(WorldTile tile)
        {
            return DivineInterventionSystem.AnointWarHeroAtTile(tile);
        }

        public string DeployMercenariesAtTile(WorldTile tile)
        {
            return DivineInterventionSystem.DeployMercenariesAtTile(tile);
        }

        public string BlessKingAndDynastyAtTile(WorldTile tile)
        {
            return DivineInterventionSystem.BlessKingAndDynastyAtTile(tile);
        }

        public string GetWarCause(long warId)
        {
            return EspionageSystem.GetWarCause(warId);
        }

        /// <summary>
        /// Forget everything tied to the previous world. Kingdom, city, actor and war ids start over in
        /// every loaded or generated world, so leftover missions, pacts, grudges and governments would
        /// otherwise act on unrelated kingdoms and units of the new world.
        /// </summary>
        public static void ResetWorldState()
        {
            DefensePacts.Clear();
            PactStore.OnWorldCleared();
            ActiveBlockades.Clear();
            EspionageSystem.ResetWorldState();
            GeopoliticsAndTradeSystem.ResetWorldState();
            DivineInterventionSystem.ResetWorldState();
            Flamewardens.ResetWorldState();
        }

        /// <summary>Forges the next defense pact: the biggest kingdom with the fewest pacts and its best partner.</summary>
        public string FormTopDefensePact() => PactStore.ForgeNext();

        /// <summary>A defense pact between the kingdom at the tile and its best partner.</summary>
        public string ForgeDefensePactAtTile(WorldTile tile) => PactStore.ForgePactAtTile(tile);

        private void Update()
        {
            if (Settings == null) return;

            if (Input.GetKeyDown(Settings.WarRoomKey))
            {
                ToggleHud();
            }

            try
            {
                EspionageSystem.EnsureAssetsRegistered();
                GeopoliticsAndTradeSystem.EnsureAssetsRegistered();

                if (Config.paused || MapBox.instance == null || SmoothLoader.isLoading()) return;

                float dt = Time.deltaTime;
                EspionageSystem.Tick(dt);
                GeopoliticsAndTradeSystem.Tick(dt);
                Flamewardens.Tick(dt);

                if (Settings.EnableNavalCombat)
                {
                    _navalTimer += dt;
                    if (_navalTimer >= Settings.NavalVolleyCooldown)
                    {
                        _navalTimer = 0f;
                        NavalCombatSystem.TickNavalCombat();
                    }
                }

                if (Settings.EnableSupplyAttrition)
                {
                    _supplyTimer += dt;
                    if (_supplyTimer >= Settings.SupplyCheckInterval)
                    {
                        _supplyTimer = 0f;
                        SupplyLineSystem.TickSupplyAttrition();
                    }
                }

                // blockades run on their own clock (same cadence as supply), so turning supply
                // attrition off doesn't quietly turn blockades off too
                if (Settings.EnableNavalBlockades)
                {
                    _blockadeTimer += dt;
                    if (_blockadeTimer >= Settings.SupplyCheckInterval)
                    {
                        _blockadeTimer = 0f;
                        NavalCombatSystem.TickNavalBlockades();
                    }
                }
                else if (ActiveBlockades.Count > 0)
                {
                    ActiveBlockades.Clear();
                }
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[GrandWarfare] Update tick exception: {e.Message}");
                }
            }
        }

        private void DrawGui()
        {
            if (!_showWarRoom || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GameUiStyle.Window(941205, _windowRect, DrawWarRoom, "GrandWarfare: War Room", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949004);
        }

        private void DrawWarRoom(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);

            GUILayout.BeginHorizontal();
            if (GameUiStyle.ToggleButton(
                "Warfare",
                _warRoomTab == 0,
                "Warfare & Logistics|Naval broadsides, coastal shelling, port blockades, supply attrition, and mutual defense pacts."))
            {
                _warRoomTab = 0;
            }
            if (GameUiStyle.ToggleButton(
                "Intel & Spies",
                _warRoomTab == 1,
                "Intelligence & Counter-Intelligence|Manage covert spy infiltration, palace coups, counter-intelligence, and peaceful throne takeovers."))
            {
                _warRoomTab = 1;
            }
            if (GameUiStyle.ToggleButton(
                "Geopolitics",
                _warRoomTab == 2,
                "Geopolitics & Alliance Trade|Inspect kingdom governments, trade specialties, and live cross-border alliance trade shipments."))
            {
                _warRoomTab = 2;
            }
            if (GameUiStyle.ToggleButton(
                "Powers",
                _warRoomTab == 3,
                "War Powers|Armory Blessing, Anoint War Hero, Royal Dynasty Blessing, Mercenaries, the 2-click spy and the pact forge: press one, then click the map."))
            {
                _warRoomTab = 3;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);

            if (_warRoomTab == 0)
            {
                DrawWarfareTab();
            }
            else if (_warRoomTab == 1)
            {
                DrawIntelligenceTab();
            }
            else if (_warRoomTab == 2)
            {
                DrawGeopoliticsTab();
            }
            else
            {
                DrawPowersTab();
            }

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }

        private void DrawWarfareTab()
        {
            var world = MapBox.instance;
            long activeWars = world?.wars != null ? world.wars.countActiveWars() : 0;

            GameUiStyle.Label($"Active Wars: {activeWars}  |  Pacts: {PactStore.PactCount()}", "War Room Overview|Ongoing world wars and mutual defense treaties currently enforced by GrandWarfare.", isHeader: true);
            GameUiStyle.Label($"Naval Volleys: {NavalVolleysFired}  |  Ships Sunk: {ShipsSunk}", "Naval Combat Stats|Broadside volleys exchanged and enemy vessels sunk during this session.");
            GameUiStyle.Label($"Supply Attrition: {AttritionTicksApplied}  |  Blockades: {ActiveBlockades.Count}", "Logistics & Blockades|Attrition ticks dealt to overextended armies and enemy ports currently under naval blockade.");
            GUILayout.Space(6);

            if (GameUiStyle.ToggleButton(
                $"Naval Combat: {(Settings.EnableNavalCombat ? "ON" : "OFF")}",
                Settings.EnableNavalCombat,
                "Ship-to-Ship Broadsides|Allows warships of warring kingdoms to fire volleys and sink enemy boats at sea.|Saved automatically"))
            {
                Settings.EnableNavalCombat = !Settings.EnableNavalCombat;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Coastal Bombardment: {(Settings.EnableCoastalBombardment ? "ON" : "OFF")}",
                Settings.EnableCoastalBombardment,
                "Coastal Bombardment|Warships fire upon hostile land soldiers marching near coastlines when no enemy vessels are in range.|Saved automatically"))
            {
                Settings.EnableCoastalBombardment = !Settings.EnableCoastalBombardment;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Naval Blockades: {(Settings.EnableNavalBlockades ? "ON" : "OFF")}",
                Settings.EnableNavalBlockades,
                "Port Blockades|Enemy ships holding within 24 tiles of a hostile coastal city drain nutrition from its defending garrison. Works with or without supply attrition.|Saved automatically"))
            {
                Settings.EnableNavalBlockades = !Settings.EnableNavalBlockades;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Supply Line Attrition: {(Settings.EnableSupplyAttrition ? "ON" : "OFF")}",
                Settings.EnableSupplyAttrition,
                "Supply-Line Attrition|Campaigning armies marching far beyond friendly city supply range gradually lose nutrition and health.|Saved automatically"))
            {
                Settings.EnableSupplyAttrition = !Settings.EnableSupplyAttrition;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Defense Pacts: {(Settings.EnableDefensePacts ? "ON" : "OFF")}",
                Settings.EnableDefensePacts,
                "Mutual Defense Pacts|Automatically pulls allied pact partners into defensive wars whenever a member kingdom is attacked.|Saved automatically"))
            {
                Settings.EnableDefensePacts = !Settings.EnableDefensePacts;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Flamewardens: {(Settings.EnableFlamewardens ? "ON" : "OFF")} ({Flamewardens.KingdomsTraining} training, {Flamewardens.TotalTrained} trained)",
                Settings.EnableFlamewardens,
                "Flamewardens|Kingdoms that keep losing people and cities to fire, fire elementals or demons train their warriors near the flames to be fire-proof, a few at a time. A kingdom whose city burned deals extra damage to fire creatures for a while. When the fire is long gone the Flamewardens stand down.|Saved automatically"))
            {
                Settings.EnableFlamewardens = !Settings.EnableFlamewardens;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.Button(
                "Forge Next Defense Pact",
                "Forge Defense Pact|The biggest kingdom with the fewest pacts signs a mutual defense pact with its best partner (its own alliance first, then a kingdom it likes, then the closest; never an enemy). Press again for the next kingdom. To choose the kingdom yourself, use the Powers tab.|Pacts are kept in the save"))
            {
                try { WorldTip.showNowTop(FormTopDefensePact(), false); } catch { }
            }
        }

        private void DrawIntelligenceTab()
        {
            GameUiStyle.Label(
                $"Active Spies: {EspionageSystem.ActiveMissions.Count}  |  Caught: {EspionageSystem.SpiesCaught}  |  Takeovers: {EspionageSystem.PeacefulTakeovers}",
                "Intelligence Overview|Live covert agents currently operating abroad, spies caught by counter-intelligence, and completed peaceful kingdom takeovers.",
                isHeader: true);

            if (GameUiStyle.ToggleButton(
                $"Espionage & Counter-Intel: {(Settings.EnableEspionage ? "ON" : "OFF")}",
                Settings.EnableEspionage,
                "Kingdom Espionage|Allows rival kingdoms to infiltrate agents into target capitals, rise to city leader, stage palace coups, and unite kingdoms peacefully — or get caught by counter-intelligence.|Saved automatically"))
            {
                ToggleEspionage();
            }

            if (GameUiStyle.ToggleButton(
                $"AI Auto-Spies: {(Settings.EnableAutoEspionage ? "ON" : "OFF (Manual Only)")}",
                Settings.EnableAutoEspionage,
                "AI Autonomous Spy Dispatch|OFF by default so spies only launch when you pick Origin → Target kingdoms (Powers tab here, or SuiteHub's Spy brush). Turn ON to let rival AI kingdoms also dispatch spies periodically.|Saved automatically"))
            {
                ToggleAutoEspionage();
            }

            string intensityLabel = Settings.ChaoticEspionageMode ? "Active / Chaotic" : "Rare / Balanced";
            if (GameUiStyle.ToggleButton(
                $"Intensity: {intensityLabel}",
                Settings.ChaoticEspionageMode,
                "Espionage Intensity|Controls infiltration speed, palace coup pacing, and AI auto-spy frequency when AI Auto-Spies is enabled.|Saved automatically"))
            {
                ToggleEspionageIntensity();
            }

            if (GameUiStyle.Button(
                "Dispatch Random Rival Spy Now",
                "Instant Covert Operation|Dispatches a spy from a weaker rival kingdom toward a stronger target capital on foot or by sea."))
            {
                string msg = DispatchSpyNow();
                try { WorldTip.showNowTop(msg, false); } catch { }
            }

            GUILayout.Space(5);
            _intelScroll = GUILayout.BeginScrollView(_intelScroll, GUILayout.Height(195));

            GameUiStyle.Label($"Active Operations ({EspionageSystem.ActiveMissions.Count})", "Active Spy Cells|Live missions with physical travel distance, infiltration stage, influence progress, and cover integrity.", isHeader: true);
            if (EspionageSystem.ActiveMissions.Count == 0)
            {
                GameUiStyle.Subtle("No active covert agents in the field.");
            }
            else
            {
                var missionsSnapshot = new List<SpyMission>(EspionageSystem.ActiveMissions);
                for (int i = 0; i < missionsSnapshot.Count; i++)
                {
                    SpyMission m = missionsSnapshot[i];
                    string stage = EspionageSystem.FormatMissionStage(m);
                    string line = $"{m.SpyName} ({m.OriginName} → {m.TargetName})";
                    string detail = $"   {stage}  |  Inf: {m.Influence:0}%  |  Cover: {m.Cover:0}%";
                    string tip = $"{m.SpyName}|Origin: {m.OriginName}\nTarget: {m.TargetName}\nStage: {stage}\nInfluence: {m.Influence:0}%  |  Cover: {m.Cover:0}%";
                    GameUiStyle.Label(line, tip);
                    GameUiStyle.Subtle(detail, tip);
                }
            }

            GUILayout.Space(6);
            GameUiStyle.Label("Recent Intelligence Log", "Intelligence Feed|Latest dispatches, promotions, palace coups, executions, and peaceful unions.", isHeader: true);
            if (EspionageSystem.RecentEvents.Count == 0)
            {
                GameUiStyle.Subtle("No intelligence reports yet.");
            }
            else
            {
                var eventsSnapshot = new List<string>(EspionageSystem.RecentEvents);
                for (int i = eventsSnapshot.Count - 1; i >= 0; i--)
                {
                    GameUiStyle.Subtle("• " + eventsSnapshot[i]);
                }
            }

            GUILayout.EndScrollView();
        }

        private void DrawGeopoliticsTab()
        {
            GameUiStyle.Label(
                $"Shipments: {GeopoliticsAndTradeSystem.TotalShipments}  |  Volume: {GeopoliticsAndTradeSystem.TotalResourcesTraded}  |  Boats: {GeopoliticsAndTradeSystem.TradeBoatsLaunched}",
                "Geopolitics & Trade Overview|Total real resource shipments delivered between allied capitals and trading vessels launched from coastal docks.",
                isHeader: true);

            if (GameUiStyle.ToggleButton(
                $"Geopolitics & Alliance Trade: {(Settings.EnableGeopoliticsAndTrade ? "ON" : "OFF")}",
                Settings.EnableGeopoliticsAndTrade,
                "Kingdom Governments & Real Trade|Assigns each kingdom a government and trade specialty, and ships real food, war materials, and gold between allied capitals.|Saved automatically"))
            {
                ToggleGeopoliticsAndTrade();
            }

            if (GameUiStyle.Button(
                "Run Alliance Trade Pulse",
                "Manual Trade Pulse|Immediately runs government buffs and alliance trade shipments across all active alliances."))
            {
                string msg = GeopoliticsAndTradeSystem.RunTradePulseNow();
                try { WorldTip.showNowTop(msg, false); } catch { }
            }

            GUILayout.Space(5);
            _geoScroll = GUILayout.BeginScrollView(_geoScroll, GUILayout.Height(255));

            GameUiStyle.Label("Kingdom Regimes & Specialties", "World Geopolitics|Each empire's persistent government and trade specialty. Click Gov or Spec to cycle them.", isHeader: true);
            var world = MapBox.instance;
            if (world?.kingdoms == null)
            {
                GameUiStyle.Subtle("Load a world to inspect kingdom regimes.");
            }
            else
            {
                int shown = 0;
                var kingdomsSnapshot = new List<Kingdom>(world.kingdoms);
                for (int i = 0; i < kingdomsSnapshot.Count && shown < 10; i++)
                {
                    Kingdom k = kingdomsSnapshot[i];
                    if (k == null || !k.isAlive() || !k.isCiv()) continue;
                    var st = GeopoliticsAndTradeSystem.GetOrCreateState(k);
                    if (st == null) continue;

                    string govLabel = GeopoliticsAndTradeSystem.FormatGovernment(st.Government);
                    string specLabel = GeopoliticsAndTradeSystem.FormatSpecialty(st.Specialty);
                    string tip = $"{k.name}|Government: {govLabel}\nTrade Specialty: {specLabel}\nShipments Sent: {st.ShipmentsSent}  |  Received: {st.ShipmentsReceived}";

                    GUILayout.BeginHorizontal();
                    GameUiStyle.Label($"• {k.name} · {govLabel} / {specLabel}", tip);
                    if (GameUiStyle.Button("Gov", $"Cycle {k.name} Government|Switch between Monarchy, Republic, Collectivist, Merchant League, Military Junta, and Technocracy.", GUILayout.Width(38)))
                    {
                        GeopoliticsAndTradeSystem.CycleGovernment(k);
                    }
                    if (GameUiStyle.Button("Spec", $"Cycle {k.name} Specialty|Switch between Balanced, Breadbasket (feeds allies), Armory State (arms allies), Maritime Hub (port gold and trade boats) and Research Hub (schools a few of its people every pulse; with ModernAge it also shares tech tiers with allies).", GUILayout.Width(42)))
                    {
                        GeopoliticsAndTradeSystem.CycleSpecialty(k);
                    }
                    GUILayout.EndHorizontal();
                    shown++;
                }

                if (shown == 0)
                {
                    GameUiStyle.Subtle("No active civilized kingdoms yet.");
                }
            }

            GUILayout.Space(6);
            GameUiStyle.Label("Recent Alliance Trade Shipments", "Trade Ledger|Latest real food, metal, wood, stone, and gold shipments delivered between allied capitals.", isHeader: true);
            if (GeopoliticsAndTradeSystem.RecentTradeLogs.Count == 0)
            {
                GameUiStyle.Subtle("No alliance trade shipments recorded yet.");
            }
            else
            {
                var logsSnapshot = new List<string>(GeopoliticsAndTradeSystem.RecentTradeLogs);
                for (int i = logsSnapshot.Count - 1; i >= 0; i--)
                {
                    GameUiStyle.Subtle("• " + logsSnapshot[i]);
                }
            }

            GUILayout.EndScrollView();
        }
    }

    public static class NavalCombatSystem
    {
        public static void TickNavalCombat()
        {
            var world = MapBox.instance;
            if (world == null || world.units == null || world.units.units_only_alive == null) return;

            var settings = Main.Settings;
            float rangeSq = settings.NavalAttackRangeTiles * settings.NavalAttackRangeTiles;

            // Gather active naval vessels belonging to civilized kingdoms
            var ships = new List<Actor>(64);
            var alive = new List<Actor>(world.units.units_only_alive);
            for (int i = 0; i < alive.Count; i++)
            {
                Actor u = alive[i];
                if (u == null || !u.isAlive() || u.current_tile == null || u.kingdom == null || !u.kingdom.isCiv())
                    continue;
                if (u.asset != null && u.asset.is_boat)
                {
                    ships.Add(u);
                }
            }

            if (ships.Count == 0) return;

            // Land units bucketed once per volley so each ship only looks at nearby cells
            // (scanning every unit per ship froze huge worlds)
            UnitGrid shoreGrid = null;
            if (settings.EnableCoastalBombardment)
            {
                shoreGrid = new UnitGrid();
                for (int i = 0; i < alive.Count; i++)
                {
                    Actor u = alive[i];
                    if (u == null || !u.isAlive() || u.current_tile == null || u.kingdom == null) continue;
                    if ((u.asset != null && u.asset.is_boat) || IsInsideBoat(u)) continue;
                    shoreGrid.Add(u);
                }
            }

            for (int i = 0; i < ships.Count; i++)
            {
                Actor shooter = ships[i];
                if (!shooter.isAlive() || shooter.current_tile == null) continue;

                // 1. Ship-to-ship engagement
                Actor bestShip = null;
                float bestDistSq = rangeSq;

                for (int j = 0; j < ships.Count; j++)
                {
                    if (i == j) continue;
                    Actor target = ships[j];
                    if (!target.isAlive() || target.current_tile == null) continue;
                    if (!shooter.kingdom.isEnemy(target.kingdom)) continue;

                    float dx = shooter.current_tile.x - target.current_tile.x;
                    float dy = shooter.current_tile.y - target.current_tile.y;
                    float dSq = dx * dx + dy * dy;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestShip = target;
                    }
                }

                if (bestShip != null)
                {
                    FireBroadside(shooter, bestShip, settings.NavalDamage);
                    continue;
                }

                // 2. Coastal bombardment of enemy soldiers near shorelines
                if (shoreGrid != null)
                {
                    Actor shoreTarget = FindEnemyNearCoast(shooter, shoreGrid, rangeSq * 0.7f);
                    if (shoreTarget != null)
                    {
                        FireBroadside(shooter, shoreTarget, Math.Max(6, settings.NavalDamage / 2));
                    }
                }
            }
        }

        private static readonly FieldInfo ActorInsideBoatField = AccessTools.Field(typeof(Actor), "is_inside_boat");
        private static readonly AccessTools.FieldRef<Actor, bool> ActorInsideBoatRef = InitInsideBoatRef();

        private static AccessTools.FieldRef<Actor, bool> InitInsideBoatRef()
        {
            try { return AccessTools.FieldRefAccess<Actor, bool>("is_inside_boat"); }
            catch { return null; }
        }

        public static bool IsInsideBoat(Actor a)
        {
            if (a == null) return false;
            if (ActorInsideBoatRef != null) return ActorInsideBoatRef(a);
            if (ActorInsideBoatField == null) return false;
            try
            {
                return ActorInsideBoatField.GetValue(a) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        private static Actor FindEnemyNearCoast(Actor ship, UnitGrid grid, float maxDistSq)
        {
            int sx = ship.current_tile.x;
            int sy = ship.current_tile.y;
            Kingdom shipKingdom = ship.kingdom;
            return grid.FindFirst(sx, sy, Mathf.Sqrt(maxDistSq), cand =>
            {
                if (!cand.isAlive() || cand.current_tile == null || cand.kingdom == null) return false;
                if (!shipKingdom.isEnemy(cand.kingdom)) return false;
                float dx = sx - cand.current_tile.x;
                float dy = sy - cand.current_tile.y;
                return dx * dx + dy * dy <= maxDistSq;
            });
        }

        private static void FireBroadside(Actor shooter, Actor target, int damage)
        {
            var world = MapBox.instance;
            if (world?.projectiles != null && shooter.current_tile != null && target.current_tile != null)
            {
                try
                {
                    world.projectiles.spawn(
                        shooter,
                        target,
                        "arrow",
                        shooter.current_tile.posV3,
                        target.current_tile.posV3,
                        1.5f,
                        0.4f
                    );
                }
                catch
                {
                    // Fallback to direct broadside impact if projectile asset differs
                }
            }

            bool wasAlive = target.isAlive();
            target.changeHealth(-damage);
            target.startShake(0.25f, 0.08f, true, true);
            Main.NavalVolleysFired++;

            if (wasAlive && target.getHealth() <= 0 && target.asset != null && target.asset.is_boat)
            {
                Main.ShipsSunk++;
            }
        }

        private static readonly FieldInfo CityKingdomField = AccessTools.Field(typeof(City), "kingdom");

        /// <summary>
        /// Enemy warships hovering within blockade range of a city starve its defending garrison.
        /// </summary>
        public static void TickNavalBlockades()
        {
            Main.ActiveBlockades.Clear();
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world?.cities == null || world.units?.units_only_alive == null || settings == null) return;

            var alive = new List<Actor>(world.units.units_only_alive);
            var ships = new List<Actor>(32);
            for (int i = 0; i < alive.Count; i++)
            {
                Actor u = alive[i];
                if (u != null && u.isAlive() && u.current_tile != null && u.kingdom != null && u.kingdom.isCiv() && u.asset != null && u.asset.is_boat)
                {
                    ships.Add(u);
                }
            }
            if (ships.Count == 0) return;

            float rSq = settings.BlockadeRangeTiles * settings.BlockadeRangeTiles;
            float range = Mathf.Sqrt(rSq);

            // Built lazily, only once a port is actually blockaded
            UnitGrid garrisonGrid = null;

            var citiesSnapshot = new List<City>(world.cities);
            for (int cIdx = 0; cIdx < citiesSnapshot.Count; cIdx++)
            {
                City city = citiesSnapshot[cIdx];
                if (city == null || !city.isAlive()) continue;
                WorldTile cTile = city.getTile();
                Kingdom cKing = CityKingdomField?.GetValue(city) as Kingdom;
                if (cTile == null || cKing == null || !cKing.isCiv()) continue;

                bool blockaded = false;
                for (int i = 0; i < ships.Count; i++)
                {
                    Actor ship = ships[i];
                    if (!cKing.isEnemy(ship.kingdom)) continue;
                    float dx = ship.current_tile.x - cTile.x;
                    float dy = ship.current_tile.y - cTile.y;
                    if (dx * dx + dy * dy <= rSq)
                    {
                        blockaded = true;
                        break;
                    }
                }

                if (!blockaded) continue;
                Main.ActiveBlockades.Add(city.name ?? "Port");

                if (garrisonGrid == null)
                {
                    garrisonGrid = new UnitGrid();
                    for (int i = 0; i < alive.Count; i++)
                    {
                        Actor u = alive[i];
                        if (u != null && u.isAlive() && u.current_tile != null && u.kingdom != null && u.kingdom.isCiv())
                        {
                            garrisonGrid.Add(u);
                        }
                    }
                }

                // Drain garrison nutrition inside the blockaded port city
                int starved = 0;
                int cx = cTile.x;
                int cy = cTile.y;
                garrisonGrid.FindFirst(cx, cy, range, u =>
                {
                    if (u.isAlive() && u.kingdom == cKing && u.current_tile != null)
                    {
                        float dx = u.current_tile.x - cx;
                        float dy = u.current_tile.y - cy;
                        if (dx * dx + dy * dy <= rSq)
                        {
                            u.decreaseNutrition(12);
                            starved++;
                        }
                    }
                    return starved >= 18;
                });
            }
        }
    }

    /// <summary>
    /// Units bucketed into 16x16-tile cells, built once per tick, so "who is near this tile"
    /// costs a few cells instead of a pass over every unit in the world.
    /// </summary>
    internal sealed class UnitGrid
    {
        private const int CellShift = 4;
        private readonly Dictionary<long, List<Actor>> _cells = new Dictionary<long, List<Actor>>();

        private static long Key(int cx, int cy)
        {
            return ((long)cx << 32) | (uint)cy;
        }

        public void Add(Actor a)
        {
            WorldTile t = a?.current_tile;
            if (t == null) return;
            long key = Key(t.x >> CellShift, t.y >> CellShift);
            if (!_cells.TryGetValue(key, out List<Actor> list))
            {
                list = new List<Actor>(8);
                _cells[key] = list;
            }
            list.Add(a);
        }

        /// <summary>First unit in the cells covering the square around (x, y) that matches; null if none.</summary>
        public Actor FindFirst(int x, int y, float radius, Func<Actor, bool> match)
        {
            int r = Mathf.CeilToInt(Mathf.Max(0f, radius));
            int cx0 = (x - r) >> CellShift;
            int cx1 = (x + r) >> CellShift;
            int cy0 = (y - r) >> CellShift;
            int cy1 = (y + r) >> CellShift;
            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!_cells.TryGetValue(Key(cx, cy), out List<Actor> list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Actor a = list[i];
                        if (a != null && match(a)) return a;
                    }
                }
            }
            return null;
        }
    }

    public static class SupplyLineSystem
    {
        public static void TickSupplyAttrition()
        {
            var world = MapBox.instance;
            if (world == null || world.units == null || world.units.units_only_alive == null) return;

            var settings = Main.Settings;
            float maxDistSq = settings.MaxSupplyDistanceTiles * settings.MaxSupplyDistanceTiles;
            var alive = new List<Actor>(world.units.units_only_alive);

            for (int i = 0; i < alive.Count; i++)
            {
                Actor unit = alive[i];
                if (unit == null || !unit.isAlive() || unit.current_tile == null) continue;
                if (unit.kingdom == null || !unit.kingdom.isCiv() || NavalCombatSystem.IsInsideBoat(unit)) continue;
                if (unit.asset != null && unit.asset.is_boat) continue;
                if (unit.army == null) continue; // Only campaigning army soldiers suffer deep supply attrition

                if (!IsWithinFriendlySupply(unit, maxDistSq))
                {
                    unit.decreaseNutrition(10);
                    if (unit.getHealth() > settings.AttritionHealthLoss + 5)
                    {
                        unit.changeHealth(-settings.AttritionHealthLoss);
                    }
                    Main.AttritionTicksApplied++;
                }
            }
        }

        private static bool IsWithinFriendlySupply(Actor unit, float maxDistSq)
        {
            if (unit?.kingdom == null || !unit.kingdom.isAlive()) return true;
            var citiesRaw = unit.kingdom.cities;
            if (citiesRaw == null || citiesRaw.Count == 0) return true;

            int ux = unit.current_tile.x;
            int uy = unit.current_tile.y;

            var cities = new List<City>(citiesRaw);
            for (int i = 0; i < cities.Count; i++)
            {
                City city = cities[i];
                if (city == null || !city.isAlive()) continue;
                WorldTile cTile = city.getTile();
                if (cTile == null) continue;
                float dx = ux - cTile.x;
                float dy = uy - cTile.y;
                if (dx * dx + dy * dy <= maxDistSq)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class WorldResetPatches
    {
        // Runs for both loading a save and generating a new world (both queue MapBox.clearWorld)
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.clearWorld))]
        private static void ClearWorldPostfix()
        {
            try
            {
                Main.ResetWorldState();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] World reset skipped: {e.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(DiplomacyManager))]
    public static class DiplomacyPactSystem
    {
        public static void AddDefensePact(Kingdom a, Kingdom b)
        {
            if (a == null || b == null || a.id == b.id) return;
            if (!Main.DefensePacts.TryGetValue(a.id, out var setA))
            {
                setA = new HashSet<long>();
                Main.DefensePacts[a.id] = setA;
            }
            if (!Main.DefensePacts.TryGetValue(b.id, out var setB))
            {
                setB = new HashSet<long>();
                Main.DefensePacts[b.id] = setB;
            }
            setA.Add(b.id);
            setB.Add(a.id);
            Debug.Log($"[GrandWarfare] Defense pact formed between {a.name} and {b.name}");
        }

        // When a war starts, pull any defense-pact allies of the defender onto the defending side
        [HarmonyPostfix]
        [HarmonyPatch("startWar")]
        private static void StartWarPostfix(Kingdom pAttacker, Kingdom pDefender, War __result)
        {
            try
            {
                if (Main.Settings == null || !Main.Settings.EnableDefensePacts) return;
                if (__result == null || pAttacker == null || pDefender == null) return;
                if (!Main.DefensePacts.TryGetValue(pDefender.id, out var allies) || allies == null || allies.Count == 0) return;

                var world = MapBox.instance;
                if (world?.kingdoms == null) return;

                var allySnapshot = new List<long>(allies);
                for (int i = 0; i < allySnapshot.Count; i++)
                {
                    long allyId = allySnapshot[i];
                    if (allyId == pAttacker.id) continue;
                    Kingdom ally = world.kingdoms.get(allyId);
                    if (ally != null && ally.isCiv() && ally.isAlive() && !__result.hasKingdom(ally))
                    {
                        __result.joinDefenders(ally);
                        Debug.Log($"[GrandWarfare] {ally.name} honored its defense pact and joined {pDefender.name}!");
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] Defense pact hook skipped: {e.Message}");
            }
        }
    }
}
