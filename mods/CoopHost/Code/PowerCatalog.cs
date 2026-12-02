using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CoopHost
{
    /// <summary>
    /// The god powers a guest can use: the game's own toolbar tabs (drawing, kingdoms, creatures,
    /// bombs, nature, other) in the game's order, so creatures and powers other mods add show up
    /// too. Powers that open windows, toggle world laws or pick units are left out; what's left acts
    /// on a tile, exactly as a click of the host's own mouse would.
    /// </summary>
    public static class PowerCatalog
    {
        // powers that hurt: a guest needs the "everything" permission for them
        private static readonly string[] Destructive =
        {
            "bomb", "nuke", "napalm", "meteor", "tornado", "earthquake", "acid", "lava", "fire", "goo", "curse",
            "plague", "madness", "lightning", "tsunami", "volcano", "geyser", "blood", "zombie", "infect", "explos",
            "czar", "atomic", "antimatter", "death", "skull", "demon", "dragon", "ufo", "alien", "cloud_of",
            "evil", "crab_mega", "heat", "black_hole", "remove", "eraser", "destroy", "void", "dust_black", "tumor",
        };

        private static readonly Dictionary<string, string> IconCache = new Dictionary<string, string>();
        private static bool _iconWarned;

        public static bool IsDestructive(GodPower p)
        {
            string id = p.id ?? "";
            foreach (string d in Destructive) if (id.Contains(d)) return true;
            return false;
        }

        /// <summary>A power a guest may use: one that acts on a tile, without windows, toggles or unit picking.</summary>
        public static bool Usable(GodPower p)
        {
            if (p == null || p.type == PowerActionType.PowerSpecial || p.toggle_action != null) return false;
            if (p.click_special_action != null) return false;
            if (p.click_action == null && p.click_brush_action == null && p.click_power_action == null && p.click_power_brush_action == null) return false;
            if (p.requires_premium && !Config.hasPremium) return false;
            try { if (!p.isAvailable()) return false; } catch { }
            return true;
        }

        /// <summary>Tabs with their powers in the game's order, plus every brush size.</summary>
        public static JObject Build()
        {
            var tabs = new JArray();
            var seen = new HashSet<string>();
            foreach (PowersTab tab in Resources.FindObjectsOfTypeAll<PowersTab>().OrderBy(TabOrder))
            {
                PowerTabAsset asset = null;
                try { asset = tab.getAsset(); } catch { }
                if (asset == null || !asset.tab_type_main) continue;
                var buttons = tab.GetComponentsInChildren<PowerButton>(true)
                    .OrderBy(b => b.transform.GetSiblingIndex()).ToList();
                var powers = new JArray();
                foreach (PowerButton b in buttons)
                {
                    GodPower p = b != null ? b.godPower : null;
                    if (!Usable(p) || !seen.Add(p.id)) continue;
                    powers.Add(Describe(p, b));
                }
                if (powers.Count == 0) continue;
                string name = asset.id;
                try { if (!string.IsNullOrEmpty(asset.locale_key)) name = LocalizedTextManager.getText(asset.locale_key); } catch { }
                tabs.Add(new JObject { ["id"] = asset.id, ["name"] = name, ["powers"] = powers });
            }

            var brushes = new JArray();
            foreach (BrushData b in AssetManager.brush_library.list)
            {
                if (b != null && b.id.StartsWith("circ_") && b.show_in_brush_window) brushes.Add(b.size);
            }
            return new JObject { ["tabs"] = tabs, ["brushes"] = brushes };
        }

        private static int TabOrder(PowersTab t)
        {
            // the toolbar's own order, left to right
            string[] order = { "main", "drawing", "kingdoms", "creatures", "nature", "bombs", "other" };
            string id = "";
            try { id = t.getAsset()?.id ?? ""; } catch { }
            int i = Array.IndexOf(order, id);
            return i < 0 ? 99 : i;
        }

        private static JObject Describe(GodPower p, PowerButton button)
        {
            string name = p.id;
            try { name = p.getTranslatedName(); } catch { }
            return new JObject
            {
                ["id"] = p.id,
                ["name"] = name,
                ["icon"] = Icon(p, button),
                ["hold"] = p.hold_action,
                ["interval"] = p.click_interval,
                ["sizes"] = p.show_tool_sizes,
                ["harm"] = IsDestructive(p),
                ["kind"] = p.type.ToString(),
            };
        }

        /// <summary>The power's toolbar icon as a base64 PNG (cached; the game's atlases aren't readable, so it's copied through the GPU).</summary>
        private static string Icon(GodPower p, PowerButton button)
        {
            if (IconCache.TryGetValue(p.id, out string cached)) return cached;
            string png = "";
            try
            {
                // most powers' icons are only on their toolbar button
                Sprite s = button != null && button.icon != null ? button.icon.sprite : null;
                if (s == null) s = p.getIconSprite();
                if (s != null) png = Convert.ToBase64String(SpritePng(s));
            }
            catch (Exception e)
            {
                if (!_iconWarned) { _iconWarned = true; Debug.LogWarning($"[CoopHost] icon for {p.id}: {e.Message}"); }
            }
            IconCache[p.id] = png;
            return png;
        }

        private static Material _spriteMat;

        /// <summary>
        /// A sprite as PNG bytes. The game's icons live in atlases that aren't readable and are often
        /// packed tightly (by shape), so the sprite's own mesh is drawn into a small render texture
        /// and read back from there.
        /// </summary>
        public static byte[] SpritePng(Sprite s)
        {
            int w = Mathf.Clamp(Mathf.RoundToInt(s.rect.width), 1, 128), h = Mathf.Clamp(Mathf.RoundToInt(s.rect.height), 1, 128);
            if (_spriteMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (sh == null) throw new Exception("no sprite shader");
                _spriteMat = new Material(sh);
            }
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0, 0, 0, 0));
                _spriteMat.mainTexture = s.texture;
                _spriteMat.SetPass(0);
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, w, 0, h);
                Vector2[] v = s.vertices, uv = s.uv;
                ushort[] tri = s.triangles;
                Bounds b = s.bounds;
                float sx = w / Mathf.Max(1e-5f, b.size.x), sy = h / Mathf.Max(1e-5f, b.size.y);
                GL.Begin(GL.TRIANGLES);
                GL.Color(Color.white);
                for (int i = 0; i < tri.Length; i++)
                {
                    int k = tri[i];
                    GL.TexCoord2(uv[k].x, uv[k].y);
                    GL.Vertex3((v[k].x - b.min.x) * sx, (v[k].y - b.min.y) * sy, 0f);
                }
                GL.End();
                GL.PopMatrix();
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        /// <summary>
        /// Use a power on a tile as a click of the host's mouse would (PlayerControl.clickedFinal),
        /// with the guest's brush size instead of the host's; the host's brush and drawing state are
        /// put back right after.
        /// </summary>
        public static string Use(GodPower p, WorldTile tile, int size)
        {
            if (!Usable(p)) return "That power can't be used from co-op.";
            MapBox world = MapBox.instance;
            PlayerControl pc = world?.player_control;
            string oldBrush = Config.current_brush;
            WorldTile oldTile = pc?.first_pressed_tile;
            TileType oldType = pc?.first_pressed_type;
            TopTileType oldTop = pc?.first_pressed_top_type;
            try
            {
                string brush = "circ_" + Mathf.Clamp(size, 0, 50);
                if (AssetManager.brush_library.get(brush) != null) Config.current_brush = brush;
                if (pc != null)
                {
                    pc.first_pressed_tile = tile;
                    pc.first_pressed_type = tile.main_type;
                    pc.first_pressed_top_type = tile.top_type;
                }
                if (p.click_power_brush_action != null) p.click_power_brush_action(tile, p);
                else if (p.click_power_action != null) p.click_power_action(tile, p);
                else if (p.click_brush_action != null) p.click_brush_action(tile, p.id);
                else if (p.click_action != null) p.click_action(tile, p.id);
                return null;
            }
            finally
            {
                if (!string.IsNullOrEmpty(oldBrush)) Config.current_brush = oldBrush;
                if (pc != null)
                {
                    pc.first_pressed_tile = oldTile;
                    pc.first_pressed_type = oldType;
                    pc.first_pressed_top_type = oldTop;
                }
            }
        }
    }
}
