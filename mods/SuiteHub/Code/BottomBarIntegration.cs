using System;
using System.Collections.Generic;
using System.IO;
using NeoModLoader.General;
using NeoModLoader.General.UI.Tab;
using NeoModLoader.utils;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace SuiteHub
{
    public static class BottomBarIntegration
    {
        private static bool _initialized = false;
        private static readonly Color OnTint  = new Color(0.75f, 1.00f, 0.78f, 1.00f);
        private static readonly Color OffTint = new Color(0.58f, 0.56f, 0.54f, 0.78f);

        public static void RegisterBottomTabs(string modFolder)
        {
            if (_initialized) return;
            try
            {
                EnsureLocalesLoaded(modFolder);

                string resDir = Path.Combine(modFolder, "GameResources");
                Sprite tabIcon            = LoadButtonSprite(Path.Combine(modFolder, "icon.png"));
                Sprite iconHub            = LoadButtonSprite(Path.Combine(resDir, "btn_hub.png")) ?? tabIcon;
                Sprite iconScale          = LoadButtonSprite(Path.Combine(resDir, "btn_scale.png")) ?? tabIcon;
                Sprite iconHyperSpeed     = LoadButtonSprite(Path.Combine(resDir, "btn_hyper_speed.png")) ?? iconScale;
                Sprite iconWar            = LoadButtonSprite(Path.Combine(resDir, "btn_war_matrix.png")) ?? tabIcon;
                Sprite iconWarfareSuite   = LoadButtonSprite(Path.Combine(resDir, "btn_warfare_suite.png")) ?? iconWar;
                Sprite iconArmoryBlessing = LoadButtonSprite(Path.Combine(resDir, "btn_armory_blessing.png")) ?? iconWar;
                Sprite iconAnointHero     = LoadButtonSprite(Path.Combine(resDir, "btn_anoint_hero.png")) ?? iconWar;
                Sprite iconBlessKing      = LoadButtonSprite(Path.Combine(resDir, "btn_bless_king.png")) ?? iconAnointHero;
                Sprite iconMercDrop       = LoadButtonSprite(Path.Combine(resDir, "btn_merc_drop.png")) ?? iconWar;
                Sprite iconRadar          = LoadButtonSprite(Path.Combine(resDir, "btn_battle_radar.png")) ?? tabIcon;
                Sprite iconWorld          = LoadButtonSprite(Path.Combine(resDir, "btn_world_builder.png")) ?? tabIcon;
                Sprite iconPortal         = LoadButtonSprite(Path.Combine(resDir, "btn_portal.png")) ?? tabIcon;
                Sprite iconApex           = LoadButtonSprite(Path.Combine(resDir, "btn_apex.png")) ?? tabIcon;
                Sprite iconWardenDrop     = LoadButtonSprite(Path.Combine(resDir, "btn_warden_drop.png")) ?? iconApex;
                Sprite iconAnimalKingdoms = LoadButtonSprite(Path.Combine(resDir, "btn_animal_kingdoms.png")) ?? iconApex;
                Sprite iconLivingKingdoms = LoadButtonSprite(Path.Combine(resDir, "btn_living_kingdoms.png")) ?? iconAnimalKingdoms;
                Sprite iconBlessDragon    = LoadButtonSprite(Path.Combine(resDir, "btn_bless_dragon.png")) ?? iconApex;
                Sprite iconAlwaysDay      = LoadButtonSprite(Path.Combine(resDir, "btn_always_day.png")) ?? tabIcon;
                Sprite iconDistinctColors = LoadButtonSprite(Path.Combine(resDir, "btn_distinct_colors.png")) ?? iconAlwaysDay;
                Sprite iconHdZoom         = LoadButtonSprite(Path.Combine(resDir, "btn_hd_zoom.png")) ?? iconAlwaysDay;
                Sprite iconWarTicker      = LoadButtonSprite(Path.Combine(resDir, "btn_war_ticker.png")) ?? iconWar;
                Sprite iconWorldTv        = LoadButtonSprite(Path.Combine(resDir, "btn_world_tv.png")) ?? iconHdZoom;
                Sprite iconDispatchSpy    = LoadButtonSprite(Path.Combine(resDir, "btn_dispatch_spy.png")) ?? iconWar;
                Sprite iconChron          = LoadButtonSprite(Path.Combine(resDir, "btn_chronicle.png")) ?? tabIcon;
                Sprite iconRelics         = LoadButtonSprite(Path.Combine(resDir, "btn_relics.png")) ?? tabIcon;
                Sprite iconHighways       = LoadButtonSprite(Path.Combine(resDir, "btn_highways_citadels.png")) ?? iconRelics;
                Sprite iconDenseCities    = LoadButtonSprite(Path.Combine(resDir, "btn_dense_cities.png")) ?? iconRelics;
                Sprite iconPangaeaDrift   = LoadButtonSprite(Path.Combine(resDir, "btn_pangaea_drift.png")) ?? iconWorld;
                Sprite iconTectonicRift   = LoadButtonSprite(Path.Combine(resDir, "btn_tectonic_rift.png")) ?? iconWorld;
                Sprite iconCoop           = LoadButtonSprite(Path.Combine(resDir, "btn_coop.png")) ?? tabIcon;
                Sprite iconModern         = LoadButtonSprite(Path.Combine(resDir, "btn_modern.png")) ?? tabIcon;
                Sprite iconLivingWorld    = LoadButtonSprite(Path.Combine(resDir, "btn_living_world.png")) ?? iconWorld;

                // Every companion mod is optional: a mod's buttons only appear when it's loaded
                // (a Workshop subscriber with SuiteHub alone gets SuiteHub's own tools, not a bar
                // of buttons that do nothing). Anything still clicked without its mod says which
                // mod it needs (Main.InvokeCompanionAction).
                bool hasModern = Main.IsCompanionLoaded("ModernAge.Main");
                bool hasApex = Main.IsCompanionLoaded("ApexFactions.Main");
                bool hasWarfare = Main.IsCompanionLoaded("GrandWarfare.Main");
                bool hasRelics = Main.IsCompanionLoaded("WorldRelics.Main");
                bool hasLiving = Main.IsCompanionLoaded("LivingWorld.Main");
                bool hasLinked = Main.IsCompanionLoaded("LinkedContinents.Main");
                bool hasChronicle = Main.IsCompanionLoaded("EraChronicle.Main");
                bool hasCore = Main.IsCompanionLoaded("CoreScale.Main");
                bool hasVisual = Main.IsCompanionLoaded("VisualPolish.Main");
                bool hasCoop = Main.IsCompanionLoaded("CoopHost.Main");
                // tectonics moved from WorldRelics to LivingWorld in 1.2: with WorldRelics alone the
                // buttons stay and say that they need LivingWorld now
                bool showTectonics = hasLiving || hasRelics;

                // =========================================================================
                // TAB 1: SUITE POWERS (Direct click-on-map brushes & 1-click god actions!)
                // =========================================================================
                PowersTab powersTab = TabManager.CreateTab(
                    "worldbox_suite_powers",
                    "tab_suite_powers",
                    "tab_suite_powers_desc",
                    tabIcon
                );

                if (powersTab != null)
                {
                    var pGroups = new List<string>();
                    if (hasApex) pGroups.Add("p_factions");
                    pGroups.Add("p_war");
                    if (hasRelics) pGroups.Add("p_relics");
                    pGroups.Add("p_worlds");
                    if (hasModern) pGroups.Add("p_modern");
                    powersTab.SetLayout(pGroups);

                    // Group 1: Factions & Creatures (ApexFactions)
                    if (hasApex)
                    {
                        AddDropPower(powersTab, "p_factions", "suite_drop_wardens", iconWardenDrop, (tile, _) =>
                        {
                            if (tile == null || tile.Type == null || tile.Type.liquid)
                            {
                                Main.ShowToast("Click on solid land to drop a Sentinel Warden Colony.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("ApexFactions.Main", "SpawnWardenAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_factions", "suite_drop_wolfkin", iconApex, (tile, _) =>
                        {
                            if (tile == null || tile.Type == null || tile.Type.liquid)
                            {
                                Main.ShowToast("Click on solid land to drop Wolfkin settlers.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("ApexFactions.Main", "SpawnWolfkinAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_factions", "suite_bless_dragon", iconBlessDragon, (tile, _) =>
                        {
                            if (tile == null)
                            {
                                Main.ShowToast("Click near a wild dragon.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("ApexFactions.Main", "BlessDragonAtTile", tile));
                            return true;
                        });

                        AddAction(powersTab, "p_factions", "suite_awaken_animals", iconAnimalKingdoms,
                            () => Main.ShowToast(Main.InvokeCompanionAction("ApexFactions.Main", "AwakenAllAnimals")));
                    }

                    // Group 2: Warfare, Heroes & Mercenaries
                    if (hasWarfare)
                    {
                        AddDropPower(powersTab, "p_war", "suite_armory_blessing", iconArmoryBlessing, (tile, _) =>
                        {
                            if (tile == null)
                            {
                                Main.ShowToast("Click on a city or army to bestow an Armory Blessing.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("GrandWarfare.Main", "ArmoryBlessingAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_war", "suite_anoint_hero", iconAnointHero, (tile, _) =>
                        {
                            if (tile == null)
                            {
                                Main.ShowToast("Click near a warrior or city to anoint a War Hero.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("GrandWarfare.Main", "AnointWarHeroAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_war", "suite_bless_king", iconBlessKing, (tile, _) =>
                        {
                            if (tile == null)
                            {
                                Main.ShowToast("Click inside a kingdom to bestow a Royal Dynasty Blessing.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("GrandWarfare.Main", "BlessKingAndDynastyAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_war", "suite_merc_drop", iconMercDrop, (tile, _) =>
                        {
                            if (tile == null || tile.Type == null || tile.Type.liquid)
                            {
                                Main.ShowToast("Click on solid land to deploy a Mercenary Company.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("GrandWarfare.Main", "DeployMercenariesAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_war", "suite_dispatch_spy", iconDispatchSpy, (tile, _) =>
                        {
                            if (tile == null)
                            {
                                Main.ShowToast("1st click: Spy Origin Kingdom · 2nd click: Target Kingdom to infiltrate.");
                                return false;
                            }
                            Main.ShowToast(Main.InvokeCompanionAction("GrandWarfare.Main", "SelectSpyKingdomAtTile", tile));
                            return true;
                        });
                    }

                    AddAction(powersTab, "p_war", "suite_jump_battle", iconRadar,
                        () => Main.ShowToast(Main.JumpToActiveBattle()));

                    // Group 3: Highways, Citadels, Walls, Bridges & Ruins (WorldRelics)
                    if (hasRelics)
                    {
                        AddAction(powersTab, "p_relics", "suite_build_infra", iconHighways,
                            () => Main.ShowToast(Main.InvokeCompanionAction("WorldRelics.Main", "BuildInfrastructureNow")));

                        AddAction(powersTab, "p_relics", "suite_fortify_now", iconRelics,
                            () => Main.ShowToast(Main.InvokeCompanionAction("WorldRelics.Main", "FortifyNow")));

                        AddAction(powersTab, "p_relics", "suite_bridges_now", iconRelics,
                            () => Main.ShowToast(Main.InvokeCompanionAction("WorldRelics.Main", "BuildBridgesNow")));

                        AddAction(powersTab, "p_relics", "suite_age_ruins", iconRelics,
                            () => Main.ShowToast(Main.InvokeCompanionAction("WorldRelics.Main", "AgeRuinsNow")));
                    }

                    // Group 4: Tectonics, Multi-Continent Builder, Portals & Chronicles
                    if (showTectonics)
                    {
                        // Pangaea Drift knocks down every building: LivingWorld asks for a second click
                        AddAction(powersTab, "p_worlds", "suite_pangaea_drift", iconPangaeaDrift,
                            () => Main.ShowToast(Main.InvokeTectonics("TriggerPangaeaDrift")));

                        AddAction(powersTab, "p_worlds", "suite_tectonic_rift", iconTectonicRift,
                            () => Main.ShowToast(Main.InvokeTectonics("TriggerTectonicRift")));
                    }

                    AddAction(powersTab, "p_worlds", "suite_gen_continent", iconWorld,
                        () => Main.ShowToast(MultiContinentGenerator.RequestGenerate()));

                    if (hasLinked)
                    {
                        AddAction(powersTab, "p_worlds", "suite_dispatch_fleet", iconPortal,
                            () => Main.ShowToast(Main.InvokeCompanionAction("LinkedContinents.Main", "SendExpeditionNow")));
                    }

                    if (hasChronicle)
                    {
                        AddAction(powersTab, "p_worlds", "suite_record_chronicle", iconChron,
                            () => Main.ShowToast(Main.InvokeCompanionAction("EraChronicle.Main", "RecordSnapshotNow")));
                    }

                    if (hasCore)
                    {
                        AddAction(powersTab, "p_worlds", "suite_cycle_speed", iconHyperSpeed,
                            () => Main.ShowToast(Main.InvokeCompanionAction("CoreScale.Main", "CycleHyperSpeed")));
                    }

                    if (hasLiving)
                    {
                        AddAction(powersTab, "p_worlds", "suite_climate_era", iconLivingWorld,
                            () => Main.ShowToast(Main.InvokeCompanionAction("LivingWorld.Main", "AdvanceClimateEra")));
                    }

                    // Group 5: ModernAge (only when installed)
                    if (hasModern)
                    {
                        AddAction(powersTab, "p_modern", "suite_modern_advance", iconModern,
                            () => Main.ShowToast(Main.InvokeCompanionAction("ModernAge.Main", "AdvanceTopKingdom")));

                        AddDropPower(powersTab, "p_modern", "suite_drop_armor", iconModern, (tile, _) =>
                        {
                            Main.ShowToast(Main.InvokeCompanionAction("ModernAge.Main", "DeployArmorAtTile", tile));
                            return true;
                        });

                        AddDropPower(powersTab, "p_modern", "suite_drop_air", iconModern, (tile, _) =>
                        {
                            Main.ShowToast(Main.InvokeCompanionAction("ModernAge.Main", "ScrambleAirAtTile", tile));
                            return true;
                        });
                    }

                    powersTab.UpdateLayout();
                }

                // =========================================================================
                // TAB 2: SUITE RULES & TOGGLES (one master switch per installed system)
                // =========================================================================
                PowersTab rulesTab = TabManager.CreateTab(
                    "worldbox_suite_rules",
                    "tab_suite_rules",
                    "tab_suite_rules_desc",
                    iconHub
                );

                if (rulesTab != null)
                {
                    bool anyWorldToggle = hasWarfare || hasApex || hasRelics || hasLiving || hasCoop;
                    var rGroups = new List<string> { "r_core" };
                    if (anyWorldToggle) rGroups.Add("r_world");
                    if (hasModern) rGroups.Add("r_modern");
                    rulesTab.SetLayout(rGroups);
                    _toggleCount = 0;

                    // Group 1: Core Performance, Visuals & Live War Ticker
                    if (hasCore)
                    {
                        AddToggle(rulesTab, "r_core", "suite_tog_turbo", iconScale,
                            () => Main.GetCompanionState("CoreScale.Main", "turbo"),
                            () => Main.InvokeCompanionAction("CoreScale.Main", "ToggleTurboMode"));

                        AddToggle(rulesTab, "r_core", "suite_tog_pop_guard", iconScale,
                            () => Main.GetCompanionState("CoreScale.Main", "pop_guard"),
                            () => Main.InvokeCompanionAction("CoreScale.Main", "TogglePopulationGuard"));
                    }

                    if (hasVisual)
                    {
                        AddToggle(rulesTab, "r_core", "suite_tog_always_day", iconAlwaysDay,
                            () => Main.GetCompanionState("VisualPolish.Main", "always_day"),
                            () => Main.InvokeCompanionAction("VisualPolish.Main", "ToggleAlwaysDay"));

                        AddToggle(rulesTab, "r_core", "suite_tog_borders", iconDistinctColors,
                            () => Main.GetCompanionState("VisualPolish.Main", "colors_borders"),
                            () => Main.InvokeCompanionAction("VisualPolish.Main", "ToggleColorsAndBorders"));

                        AddToggle(rulesTab, "r_core", "suite_tog_hd_zoom", iconHdZoom,
                            () => Main.GetCompanionState("VisualPolish.Main", "hd_zoom"),
                            () => Main.InvokeCompanionAction("VisualPolish.Main", "ToggleExtendedHdZoom"));

                        AddToggle(rulesTab, "r_core", "suite_tog_world_tv", iconWorldTv,
                            () => Main.GetCompanionState("VisualPolish.Main", "world_tv"),
                            () => Main.InvokeCompanionAction("VisualPolish.Main", "ToggleWorldTv"));
                    }

                    AddToggle(rulesTab, "r_core", "suite_tog_war_ticker", iconWarTicker,
                        () => WarTickerOverlay.Visible,
                        () => Main.Instance?.ToggleWarTicker() ?? "");

                    // Group 2: World Simulation Bundles & Co-Op
                    if (hasWarfare)
                    {
                        AddToggle(rulesTab, "r_world", "suite_tog_warfare_suite", iconWarfareSuite,
                            () => Main.GetCompanionState("GrandWarfare.Main", "warfare_suite"),
                            () => Main.InvokeCompanionAction("GrandWarfare.Main", "ToggleWarfareAndIntelBundle"));
                    }

                    if (hasApex)
                    {
                        AddToggle(rulesTab, "r_world", "suite_tog_auto_kingdoms", iconAnimalKingdoms,
                            () => Main.GetAnyCompanionState("ApexFactions.Main", "auto_kingdoms", "auto_animal_kingdoms", "animal_kingdoms"),
                            () => Main.InvokeFirstCompanionAction("ApexFactions.Main", new[] { "ToggleAutoAnimalKingdoms", "ToggleAutoKingdoms", "ToggleAnimalKingdoms" }));

                        AddToggle(rulesTab, "r_world", "suite_tog_living_kingdoms", iconLivingKingdoms,
                            () => Main.GetCompanionState("ApexFactions.Main", "living_kingdoms"),
                            () => Main.InvokeCompanionAction("ApexFactions.Main", "ToggleLivingKingdoms"));
                    }

                    if (hasRelics)
                    {
                        AddToggle(rulesTab, "r_world", "suite_tog_dense_cities", iconDenseCities,
                            () => Main.GetCompanionState("WorldRelics.Main", "relics_cities"),
                            () => Main.InvokeCompanionAction("WorldRelics.Main", "ToggleRelicsAndCitiesBundle"));
                    }

                    if (hasLiving)
                    {
                        AddToggle(rulesTab, "r_world", "suite_tog_living_world", iconLivingWorld,
                            () => Main.GetCompanionState("LivingWorld.Main", "living_world"),
                            () => Main.InvokeCompanionAction("LivingWorld.Main", "ToggleLivingWorld"));
                    }

                    if (hasCoop)
                    {
                        AddToggle(rulesTab, "r_world", "suite_tog_coop", iconCoop,
                            () => Main.GetCompanionState("CoopHost.Main", "server"),
                            () => Main.InvokeCompanionAction("CoopHost.Main", "ToggleServer"));
                    }

                    if (hasModern)
                    {
                        AddToggle(rulesTab, "r_modern", "suite_tog_modern_auto", iconModern,
                            () => Main.GetCompanionState("ModernAge.Main", "auto"),
                            () => Main.InvokeCompanionAction("ModernAge.Main", "ToggleAutoProgression"));
                    }

                    rulesTab.UpdateLayout();
                    ApplyRulesDescription(_toggleCount);
                }

                RegisterWindowsTab(resDir, tabIcon);

                _initialized = true;
                Debug.Log($"[SuiteHub] Registered native Suite: Powers, Suite: Rules and Suite: Windows ({WindowButtons.Count} windows) bottom tabs.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Bottom-bar registration deferred or skipped: {e.Message}");
            }
        }

        // =========================================================================
        // TAB 3: SUITE WINDOWS (every suite window as a button, instead of a hotkey)
        // =========================================================================
        private sealed class WindowButton
        {
            public PowerButton Button;
            public Func<bool> IsOpen;
            public Image Background;
            public Sprite Normal;
        }

        private struct WindowDef
        {
            public string Type; // the mod's main type, null for SuiteHub's own windows
            public string Id;
            public Sprite Icon;
            public Action Toggle;
            public Func<bool> IsOpen;
        }

        private static readonly List<WindowButton> WindowButtons = new List<WindowButton>();
        private static float _windowTintTimer;
        private static readonly Color OpenTint = new Color(0.62f, 1.00f, 0.66f, 1.00f);
        private static Sprite _selectedFrame;

        private static void RegisterWindowsTab(string resDir, Sprite fallback)
        {
            Sprite Icon(string name) => LoadButtonSprite(Path.Combine(resDir, name + ".png")) ?? fallback;

            PowersTab tab = TabManager.CreateTab("worldbox_suite_windows", "tab_suite_windows", "tab_suite_windows_desc", Icon("btn_windows"));
            if (tab == null) return;

            // an open window's button gets the game's own selected-power frame (yellow)
            _selectedFrame = null;
            foreach (Sprite sp in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sp != null && sp.name == "buttonSelected") { _selectedFrame = sp; break; }
            }

            var suite = new List<WindowDef>
            {
                Own("suite_win_hub", Icon("btn_hub"), () => Main.Instance?.ToggleHub(), () => Main.Instance != null && Main.Instance.HubOpen),
                Own("suite_win_war_monitor", Icon("btn_war_matrix"), () => Main.Instance?.ToggleWarMatrix(), () => Main.Instance != null && Main.Instance.WarMonitorOpen),
                Own("suite_win_war_ticker", Icon("btn_war_ticker"), () => Main.ShowToast(Main.Instance?.ToggleWarTicker()), () => WarTickerOverlay.Visible),
                Own("suite_win_world_builder", Icon("btn_world_builder"), () => Main.Instance?.ToggleWorldBuilder(), () => Main.Instance != null && Main.Instance.WorldBuilderOpen),
            };
            var mods = new List<WindowDef>
            {
                Companion("CoreScale.Main", "suite_win_corescale", Icon("btn_scale")),
                Companion("VisualPolish.Main", "suite_win_visualpolish", Icon("btn_visual")),
                Companion("ApexFactions.Main", "suite_win_apex", Icon("btn_species_panel")),
                Companion("GrandWarfare.Main", "suite_win_warfare", Icon("btn_warfare_suite")),
                Companion("WorldRelics.Main", "suite_win_relics", Icon("btn_relics")),
                Companion("LivingWorld.Main", "suite_win_living", Icon("btn_living_world")),
                Companion("LinkedContinents.Main", "suite_win_linked", Icon("btn_portal")),
                Companion("CoopHost.Main", "suite_win_coop", Icon("btn_coop")),
                Companion("ModernAge.Main", "suite_win_modern", Icon("btn_modern")),
            };
            var history = new List<WindowDef>
            {
                Companion("EraChronicle.Main", "suite_win_chronicle", Icon("btn_chronicle")),
                new WindowDef
                {
                    Type = "EraChronicle.Main", Id = "suite_win_legends", Icon = Icon("btn_legends"),
                    Toggle = () => Main.InvokeCompanionAction("EraChronicle.Main", "ToggleLegends"),
                    IsOpen = () => Main.GetCompanionFlag("EraChronicle.Main", "LegendsOpen"),
                },
            };

            // a mod's buttons only appear when it's loaded
            mods = mods.FindAll(w => Main.IsCompanionLoaded(w.Type));
            history = history.FindAll(w => Main.IsCompanionLoaded(w.Type));

            var groups = new List<string> { "w_suite" };
            if (mods.Count > 0) groups.Add("w_mods");
            if (history.Count > 0) groups.Add("w_history");
            tab.SetLayout(groups);

            WindowButtons.Clear();
            foreach (var w in suite) AddWindowButton(tab, "w_suite", w);
            foreach (var w in mods) AddWindowButton(tab, "w_mods", w);
            foreach (var w in history) AddWindowButton(tab, "w_history", w);
            tab.UpdateLayout();
        }

        private static WindowDef Own(string id, Sprite icon, Action toggle, Func<bool> isOpen) =>
            new WindowDef { Type = null, Id = id, Icon = icon, Toggle = toggle, IsOpen = isOpen };

        private static WindowDef Companion(string type, string id, Sprite icon) =>
            new WindowDef
            {
                Type = type, Id = id, Icon = icon,
                Toggle = () => Main.Instance?.ToggleCompanionHud(type),
                IsOpen = () => Main.GetCompanionFlag(type, "PanelOpen"),
            };

        private static void AddWindowButton(PowersTab tab, string group, WindowDef def)
        {
            var entry = new WindowButton { IsOpen = def.IsOpen };
            PowerButton btn = PowerButtonCreator.CreateSimpleButton(def.Id, () =>
            {
                def.Toggle?.Invoke();
                TintWindowButton(entry);
            }, def.Icon);
            if (btn == null) return;
            WireNativeTooltip(btn, def.Id);
            tab.AddPowerButton(group, btn);
            entry.Button = btn;
            entry.Background = btn.GetComponent<Image>();
            entry.Normal = entry.Background != null ? entry.Background.sprite : null;
            WindowButtons.Add(entry);
            TintWindowButton(entry);
        }

        /// <summary>Buttons light up while their window is open (a window can also close from its own X).</summary>
        public static void TickWindowButtons()
        {
            if (WindowButtons.Count == 0) return;
            _windowTintTimer += Time.unscaledDeltaTime;
            if (_windowTintTimer < 0.4f) return;
            _windowTintTimer = 0f;
            foreach (var w in WindowButtons)
            {
                if (w.Button == null || !w.Button.gameObject.activeInHierarchy) continue;
                TintWindowButton(w);
            }
        }

        private static void TintWindowButton(WindowButton w)
        {
            if (w?.Button == null || w.Button.icon == null) return;
            bool open;
            try { open = w.IsOpen != null && w.IsOpen(); } catch { open = false; }
            if (_selectedFrame != null && w.Background != null && w.Normal != null)
            {
                Sprite want = open ? _selectedFrame : w.Normal;
                if (w.Background.sprite != want) w.Background.sprite = want;
                w.Button.icon.color = Color.white;
            }
            else
            {
                w.Button.icon.color = open ? OpenTint : Color.white;
            }
        }

        private static void AddDropPower(PowersTab tab, string group, string id, Sprite sprite, PowerActionWithID onClickTile)
        {
            if (AssetManager.powers != null && !AssetManager.powers.has(id))
            {
                AssetManager.powers.add(new GodPower
                {
                    id = id,
                    name = id,
                    force_brush = "circ_1",
                    hold_action = false,
                    show_tool_sizes = false,
                    click_action = onClickTile
                });
            }

            PowerButton btn = PowerButtonCreator.CreateGodPowerButton(id, sprite);
            if (btn != null)
            {
                WireNativeTooltip(btn, id);
                tab.AddPowerButton(group, btn);
            }
        }

        private static void AddAction(PowersTab tab, string group, string id, Sprite sprite, UnityEngine.Events.UnityAction onClick)
        {
            PowerButton btn = PowerButtonCreator.CreateSimpleButton(id, onClick, sprite);
            if (btn != null)
            {
                WireNativeTooltip(btn, id);
                tab.AddPowerButton(group, btn);
            }
        }

        private static int _toggleCount;

        /// <summary>The Rules tab's tooltip names how many switches it really has (it depends on the mods installed).</summary>
        private static void ApplyRulesDescription(int toggles)
        {
            try
            {
                string text = LocalizedTextManager.stringExists("tab_suite_rules_desc") ? LocalizedTextManager.getText("tab_suite_rules_desc") : "";
                if (string.IsNullOrEmpty(text) || !text.Contains("{count}")) return;
                LM.AddToCurrentLocale("tab_suite_rules_desc", text.Replace("{count}", toggles.ToString()));
                LM.ApplyLocale(false);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Rules tab description not updated: {e.Message}");
            }
        }

        private static void AddToggle(PowersTab tab, string group, string id, Sprite sprite, Func<bool> getState, Func<string> toggleAndMessage)
        {
            _toggleCount++;
            PowerButton btn = null;
            btn = PowerButtonCreator.CreateSimpleButton(id, () =>
            {
                string msg = toggleAndMessage?.Invoke() ?? "";
                ApplyToggleTint(btn, getState != null && getState());
                Main.ShowToast(msg);
            }, sprite);

            if (btn != null)
            {
                WireNativeTooltip(btn, id);
                ApplyToggleTint(btn, getState != null && getState());
                tab.AddPowerButton(group, btn);
            }
        }

        private static void ApplyToggleTint(PowerButton btn, bool isOn)
        {
            if (btn == null) return;
            try
            {
                if (btn.icon != null)
                {
                    btn.icon.color = isOn ? OnTint : OffTint;
                }
            }
            catch { }
        }

        private static void EnsureLocalesLoaded(string modFolder)
        {
            try
            {
                string enPath = Path.Combine(modFolder, "Locales", "en.json");
                if (!File.Exists(enPath)) return;
                var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(enPath));
                if (dict == null || dict.Count == 0) return;

                foreach (var kv in dict)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    LM.AddToCurrentLocale(kv.Key, kv.Value);
                }
                LM.ApplyLocale(false);
                bool ok = LocalizedTextManager.stringExists("suite_drop_wardens");
                string sample = ok ? LocalizedTextManager.getText("suite_drop_wardens") : "MISSING";
                Debug.Log($"[SuiteHub] Loaded {dict.Count} tooltip locale strings (verified={ok}, sample='{sample}').");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Failed to apply locales: {e.Message}");
            }
        }

        private static void WireNativeTooltip(PowerButton btn, string id)
        {
            try
            {
                TipButton tip = btn.GetComponent<TipButton>();
                if (tip != null)
                {
                    tip.textOnClick = id;
                    tip.textOnClickDescription = id + "_description";
                    tip.text_description_2 = id + "_tip";
                    // Keep PowerButtonCreator's native tip.type ("tip" for simple/toggle buttons, "normal" for GodPower buttons)
                }
            }
            catch { }
        }

        private static Sprite LoadButtonSprite(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return SpriteLoadUtils.LoadSingleSprite(path);
            }
            catch
            {
                return null;
            }
        }
    }
}
