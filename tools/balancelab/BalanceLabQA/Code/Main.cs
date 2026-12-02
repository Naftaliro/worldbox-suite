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
        // mod settings for this run only, by mod: { "CoreScale": { "TurboMode": true } } (set on <Mod>.Main.Settings, put back afterwards)
        public Dictionary<string, Dictionary<string, object>> settings = new Dictionary<string, Dictionary<string, object>>();
        public string zoom = "";       // "far" (whole map), "near" (close on a city) or "" (as loaded)
        public float warmup = 30f;     // real seconds after loading left out of the frame-time summary
        public int ignite = 0;             // fire stress: random burnable tiles set alight every igniteSeconds
        public float igniteSeconds = 10f;
        public List<LabAction> actions = new List<LabAction>(); // calls into the mods at set times (Checks.Call)
        public List<string> probes = new List<string>();        // values read at the end (and around a save-and-reload)
        public List<string> traits = new List<string>();        // trait ids counted on living units at the end
        public bool saveReload = false; // at the end: save the lab's world copy, load it again, read the probes once more
    }

    public class LabRequest
    {
        public string label = "";
        public float sampleSeconds = 20f;
        public bool quitWhenDone = true;
        public bool profile = false;   // time the game's sections, batch jobs and suite patches (costs a little fps)
        public List<string> profileMethods = new List<string>(); // extra game methods to time, "Type.method"
        public bool pathStats = false; // break pathfinding down by unit kind, island and outcome (PathStats.cs)
        public bool dirtyStats = false; // who marks unit stats dirty, and recalcs per tick (DirtyStats.cs; slow)
        public bool frameLog = false;  // every frame's time (ms) per run, for scene windows; the frame after a sample is negative (harness cost)
        public List<LabRun> runs = new List<LabRun>();
        public bool probePanels = false;            // open each suite mod's panel for a few seconds per run
        public List<string> suiteMods = new List<string>();   // every suite folder (= namespace)
        public List<string> expectMods = new List<string>();  // the ones switched on for this launch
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
        private readonly List<float> _frameMs = new List<float>(65536);
        private List<float> _frameLog;
        private List<int> _gcFrames;
        private int _gcSeen;
        private readonly List<KeyValuePair<string, object>> _restore = new List<KeyValuePair<string, object>>();
        private readonly int[] _tierFrames = new int[4];
        private readonly int[] _gcStart = new int[3];
        private long _memStart;
        private bool _skipFrame;

        // zoom sweep: the camera's target zoom swings smoothly between close in and the whole map, like a
        // player rolling the mouse wheel; the zoom of every frame meanwhile goes into zoom_frames
        private float _sweepPeriod, _sweepLeft, _sweepT;
        private int _sweepStartFrame = -1;
        private List<float> _zoomLog;
        private PropertyInfo _tierProp;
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
            if (_req.profile)
            {
                try { Profiler.Install(_req.profileMethods); } catch (Exception e) { _result["profiler_error"] = e.ToString(); }
            }
            if (_req.pathStats)
            {
                try { PathStats.Install(); } catch (Exception e) { _result["pathstats_error"] = e.ToString(); }
            }
            if (_req.dirtyStats)
            {
                try { DirtyStats.Install(); } catch (Exception e) { _result["dirtystats_error"] = e.ToString(); }
            }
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

        void LateUpdate()
        {
            if (!Profiler.Installed || _req == null) return;
            bool count = _state == 3 && _idx >= 0 && _idx < _req.runs.Count && _timer > _req.runs[_idx].warmup;
            Profiler.EndFrame(count);
        }

        private void Step(float dt)
        {
            switch (_state)
            {
                case 0: // wait for the main menu world
                    if (Config.game_loaded && MapBox.instance != null && !SmoothLoader.isLoading() && _timer > 8f)
                    {
                        _state = 1; _timer = 0f;
                        RecordLoadedMods();
                    }
                    break;
                case 1: // load the next world copy by path
                    _idx++;
                    if (_idx >= _req.runs.Count) { Finish(); return; }
                    var r = _req.runs[_idx];
                    _run = new Dictionary<string, object> { { "name", r.name }, { "folder", r.folder } };
                    _runs.Add(_run);
                    _wars.Clear(); _kingdoms.Clear();
                    _probeStage = 0;
                    _actionsDone = 0;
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
                        _run["warmup"] = run.warmup;
                        ApplySettings(run);
                        try { ApplyZoom(run.zoom); } catch (Exception e) { _run["zoom_error"] = e.Message; }
                        OpenCsv(run.name);
                        _state = 3; _timer = 0f; _sampleTimer = 0f; _igniteTimer = 0f; _worst = 0f; _frameSum = 0f; _frames = 0;
                        _frameMs.Clear(); Array.Clear(_tierFrames, 0, 4); _skipFrame = false;
                        _perfStarted = false;
                        _sweepLeft = 0f; _sweepStartFrame = -1; _zoomLog = null;
                        _frameLog = _req.frameLog ? new List<float>(32768) : null;
                        _gcFrames = _req.frameLog ? new List<int>() : null;
                        _gcSeen = GC.CollectionCount(0);
                        try { _run["stats_start"] = Checks.MapStatsSnapshot(); } catch (Exception e) { _run["stats_error"] = e.Message; }
                        if (Profiler.Installed) Profiler.Reset();
                        if (PathStats.Installed) PathStats.Reset();
                        if (DirtyStats.Installed) DirtyStats.Reset();
                        Sample();
                    }
                    else if (_timer > 600f) { _run["error"] = "load timeout"; _state = 1; }
                    break;
                case 3: // run and sample
                    if (Config.paused) Config.paused = false;
                    _worst = Mathf.Max(_worst, dt); _frameSum += dt; _frames++;
                    _frameLog?.Add((float)Math.Round(dt * 1000f * (_skipFrame ? -1f : 1f), 1));
                    if (_gcFrames != null)
                    {
                        // a collection since the last frame: it ran during the frame just measured
                        int gcNow = GC.CollectionCount(0);
                        if (gcNow != _gcSeen) { _gcSeen = gcNow; _gcFrames.Add(_frameLog.Count - 1); }
                    }
                    if (_timer > _req.runs[_idx].warmup)
                    {
                        if (!_perfStarted) StartPerf();
                        // the frame after a sample carries the harness's own counting; leave it out
                        if (!_skipFrame) _frameMs.Add(dt * 1000f);
                        int tier = LodTier();
                        if (tier >= 0 && tier < 4) _tierFrames[tier]++;
                    }
                    _skipFrame = false;
                    _sampleTimer += dt;
                    var cur = _req.runs[_idx];
                    if (cur.ignite > 0)
                    {
                        _igniteTimer += dt;
                        if (_igniteTimer >= Math.Max(1f, cur.igniteSeconds)) { _igniteTimer = 0f; Ignite(cur.ignite); }
                    }
                    if (_sampleTimer >= _req.sampleSeconds) { _sampleTimer = 0f; Sample(); Flush(); _skipFrame = true; }
                    if (_req.probePanels) ProbePanels();
                    RunActions(cur);
                    StepZoomSweep(dt);
                    int yearsPassed = MapBox.instance.map_stats.history_current_year - _startYear;
                    if (_timer > cur.seconds || (cur.years > 0 && yearsPassed >= cur.years))
                    {
                        Sample();
                        if (_probeStage == 1) ProbePanelsClose();
                        _run["checks_end"] = ReadChecks(cur);
                        if (cur.saveReload)
                        {
                            // save the lab's copy (never a slot), then load it back and look again
                            try { _run["save"] = Checks.SaveLabCopy(cur.folder); }
                            catch (Exception e) { _run["save"] = "error: " + e; }
                            CloseRun();
                            Flush();
                            _loaded = false;
                            SaveManager.setCurrentPath(cur.folder);
                            MapBox.instance.save_manager.startLoadSlot();
                            _state = 4; _timer = 0f;
                            break;
                        }
                        CloseRun();
                        _state = 1; _timer = 0f;
                        Flush();
                    }
                    break;
                case 4: // waiting for the reloaded copy
                    if (_timer > 1f && !SmoothLoader.isLoading() && !SaveManager.isLoadingSaveAnimationActive() && (_loaded || _timer > 300f))
                    {
                        _state = 5; _timer = 0f;
                    }
                    else if (_timer > 600f) { _run["reload_error"] = "load timeout"; _state = 1; _timer = 0f; Flush(); }
                    break;
                case 5: // let the mods settle a few seconds, then read the checks again
                    if (_timer > 5f)
                    {
                        _run["checks_after_reload"] = ReadChecks(_req.runs[_idx]);
                        _state = 1; _timer = 0f;
                        Flush();
                    }
                    break;
            }
        }

        // ---------- is each suite mod there, and do its panels draw? ----------

        private static MonoBehaviour FindSuiteMain(string ns)
        {
            foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
                if (mb != null && mb.GetType().FullName == ns + ".Main") return mb;
            return null;
        }

        private void RecordLoadedMods()
        {
            var loaded = new List<string>();
            foreach (string ns in _req.suiteMods ?? new List<string>())
                if (FindSuiteMain(ns) != null) loaded.Add(ns);
            _result["suite_mods_loaded"] = loaded;
            _result["suite_mods_expected"] = _req.expectMods;
            _result["suite_mods_missing"] = (_req.expectMods ?? new List<string>()).Where(m => !loaded.Contains(m)).ToList();
            Flush();
        }

        private int _probeStage;
        private float _probeStart;
        private int _probeErrors;
        private readonly List<KeyValuePair<MonoBehaviour, FieldInfo>> _probed = new List<KeyValuePair<MonoBehaviour, FieldInfo>>();

        // 10 s into a run: switch on every bool _show* field of each live suite mod's Main (what its
        // hotkey toggles), let OnGUI draw it for 6 s, then switch them off again and record how
        // many errors the log got meanwhile.
        private void ProbePanels()
        {
            if (_probeStage == 0 && _timer > 10f)
            {
                _probed.Clear();
                var opened = new List<string>();
                foreach (string ns in _req.expectMods ?? new List<string>())
                {
                    var main = FindSuiteMain(ns);
                    if (main == null) continue;
                    foreach (var f in main.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                    {
                        if (f.FieldType != typeof(bool) || !f.Name.StartsWith("_show")) continue;
                        try { f.SetValue(main, true); _probed.Add(new KeyValuePair<MonoBehaviour, FieldInfo>(main, f)); opened.Add(ns + "." + f.Name); }
                        catch (Exception e) { _run["panel_error_" + ns] = e.Message; }
                    }
                    EnableRunners(main);
                }
                _run["panels_opened"] = opened;
                lock (_errors) { _probeErrors = _errors.Count; }
                _probeStart = _timer;
                _probeStage = 1;
            }
            else if (_probeStage == 1 && _timer - _probeStart > 6f)
            {
                ProbePanelsClose();
            }
        }

        private void ProbePanelsClose()
        {
            foreach (var kv in _probed)
            {
                try { if (kv.Key != null) kv.Value.SetValue(kv.Key, false); } catch { }
            }
            foreach (var kv in _probedRunners)
            {
                try { if (kv.Key != null) kv.Key.enabled = kv.Value; } catch { }
            }
            _probedRunners.Clear();
            lock (_errors) { _run["panel_errors"] = _errors.Count - _probeErrors; }
            _probeStage = 2;
        }

        // Most panels only draw while their GuiOverlayRunner component is enabled (the hotkey turns
        // both on), so switching the _show flag alone draws nothing: turn the mod's runners on too
        // for the probe and put each back as it was.
        private readonly List<KeyValuePair<Behaviour, bool>> _probedRunners = new List<KeyValuePair<Behaviour, bool>>();

        private void EnableRunners(MonoBehaviour main)
        {
            foreach (var f in main.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (f.FieldType.Name != "GuiOverlayRunner") continue;
                try
                {
                    if (f.GetValue(main) is Behaviour b && b != null)
                    {
                        _probedRunners.Add(new KeyValuePair<Behaviour, bool>(b, b.enabled));
                        b.enabled = true;
                    }
                }
                catch { }
            }
        }

        // ---------- actions, probes, save-and-reload ----------

        private int _actionsDone;

        private void RunActions(LabRun run)
        {
            if (run.actions == null) return;
            var log = _run.ContainsKey("actions") ? (List<Dictionary<string, object>>)_run["actions"] : null;
            while (_actionsDone < run.actions.Count && _timer >= run.actions[_actionsDone].at)
            {
                var a = run.actions[_actionsDone++];
                if (!Checks.Applies(a)) continue;
                string res;
                try
                {
                    if (a.call == "lab.addRuinSite") res = Checks.AddRuinSite();
                    else if (a.call == "lab.zoomIn") res = Checks.ZoomIn();
                    // lab.zoomSweep:<seconds per in-and-out>:<how many>
                    else if (a.call.StartsWith("lab.zoomSweep:")) res = StartZoomSweep(a.call.Split(':'));
                    else if (a.call == "lab.zoomFar" || a.call == "lab.zoomNear") { ApplyZoom(a.call == "lab.zoomFar" ? "far" : "near"); res = "zoom " + _run["zoom"]; }
                    else if (a.call.StartsWith("lab.worldBuilder:")) res = Checks.WorldBuilder(int.Parse(a.call.Split(':')[1]));
                    else if (a.call.StartsWith("lab.giveTrait:")) { var p = a.call.Split(':'); res = "given=" + Checks.GiveTrait(p[1], p.Length > 2 ? int.Parse(p[2]) : 3); }
                    // intensity scenes: lab.war:<n>, lab.spawn:<asset>:<n>, lab.kill:<asset>, lab.remove:<asset>, lab.power:<id>:<n>, lab.ignite:<n>
                    else if (a.call == "lab.mark") res = "scene starts";
                    else if (a.call.StartsWith("lab.war:")) res = Checks.StartWars(int.Parse(a.call.Split(':')[1]));
                    else if (a.call.StartsWith("lab.spawn:")) { var p = a.call.Split(':'); res = Checks.SpawnHorde(p[1], int.Parse(p[2])); }
                    else if (a.call.StartsWith("lab.kill:")) res = Checks.KillAll(a.call.Split(':')[1], false);
                    else if (a.call.StartsWith("lab.remove:")) res = Checks.KillAll(a.call.Split(':')[1], true);
                    else if (a.call.StartsWith("lab.power:")) { var p = a.call.Split(':'); res = Checks.UsePower(p[1], p.Length > 2 ? int.Parse(p[2]) : 1); }
                    else if (a.call.StartsWith("lab.ignite:")) { int before = Ignited; Ignite(int.Parse(a.call.Split(':')[1])); res = "ignited=" + (Ignited - before); }
                    // ui checks: lab.screenshot:<name> (lab_shot_<name>.png next to the results), lab.window:<game window id>, lab.tab:<power tab id>
                    else if (a.call.StartsWith("lab.screenshot:")) res = Screenshot(a.call.Substring("lab.screenshot:".Length));
                    else if (a.call.StartsWith("lab.window:")) { ScrollWindow.showWindow(a.call.Substring("lab.window:".Length)); res = "shown"; }
                    else if (a.call.StartsWith("lab.tab:")) res = ShowTab(a.call.Substring("lab.tab:".Length));
                    else if (a.call.StartsWith("lab.uiHit:")) { var p = a.call.Split(':'); res = UiHit(float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture)); }
                    else if (a.call.StartsWith("lab.sprites:")) res = DumpSprites(a.call.Substring("lab.sprites:".Length));
                    else if (a.call.StartsWith("lab.dumpUi:")) res = DumpUi(a.call.Substring("lab.dumpUi:".Length));
                    else res = Checks.Call(a);
                }
                catch (Exception e) { res = "error: " + (e.InnerException ?? e).Message; }
                if (log == null) { log = new List<Dictionary<string, object>>(); _run["actions"] = log; }
                log.Add(new Dictionary<string, object> { { "at", Math.Round(_timer, 1) }, { "frame", _frameLog?.Count ?? -1 }, { "call", a.call }, { "arg", a.arg }, { "result", res } });
            }
        }

        private string Screenshot(string name)
        {
            string safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            string path = Path.Combine(Folder, $"lab_shot_{safe}.png");
            ScreenCapture.CaptureScreenshot(path);
            return path;
        }

        private static string ShowTab(string id)
        {
            var buttons = Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>().Where(b => b != null && b.gameObject.scene.IsValid()).ToList();
            var hit = buttons.FirstOrDefault(b => b.name == id)
                ?? buttons.FirstOrDefault(b => b.name.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0 && b.GetComponentInParent<PowersTab>() == null);
            if (hit != null)
            {
                PowersTab.showTabFromButton(hit, true);
                return "shown " + hit.name;
            }
            var named = buttons.Where(b => b.name.IndexOf("suite", StringComparison.OrdinalIgnoreCase) >= 0 || b.name.IndexOf("tab", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(b => b.name + "<" + (b.transform.parent != null ? b.transform.parent.name : "")).Take(40);
            return "no tab button " + id + "; buttons: " + string.Join(",", named);
        }

        // what the game's own windows are made of (sprites, slicing, fonts, canvas scale), for matching their look
        private string DumpUi(string name)
        {
            var sb = new StringBuilder();
            foreach (var c in Resources.FindObjectsOfTypeAll<Canvas>().Where(c => c != null && c.isRootCanvas && c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy))
            {
                var cs = c.GetComponent<UnityEngine.UI.CanvasScaler>();
                sb.AppendLine($"CANVAS {c.name} scale={c.scaleFactor:0.###} mode={c.renderMode} scaler={(cs == null ? "-" : $"{cs.uiScaleMode} ref={cs.referenceResolution} match={cs.matchWidthOrHeight} spu={cs.scaleFactor}")} screen={Screen.width}x{Screen.height}");
            }
            var win = ScrollWindow.getCurrentWindow();
            sb.AppendLine("WINDOW " + (win == null ? "none" : win.name));
            if (win != null) Walk(win.transform, "", 0, sb);
            foreach (var t in Resources.FindObjectsOfTypeAll<PowersTab>().Where(t => t != null && t.gameObject.scene.IsValid() && t.gameObject.activeInHierarchy).Take(1))
            {
                sb.AppendLine("TAB " + t.name);
                Walk(t.transform, "", 0, sb, 4);
            }
            string path = Path.Combine(Folder, $"lab_ui_{name}.txt");
            File.WriteAllText(path, sb.ToString());
            return path;
        }

        // the game's UI sprites whose name matches, listed with their slicing and saved as PNGs (lab_sprite_<name>.png)
        private string DumpSprites(string pattern)
        {
            var rx = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var sprites = Resources.FindObjectsOfTypeAll<Sprite>()
                .Where(s => s != null && s.texture != null && rx.IsMatch(s.name))
                .GroupBy(s => s.name).Select(g => g.First()).OrderBy(s => s.name).Take(200).ToList();
            var sb = new StringBuilder();
            var byTex = new Dictionary<Texture2D, RenderTexture>();
            var prev = RenderTexture.active;
            int saved = 0;
            try
            {
                foreach (var s in sprites)
                {
                    sb.AppendLine($"{s.name} tex={s.texture.name} rect={s.rect} texRect={s.textureRect} border={s.border} packed={s.packed} rot={s.packingRotation}");
                    if (!byTex.TryGetValue(s.texture, out var rt))
                    {
                        rt = RenderTexture.GetTemporary(s.texture.width, s.texture.height, 0, RenderTextureFormat.ARGB32);
                        Graphics.Blit(s.texture, rt);
                        byTex[s.texture] = rt;
                    }
                    var r = s.textureRect;
                    if (r.width < 1 || r.height < 1 || r.width > 1024 || r.height > 1024) continue;
                    RenderTexture.active = rt;
                    var t = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                    t.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
                    t.Apply();
                    string safe = new string(s.name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
                    File.WriteAllBytes(Path.Combine(Folder, $"lab_sprite_{safe}.png"), t.EncodeToPNG());
                    UnityEngine.Object.Destroy(t);
                    saved++;
                }
            }
            finally
            {
                RenderTexture.active = prev;
                foreach (var rt in byTex.Values) RenderTexture.ReleaseTemporary(rt);
            }
            File.WriteAllText(Path.Combine(Folder, "lab_sprites.txt"), sb.ToString());
            return $"{sprites.Count} sprites, {saved} saved";
        }

        // what the game's UI raycaster (its "is the mouse over UI" check) finds at a point given as screen fractions from the top left
        private static string UiHit(float fx, float fy)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return "no event system";
            var data = new UnityEngine.EventSystems.PointerEventData(es) { position = new Vector2(fx * Screen.width, (1f - fy) * Screen.height) };
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(data, hits);
            return hits.Count == 0 ? "nothing" : string.Join(",", hits.Take(5).Select(h => h.gameObject.name));
        }

        private static void Walk(Transform tr, string prefix, int depth, StringBuilder sb, int maxDepth = 7)
        {
            if (tr == null || depth > maxDepth || !tr.gameObject.activeInHierarchy) return;
            string p = prefix + "/" + tr.name;
            var rt = tr as RectTransform;
            string size = rt != null ? $"{rt.rect.width:0}x{rt.rect.height:0}" : "";
            foreach (var img in tr.GetComponents<UnityEngine.UI.Image>())
            {
                var s = img.sprite;
                sb.AppendLine($"IMG {p} {size} sprite={(s == null ? "-" : s.name)} tex={(s?.texture == null ? "-" : s.texture.name + " " + s.texture.width + "x" + s.texture.height)} rect={(s == null ? "" : s.rect.ToString())} border={(s == null ? "" : s.border.ToString())} ppu={(s == null ? 0 : s.pixelsPerUnit)} type={img.type} color={img.color} mul={img.pixelsPerUnitMultiplier}");
            }
            foreach (var tx in tr.GetComponents<UnityEngine.UI.Text>())
                sb.AppendLine($"TXT {p} {size} font={(tx.font == null ? "-" : tx.font.name)} size={tx.fontSize} style={tx.fontStyle} color={tx.color} best={tx.resizeTextForBestFit}({tx.resizeTextMinSize}-{tx.resizeTextMaxSize}) shadow={tr.GetComponent<UnityEngine.UI.Shadow>() != null} text=\"{(tx.text ?? "").Replace("\n", " ").Substring(0, Math.Min(40, (tx.text ?? "").Length))}\"");
            if (tr.GetComponent<UnityEngine.UI.Button>() != null) sb.AppendLine($"BTN {p} {size}");
            for (int i = 0; i < tr.childCount; i++) Walk(tr.GetChild(i), p, depth + 1, sb, maxDepth);
        }

        private Dictionary<string, object> ReadChecks(LabRun run)
        {
            var d = new Dictionary<string, object>();
            foreach (string p in run.probes ?? new List<string>()) d[p] = p == "lab:modernTiers" ? Checks.ModernTiers() : Checks.Probe(p);
            foreach (string t in run.traits ?? new List<string>()) d["trait:" + t] = Checks.UnitsWithTrait(t);
            d["custom_data"] = Checks.CustomDataKeys();
            d["year"] = MapBox.instance?.map_stats?.history_current_year ?? -1;
            d["units"] = MapBox.instance?.units?.units_only_alive?.Count ?? -1;
            lock (_errors) { d["errors_so_far"] = _errors.Count; }
            return d;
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
                { "t", Math.Round(_timer, 1) }, { "year", year }, { "world_time", Math.Round(world.getCurWorldTime(), 2) },
                { "species_kingdoms", new Dictionary<string, int>(speciesKingdoms) },
                { "species_population", new Dictionary<string, int>(speciesPop) },
            });
            _worst = 0f; _frameSum = 0f; _frames = 0;
        }

        // ---------- frame time, settings and camera ----------

        private bool _perfStarted;
        private int _perfYear, _perfUnits;
        private float _perfTime;

        private void StartPerf()
        {
            _perfStarted = true;
            for (int g = 0; g < 3; g++) _gcStart[g] = GC.CollectionCount(g);
            _memStart = GC.GetTotalMemory(false);
            _perfYear = MapBox.instance.map_stats.history_current_year;
            _perfUnits = MapBox.instance.units.units_only_alive.Count;
            _perfTime = _timer;
        }

        private Dictionary<string, object> PerfSummary()
        {
            var d = new Dictionary<string, object>();
            if (!_perfStarted || _frameMs.Count == 0) return d;
            var sorted = new List<float>(_frameMs);
            sorted.Sort();
            float P(double q) => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
            double sum = 0; foreach (var f in _frameMs) sum += f;
            float secs = Mathf.Max(1f, _timer - _perfTime);
            int years = MapBox.instance.map_stats.history_current_year - _perfYear;
            d["seconds"] = Math.Round(secs, 1);
            d["frames"] = _frameMs.Count;
            d["fps"] = Math.Round(_frameMs.Count * 1000.0 / Math.Max(1.0, sum), 1);
            d["frame_ms_mean"] = Math.Round(sum / _frameMs.Count, 1);
            d["frame_ms_p50"] = Math.Round(P(0.50), 1);
            d["frame_ms_p95"] = Math.Round(P(0.95), 1);
            d["frame_ms_p99"] = Math.Round(P(0.99), 1);
            d["frame_ms_worst"] = Math.Round(sorted[sorted.Count - 1], 1);
            d["frames_over_100ms"] = _frameMs.Count(f => f > 100f);
            d["frames_over_250ms"] = _frameMs.Count(f => f > 250f);
            d["frames_over_500ms"] = _frameMs.Count(f => f > 500f);
            d["frames_over_1000ms"] = _frameMs.Count(f => f > 1000f);
            d["years"] = years;
            d["years_per_minute"] = Math.Round(years * 60.0 / secs, 2);
            d["units_start"] = _perfUnits;
            d["units_end"] = MapBox.instance.units.units_only_alive.Count;
            d["gc_gen0"] = GC.CollectionCount(0) - _gcStart[0];
            d["gc_gen1"] = GC.CollectionCount(1) - _gcStart[1];
            d["gc_gen2"] = GC.CollectionCount(2) - _gcStart[2];
            d["managed_mb_start"] = Math.Round(_memStart / 1048576.0, 1);
            d["managed_mb_end"] = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1);
            int tf = _tierFrames.Sum();
            if (tf > 0) d["lod_tier_share"] = _tierFrames.Select(x => Math.Round((double)x / tf, 3)).ToList();
            d["corescale"] = CoreScaleState();
            return d;
        }

        private int LodTier()
        {
            try
            {
                if (_tierProp == null)
                {
                    var t = T("CoreScale.Main");
                    _tierProp = t?.GetProperty("EffectiveLodTier", BindingFlags.Public | BindingFlags.Static);
                    if (_tierProp == null) return -1;
                }
                return Convert.ToInt32(_tierProp.GetValue(null));
            }
            catch { return -1; }
        }

        private static Dictionary<string, string> CoreScaleState()
        {
            var d = new Dictionary<string, string>();
            foreach (var m in new[] { "EffectiveLodTier", "CurrentLodTier", "LivePopulation", "LodReason" })
            {
                string v = Stat("CoreScale.Main", m);
                if (v != "") d[m] = v;
            }
            foreach (var m in new[] { "Interventions", "BudgetFactor" }) d["safety_" + m] = Stat("CoreScale.PerformanceSafety", m);
            return d;
        }

        private static object ModSettings(string mod)
        {
            var t = T(mod + ".Main");
            var p = t?.GetProperty("Settings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (p != null) return p.GetValue(null);
            return t?.GetField("Settings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        }

        private void ApplySettings(LabRun run)
        {
            _restore.Clear();
            if (run.settings == null || run.settings.Count == 0) return;
            var applied = new List<string>();
            foreach (var mod in run.settings)
            {
                object cfg = ModSettings(mod.Key);
                if (cfg == null) { applied.Add($"{mod.Key}: no settings object"); continue; }
                foreach (var kv in mod.Value)
                {
                    var f = cfg.GetType().GetField(kv.Key, BindingFlags.Public | BindingFlags.Instance);
                    if (f == null) { applied.Add($"{mod.Key}.{kv.Key}: no such field"); continue; }
                    try
                    {
                        object v = f.FieldType.IsEnum ? Enum.Parse(f.FieldType, Convert.ToString(kv.Value, Inv)) : Convert.ChangeType(kv.Value, f.FieldType, Inv);
                        _restore.Add(new KeyValuePair<string, object>(mod.Key + "|" + kv.Key, f.GetValue(cfg)));
                        f.SetValue(cfg, v);
                        applied.Add($"{mod.Key}.{kv.Key}={v}");
                    }
                    catch (Exception e) { applied.Add($"{mod.Key}.{kv.Key}: {e.Message}"); }
                }
            }
            _run["settings_applied"] = applied;
        }

        private void RestoreSettings()
        {
            foreach (var kv in _restore)
            {
                try
                {
                    string[] parts = kv.Key.Split('|');
                    object cfg = ModSettings(parts[0]);
                    cfg?.GetType().GetField(parts[1], BindingFlags.Public | BindingFlags.Instance)?.SetValue(cfg, kv.Value);
                }
                catch { }
            }
            _restore.Clear();
        }

        private string StartZoomSweep(string[] p)
        {
            var cam = MoveCamera.instance;
            if (cam == null) return "no camera";
            _sweepPeriod = Mathf.Max(2f, p.Length > 1 ? float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) : 10f);
            int cycles = Math.Max(1, p.Length > 2 ? int.Parse(p[2]) : 3);
            _sweepLeft = _sweepPeriod * cycles;
            _sweepT = 0f;
            ApplyZoom("near"); // start close on the biggest city
            if (_zoomLog == null) { _zoomLog = new List<float>(8192); _sweepStartFrame = _frameLog?.Count ?? 0; }
            return $"sweeping {cycles} x {_sweepPeriod:0.#} s between {MoveCamera.ORTHOGRAPHIC_SIZE_MIN:0.#} and {cam.orthographic_size_max:0}";
        }

        private void StepZoomSweep(float dt)
        {
            if (_zoomLog == null) return;
            var cam = MoveCamera.instance;
            if (cam == null) return;
            if (_sweepLeft > 0f)
            {
                _sweepLeft -= dt;
                _sweepT += dt;
                // geometric (like the wheel): out for half the period, back in for the other half
                float phase = (_sweepT % _sweepPeriod) / _sweepPeriod;
                float u = phase < 0.5f ? phase * 2f : 2f - phase * 2f;
                float lo = Mathf.Max(MoveCamera.ORTHOGRAPHIC_SIZE_MIN, 5f), hi = Mathf.Max(lo + 1f, cam.orthographic_size_max);
                cam.setTargetZoom(lo * Mathf.Pow(hi / lo, u));
            }
            // the zoom this frame was drawn at, for every frame from the first sweep on
            if (_frameLog != null)
                while (_zoomLog.Count < _frameLog.Count - _sweepStartFrame) _zoomLog.Add((float)Math.Round(Camera.main != null ? Camera.main.orthographicSize : -1f, 1));
        }

        private void ApplyZoom(string zoom)
        {
            var cam = MoveCamera.instance;
            if (cam == null || string.IsNullOrEmpty(zoom)) return;
            Vector3 pos = cam.main_camera.transform.position;
            float size;
            if (zoom == "far")
            {
                pos = new Vector3(MapBox.width / 2f, MapBox.height / 2f, pos.z);
                size = cam.orthographic_size_max;
            }
            else
            {
                // close on the biggest city, like a player watching one place
                City best = null;
                foreach (City c in MapBox.instance.cities)
                    if (c != null && c.isAlive() && (best == null || c.getPopulationPeople() > best.getPopulationPeople())) best = c;
                Actor a = best?.units?.FirstOrDefault(u => u != null && u.isAlive());
                if (a != null) pos = new Vector3(a.current_position.x, a.current_position.y, pos.z);
                // "near" is close on it; a number is that camera size (orthographic) on the same spot
                size = float.TryParse(zoom, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z) ? z : 20f;
            }
            cam.main_camera.transform.position = pos;
            cam.forceZoom(size);
            _run["zoom"] = $"{zoom} ({size:0})";
        }

        private void CloseRun()
        {
            _run["perf"] = PerfSummary();
            if (_frameLog != null) _run["frames_ms"] = _frameLog;
            if (_gcFrames != null) _run["gc_frames"] = _gcFrames;
            if (_zoomLog != null) { _run["zoom_frames"] = _zoomLog; _run["zoom_first_frame"] = _sweepStartFrame; }
            if (PathStats.Installed) _run["path_stats"] = PathStats.Results();
            if (DirtyStats.Installed) _run["dirty_stats"] = DirtyStats.Results();
            try { _run["stats_end"] = Checks.MapStatsSnapshot(); } catch { }
            if (Profiler.Installed)
            {
                _run["profile"] = Profiler.Results();
                _run["profile_frames"] = Profiler.Frames;
            }
            RestoreSettings();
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

        private static readonly Dictionary<string, MethodInfo> MethodCache = new Dictionary<string, MethodInfo>();

        private static object CallStatic(string type, string method, params object[] args)
        {
            try
            {
                string key = type + "::" + method + "/" + args.Length;
                if (!MethodCache.TryGetValue(key, out var m))
                {
                    m = T(type)?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                        .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
                    MethodCache[key] = m;
                }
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
