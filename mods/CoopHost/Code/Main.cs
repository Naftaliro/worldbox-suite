using System;
using System.Collections.Generic;
using System.IO;
using NeoModLoader.api;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CoopHost
{
    /// <summary>
    /// Co-op, hosted by an app on this PC (Kestrel's Nest or WorldBox Studio). The game side: a link
    /// to that app on this PC only (Bridge),
    /// the world's picture and state for the guests (WorldStream), the guests' god powers carried out
    /// as the host's own clicks (PowerCatalog), and their cursors and an activity feed in the game.
    /// The app does everything that faces the network: invites, encryption, permissions, kicking.
    /// </summary>
    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static CoopHostConfig Settings { get; private set; }

        private const int MaxActsPerFrame = 32;
        private const int MaxQueuedActs = 512;

        private ModDeclare _declare;
        private GameObject _gameObject;
        private Bridge _bridge;
        private WorldStream _stream;
        private bool _streaming;
        private bool _hosting;
        private int _guestCount;

        private readonly Queue<JObject> _acts = new Queue<JObject>();
        private readonly List<string> _activity = new List<string>();
        private readonly Dictionary<string, Cursor> _cursors = new Dictionary<string, Cursor>();
        private List<JObject> _guests = new List<JObject>();

        private bool _showHud;
        private GuiOverlayRunner _cursorRunner;
        private GuiOverlayRunner _panelRunner;
        private Rect _windowRect = new Rect(695, 86, 380, 360);
        private Texture2D _cursorTex;
        private GUIStyle _cursorLabelStyle;
        private float _lastWarn = -99f;
        // the linked app's name, from its hello; WorldBox Studio's hello has none
        private string _appName;

        private const string AnyApp = "Kestrel's Nest or WorldBox Studio";
        private string AppName => _bridge != null && _bridge.Connected ? (_appName ?? "WorldBox Studio") : AnyApp;

        private class Cursor { public string Name; public Color Color; public float X, Y, Seen; }

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            _cursorRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _cursorRunner.Configure(false, DrawCursors);
            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanel);
            Settings = CoopHostConfig.LoadOrCreate(_declare.FolderPath);

            // a fresh token every start: the app reads it from this file, nobody else can
            string token = CoopHostConfig.NewToken();
            _bridge = new Bridge(Settings.Port, token);
            _stream = new WorldStream(_bridge);
            bool ok = _bridge.Start();
            try
            {
                File.WriteAllText(SuiteData.WritePath(_declare.FolderPath, "coop_bridge.json"), JsonConvert.SerializeObject(new
                {
                    port = Settings.Port,
                    token,
                    pid = System.Diagnostics.Process.GetCurrentProcess().Id,
                    version = _declare.Version,
                    listening = ok,
                }, Formatting.Indented));
            }
            catch (Exception e) { Debug.LogWarning("[CoopHost] couldn't write coop_bridge.json: " + e.Message); }
            Debug.Log($"[CoopHost] Loaded v{_declare.Version}; local link for the co-op app on 127.0.0.1:{Settings.Port}" + (ok ? "" : " FAILED: " + _bridge.LastError));
        }

        public void OnUnload() => _bridge?.Stop();

        public void ToggleHud()
        {
            _showHud = !_showHud;
            if (_panelRunner != null) _panelRunner.enabled = _showHud;
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its button lights up while the window is open).</summary>
        public bool PanelOpen => _showHud;

        public bool GetState(string key) => key == "server" && _hosting;

        /// <summary>SuiteHub's power-bar button: ask the app to start or stop hosting (the invite code shows in the app, not on screen).</summary>
        public string ToggleServer()
        {
            if (_bridge == null || !_bridge.Connected) return $"Co-op is hosted from {AnyApp}: open its Co-op page while the game runs.";
            _bridge.SendJson(new JObject { ["t"] = _hosting ? "stopHosting" : "startHosting" });
            return _hosting ? $"Asked {AppName} to stop hosting." : $"Asked {AppName} to start hosting: the invite code is on its Co-op page.";
        }

        private void Update()
        {
            if (Settings == null) return;
            if ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Settings.PanelKey != KeyCode.None && Input.GetKeyDown(Settings.PanelKey)) ToggleHud();
            if (_bridge == null) return;
            try
            {
                if (!_bridge.Connected && (_hosting || _streaming))
                {
                    _hosting = false;
                    _streaming = false;
                    _guestCount = 0;
                    _guests.Clear();
                    _cursors.Clear();
                }
                if (!_bridge.Connected) _appName = null;
                if (_bridge.JustConnected)
                {
                    _bridge.JustConnected = false;
                    _stream.Resync();
                    SendHello();
                }
                else if (_bridge.Connected && MapBox.instance != null && _stream.WorldChanged())
                {
                    SendHello();
                }

                while (_bridge.Incoming.TryDequeue(out JObject msg)) Handle(msg);

                int n = 0;
                while (n < MaxActsPerFrame && _acts.Count > 0) { RunAct(_acts.Dequeue()); n++; }

                if (_streaming) _stream.Tick(Time.unscaledDeltaTime, Settings.MaxStreamedUnits);

                bool showCursors = Settings.ShowGuestCursorInGame && _cursors.Count > 0;
                if (_cursorRunner != null && _cursorRunner.enabled != showCursors) _cursorRunner.enabled = showCursors;
            }
            catch (Exception e)
            {
                if (Time.unscaledTime - _lastWarn > 30f)
                {
                    _lastWarn = Time.unscaledTime;
                    Debug.LogWarning("[CoopHost] " + e);
                }
            }
        }

        private void SendHello()
        {
            var world = MapBox.instance;
            var hello = new JObject
            {
                ["t"] = "hello",
                ["version"] = _declare.Version,
                ["world"] = world == null ? null : new JObject { ["name"] = world.map_stats?.name ?? "", ["w"] = MapBox.width, ["h"] = MapBox.height },
            };
            if (world != null)
            {
                try { hello["catalog"] = PowerCatalog.Build(); }
                catch (Exception e) { Debug.LogWarning("[CoopHost] power list: " + e.Message); }
            }
            _bridge.SendJson(hello);
        }

        private void Handle(JObject m)
        {
            switch ((string)m["t"])
            {
                case "act":
                    if (_acts.Count < MaxQueuedActs) _acts.Enqueue(m);
                    else Ack(m, false, "busy");
                    break;
                case "stream":
                    _streaming = (bool?)m["on"] ?? false;
                    if (_streaming) _stream.Resync();
                    break;
                case "resync":
                    _stream.Resync();
                    break;
                case "hello":
                    string app = (string)m["app"];
                    if (!string.IsNullOrEmpty(app)) _appName = Clean(app, 40);
                    SendHello();
                    break;
                case "hosting":
                    _hosting = (bool?)m["on"] ?? false;
                    if (!_hosting) { _guests.Clear(); _cursors.Clear(); _guestCount = 0; }
                    break;
                case "guests":
                    _guests = new List<JObject>();
                    if (m["list"] is JArray gl) foreach (var g in gl) if (g is JObject go) _guests.Add(go);
                    _guestCount = _guests.Count;
                    // forget cursors of guests who left
                    var keep = new HashSet<string>();
                    foreach (var g in _guests) keep.Add((string)g["id"] ?? "");
                    foreach (string id in new List<string>(_cursors.Keys)) if (!keep.Contains(id)) _cursors.Remove(id);
                    break;
                case "cursor":
                    {
                        string id = (string)m["id"] ?? "";
                        if (!_cursors.TryGetValue(id, out Cursor c)) _cursors[id] = c = new Cursor();
                        c.Name = Clean((string)m["name"]);
                        c.Color = ParseColor((string)m["color"]);
                        c.X = (float?)m["x"] ?? -1f;
                        c.Y = (float?)m["y"] ?? -1f;
                        c.Seen = Time.unscaledTime;
                        break;
                    }
                case "pause":
                    Config.paused = (bool?)m["on"] ?? !Config.paused;
                    AddLog($"{Clean((string)m["guest"])} {(Config.paused ? "paused" : "resumed")} the world");
                    break;
                case "log":
                    AddLog(Clean((string)m["text"], 120));
                    break;
            }
        }

        private void RunAct(JObject m)
        {
            var world = MapBox.instance;
            if (world == null || SmoothLoader.isLoading()) { Ack(m, false, "no world"); return; }
            string id = (string)m["power"] ?? "";
            GodPower p = AssetManager.powers.get(id);
            int x = (int?)m["x"] ?? -1, y = (int?)m["y"] ?? -1;
            WorldTile tile = world.GetTile(x, y);
            if (p == null || tile == null) { Ack(m, false, "unknown power or tile"); return; }
            string err;
            try { err = PowerCatalog.Use(p, tile, (int?)m["size"] ?? 1); }
            catch (Exception e) { err = e.Message; }
            if (err == null && ((bool?)m["first"] ?? true))
            {
                string name = p.id;
                try { name = p.getTranslatedName(); } catch { }
                AddLog($"{Clean((string)m["guest"])}: {name}");
            }
            Ack(m, err == null, err);
        }

        private void Ack(JObject m, bool ok, string err)
        {
            var a = new JObject { ["t"] = "ack", ["seq"] = m["seq"], ["gid"] = m["gid"], ["ok"] = ok };
            if (err != null) a["error"] = err;
            _bridge.SendJson(a, droppable: true);
        }

        private void AddLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _activity.Add($"{DateTime.Now:HH:mm} {line}");
            if (_activity.Count > 40) _activity.RemoveAt(0);
        }

        private static string Clean(string s, int max = 24)
        {
            if (string.IsNullOrEmpty(s)) return "Guest";
            var sb = new System.Text.StringBuilder(max);
            foreach (char c in s)
            {
                if (sb.Length >= max) break;
                if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);
            }
            string r = sb.ToString().Trim();
            return r.Length == 0 ? "Guest" : r;
        }

        private static Color ParseColor(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return new Color(1f, 0.875f, 0.45f);
        }

        // ---------- in-game cursors ----------

        private void EnsureCursorStyles()
        {
            if (_cursorTex != null) return;
            const int sz = 32;
            _cursorTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = (d >= 0.65f && d <= 0.96f) ? 0.95f : (d < 0.25f ? 0.95f : 0f);
                    _cursorTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            _cursorTex.Apply();
            _cursorLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11, fontStyle = FontStyle.Bold };
        }

        private void DrawCursors()
        {
            if (Event.current.type != EventType.Repaint) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            EnsureCursorStyles();
            // screen pixels per suite unit: 1 at 1080p, about 2 at 4K (the same scale as the panels)
            GameUiStyle.UpdateScale();
            float k = GameUiStyle.Scale;
            int fontSize = Mathf.RoundToInt(11f * k);
            if (_cursorLabelStyle.fontSize != fontSize) _cursorLabelStyle.fontSize = fontSize;
            float now = Time.unscaledTime;
            foreach (Cursor c in _cursors.Values)
            {
                if (c.X < 0 || now - c.Seen > 10f) continue;
                Vector3 scr = cam.WorldToScreenPoint(new Vector3(c.X, c.Y, 0f));
                if (scr.z < 0f) continue;
                float sx = scr.x, sy = Screen.height - scr.y;
                Color prev = GUI.color;
                GUI.color = c.Color;
                GUI.DrawTexture(new Rect(sx - 14f * k, sy - 14f * k, 28f * k, 28f * k), _cursorTex);
                _cursorLabelStyle.normal.textColor = c.Color;
                GUI.Label(new Rect(sx - 70f * k, sy - 30f * k, 140f * k, 16f * k), c.Name, _cursorLabelStyle);
                GUI.color = prev;
            }
        }

        // ---------- Alt+C panel ----------

        private void DrawPanel()
        {
            if (!_showHud || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GameUiStyle.Window(941216, _windowRect, DrawHud, "CoopHost: Co-op", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949009);
        }

        private void DrawHud(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            bool linked = _bridge != null && _bridge.Connected;
            string status = !linked ? "No co-op app connected" : _hosting ? $"Hosting: {_guestCount} guest{(_guestCount == 1 ? "" : "s")}" : $"{AppName} connected, not hosting";
            GameUiStyle.Label(status, $"Co-op|Co-op is hosted from the Co-op page of {AppName}: it makes the invite code, keeps the connection encrypted and lets you set what each guest may do.", isHeader: true);
            if (_bridge != null && !string.IsNullOrEmpty(_bridge.LastError)) GameUiStyle.Subtle("Local link error: " + _bridge.LastError);
            if (!linked) GameUiStyle.Subtle($"Open {AnyApp} and its Co-op page to host.");

            foreach (JObject g in _guests)
            {
                string level = (string)g["level"] ?? "";
                GameUiStyle.Subtle($"• {Clean((string)g["name"])} ({level})");
            }

            GUILayout.Space(6);
            if (linked && GameUiStyle.Button(_hosting ? "Stop hosting" : "Start hosting", $"Hosting|Asks {AppName} to start or stop hosting. The invite code shows in the app, not here, so it stays off a stream."))
                AddLog(ToggleServer());

            if (GameUiStyle.ToggleButton($"Guest cursors in game: {(Settings.ShowGuestCursorInGame ? "ON" : "OFF")}", Settings.ShowGuestCursorInGame,
                "Guest cursors|Shows where each guest is pointing, in their color with their name."))
            {
                Settings.ShowGuestCursorInGame = !Settings.ShowGuestCursorInGame;
                Settings.Save(_declare.FolderPath);
            }

            GUILayout.Space(8);
            GameUiStyle.Label("Recent co-op activity:", "Activity|What your guests did lately.", isHeader: true);
            int shown = 0;
            for (int i = _activity.Count - 1; i >= 0 && shown < 8; i--, shown++) GameUiStyle.Subtle(_activity[i]);

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }
}
