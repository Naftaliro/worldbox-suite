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
        public bool EnableEraProgression = true;
        public bool EnableAutoSnapshots = true;
        public int SnapshotIntervalYears = 5;
        public KeyCode ChronicleHudKey = KeyCode.F7;

        public static EraChronicleConfig LoadOrCreate(string modFolder)
        {
            string path = Path.Combine(modFolder, "erachronicle_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<EraChronicleConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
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
                    Path.Combine(modFolder, "erachronicle_config.json"),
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
        public List<ChronicleEntry> Entries = new List<ChronicleEntry>();
    }

    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static EraChronicleConfig Settings { get; private set; }

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static readonly object ChronicleWriteLock = new object();

        // A chronicle keeps at most this many entries. Past that the older half is thinned (every other
        // entry dropped), so a world run for thousands of years keeps its whole timeline at a coarser
        // grain instead of a file that grows, and is rewritten, forever.
        private const int MaxChronicleEntries = 720;

        // Entries wait here for the one background writer; it takes them all at once, so a slow disk
        // never stacks up one write task per snapshot
        private static readonly List<(string dir, string path, string world, ChronicleEntry entry)> PendingWrites =
            new List<(string, string, string, ChronicleEntry)>();
        private static bool _writerRunning = false;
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
        private Rect _windowRect = new Rect(360, 320, 330, 315);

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

            _chroniclesDir = Path.Combine(_declare.FolderPath, "chronicles");
            Directory.CreateDirectory(_chroniclesDir);

            Debug.Log($"[EraChronicle] Loaded v{_declare.Version} (chronicles={_chroniclesDir})");
        }

        public void OnUnload()
        {
            Debug.Log("[EraChronicle] Unloaded.");
        }

        public void ToggleHud()
        {
            _showHud = !_showHud;
            if (_panelRunner != null) _panelRunner.enabled = _showHud;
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

            string worldName = string.IsNullOrEmpty(stats.name) ? "Untitled_World" : stats.name;
            string safeName = SanitizeFileName(worldName);
            string chroniclesDir = _chroniclesDir;
            string filePath = Path.Combine(chroniclesDir, $"{safeName}_chronicle.json");

            // Gather plain C# snapshot DTOs on the main thread, then offload JSON merge & disk I/O to a worker core
            var entry = new ChronicleEntry
            {
                Year = stats.history_current_year,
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

            lock (ChronicleWriteLock)
            {
                PendingWrites.Add((chroniclesDir, filePath, worldName, entry));
                if (_writerRunning) return;
                _writerRunning = true;
            }
            Task.Run(DrainPendingWrites);
        }

        private static void DrainPendingWrites()
        {
            while (true)
            {
                List<(string dir, string path, string world, ChronicleEntry entry)> batch;
                lock (ChronicleWriteLock)
                {
                    if (PendingWrites.Count == 0)
                    {
                        _writerRunning = false;
                        return;
                    }
                    batch = new List<(string, string, string, ChronicleEntry)>(PendingWrites);
                    PendingWrites.Clear();
                }

                // One read and one write per chronicle file, however many entries piled up
                var byFile = new Dictionary<string, List<(string dir, string path, string world, ChronicleEntry entry)>>();
                foreach (var item in batch)
                {
                    if (!byFile.TryGetValue(item.path, out var list)) byFile[item.path] = list = new List<(string, string, string, ChronicleEntry)>();
                    list.Add(item);
                }
                foreach (var kv in byFile)
                {
                    WriteChronicleEntries(kv.Value);
                }
            }
        }

        private static void WriteChronicleEntries(List<(string dir, string path, string world, ChronicleEntry entry)> items)
        {
            string chroniclesDir = items[0].dir;
            string filePath = items[0].path;
            try
            {
                Directory.CreateDirectory(chroniclesDir);
                WorldChronicleFile doc = null;
                if (File.Exists(filePath))
                {
                    try
                    {
                        doc = JsonConvert.DeserializeObject<WorldChronicleFile>(File.ReadAllText(filePath));
                    }
                    catch
                    {
                        // Don't overwrite history that can't be read: keep it next to the new file
                        try { File.Move(filePath, filePath + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}"); } catch { }
                    }
                }
                if (doc == null) doc = new WorldChronicleFile();
                if (doc.Entries == null) doc.Entries = new List<ChronicleEntry>();

                foreach (var item in items)
                {
                    doc.WorldName = item.world;
                    doc.Entries.Add(item.entry);
                }
                ThinOldEntries(doc.Entries);

                // Temp file + swap, so quitting mid-write can't leave a half-written chronicle
                string tmp = filePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(doc, Formatting.None));
                if (!File.Exists(filePath))
                {
                    File.Move(tmp, filePath);
                }
                else
                {
                    try { File.Replace(tmp, filePath, null); }
                    catch
                    {
                        File.Copy(tmp, filePath, true);
                        File.Delete(tmp);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Failed to write chronicle: {e.Message}");
            }
        }

        private static void ThinOldEntries(List<ChronicleEntry> entries)
        {
            if (entries.Count <= MaxChronicleEntries) return;
            // Keep the newest half as is; in the older half keep every other entry
            int keepRecent = MaxChronicleEntries / 2;
            int olderCount = entries.Count - keepRecent;
            var thinned = new List<ChronicleEntry>(MaxChronicleEntries);
            for (int i = 0; i < olderCount; i += 2) thinned.Add(entries[i]);
            for (int i = olderCount; i < entries.Count; i++) thinned.Add(entries[i]);
            entries.Clear();
            entries.AddRange(thinned);
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name.Replace(' ', '_');
        }

        private void DrawPanelGui()
        {
            if (!_showHud || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GUI.Window(941207, _windowRect, DrawHud, "EraChronicle (F7)", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949006);
        }

        private void DrawHud(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            var stats = GetMapStats();
            int year = stats != null ? stats.history_current_year : 0;

            GameUiStyle.Label($"Year {year}  |  Tracked Kingdoms: {_kingdomEraTier.Count}", "Chronicle Status|Current world year and how many kingdoms have unlocked era milestones so far.", isHeader: true);
            GameUiStyle.Label($"Last Snapshot Year: {(_lastSnapshotYear < 0 ? "None" : _lastSnapshotYear.ToString())}", "Snapshot History|Most recent year saved to JSON for population and war charts in WorldBox Studio.");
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

            if (GameUiStyle.Button(
                "Record Chronicle Snapshot Now",
                "Save Snapshot Immediately|Captures a fresh history entry for the current year and saves it to EraChronicle/chronicles/.") && stats != null)
            {
                RecordSnapshot(stats);
                _lastSnapshotYear = year;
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
