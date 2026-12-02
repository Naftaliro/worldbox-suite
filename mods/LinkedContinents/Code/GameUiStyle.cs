using System;
using System.Collections.Generic;
using UnityEngine;

namespace LinkedContinents
{
    /// <summary>
    /// Dedicated IMGUI runner that stays disabled (0.00ms Unity IMGUI overhead) when no overlay/panel is visible.
    /// </summary>
    public class GuiOverlayRunner : MonoBehaviour
    {
        public Action OnGuiCallback;

        public void Configure(bool useLayout, Action callback)
        {
            useGUILayout = useLayout;
            OnGuiCallback = callback;
            enabled = false;
        }

        private void OnGUI()
        {
            OnGuiCallback?.Invoke();
        }
    }

    /// <summary>
    /// Invisible UI panels the size of the open suite windows, so the game sees the mouse as over its UI there
    /// (it asks Unity's UI raycaster, which can't see IMGUI windows): a click or scroll on a suite window
    /// doesn't also use the selected god power or zoom the map underneath. A window that wasn't drawn last
    /// frame loses its panel.
    /// </summary>
    public class SuiteWindowBlockers : MonoBehaviour
    {
        internal readonly Dictionary<int, KeyValuePair<RectTransform, int>> Panels = new Dictionary<int, KeyValuePair<RectTransform, int>>();
        private readonly List<int> _keys = new List<int>();

        private void LateUpdate()
        {
            int stale = Time.frameCount - 1;
            _keys.Clear();
            _keys.AddRange(Panels.Keys);
            foreach (int id in _keys)
            {
                var kv = Panels[id];
                if (kv.Key == null) { Panels.Remove(id); continue; }
                if (kv.Value < stale && kv.Key.gameObject.activeSelf) kv.Key.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>
    /// The suite's windows in the game's own look: WorldBox's stone window frames, buttons, tooltip, close
    /// icon and Roboto-Bold font, taken from the running game, at the size the game draws its own windows
    /// (it follows the game's window scale, so its UI-size setting too). If the game's art can't be found
    /// it falls back to a drawn look of the same layout. Every suite mod has this same file; only the
    /// namespace differs. Tooltip text supports "Title|Description" or "Title|Description|Hint".
    /// </summary>
    public static class GameUiStyle
    {
        private static bool _ready;
        private static bool _artTried;
        private static bool _gameArt;

        private static Texture2D _dividerTex;
        private static Texture2D _closeIcon;
        private static GUISkin _skin;
        private static Font _font;

        public static GUIStyle WindowStyle { get; private set; }  // tall windows: the game's big stone window with its title notch
        public static GUIStyle FrameStyle { get; private set; }   // shorter windows: the game's plain stone frame
        public static GUIStyle PlateStyle { get; private set; }   // strips: the game's name plate
        public static GUIStyle HeaderStyle { get; private set; }
        public static GUIStyle LabelStyle { get; private set; }
        public static GUIStyle SubtleStyle { get; private set; }
        public static GUIStyle ButtonStyle { get; private set; }
        public static GUIStyle ToggleOnStyle { get; private set; }
        public static GUIStyle CloseButtonStyle { get; private set; }
        public static GUIStyle TextFieldStyle { get; private set; }

        private static GUIStyle _tooltipBoxStyle;
        private static GUIStyle _tooltipTitleStyle;
        private static GUIStyle _tooltipBodyStyle;
        private static GUIStyle _tooltipHintStyle;

        private static string _activeTooltip = "";
        private static string _lastRepaintTooltip = "";
        private static string _currentRepaintTooltip = "";

        // ---------- size ----------

        /// <summary>GUI units to screen pixels: half the game's own window scale (so a suite window sits beside a game window at a similar text size), never below 1 and never so big that the tallest suite window can't fit.</summary>
        public static float Scale { get; private set; } = 1f;
        public static float ScreenWidth => Screen.width / Scale;
        public static float ScreenHeight => Screen.height / Scale;

        private static Canvas _windowsCanvas;
        private static float _scaleCheckedAt = -99f;

        private static void UpdateScale()
        {
            float now = Time.unscaledTime;
            if (now - _scaleCheckedAt < 1f && _scaleCheckedAt > 0f) return;
            _scaleCheckedAt = now;
            float canvasScale = 0f;
            try
            {
                if (_windowsCanvas == null)
                {
                    foreach (Canvas c in UnityEngine.Object.FindObjectsOfType<Canvas>())
                    {
                        if (c != null && c.isRootCanvas && c.name == "Canvas - Windows") { _windowsCanvas = c; break; }
                    }
                }
                if (_windowsCanvas != null) canvasScale = _windowsCanvas.scaleFactor;
            }
            catch { }
            float s = canvasScale > 0.1f ? canvasScale * 0.5f : Screen.height / 840f;
            s = Mathf.Min(s, Screen.height / 760f);
            Scale = Mathf.Clamp(s, 1f, 4f);
        }

        private static Matrix4x4 ScaleMatrix => Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));

        // ---------- setup ----------

        public static void Ensure()
        {
            if (!_ready)
            {
                _ready = true;
                UpdateScale();
                BuildStyles(null);
            }
            // the game's art is read once, outside a repaint (reading it switches render targets)
            if (!_artTried && Event.current != null && Event.current.type != EventType.Repaint)
            {
                _artTried = true;
                try
                {
                    var art = LoadGameArt();
                    if (art != null)
                    {
                        BuildStyles(art);
                        _gameArt = true;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[" + typeof(GameUiStyle).Namespace + "] game window art not available, using the drawn look: " + e.Message);
                }
            }
        }

        private sealed class Art
        {
            public Texture2D Window, Frame, Plate, Button, ButtonHover, ButtonActive, ButtonOn, ButtonOnHover, Close, Field, Tooltip;
            public RectOffset WindowB, FrameB, PlateB, ButtonB, ButtonActiveB, CloseB, FieldB, TooltipB;
        }

        private static Art LoadGameArt()
        {
            string[] names =
            {
                "windowBig", "windowEmptyFrame", "windowNamePlate", "special_buttonGray", "special_buttonGray_insides",
                "windowBigCloseSliced", "iconClose", "tooltip_rounded_2",
            };
            var want = new HashSet<string>(names);
            var found = new Dictionary<string, Sprite>();
            foreach (Sprite s in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (s != null && s.texture != null && want.Contains(s.name) && !found.ContainsKey(s.name)) found[s.name] = s;
            }
            if (!found.ContainsKey("windowBig") || !found.ContainsKey("special_buttonGray")) return null;

            _font = null;
            foreach (Font f in Resources.FindObjectsOfTypeAll<Font>())
            {
                if (f != null && f.name == "Roboto-Bold") { _font = f; break; }
            }

            var rts = new Dictionary<Texture, RenderTexture>();
            RenderTexture prev = RenderTexture.active;
            var tex = new Dictionary<string, Texture2D>();
            try
            {
                foreach (var kv in found)
                {
                    Texture2D t = ReadSprite(kv.Value, rts);
                    if (t != null) tex[kv.Key] = t;
                }
            }
            finally
            {
                RenderTexture.active = prev;
                foreach (RenderTexture rt in rts.Values) RenderTexture.ReleaseTemporary(rt);
            }
            if (!tex.ContainsKey("windowBig") || !tex.ContainsKey("special_buttonGray")) return null;

            Texture2D Get(string n) => tex.TryGetValue(n, out Texture2D t) ? t : null;
            RectOffset B(string n) => found.TryGetValue(n, out Sprite s) ? new RectOffset((int)s.border.x, (int)s.border.z, (int)s.border.w, (int)s.border.y) : new RectOffset(4, 4, 4, 4);

            Texture2D btn = Get("special_buttonGray");
            var art = new Art
            {
                Window = Get("windowBig"), WindowB = B("windowBig"),
                Frame = Get("windowEmptyFrame"), FrameB = B("windowEmptyFrame"),
                Plate = Get("windowNamePlate"), PlateB = B("windowNamePlate"),
                Button = btn, ButtonB = B("special_buttonGray"),
                ButtonHover = Recolor(btn, c => new Color(c.r * 1.22f, c.g * 1.22f, c.b * 1.18f, c.a)),
                ButtonActive = Get("special_buttonGray_insides") ?? btn, ButtonActiveB = Get("special_buttonGray_insides") != null ? B("special_buttonGray_insides") : B("special_buttonGray"),
                // "on" is the same stone button in green, so switches read like the game's green-framed active laws
                ButtonOn = Recolor(btn, c => { float l = (c.r + c.g + c.b) / 3f; return new Color(l * 0.50f, l * 1.30f + 0.04f, l * 0.55f, c.a); }),
                Close = Get("windowBigCloseSliced"), CloseB = B("windowBigCloseSliced"),
                Field = null, FieldB = null, // the game's name-edit plate reads as a black bar here; the drawn dark-stone field fits better
                Tooltip = Get("tooltip_rounded_2"), TooltipB = B("tooltip_rounded_2"),
            };
            art.ButtonOnHover = Recolor(art.ButtonOn, c => new Color(c.r * 1.15f, c.g * 1.15f, c.b * 1.15f, c.a));
            _closeIcon = Get("iconClose");
            return art;
        }

        private static Texture2D ReadSprite(Sprite s, Dictionary<Texture, RenderTexture> rts)
        {
            Rect r = s.textureRect;
            // a tightly packed sprite has lost its transparent margin (its slicing would be off), and a rotated one reads sideways
            if (Mathf.Abs(r.width - s.rect.width) > 0.5f || Mathf.Abs(r.height - s.rect.height) > 0.5f) return null;
            if (s.packed && s.packingRotation != SpritePackingRotation.None) return null;
            if (!rts.TryGetValue(s.texture, out RenderTexture rt))
            {
                rt = RenderTexture.GetTemporary(s.texture.width, s.texture.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(s.texture, rt);
                rts[s.texture] = rt;
            }
            RenderTexture.active = rt;
            int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.ReadPixels(new Rect(Mathf.Round(r.x), Mathf.Round(r.y), w, h), 0, 0);
            t.Apply();
            return t;
        }

        private static Texture2D Recolor(Texture2D src, Func<Color, Color> f)
        {
            if (src == null) return null;
            Color[] px = src.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = f(px[i]);
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        private static void BuildStyles(Art art)
        {
            // the game's colors: orange titles, white text, a soft grey-green for notes
            Color title     = new Color(1.000f, 0.607f, 0.110f, 1f);
            Color text      = new Color(0.96f, 0.96f, 0.93f, 1f);
            Color muted     = new Color(0.78f, 0.81f, 0.72f, 1f);
            Color hint      = new Color(0.60f, 0.95f, 0.58f, 1f);

            // fallback: the drawn look, in the game's stone colors
            Color outline   = Hex(0x1E, 0x20, 0x1A, 1f);
            Color stone     = Hex(0x4A, 0x4D, 0x42, 0.98f);
            Color stoneHead = Hex(0x5A, 0x5E, 0x50, 0.98f);
            Color stoneHi   = Hex(0x7A, 0x80, 0x6C, 1f);
            Color stoneLo   = Hex(0x33, 0x35, 0x2D, 1f);
            Color btnFill   = Hex(0x5C, 0x5C, 0x5C, 0.98f);
            Color btnHover  = Hex(0x72, 0x72, 0x72, 1f);
            Color btnPress  = Hex(0x48, 0x4C, 0x44, 1f);
            Color green     = Hex(0x3C, 0x7A, 0x3E, 0.98f);
            Color greenHov  = Hex(0x4C, 0x92, 0x4E, 1f);
            Color red       = Hex(0xC8, 0x3A, 0x2E, 0.98f);

            Texture2D window = art?.Window ?? MakeWindowTex(stone, stoneHead, outline, stoneHi, stoneLo);
            Texture2D frame = art?.Frame ?? window;
            Texture2D plate = art?.Plate ?? MakeBevelTex(stoneHead, outline, stoneHi, stoneLo);
            Texture2D button = art?.Button ?? MakeBevelTex(btnFill, outline, stoneHi, stoneLo);
            Texture2D buttonHover = art?.ButtonHover ?? MakeBevelTex(btnHover, outline, stoneHi, stoneLo);
            Texture2D buttonActive = art?.ButtonActive ?? MakeBevelTex(btnPress, outline, stoneLo, stoneHi);
            Texture2D buttonOn = art?.ButtonOn ?? MakeBevelTex(green, outline, stoneHi, stoneLo);
            Texture2D buttonOnHover = art?.ButtonOnHover ?? MakeBevelTex(greenHov, outline, stoneHi, stoneLo);
            Texture2D close = art?.Close ?? MakeBevelTex(red, outline, stoneHi, stoneLo);
            Texture2D field = art?.Field ?? MakeBevelTex(Hex(0x38, 0x3B, 0x32, 0.98f), outline, stoneLo, stoneHi);
            Texture2D tooltip = art?.Tooltip ?? MakeBevelTex(Hex(0x1C, 0x22, 0x2E, 0.98f), outline, Hex(0x3A, 0x44, 0x56, 1f), outline);
            _dividerTex = MakeSolidTex(new Color(title.r, title.g, title.b, 0.45f));

            RectOffset bWindow = art?.WindowB ?? new RectOffset(6, 6, 26, 6);
            RectOffset bFrame = art?.FrameB ?? new RectOffset(6, 6, 26, 6);
            RectOffset bPlate = art?.PlateB ?? new RectOffset(4, 4, 4, 4);
            RectOffset bButton = art?.ButtonB ?? new RectOffset(4, 4, 4, 4);
            RectOffset bActive = art?.ButtonActiveB ?? bButton;
            RectOffset bClose = art?.CloseB ?? new RectOffset(4, 4, 4, 4);
            RectOffset bField = art?.FieldB ?? new RectOffset(4, 4, 4, 4);
            RectOffset bTip = art?.TooltipB ?? new RectOffset(4, 4, 4, 4);
            bool game = art != null;

            GUIStyle Win(Texture2D bg, RectOffset border, RectOffset padding, float titleY)
            {
                var st = new GUIStyle(GUI.skin.window)
                {
                    border = border,
                    padding = padding,
                    contentOffset = new Vector2(0f, titleY - padding.top),
                    alignment = TextAnchor.UpperCenter,
                    fontStyle = game ? FontStyle.Normal : FontStyle.Bold,
                    fontSize = 14,
                    font = _font,
                    clipping = TextClipping.Clip,
                };
                st.normal.background = bg;
                st.onNormal.background = bg;
                st.normal.textColor = title;
                st.onNormal.textColor = title;
                return st;
            }
            // the big window's title sits in its raised notch; the plain frame's just inside its top edge
            WindowStyle = game ? Win(window, bWindow, new RectOffset(18, 18, 40, 16), 11f) : Win(window, bWindow, new RectOffset(12, 12, 30, 10), 6f);
            FrameStyle = game ? Win(frame, bFrame, new RectOffset(14, 14, 32, 12), 11f) : Win(frame, bFrame, new RectOffset(12, 12, 30, 10), 6f);
            PlateStyle = Win(plate, bPlate, new RectOffset(8, 8, 4, 4), 4f);
            PlateStyle.fontSize = 12;

            GUIStyle Text(int size, Color col, bool bold)
            {
                var st = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true, font = _font, fontStyle = bold && !game ? FontStyle.Bold : FontStyle.Normal };
                st.normal.textColor = col;
                return st;
            }
            HeaderStyle = Text(12, title, true);
            LabelStyle = Text(12, text, false);
            SubtleStyle = Text(11, muted, false);

            ButtonStyle = new GUIStyle(GUI.skin.button)
            {
                border = bButton,
                padding = new RectOffset(8, 8, 5, 6),
                margin = new RectOffset(2, 2, 3, 3),
                fontSize = 12,
                fontStyle = game ? FontStyle.Normal : FontStyle.Bold,
                font = _font,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            ButtonStyle.normal.background = button;
            ButtonStyle.hover.background = buttonHover;
            ButtonStyle.active.background = buttonActive;
            ButtonStyle.focused.background = button;
            ButtonStyle.normal.textColor = text;
            ButtonStyle.hover.textColor = Color.white;
            ButtonStyle.active.textColor = title;
            if (game && bActive.left != bButton.left)
            {
                // the pressed sprite has its own slicing; IMGUI uses one border per style, so pressing keeps the normal one
                ButtonStyle.active.background = buttonHover;
            }

            ToggleOnStyle = new GUIStyle(ButtonStyle);
            ToggleOnStyle.normal.background = buttonOn;
            ToggleOnStyle.hover.background = buttonOnHover;
            ToggleOnStyle.active.background = buttonOn;
            ToggleOnStyle.focused.background = buttonOn;
            ToggleOnStyle.normal.textColor = Color.white;
            ToggleOnStyle.hover.textColor = Color.white;

            CloseButtonStyle = new GUIStyle(ButtonStyle)
            {
                border = bClose,
                padding = new RectOffset(3, 3, 3, 3),
                margin = new RectOffset(0, 0, 0, 0),
                imagePosition = _closeIcon != null ? ImagePosition.ImageOnly : ImagePosition.TextOnly,
            };
            CloseButtonStyle.normal.background = close;
            CloseButtonStyle.hover.background = close;
            CloseButtonStyle.active.background = close;
            CloseButtonStyle.focused.background = close;

            TextFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                border = bField,
                padding = new RectOffset(6, 6, 4, 4),
                fontSize = 12,
                font = _font
            };
            TextFieldStyle.normal.background = field;
            TextFieldStyle.focused.background = field;
            TextFieldStyle.hover.background = field;
            TextFieldStyle.normal.textColor = text;
            TextFieldStyle.focused.textColor = Color.white;

            _tooltipBoxStyle = new GUIStyle(GUI.skin.box) { border = bTip, padding = new RectOffset(10, 10, 8, 8) };
            _tooltipBoxStyle.normal.background = tooltip;
            _tooltipTitleStyle = Text(12, title, true);
            _tooltipTitleStyle.padding = new RectOffset(0, 0, 0, 2);
            _tooltipBodyStyle = Text(11, text, false);
            _tooltipBodyStyle.padding = new RectOffset(0, 0, 2, 0);
            _tooltipHintStyle = Text(11, hint, false);
            _tooltipHintStyle.fontStyle = FontStyle.Italic;
            _tooltipHintStyle.padding = new RectOffset(0, 0, 3, 0);

            // a skin for what the mods draw with IMGUI's defaults (scroll bars, sliders, plain labels): the game's font and stone colors
            if (_skin == null) _skin = UnityEngine.Object.Instantiate(GUI.skin);
            _skin.hideFlags = HideFlags.HideAndDontSave;
            _skin.font = _font;
            Texture2D track = MakeBevelTex(Hex(0x2A, 0x2C, 0x26, 0.9f), outline, stoneLo, stoneLo);
            Texture2D thumb = MakeBevelTex(Hex(0x8A, 0x8E, 0x7C, 1f), outline, Hex(0xB4, 0xB8, 0xA4, 1f), stoneLo);
            Texture2D thumbHover = MakeBevelTex(Hex(0xA4, 0xA8, 0x94, 1f), outline, Hex(0xC8, 0xCC, 0xB8, 1f), stoneLo);
            _skin.verticalScrollbar.normal.background = track;
            _skin.verticalScrollbar.border = new RectOffset(3, 3, 3, 3);
            _skin.verticalScrollbarThumb.normal.background = thumb;
            _skin.verticalScrollbarThumb.hover.background = thumbHover;
            _skin.verticalScrollbarThumb.active.background = thumbHover;
            _skin.verticalScrollbarThumb.border = new RectOffset(3, 3, 3, 3);
            _skin.horizontalScrollbar.normal.background = track;
            _skin.horizontalScrollbarThumb.normal.background = thumb;
            _skin.horizontalSlider.normal.background = track;
            _skin.horizontalSlider.border = new RectOffset(3, 3, 3, 3);
            _skin.horizontalSliderThumb.normal.background = buttonOn;
            _skin.horizontalSliderThumb.hover.background = buttonOnHover;
            _skin.horizontalSliderThumb.active.background = buttonOnHover;
            _skin.horizontalSliderThumb.border = new RectOffset(2, 2, 2, 2);
            _skin.label.font = _font;
            _skin.label.normal.textColor = text;
            _skin.button.font = _font;
            _skin.toggle.font = _font;
            _skin.toggle.normal.textColor = text;
            _skin.textField.font = _font;
        }

        // ---------- per frame ----------

        public static void BeginFrame()
        {
            Ensure();
            UpdateScale();
            if (Event.current.type == EventType.Layout)
            {
                _activeTooltip = _lastRepaintTooltip;
            }
            else if (Event.current.type == EventType.Repaint)
            {
                _currentRepaintTooltip = "";
            }
        }

        /// <summary>The style a window of this size gets: the big stone window when it's tall enough for its frame, the plain frame otherwise, a name plate for strips.</summary>
        public static GUIStyle StyleFor(Rect r)
        {
            Ensure();
            if (r.height < 60f) return PlateStyle;
            if (_gameArt && (r.height < 250f || r.width < 230f)) return FrameStyle;
            return WindowStyle;
        }

        /// <summary>GUI.Window at the game's window size, in the game's look, kept on screen. Rects are in suite units (see <see cref="Scale"/>); the window keeps its size when the screen is too small to show all of it.</summary>
        public static Rect Window(int id, Rect rect, GUI.WindowFunction func, string text, GUIStyle style = null)
        {
            Ensure();
            rect = RememberedPosition(id, rect);
            float sw = ScreenWidth, sh = ScreenHeight;
            var draw = new Rect(rect.x, rect.y, Mathf.Min(rect.width, sw), Mathf.Min(rect.height, sh));
            draw.x = Mathf.Clamp(draw.x, 0f, Mathf.Max(0f, sw - draw.width));
            draw.y = Mathf.Clamp(draw.y, 0f, Mathf.Max(0f, sh - draw.height));
            Matrix4x4 prevMatrix = GUI.matrix;
            GUISkin prevSkin = GUI.skin;
            Rect moved;
            try
            {
                GUI.matrix = ScaleMatrix;
                if (_skin != null) GUI.skin = _skin;
                moved = GUI.Window(id, draw, func, text, StyleFor(draw));
            }
            finally
            {
                GUI.matrix = prevMatrix;
                GUI.skin = prevSkin;
            }
            MarkBlocked(id, moved);
            if (Mathf.Abs(moved.x - draw.x) > 0.01f || Mathf.Abs(moved.y - draw.y) > 0.01f) RememberPosition(id, moved);
            return new Rect(moved.x, moved.y, rect.width, rect.height);
        }

        // where the player last dragged each window (in the game's own PlayerPrefs, so every suite mod shares
        // one place and nothing is written until a window is actually dragged)
        private static readonly HashSet<int> _positionLoaded = new HashSet<int>();

        private static string PositionKey(int id) => "wbsuite.window." + id;

        private static Rect RememberedPosition(int id, Rect rect)
        {
            if (!_positionLoaded.Add(id)) return rect;
            try
            {
                string v = PlayerPrefs.GetString(PositionKey(id), "");
                string[] p = v.Split(',');
                if (p.Length == 2
                    && float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y))
                {
                    return new Rect(x, y, rect.width, rect.height);
                }
            }
            catch { }
            return rect;
        }

        private static void RememberPosition(int id, Rect r)
        {
            try
            {
                PlayerPrefs.SetString(PositionKey(id), r.x.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "," + r.y.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch { }
        }

        private static SuiteWindowBlockers _blockers;

        private static void MarkBlocked(int id, Rect r)
        {
            try
            {
                if (_blockers == null)
                {
                    var go = new GameObject("SuiteWindowBlockers_" + typeof(GameUiStyle).Namespace);
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    var canvas = go.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 30000;
                    go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
                    _blockers = go.AddComponent<SuiteWindowBlockers>();
                }
                RectTransform rt;
                if (!_blockers.Panels.TryGetValue(id, out var kv) || kv.Key == null)
                {
                    var panel = new GameObject("window_" + id, typeof(RectTransform));
                    panel.transform.SetParent(_blockers.transform, false);
                    var img = panel.AddComponent<UnityEngine.UI.Image>();
                    img.color = new Color(0f, 0f, 0f, 0f);
                    img.raycastTarget = true;
                    rt = (RectTransform)panel.transform;
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                }
                else rt = kv.Key;
                float s = Scale;
                // the canvas has no scaler, so its units are screen pixels
                float k = 1f / Mathf.Max(0.01f, _blockers.GetComponent<Canvas>().scaleFactor);
                rt.anchoredPosition = new Vector2(r.x * s * k, -r.y * s * k);
                rt.sizeDelta = new Vector2(r.width * s * k, r.height * s * k);
                if (!rt.gameObject.activeSelf) rt.gameObject.SetActive(true);
                _blockers.Panels[id] = new KeyValuePair<RectTransform, int>(rt, Time.frameCount);
            }
            catch
            {
                // a missing panel only means clicks reach the map again, as before 1.2.3
            }
        }

        /// <summary>A plate across the top middle of the screen (for status lines), at the suite's size.</summary>
        public static void TopBanner(string text, float width)
        {
            Ensure();
            UpdateScale();
            Matrix4x4 prev = GUI.matrix;
            try
            {
                GUI.matrix = ScaleMatrix;
                var rect = new Rect((ScreenWidth - width) * 0.5f, 4f, width, 24f);
                GUI.Box(rect, GUIContent.none, PlateStyle);
                GUI.Label(new Rect(rect.x + 8, rect.y + 3, rect.width - 16, rect.height - 6), text, SubtleStyle);
            }
            finally
            {
                GUI.matrix = prev;
            }
        }

        public static void CaptureTooltip()
        {
            if (Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(GUI.tooltip))
            {
                _currentRepaintTooltip = GUI.tooltip;
            }
        }

        public static bool Button(string text, string tooltip, params GUILayoutOption[] options)
        {
            Ensure();
            return GUILayout.Button(new GUIContent(text, tooltip ?? ""), ButtonStyle, options);
        }

        public static bool ToggleButton(string text, bool isOn, string tooltip, params GUILayoutOption[] options)
        {
            Ensure();
            return GUILayout.Button(new GUIContent(text, tooltip ?? ""), isOn ? ToggleOnStyle : ButtonStyle, options);
        }

        public static void Label(string text, string tooltip = null, bool isHeader = false)
        {
            Ensure();
            GUILayout.Label(new GUIContent(text, tooltip ?? ""), isHeader ? HeaderStyle : LabelStyle);
        }

        public static void Subtle(string text, string tooltip = null)
        {
            Ensure();
            GUILayout.Label(new GUIContent(text, tooltip ?? ""), SubtleStyle);
        }

        public static float SliderRow(string labelText, float value, float min, float max, string tooltip)
        {
            Ensure();
            GUILayout.Label(new GUIContent(labelText, tooltip ?? ""), LabelStyle);
            Rect r = GUILayoutUtility.GetRect(10f, 18f, GUILayout.ExpandWidth(true));
            float next = GUI.HorizontalSlider(r, value, min, max);
            if (!string.IsNullOrEmpty(tooltip) && r.Contains(Event.current.mousePosition) && Event.current.type == EventType.Repaint)
            {
                _currentRepaintTooltip = tooltip;
            }
            return next;
        }

        public static void DrawCloseButton(Rect windowRect, Action onClose)
        {
            Ensure();
            GUIStyle st = StyleFor(windowRect);
            // on the big window the X sits on the stone corner beside the title notch, like the game's own close button
            Rect closeRect = st == WindowStyle && _gameArt
                ? new Rect(windowRect.width - 38f, 24f, 24f, 24f)
                : st == PlateStyle ? new Rect(windowRect.width - 22f, 2f, 18f, 18f) : new Rect(windowRect.width - 30f, 6f, 22f, 22f);
            var content = _closeIcon != null
                ? new GUIContent(_closeIcon, "Close|Hide this window.|Open it again from the Suite: Windows tab.")
                : new GUIContent("X", "Close|Hide this window.|Open it again from the Suite: Windows tab.");
            if (GUI.Button(closeRect, content, CloseButtonStyle))
            {
                onClose?.Invoke();
            }
        }

        public static void DrawTooltip(int tooltipWindowId)
        {
            if (Event.current.type == EventType.Repaint)
            {
                _lastRepaintTooltip = _currentRepaintTooltip;
            }
            if (string.IsNullOrEmpty(_activeTooltip)) return;
            Ensure();

            string[] parts = _activeTooltip.Split('|');
            string title = parts.Length >= 2 ? parts[0].Trim() : "";
            string body  = parts.Length >= 2 ? parts[1].Trim() : parts[0].Trim();
            string hint  = parts.Length >= 3 ? parts[2].Trim() : "";

            const float maxWidth = 270f;
            float innerW = maxWidth - 20f;

            float h = 16f;
            float titleH = 0f;
            float bodyH = 0f;
            float hintH = 0f;

            if (!string.IsNullOrEmpty(title))
            {
                titleH = _tooltipTitleStyle.CalcHeight(new GUIContent(title), innerW);
                h += titleH + 5f;
            }
            if (!string.IsNullOrEmpty(body))
            {
                bodyH = _tooltipBodyStyle.CalcHeight(new GUIContent(body), innerW);
                h += bodyH;
            }
            if (!string.IsNullOrEmpty(hint))
            {
                hintH = _tooltipHintStyle.CalcHeight(new GUIContent(hint), innerW);
                h += hintH;
            }

            // the mouse is in screen pixels out here; the tooltip is drawn at the suite's size
            Vector2 mouse = GUIUtility.GUIToScreenPoint(Event.current.mousePosition) / Scale;
            float sw = ScreenWidth, sh = ScreenHeight;
            float x = mouse.x + 16f;
            float y = mouse.y + 18f;
            if (x + maxWidth > sw - 8f) x = mouse.x - maxWidth - 12f;
            if (y + h > sh - 8f) y = mouse.y - h - 12f;
            x = Mathf.Clamp(x, 8f, Mathf.Max(8f, sw - maxWidth - 8f));
            y = Mathf.Clamp(y, 8f, Mathf.Max(8f, sh - h - 8f));

            Rect tipRect = new Rect(x, y, maxWidth, h);
            Matrix4x4 prev = GUI.matrix;
            try
            {
                GUI.matrix = ScaleMatrix;
                GUI.Window(tooltipWindowId, tipRect, _ =>
                {
                    float cy = 8f;
                    if (!string.IsNullOrEmpty(title))
                    {
                        GUI.Label(new Rect(10f, cy, innerW, titleH + 2f), title, _tooltipTitleStyle);
                        cy += titleH + 2f;
                        GUI.DrawTexture(new Rect(10f, cy, innerW, 1f), _dividerTex);
                        cy += 3f;
                    }
                    if (!string.IsNullOrEmpty(body))
                    {
                        GUI.Label(new Rect(10f, cy, innerW, bodyH + 2f), body, _tooltipBodyStyle);
                        cy += bodyH;
                    }
                    if (!string.IsNullOrEmpty(hint))
                    {
                        GUI.Label(new Rect(10f, cy, innerW, hintH + 2f), hint, _tooltipHintStyle);
                    }
                }, GUIContent.none, _tooltipBoxStyle);
                GUI.BringWindowToFront(tooltipWindowId);
            }
            finally
            {
                GUI.matrix = prev;
            }
        }

        private static Color Hex(byte r, byte g, byte b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

        private static Texture2D MakeSolidTex(Color col)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, col);
            t.Apply();
            return t;
        }

        private static Texture2D MakeBevelTex(Color fill, Color outline, Color hi, Color lo)
        {
            const int sz = 16;
            var t = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    Color c = fill;
                    if (x == 0 || y == 0 || x == sz - 1 || y == sz - 1) c = outline;
                    else if (y == sz - 2 || x == 1) c = hi;
                    else if (y == 1 || x == sz - 2) c = lo;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }

        private static Texture2D MakeWindowTex(Color fill, Color headerFill, Color outline, Color hi, Color lo)
        {
            const int w = 32;
            const int h = 48;
            const int headerH = 24;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool inHeader = y >= h - headerH;
                    Color c = inHeader ? headerFill : fill;
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) c = outline;
                    else if (x == 1 || y == h - 2) c = hi;
                    else if (x == w - 2 || y == 1) c = lo;
                    else if (x == 2 || y == 2 || x == w - 3 || y == h - 3) c = outline;
                    else if (y == h - headerH) c = lo;
                    else if (y == h - headerH + 1) c = hi;
                    t.SetPixel(x, y, c);
                }
            }
            t.Apply();
            return t;
        }
    }
}
