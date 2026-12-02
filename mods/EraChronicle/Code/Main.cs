using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using NeoModLoader.api;
using Newtonsoft.Json;
using UnityEngine;

namespace EraChronicle
{
    [Serializable]
    public class EraChronicleConfig
    {
        public bool EnableEraProgression = true; // Kingdom eras and their rewards
        public bool EnableAutoSnapshots = true; // Write snapshots on a schedule
        public int SnapshotIntervalYears = 5; // Years between snapshots (range 1 to 500)
        // Hall of Legends: heroes, kingdoms founded and fallen, great wars (written next to the snapshots)
        public bool EnableLegends = true; // The Hall of Legends
        public int LegendHeroKills = 25; // range 5..500
        public int LegendHeroRenown = 100; // range 10..5000
        public int LegendGreatWarDeaths = 100; // range 10..100000
        public int MaxLegends = 500; // range 50..5000
        public KeyCode ChronicleHudKey = KeyCode.F7; // Opens the window (also a button on SuiteHub's Suite: Windows tab; None: no key)

        public void EnsureDefaults()
        {
            SnapshotIntervalYears = Mathf.Clamp(SnapshotIntervalYears, 1, 500);
            LegendHeroKills = Mathf.Clamp(LegendHeroKills, 5, 500);
            LegendHeroRenown = Mathf.Clamp(LegendHeroRenown, 10, 5000);
            LegendGreatWarDeaths = Mathf.Clamp(LegendGreatWarDeaths, 10, 100000);
            MaxLegends = Mathf.Clamp(MaxLegends, 50, 5000);
        }

        public static EraChronicleConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "erachronicle_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<EraChronicleConfig>(File.ReadAllText(path));
                    if (loaded != null) { loaded.EnsureDefaults(); return loaded; }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new EraChronicleConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "erachronicle_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Config save failed: {e.Message}");
            }
        }
    }

    [Serializable]
    public class KingdomSnapshot
    {
        public long Id;
        public string Name;
        public string Era;
        public int Population;
        public int Cities;
        public string King;
    }

    [Serializable]
    public class WarSnapshot
    {
        public long Id;
        public string Name;
        public long TotalDeaths;
    }

    [Serializable]
    public class ChronicleEntry
    {
        public int Year;
        public double WorldTime;
        public string WorldAge;
        public int TotalPopulation;
        public List<KingdomSnapshot> Kingdoms = new List<KingdomSnapshot>();
        public List<WarSnapshot> ActiveWars = new List<WarSnapshot>();
        public List<string> Events = new List<string>();
    }

    [Serializable]
    public class WorldChronicleFile
    {
        public string WorldName;
        // the world's own id (kept in its save), so worlds that share a name keep separate chronicles
        public string WorldId;
        // set when this world is an older save of another one, played on: its history up to
        // BranchedAtYear came from the parent's chronicle
        public string ParentId;
        public int BranchedAtYear = -1;
        // the old one-file-per-name chronicle this world's early history was copied from
        public string MigratedFrom;
        public List<ChronicleEntry> Entries = new List<ChronicleEntry>();
        public List<LegendEntry> Legends = new List<LegendEntry>();
    }

    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static EraChronicleConfig Settings { get; private set; }

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private Harmony _harmony;
        private static readonly string[] EraNames =
        {
            "Dawn Age",
            "Bronze Kingdoms",
            "Iron Empires",
            "Gunpowder & Sail",
            "High Hegemony"
        };

        private ModDeclare _declare;
        private GameObject _gameObject;
        private string _chroniclesDir;

        private bool _showHud = false;
        private GuiOverlayRunner _panelRunner;
        private int _lastSnapshotYear = -1;
        private float _pollTimer = 0f;
        private float _lastUpdateWarnTime = -99f;
        private readonly Dictionary<long, int> _kingdomEraTier = new Dictionary<long, int>();
        private readonly List<string> _recentEvents = new List<string>();

        // Which world the state above belongs to. Loading another world (or an older save of this one)
        // starts fresh, and the first pass after that only records eras: kingdoms that already reached
        // an era don't "enter" it again, get its bonus again, or flood the log on every load.
        private MapStats _trackedStats;
        private string _trackedWorldName;
        private int _lastSeenYear = int.MinValue;
        private bool _seedErasSilently = true;
        // Set while the game is loading a world; the first pass after that treats it as a new world.
        // A world loads over several frames, and a pass in the middle of it sees kingdoms without
        // their cities, so it would seed low eras and then "advance" them a moment later.
        private bool _worldLoadSeen = false;
        private Rect _windowRect = new Rect(360, 320, 330, 370);

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanelGui);
            Settings = EraChronicleConfig.LoadOrCreate(_declare.FolderPath);

            _chroniclesDir = SuiteData.SubFolder(_declare.FolderPath, "chronicles");
            Directory.CreateDirectory(_chroniclesDir);
            ChronicleStore.Init(_chroniclesDir);
            try
            {
                _harmony = new Harmony(_declare.UID);
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Legends hooks unavailable: {e.Message}");
            }

            Debug.Log($"[EraChronicle] Loaded v{_declare.Version} (chronicles={_chroniclesDir})");
        }

        public void OnUnload()
        {
            try { ChronicleStore.Flush(true, Settings?.MaxLegends ?? 500); } catch { }
            _harmony?.UnpatchSelf();
            Debug.Log("[EraChronicle] Unloaded.");
        }

        public void ToggleHud()
        {
            _showHud = !_showHud;
            SyncPanelRunner();
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its buttons light up while a window is open).</summary>
        public bool PanelOpen => _showHud;
        public bool LegendsOpen => _showLegends;

        private void SyncPanelRunner()
        {
            if (_panelRunner != null) _panelRunner.enabled = _showHud || _showLegends;
        }

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            if (key == "eras") return Settings.EnableEraProgression;
            if (key == "snapshots") return Settings.EnableAutoSnapshots;
            return false;
        }

        public string ToggleEraProgression()
        {
            Settings.EnableEraProgression = !Settings.EnableEraProgression;
            Settings.Save(_declare.FolderPath);
            return $"Era Progression: {(Settings.EnableEraProgression ? "ON" : "OFF")}";
        }

        public string ToggleAutoSnapshots()
        {
            Settings.EnableAutoSnapshots = !Settings.EnableAutoSnapshots;
            Settings.Save(_declare.FolderPath);
            return $"Auto Chronicles: {(Settings.EnableAutoSnapshots ? "ON" : "OFF")}";
        }

        public string RecordSnapshotNow()
        {
            var stats = GetMapStats();
            if (stats == null) return "Load a world to record a chronicle snapshot.";
            RecordSnapshot(stats);
            _lastSnapshotYear = stats.history_current_year;
            return $"Saved chronicle snapshot for Year {stats.history_current_year}!";
        }

        private static MapStats GetMapStats()
        {
            var world = MapBox.instance;
            return world != null ? MapStatsField?.GetValue(world) as MapStats : null;
        }

        private void Update()
        {
            if (Settings == null) return;

            if (Input.GetKeyDown(Settings.ChronicleHudKey))
            {
                ToggleHud();
            }

            if (!Config.game_loaded || MapBox.instance == null || SmoothLoader.isLoading() || SaveManager.isLoadingSaveAnimationActive())
            {
                _worldLoadSeen = true;
                return;
            }
            if (_worldLoadSeen)
            {
                _worldLoadSeen = false;
                _trackedStats = null; // next pass starts fresh for whatever world just loaded
                _pollTimer = 0f;
            }
            if (Config.paused) return;

            _pollTimer += Time.deltaTime;
            if (_pollTimer < 2.0f) return;
            _pollTimer = 0f;

            try
            {
                var stats = GetMapStats();
                if (stats == null) return;

                int year = stats.history_current_year;
                // Before a world finishes loading the year reads -1: nothing to record yet
                if (year < 0) return;
                TrackWorld(stats, year);
                LegendsSystem.Poll(MapBox.instance, year, stats.world_time);
                ChronicleStore.Flush(false, Settings.MaxLegends, stats);

                if (Settings.EnableEraProgression)
                {
                    EvaluateKingdomEras(year);
                }

                if (Settings.EnableAutoSnapshots)
                {
                    int interval = Math.Max(1, Settings.SnapshotIntervalYears);
                    if (_lastSnapshotYear < 0 || year >= _lastSnapshotYear + interval)
                    {
                        RecordSnapshot(stats);
                        _lastSnapshotYear = year;
                    }
                }
            }
            catch (Exception e)
            {
                float now = Time.unscaledTime;
                if (now - _lastUpdateWarnTime >= 30f)
                {
                    _lastUpdateWarnTime = now;
                    Debug.LogWarning($"[EraChronicle] Update tick exception: {e.Message}");
                }
            }
        }

        private void TrackWorld(MapStats stats, int year)
        {
            string name = stats.name ?? "";
            bool otherWorld = !ReferenceEquals(stats, _trackedStats)
                || name != _trackedWorldName
                || (_lastSeenYear != int.MinValue && year < _lastSeenYear);
            if (otherWorld)
            {
                _trackedStats = stats;
                _trackedWorldName = name;
                _kingdomEraTier.Clear();
                _recentEvents.Clear();
                _lastSnapshotYear = -1;
                _seedErasSilently = true;
                LegendsSystem.ResetWorld();
                ChronicleStore.IdentifyWorld(stats);
            }
            _lastSeenYear = year;
        }

        private static int ComputeEraTier(Kingdom k)
        {
            int pop = k.getPopulationPeople();
            int cities = k.cities != null ? k.cities.Count : 0;
            if (pop >= 800 && cities >= 8) return 4;
            if (pop >= 400 && cities >= 5) return 3;
            if (pop >= 160 && cities >= 3) return 2;
            if (pop >= 60 && cities >= 2) return 1;
            return 0;
        }

        private void EvaluateKingdomEras(int year)
        {
            var world = MapBox.instance;
            if (world?.kingdoms == null) return;

            bool seeding = _seedErasSilently;
            _seedErasSilently = false;
            var kingdoms = new List<Kingdom>(world.kingdoms);
            var alive = new HashSet<long>();
            for (int i = 0; i < kingdoms.Count; i++)
            {
                Kingdom k = kingdoms[i];
                if (k == null || !k.isCiv() || !k.isAlive()) continue;
                alive.Add(k.id);

                int tier = ComputeEraTier(k);
                if (seeding)
                {
                    _kingdomEraTier[k.id] = tier;
                    continue;
                }
                _kingdomEraTier.TryGetValue(k.id, out int prevTier);
                if (tier > prevTier)
                {
                    _kingdomEraTier[k.id] = tier;
                    string eraName = EraNames[Math.Min(tier, EraNames.Length - 1)];
                    string ev = $"Year {year}: {k.name} entered the {eraName}!";
                    _recentEvents.Add(ev);
                    if (_recentEvents.Count > 24) _recentEvents.RemoveAt(0);
                    GrantEraMilestoneBonus(k, tier);
                    Debug.Log($"[EraChronicle] {ev}");
                }
            }

            // Fallen kingdoms leave the table, so it doesn't grow with every kingdom a long world ever had
            if (_kingdomEraTier.Count > alive.Count + 64)
            {
                var gone = new List<long>();
                foreach (long id in _kingdomEraTier.Keys)
                {
                    if (!alive.Contains(id)) gone.Add(id);
                }
                for (int i = 0; i < gone.Count; i++) _kingdomEraTier.Remove(gone[i]);
            }
        }

        private static void GrantEraMilestoneBonus(Kingdom k, int tier)
        {
            var traits = AssetManager.traits;
            // Reward the ruling king and active army soldiers on era advancement
            if (k.king != null && k.king.isAlive())
            {
                k.king.restoreHealthPercent(1f);
                if (tier >= 2 && traits != null && traits.has("wise")) k.king.addTrait("wise");
                if (tier >= 4 && traits != null && traits.has("blessed")) k.king.addTrait("blessed");
            }

            // Only this kingdom's own units (copying every unit in the world for this got slow on big worlds)
            var own = k.getUnits();
            if (own == null) return;
            var members = new List<Actor>(own);
            int buffed = 0;
            for (int i = 0; i < members.Count && buffed < 30; i++)
            {
                Actor u = members[i];
                if (u != null && u.isAlive() && u.army != null)
                {
                    u.restoreHealthPercent(0.5f);
                    if (tier >= 3 && traits != null && traits.has("veteran")) u.addTrait("veteran");
                    buffed++;
                }
            }
        }

        public void RecordSnapshot(MapStats stats)
        {
            var world = MapBox.instance;
            if (world == null || stats == null || stats.history_current_year < 0) return;

            // the snapshot button can run before the first poll after a load has picked the chronicle
            if (ChronicleStore.CurrentPath == null || !ReferenceEquals(stats, _trackedStats)) TrackWorld(stats, stats.history_current_year);
            if (ChronicleStore.CurrentPath == null) return;

            // Gather plain C# snapshot DTOs on the main thread, then offload JSON merge & disk I/O to a worker core
            var entry = new ChronicleEntry
            {
                Year = stats.history_current_year,
                WorldTime = stats.world_time,
                WorldAge = stats.world_age_id ?? "",
                TotalPopulation = world.units?.units_only_alive?.Count ?? 0,
                Events = new List<string>(_recentEvents)
            };
            _recentEvents.Clear();

            if (world.kingdoms != null)
            {
                var kingdoms = new List<Kingdom>(world.kingdoms);
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    Kingdom k = kingdoms[i];
                    if (k == null || !k.isCiv() || !k.isAlive()) continue;
                    int tier = _kingdomEraTier.TryGetValue(k.id, out int t) ? t : ComputeEraTier(k);
                    entry.Kingdoms.Add(new KingdomSnapshot
                    {
                        Id = k.id,
                        Name = k.name,
                        Era = EraNames[Math.Min(tier, EraNames.Length - 1)],
                        Population = k.getPopulationPeople(),
                        Cities = k.cities != null ? k.cities.Count : 0,
                        King = k.king != null && k.king.isAlive() ? k.king.getName() : ""
                    });
                }
            }

            if (world.wars != null)
            {
                var activeWars = world.wars.getActiveWars();
                if (activeWars != null)
                {
                    var wars = new List<War>(activeWars);
                    for (int i = 0; i < wars.Count; i++)
                    {
                        War w = wars[i];
                        if (w == null) continue;
                        entry.ActiveWars.Add(new WarSnapshot
                        {
                            Id = w.id,
                            Name = w.name,
                            TotalDeaths = w.getDeadAttackers() + w.getDeadDefenders()
                        });
                    }
                }
            }

            ChronicleStore.EnqueueSnapshot(entry, stats, Settings.MaxLegends);
        }

        /// <summary>
        /// For other mods: add a line to the current world's Hall of Legends (ApexFactions uses it for
        /// dragon protectors). Found by reflection, so nobody needs EraChronicle to load. Main thread.
        /// </summary>
        public static void RecordLegendEvent(string kind, string name, string species, string kingdom, string text)
        {
            try { LegendsSystem.RecordExternal(kind, name, species, kingdom, text); } catch { }
        }

        // ---------- Hall of Legends viewer ----------

        private bool _showLegends;
        private Rect _legendsRect = new Rect(700, 110, 440, 500);
        private Vector2 _legendsScroll;
        private string _legendsFilter = "all";
        private volatile List<LegendEntry> _legends;
        private float _legendsAskedAt = -99f;
        private int _legendsBusy;

        private static readonly (string id, string label)[] LegendFilters = { ("all", "All"), ("hero", "Heroes"), ("kingdom", "Kingdoms"), ("great_war", "Great wars"), ("other", "Other") };

        public void ToggleLegends()
        {
            _showLegends = !_showLegends;
            if (_showLegends) RefreshLegends();
            SyncPanelRunner();
        }

        private void RefreshLegends()
        {
            if (System.Threading.Interlocked.CompareExchange(ref _legendsBusy, 1, 0) != 0) return;
            _legendsAskedAt = Time.unscaledTime;
            string path = ChronicleStore.CurrentPath;
            Task.Run(() =>
            {
                try { _legends = ChronicleStore.ReadLegends(path); }
                finally { System.Threading.Interlocked.Exchange(ref _legendsBusy, 0); }
            });
        }

        private static bool Matches(LegendEntry l, string filter)
        {
            string k = l.Kind ?? "";
            switch (filter)
            {
                case "all": return true;
                case "hero": return k.StartsWith("hero");
                case "kingdom": return k.StartsWith("kingdom");
                case "great_war": return k == "great_war";
                default: return !k.StartsWith("hero") && !k.StartsWith("kingdom") && k != "great_war";
            }
        }

        private void DrawLegends(int id)
        {
            GameUiStyle.DrawCloseButton(_legendsRect, () => { _showLegends = false; SyncPanelRunner(); });
            var list = _legends;
            int total = list?.Count ?? 0;
            GameUiStyle.Label(ChronicleStore.CurrentPath == null ? "Load a world to see its legends." : $"{total} legend{(total == 1 ? "" : "s")} in this world, newest first",
                "Hall of Legends|Heroes who rose and fell, kingdoms founded and fallen, great wars and other mods' moments, from this world's chronicle. WorldBox Studio's History page shows them with charts and maps.", isHeader: true);
            GUILayout.BeginHorizontal();
            foreach (var (fid, label) in LegendFilters)
            {
                if (GameUiStyle.ToggleButton(label, _legendsFilter == fid, "Show|Only this kind of legend.")) { _legendsFilter = fid; _legendsScroll = Vector2.zero; }
            }
            GUILayout.EndHorizontal();
            _legendsScroll = GUILayout.BeginScrollView(_legendsScroll, GUILayout.Height(_legendsRect.height - 110));
            int shown = 0;
            if (list != null)
            {
                foreach (var l in list)
                {
                    if (!Matches(l, _legendsFilter)) continue;
                    if (++shown > 300) { GameUiStyle.Subtle("… older legends are in WorldBox Studio's History page."); break; }
                    GameUiStyle.Subtle($"Year {l.Year}: {l.Text}");
                }
            }
            if (shown == 0) GameUiStyle.Subtle(_legendsBusy == 1 && list == null ? "Reading the chronicle…" : "Nothing here yet.");
            GUILayout.EndScrollView();
            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }

        private void DrawPanelGui()
        {
            if ((!_showHud && !_showLegends) || Settings == null) return;
            GameUiStyle.BeginFrame();
            if (_showHud) _windowRect = GameUiStyle.Window(941207, _windowRect, DrawHud, "EraChronicle", GameUiStyle.WindowStyle);
            if (_showLegends)
            {
                if (Time.unscaledTime - _legendsAskedAt > 10f) RefreshLegends();
                _legendsRect = GameUiStyle.Window(941218, _legendsRect, DrawLegends, "Hall of Legends", GameUiStyle.WindowStyle);
            }
            GameUiStyle.DrawTooltip(949006);
        }

        private void DrawHud(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            var stats = GetMapStats();
            int year = stats != null ? stats.history_current_year : 0;

            GameUiStyle.Label($"Year {year}  |  Tracked Kingdoms: {_kingdomEraTier.Count}", "Chronicle Status|Current world year and how many kingdoms have unlocked era milestones so far.", isHeader: true);
            GameUiStyle.Label($"Last Snapshot Year: {(_lastSnapshotYear < 0 ? "None" : _lastSnapshotYear.ToString())}", "Snapshot History|Most recent year saved to JSON for population and war charts in WorldBox Studio.");
            GameUiStyle.Subtle(ChronicleStore.CurrentPath != null ? $"Chronicle: {Path.GetFileName(ChronicleStore.CurrentPath)}" : "Chronicle: (load a world)");
            GUILayout.Space(6);

            if (GameUiStyle.ToggleButton(
                $"Era Progression: {(Settings.EnableEraProgression ? "ON" : "OFF")}",
                Settings.EnableEraProgression,
                "5-Tier Kingdom Eras|Advances kingdoms from Dawn Age up to High Hegemony based on population and cities, granting kings and soldiers milestone traits."))
            {
                Settings.EnableEraProgression = !Settings.EnableEraProgression;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Auto Snapshots (every {Settings.SnapshotIntervalYears}y): {(Settings.EnableAutoSnapshots ? "ON" : "OFF")}",
                Settings.EnableAutoSnapshots,
                "Automated World Chronicle|Periodically writes kingdom populations, eras, and war casualties to JSON files readable in WorldBox Studio."))
            {
                Settings.EnableAutoSnapshots = !Settings.EnableAutoSnapshots;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.ToggleButton(
                $"Hall of Legends: {(Settings.EnableLegends ? "ON" : "OFF")}",
                Settings.EnableLegends,
                "Hall of Legends|Writes heroes who rise and fall, kingdoms founded and fallen, and great wars into this world's chronicle, for the History view in WorldBox Studio."))
            {
                Settings.EnableLegends = !Settings.EnableLegends;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.Button(
                "Record Chronicle Snapshot Now",
                "Save Snapshot Immediately|Captures a fresh history entry for the current year and saves it to the mod's chronicles folder (in WorldBox's data folder, under mods_config).") && stats != null)
            {
                RecordSnapshot(stats);
                _lastSnapshotYear = year;
            }

            if (GameUiStyle.ToggleButton(
                _showLegends ? "Hall of Legends: open" : "Open the Hall of Legends",
                _showLegends,
                "Hall of Legends|A window with this world's legends: heroes, kingdoms founded and fallen, great wars and other mods' moments, newest first."))
            {
                ToggleLegends();
            }

            GUILayout.Space(6);
            GameUiStyle.Label("Recent Milestones:", "Recent Era Events|Latest kingdoms to ascend to a higher historical era.", isHeader: true);
            int shown = 0;
            for (int i = _recentEvents.Count - 1; i >= 0 && shown < 4; i--, shown++)
            {
                GameUiStyle.Subtle("• " + _recentEvents[i]);
            }

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }
}
