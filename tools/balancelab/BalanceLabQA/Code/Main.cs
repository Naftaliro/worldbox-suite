// Balance Lab harness mod. The lab driver (tools/balancelab) copies this folder into the game's
// Mods/ for the length of one session and removes it afterwards. It never writes a save slot:
// worlds are loaded from copies by path, autosaves are blocked, and the game quits when done.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using NeoModLoader.api;
using Newtonsoft.Json;
using UnityEngine;

namespace BalanceLabQA
{
    public class SeedGroup
    {
        public string asset = "human";
        public int groups = 1;
        public int count = 10;
        public bool found = true; // make the first unit build a city right away
    }

    public class LabRun
    {
        public string name = "";
        public string folder = "";
        public float seconds = 600f;   // real seconds of simulation (after loading)
        public int years = 0;          // stop early once this many game years passed (0 = off)
        public string speed = "x40";
        public List<SeedGroup> seed = new List<SeedGroup>();
        public bool seedWardens = false;
        public int ignite = 0;             // fire stress: random burnable tiles set alight every igniteSeconds
        public float igniteSeconds = 10f;
    }

    public class LabRequest
    {
        public string label = "";
        public float sampleSeconds = 20f;
        public bool quitWhenDone = true;
        public List<LabRun> runs = new List<LabRun>();
    }

    public class Main : MonoBehaviour, IMod
    {
        private ModDeclare _declare;
        private GameObject _go;
        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _go;
        public string GetUrl() => "";
        public static int AutosavesBlocked;

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            _declare = pModDecl;
            _go = pGameObject;
            try
            {
                new Harmony("dev.3hz.worldbox.balancelabqa").Patch(
                    AccessTools.Method(typeof(AutoSaveManager), "autoSave"),
                    prefix: new HarmonyMethod(typeof(Main), nameof(NoAutoSave)));
                Debug.Log("[BalanceLabQA] autosaves blocked");
            }
            catch (Exception e) { Debug.LogError("[BalanceLabQA] could not block autosaves: " + e); }
            pGameObject.AddComponent<Runner>().Folder = pModDecl.FolderPath;
        }

        public static bool NoAutoSave() { AutosavesBlocked++; return false; }
    }

    internal class WarRecord
    {
        public long id;
        public string name, attacker, defender, attacker_species, defender_species;
        public int start_year, end_year = -1;
        public string winner = "";
        public bool total_war;
        public int deaths;
        public bool warden_involved, creature_involved;
        [JsonIgnore] public War war;
    }

    internal class KingdomRecord
    {
        public long id;
        public string name, species;
        public int born_year, died_year = -1, peak_population, peak_cities;
        public bool warden;
    }

    public class Runner : MonoBehaviour
    {
        public string Folder;
        private LabRequest _req;
        private int _idx = -1, _state, _startYear, _frames;
        private float _timer, _sampleTimer, _worst, _frameSum;
        private bool _loaded;
        private StreamWriter _csv;
        private readonly Dictionary<string, object> _result = new Dictionary<string, object>();
        private readonly List<string> _errors = new List<string>();
        private readonly List<Dictionary<string, object>> _runs = new List<Dictionary<string, object>>();
        private Dictionary<string, object> _run;
        private readonly Dictionary<long, WarRecord> _wars = new Dictionary<long, WarRecord>();
        private readonly Dictionary<long, KingdomRecord> _kingdoms = new Dictionary<long, KingdomRecord>();
        private List<Dictionary<string, object>> _samples;

        public static readonly HashSet<string> ClassicSpecies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "human", "elf", "orc", "dwarf" };
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        void Start()
        {
            Application.logMessageReceivedThreaded += OnLog;
            MapBox.on_world_loaded = (Action)Delegate.Combine(MapBox.on_world_loaded, new Action(() => { _loaded = true; }));
            try
            {
                string p = Path.Combine(Folder, "lab_request.json");
                _req = File.Exists(p) ? JsonConvert.DeserializeObject<LabRequest>(File.ReadAllText(p)) : null;
            }
            catch (Exception e) { Debug.LogError("[BalanceLabQA] bad request: " + e); }
            if (_req == null || _req.runs == null || _req.runs.Count == 0) { _state = 9; return; }
            _result["label"] = _req.label;
            _result["runs"] = _runs;
            _result["errors"] = _errors;
            _result["started"] = DateTime.Now.ToString("o");
            Flush();
        }

        private void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            lock (_errors)
            {
                if (_errors.Count < 400) _errors.Add(DateTime.Now.ToString("HH:mm:ss ") + condition + " | " + (stackTrace ?? "").Split('\n').FirstOrDefault());
            }
        }

        private void Flush()
        {
            try
            {
                string json;
                lock (_errors) { json = JsonConvert.SerializeObject(_result, Formatting.Indented); }
                string tmp = Path.Combine(Folder, "lab_result.tmp"), dst = Path.Combine(Folder, "lab_result.json");
                File.WriteAllText(tmp, json);
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(tmp, dst);
            }
            catch { }
        }

        void Update()
        {
            if (_state == 9) return;
            float dt = Time.unscaledDeltaTime;
            _timer += dt;
            try { Step(dt); }
            catch (Exception e) { _result["harness_error"] = e.ToString(); Finish(); }
        }

        private void Step(float dt)
        {
            switch (_state)
            {
                case 0: // wait for the main menu world
                    if (Config.game_loaded && MapBox.instance != null && !SmoothLoader.isLoading() && _timer > 8f) { _state = 1; _timer = 0f; }
                    break;
                case 1: // load the next world copy by path
                    _idx++;
                    if (_idx >= _req.runs.Count) { Finish(); return; }
                    var r = _req.runs[_idx];
                    _run = new Dictionary<string, object> { { "name", r.name }, { "folder", r.folder } };
                    _runs.Add(_run);
                    _wars.Clear(); _kingdoms.Clear();
                    _samples = new List<Dictionary<string, object>>();
                    _run["samples"] = _samples;
                    _loaded = false;
                    SaveManager.setCurrentPath(r.folder);
                    MapBox.instance.save_manager.startLoadSlot();
                    _state = 2; _timer = 0f;
                    break;
                case 2: // wait for it to finish loading, then seed and start the clock
                    if (_timer > 1f && !SmoothLoader.isLoading() && !SaveManager.isLoadingSaveAnimationActive() && (_loaded || _timer > 300f))
                    {
                        var run = _req.runs[_idx];
                        _run["load_seconds"] = Math.Round(_timer, 1);
                        try { Seed(run); } catch (Exception e) { _run["seed_error"] = e.ToString(); }
                        string speed = AssetManager.time_scales.has(run.speed) ? run.speed : "x40";
                        Config.paused = false;
                        Config.setWorldSpeed(speed, true);
                        _run["speed"] = speed;
                        _startYear = MapBox.instance.map_stats.history_current_year;
                        _run["start_year"] = _startYear;
                        OpenCsv(run.name);
                        _state = 3; _timer = 0f; _sampleTimer = 0f; _igniteTimer = 0f; _worst = 0f; _frameSum = 0f; _frames = 0;
                        Sample();
                    }
                    else if (_timer > 600f) { _run["error"] = "load timeout"; _state = 1; }
                    break;
                case 3: // run and sample
                    if (Config.paused) Config.paused = false;
                    _worst = Mathf.Max(_worst, dt); _frameSum += dt; _frames++;
                    _sampleTimer += dt;
                    var cur = _req.runs[_idx];
                    if (cur.ignite > 0)
                    {
                        _igniteTimer += dt;
                        if (_igniteTimer >= Math.Max(1f, cur.igniteSeconds)) { _igniteTimer = 0f; Ignite(cur.ignite); }
                    }
                    if (_sampleTimer >= _req.sampleSeconds) { _sampleTimer = 0f; Sample(); Flush(); }
                    int yearsPassed = MapBox.instance.map_stats.history_current_year - _startYear;
                    if (_timer > cur.seconds || (cur.years > 0 && yearsPassed >= cur.years))
                    {
                        Sample();
                        CloseRun();
                        _state = 1; _timer = 0f;
                        Flush();
                    }
                    break;
            }
        }

        // ---------- fire stress ----------

        private float _igniteTimer;
        public static int Ignited;
        private static readonly MethodInfo StartFire = typeof(WorldTile).GetMethod("startFire", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private readonly System.Random _fireRng = new System.Random(1206560);

        // Lightning-strike style: forced fires on random burnable land, so the same load hits every
        // run; whether it spreads is up to the game (and CoreScale's fire budget)
        private void Ignite(int count)
        {
            var world = MapBox.instance;
            if (world == null || StartFire == null || MapBox.width <= 0) return;
            int done = 0;
            for (int tries = 0; tries < count * 20 && done < count; tries++)
            {
                WorldTile t = world.GetTile(_fireRng.Next(MapBox.width), _fireRng.Next(MapBox.height));
                if (t?.Type == null || !t.Type.burnable || t.Type.liquid) continue;
                try { if ((bool)StartFire.Invoke(t, new object[] { true })) done++; } catch { }
            }
            Ignited += done;
        }

        // ---------- seeding a fresh world ----------

        private void Seed(LabRun run)
        {
            if ((run.seed == null || run.seed.Count == 0) && !run.seedWardens) return;
            var world = MapBox.instance;
            int needed = (run.seed?.Sum(g => Math.Max(1, g.groups)) ?? 0) + (run.seedWardens ? 1 : 0);
            var sites = FindSites(needed);
            int si = 0;
            var seeded = new List<string>();
            var rng = new System.Random(1206560);
            sites = sites.OrderBy(_ => rng.Next()).ToList();
            foreach (var g in run.seed ?? new List<SeedGroup>())
            {
                for (int gi = 0; gi < Math.Max(1, g.groups) && si < sites.Count; gi++, si++)
                {
                    var site = sites[si];
                    var units = new List<Actor>();
                    for (int n = 0; n < Math.Max(1, g.count); n++)
                    {
                        WorldTile t = world.GetTile(site.x + (n % 4) - 1, site.y + ((n / 4) % 4) - 1) ?? site;
                        if (t.Type == null || t.Type.liquid || !t.Type.ground) t = site;
                        Actor u = world.units.spawnNewUnit(g.asset, t);
                        if (u != null) units.Add(u);
                    }
                    bool founded = false;
                    if (g.found && units.Count > 0)
                    {
                        try { founded = units[0].buildCityAndStartCivilization(); } catch { }
                    }
                    seeded.Add($"{g.asset} x{units.Count} at {site.x},{site.y}{(founded ? " (city)" : "")}");
                }
            }
            if (run.seedWardens && si < sites.Count)
            {
                object n = CallStatic("ApexFactions.WardenSystem", "SpawnWardenColonyAtTile", sites[si]);
                seeded.Add($"warden colony at {sites[si].x},{sites[si].y}: {n}");
            }
            _run["seeded"] = seeded;
        }

        private static List<WorldTile> FindSites(int needed)
        {
            var world = MapBox.instance;
            var sites = new List<WorldTile>();
            int area = MapBox.width * MapBox.height;
            int step = Math.Max(24, (int)Math.Sqrt(area / Math.Max(1, needed * 3)));
            for (int y = 16; y < MapBox.height - 16; y += step)
                for (int x = 16; x < MapBox.width - 16; x += step)
                {
                    WorldTile t = world.GetTile(x, y);
                    if (t == null || t.Type == null || t.Type.liquid || !t.Type.ground) continue;
                    if (t.zone == null || t.zone.hasCity() || !t.zone.isGoodForNewCity()) continue;
                    sites.Add(t);
                }
            return sites;
        }

        // ---------- sampling ----------

        private void OpenCsv(string name)
        {
            _csv?.Dispose();
            string safe = new string((name ?? "run").Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            string path = Path.Combine(Folder, $"lab_{safe}.csv");
            _csv = new StreamWriter(path, false, new UTF8Encoding(false));
            _csv.WriteLine(string.Join(",", Columns));
            _run["csv"] = path;
        }

        private static readonly string[] Columns =
        {
            "t_s", "year", "units", "civ_units", "wild_units", "fps_avg", "frame_worst_ms", "speed",
            "kingdoms", "kingdoms_classic", "kingdoms_creature", "kingdoms_warden", "creature_pop_share",
            "top_kingdom_share", "top_kingdom", "top_species",
            "active_wars", "wars_started", "wars_ended", "alliances",
            "spies_dispatched", "spies_caught", "coups", "peaceful_takeovers",
            "living_founded", "ma_tier0", "ma_tier1", "ma_tier2", "ma_tier3", "ma_vehicles",
            "era1", "era2", "era3", "era4", "era5", "governments", "guard_removed", "capacity_blocked",
            "alien_threat", "alien_invaders", "wild_top",
            "fires", "burned_tiles", "fire_elementals", "fire_elementals_wild", "fire_budget", "fire_sputtered", "fire_rains",
            "flamewarden_kingdoms", "flamewardens_trained", "white_mage_bands", "white_mages_alive", "chill_hits",
        };

        private static readonly FieldInfo FireTilesField = typeof(WorldBehaviourActionFire).GetField("_tiles", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);

        // burning tiles from the game's own set (WorldBehaviourActionFire), burned (cooling) tiles from its other set
        private static int CountFires()
        {
            try { return FireTilesField?.GetValue(null) is ICollection<WorldTile> set ? set.Count : -1; }
            catch { return -1; }
        }

        private static int CountBurned()
        {
            try { return WorldBehaviourActionBurnedTiles.countBurnedTiles(); }
            catch { return -1; }
        }

        private void Sample()
        {
            var world = MapBox.instance;
            if (world == null) return;
            int year = world.map_stats.history_current_year;
            var units = world.units.units_only_alive;
            int civUnits = 0, wildUnits = 0, vehicles = 0, fireEl = 0, fireElWild = 0;
            var wildBySpecies = new Dictionary<string, int>();
            foreach (var a in units)
            {
                if (a?.asset == null) continue;
                if (a.asset.id != null && a.asset.id.StartsWith("fire_elemental"))
                {
                    fireEl++;
                    if (a.kingdom == null || !a.kingdom.isCiv()) fireElWild++;
                }
                if (a.kingdom != null && a.kingdom.isCiv()) civUnits++;
                else if (!a.asset.is_boat)
                {
                    wildUnits++;
                    wildBySpecies[a.asset.id] = (wildBySpecies.TryGetValue(a.asset.id, out int wn) ? wn : 0) + 1;
                }
                if (a.asset.id != null && a.asset.id.StartsWith("modern_")) vehicles++;
            }

            // kingdoms
            int kCount = 0, kClassic = 0, kCreature = 0, kWarden = 0, totalPop = 0, creaturePop = 0, topPop = 0;
            string topName = "";
            var speciesKingdoms = new Dictionary<string, int>();
            var speciesPop = new Dictionary<string, int>();
            var eras = new int[6];
            var govs = new Dictionary<string, int>();
            var tiers = new int[4];
            var alive = new HashSet<long>();
            foreach (Kingdom k in world.kingdoms.ToList())
            {
                if (k == null || !k.isAlive() || !k.isCiv()) continue;
                alive.Add(k.id);
                kCount++;
                string sp = Species(k);
                bool warden = IsWarden(k);
                int pop = k.getPopulationPeople();
                int cities = k.countCities();
                totalPop += pop;
                if (warden) kWarden++;
                else if (ClassicSpecies.Contains(sp)) kClassic++;
                else { kCreature++; creaturePop += pop; }
                speciesKingdoms[sp] = (speciesKingdoms.TryGetValue(sp, out int c) ? c : 0) + 1;
                speciesPop[sp] = (speciesPop.TryGetValue(sp, out int p) ? p : 0) + pop;
                if (pop > topPop) { topPop = pop; topName = $"{k.name} ({sp})"; }
                int era = EraTier(k);
                if (era >= 0 && era < 5) eras[era + 1]++;
                string gov = Government(k);
                if (gov != null) govs[gov] = (govs.TryGetValue(gov, out int gc) ? gc : 0) + 1;
                int tier = ModernTier(k);
                if (tier >= 0 && tier < 4) tiers[tier]++;
                if (!_kingdoms.TryGetValue(k.id, out var kr))
                {
                    kr = new KingdomRecord { id = k.id, name = k.name, species = sp, born_year = year, warden = warden };
                    _kingdoms[k.id] = kr;
                }
                kr.name = k.name;
                kr.warden |= warden;
                kr.peak_population = Math.Max(kr.peak_population, pop);
                kr.peak_cities = Math.Max(kr.peak_cities, cities);
            }
            foreach (var kr in _kingdoms.Values)
                if (kr.died_year < 0 && !alive.Contains(kr.id)) kr.died_year = year;

            // wars
            int active = 0;
            var seen = new HashSet<long>();
            // the game's own list of running wars (the manager also keeps finished ones for history)
            List<War> running;
            try { running = new List<War>(world.wars.getActiveWars()); }
            catch { running = world.wars.ToList().Where(x => { try { return x != null && x.isAlive(); } catch { return false; } }).ToList(); }
            foreach (War w in running)
            {
                if (w == null) continue;
                active++;
                seen.Add(w.id);
                if (!_wars.TryGetValue(w.id, out var wr))
                {
                    var att = w.main_attacker; var def = w.main_defender;
                    wr = new WarRecord
                    {
                        id = w.id, name = w.name, war = w,
                        attacker = att?.name, defender = def?.name,
                        attacker_species = att != null ? Species(att) : "", defender_species = def != null ? Species(def) : "",
                        start_year = SafeInt(() => w.getYearStarted(), year),
                        total_war = SafeBool(() => w.isTotalWar()),
                    };
                    wr.warden_involved = (att != null && IsWarden(att)) || (def != null && IsWarden(def));
                    wr.creature_involved = !ClassicSpecies.Contains(wr.attacker_species ?? "") || !ClassicSpecies.Contains(wr.defender_species ?? "");
                    _wars[w.id] = wr;
                }
                wr.deaths = SafeInt(() => w.data.dead_attackers + w.data.dead_defenders, wr.deaths);
            }
            int ended = 0;
            foreach (var wr in _wars.Values)
            {
                if (wr.end_year < 0 && !seen.Contains(wr.id))
                {
                    wr.end_year = year;
                    try { wr.winner = wr.war?.data != null ? wr.war.data.winner.ToString() : ""; } catch { }
                    wr.war = null;
                }
                if (wr.end_year >= 0) ended++;
            }

            float avgFps = _frames > 0 ? _frames / Mathf.Max(0.001f, _frameSum) : 0f;
            var topSpecies = string.Join(" ", speciesPop.OrderByDescending(kv => kv.Value).Take(6).Select(kv => $"{kv.Key}={kv.Value}"));
            var row = new List<string>
            {
                Math.Round(_timer).ToString(Inv), year.ToString(Inv), units.Count.ToString(Inv), civUnits.ToString(Inv), wildUnits.ToString(Inv),
                avgFps.ToString("0.0", Inv), (_worst * 1000f).ToString("0", Inv), Config.time_scale_asset?.id ?? "",
                kCount.ToString(Inv), kClassic.ToString(Inv), kCreature.ToString(Inv), kWarden.ToString(Inv),
                (totalPop > 0 ? (double)creaturePop / totalPop : 0).ToString("0.000", Inv),
                (totalPop > 0 ? (double)topPop / totalPop : 0).ToString("0.000", Inv), Csv(topName), Csv(topSpecies),
                active.ToString(Inv), _wars.Count.ToString(Inv), ended.ToString(Inv), ManagerCount(world, "alliances").ToString(Inv),
                Stat("GrandWarfare.EspionageSystem", "SpiesDispatched"), Stat("GrandWarfare.EspionageSystem", "SpiesCaught"),
                Stat("GrandWarfare.EspionageSystem", "CoupsSucceeded"), Stat("GrandWarfare.EspionageSystem", "PeacefulTakeovers"),
                Stat("ApexFactions.LivingKingdomsSystem", "TotalFounded"),
                tiers[0].ToString(Inv), tiers[1].ToString(Inv), tiers[2].ToString(Inv), tiers[3].ToString(Inv), vehicles.ToString(Inv),
                eras[1].ToString(Inv), eras[2].ToString(Inv), eras[3].ToString(Inv), eras[4].ToString(Inv), eras[5].ToString(Inv),
                Csv(string.Join(" ", govs.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"))),
                Stat("CoreScale.PopulationGuard", "TotalRemoved"), Stat("CoreScale.CarryingCapacity", "BirthsBlocked"),
                Stat("ApexFactions.AlienThreatSystem", "IsAlienThreatActive"), Stat("ApexFactions.AlienThreatSystem", "ActiveAlienUnits"),
                Csv(string.Join(" ", wildBySpecies.OrderByDescending(kv => kv.Value).Take(5).Select(kv => $"{kv.Key}={kv.Value}"))),
                CountFires().ToString(Inv), CountBurned().ToString(Inv), fireEl.ToString(Inv), fireElWild.ToString(Inv),
                Stat("CoreScale.FireBudget", "Budget"), Stat("CoreScale.FireBudget", "Sputtered"), Stat("CoreScale.FireBudget", "RainsCalled"),
                Stat("GrandWarfare.Flamewardens", "KingdomsTraining"), Stat("GrandWarfare.Flamewardens", "TotalTrained"),
                Stat("ApexFactions.WhiteMageOrder", "BandsCalled"), Stat("ApexFactions.WhiteMageOrder", "MagesAlive"),
                Stat("LivingWorld.InfernalClimate", "ChillHits"),
            };
            _csv?.WriteLine(string.Join(",", row));
            _csv?.Flush();
            _samples.Add(new Dictionary<string, object>
            {
                { "t", Math.Round(_timer) }, { "year", year },
                { "species_kingdoms", new Dictionary<string, int>(speciesKingdoms) },
                { "species_population", new Dictionary<string, int>(speciesPop) },
            });
            _worst = 0f; _frameSum = 0f; _frames = 0;
        }

        private void CloseRun()
        {
            _csv?.Dispose(); _csv = null;
            var world = MapBox.instance;
            _run["end_year"] = world?.map_stats.history_current_year ?? -1;
            _run["wars"] = _wars.Values.OrderBy(w => w.start_year).ToList();
            _run["kingdoms"] = _kingdoms.Values.OrderBy(k => k.born_year).ToList();
            var counters = new Dictionary<string, string>();
            foreach (var (type, member) in new[]
            {
                ("GrandWarfare.EspionageSystem", "SpiesDispatched"), ("GrandWarfare.EspionageSystem", "SpiesCaught"),
                ("GrandWarfare.EspionageSystem", "CoupsSucceeded"), ("GrandWarfare.EspionageSystem", "PeacefulTakeovers"),
                ("GrandWarfare.GeopoliticsAndTradeSystem", "TotalShipments"), ("GrandWarfare.Main", "ShipsSunk"),
                ("GrandWarfare.Main", "NavalVolleysFired"), ("ApexFactions.LivingKingdomsSystem", "TotalFounded"),
                ("ApexFactions.LivingKingdomsSystem", "TotalMustered"), ("ApexFactions.AlienThreatSystem", "TotalAliensSlain"),
                ("ModernAge.GeopoliticsAndTradeSystem", "VehiclesDeployed"), ("ModernAge.GeopoliticsAndTradeSystem", "RadarSamShots"),
                ("ModernAge.ModernCombatPatches", "BulletsDeflected"), ("ModernAge.ModernCombatPatches", "ArmorKillsCountered"),
                ("ModernAge.ModernCombatPatches", "AirIntercepts"),
                ("CoreScale.PopulationGuard", "TotalRemoved"), ("CoreScale.PerformanceSafety", "Interventions"),
                ("CoreScale.FireBudget", "PeakFires"), ("CoreScale.FireBudget", "Sputtered"), ("CoreScale.FireBudget", "RainsCalled"),
                ("CoreScale.FireBudget", "FiresDoused"), ("GrandWarfare.Flamewardens", "TotalTrained"), ("GrandWarfare.Flamewardens", "KingdomsAdopted"),
                ("GrandWarfare.Flamewardens", "VengeanceHits"), ("ApexFactions.WhiteMageOrder", "BandsCalled"), ("ApexFactions.WhiteMageOrder", "MagesCalled"),
                ("ApexFactions.WhiteMageOrder", "InfernalsSlain"), ("LivingWorld.InfernalClimate", "ChillHits"), ("LivingWorld.InfernalClimate", "BirthsChilled"),
                ("CoreScale.FireBudget", "TotalMs"), ("CoreScale.FireBudget", "WorstMs"), ("GrandWarfare.Flamewardens", "TotalMs"), ("GrandWarfare.Flamewardens", "WorstMs"),
                ("ApexFactions.WhiteMageOrder", "TotalMs"), ("ApexFactions.WhiteMageOrder", "WorstMs"), ("LivingWorld.InfernalClimate", "TotalMs"), ("LivingWorld.InfernalClimate", "WorstMs"),
                ("LivingWorld.Engine", "TotalMs"), ("BalanceLabQA.Runner", "Ignited"), ("GrandWarfare.Flamewardens", "MaxGrief"),
            }) counters[type + "." + member] = Stat(type, member);
            _run["counters"] = counters;
            _run["autosaves_blocked"] = Main.AutosavesBlocked;
        }

        private void Finish()
        {
            _state = 9;
            if (_csv != null) CloseRun();
            _result["finished"] = DateTime.Now.ToString("o");
            Flush();
            if (_req != null && _req.quitWhenDone) Application.Quit();
        }

        // ---------- helpers ----------

        private static string Csv(string s) => "\"" + (s ?? "").Replace("\"", "'") + "\"";
        private static int SafeInt(Func<int> f, int fallback) { try { return f(); } catch { return fallback; } }
        private static bool SafeBool(Func<bool> f) { try { return f(); } catch { return false; } }

        private static string Species(Kingdom k)
        {
            try
            {
                string s = k.data?.original_actor_asset;
                if (string.IsNullOrEmpty(s)) s = k.getSpecies();
                return string.IsNullOrEmpty(s) ? "unknown" : s;
            }
            catch { return "unknown"; }
        }

        private static readonly Dictionary<string, Type> TypeCache = new Dictionary<string, Type>();

        private static Type T(string name)
        {
            if (TypeCache.TryGetValue(name, out var t)) return t;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { t = asm.GetType(name, false); } catch { t = null; }
                if (t != null) break;
            }
            TypeCache[name] = t;
            return t;
        }

        private static object CallStatic(string type, string method, params object[] args)
        {
            try
            {
                var t = T(type);
                var m = t?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
                return m?.Invoke(null, args);
            }
            catch { return null; }
        }

        private static string Stat(string type, string member)
        {
            try
            {
                var t = T(type);
                if (t == null) return "";
                var p = t.GetProperty(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object v = p != null ? p.GetValue(null) : t.GetField(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                return Convert.ToString(v, Inv) ?? "";
            }
            catch { return ""; }
        }

        private static bool IsWarden(Kingdom k)
        {
            object r = CallStatic("ApexFactions.WardenSystem", "IsWardenKingdom", k);
            return r is bool b && b;
        }

        private static int EraTier(Kingdom k)
        {
            object r = CallStatic("EraChronicle.Main", "ComputeEraTier", k);
            return r is int i ? i : -1;
        }

        private static string Government(Kingdom k)
        {
            var t = T("GrandWarfare.GeopoliticsAndTradeSystem");
            var e = T("GrandWarfare.GovernmentType");
            if (t == null || e == null) return null;
            object r = CallStatic("GrandWarfare.GeopoliticsAndTradeSystem", "GetGovernmentIndex", k);
            if (!(r is int i) || i < 0) return null;
            return Enum.GetName(e, i) ?? i.ToString(Inv);
        }

        private static int ModernTier(Kingdom k)
        {
            try
            {
                var t = T("ModernAge.GeopoliticsAndTradeSystem");
                var f = t?.GetField("States", BindingFlags.Public | BindingFlags.Static);
                if (!(f?.GetValue(null) is IDictionary states) || !states.Contains(k.id)) return t == null ? -1 : 0;
                object st = states[k.id];
                return Convert.ToInt32(st.GetType().GetField("TechTier")?.GetValue(st) ?? 0);
            }
            catch { return -1; }
        }

        private static int ManagerCount(MapBox w, string field)
        {
            try
            {
                var f = typeof(MapBox).GetField(field, BindingFlags.Public | BindingFlags.Instance);
                var v = f?.GetValue(w);
                var p = v?.GetType().GetProperty("Count", BindingFlags.Public | BindingFlags.Instance);
                return p != null ? Convert.ToInt32(p.GetValue(v)) : -1;
            }
            catch { return -1; }
        }
    }
}
