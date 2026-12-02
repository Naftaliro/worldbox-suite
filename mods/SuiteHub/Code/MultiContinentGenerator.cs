using System;
using UnityEngine;

namespace SuiteHub
{
    public enum ContinentLayout
    {
        TwinContinentsEastWest = 0,
        FourQuadrants = 1,
        NorthSouthDivide = 2,
        SuperArchipelago = 3
    }

    public enum BiomeTheme
    {
        TemperateGrass = 0,
        LushJungle = 1,
        SunSavanna = 2,
        EnchantedForest = 3,
        FrozenPermafrost = 4,
        InfernalVolcanic = 5,
        MysticSwamp = 6
    }

    public static class MultiContinentGenerator
    {
        private static Rect _rect = new Rect(340, 96, 360, 415);

        private static readonly (string label, int wChunks, int hChunks)[] SizePresets =
        {
            ("Twin Standard (8x4 chunks)", 8, 4),
            ("Twin Wide (10x4 chunks)", 10, 4),
            ("Continental Wide (12x6 chunks)", 12, 6),
            ("Colossal Square (12x12 chunks)", 12, 12),
            ("Mega Twin (16x8 chunks)", 16, 8),
            ("Continental Square (16x16 chunks)", 16, 16),
            ("Ultra Twin (20x10 chunks)", 20, 10),
        };

        private static int _sizeIdx = 1;
        private static ContinentLayout _layout = ContinentLayout.TwinContinentsEastWest;
        private static BiomeTheme _biomeA = BiomeTheme.TemperateGrass;
        private static BiomeTheme _biomeB = BiomeTheme.LushJungle;
        private static float _channelWidthFrac = 0.16f;
        private static bool _steppingStoneIslands = true;
        private static bool _seedCivilizations = true;
        private static string _statusMsg = "Ready to sculpt a fresh multi-continent world.";

        // Generating wipes the open world, so it takes a second click within this many seconds
        private const float ConfirmWindowSeconds = 5f;
        private static float _armedUntil = -1f;

        public static void Draw(System.Action onClose)
        {
            _rect = GameUiStyle.Window(941211, _rect, id => DrawContent(onClose), "Multi-Continent World Builder", GameUiStyle.WindowStyle);
        }

        private static void DrawContent(System.Action onClose)
        {
            GameUiStyle.DrawCloseButton(_rect, onClose);
            var preset = SizePresets[_sizeIdx];
            GameUiStyle.Subtle("Sculpt a fresh pre-stitched multi-continent map right in-game.");
            GUILayout.Space(4);

            if (GameUiStyle.Button($"Map Size: {preset.label}", "World Dimensions|Click to cycle map presets from Twin Standard (8x4 chunks) up to Ultra Twin (20x10 chunks).|1 chunk = 64x64 tiles"))
            {
                _sizeIdx = (_sizeIdx + 1) % SizePresets.Length;
            }

            if (GameUiStyle.Button($"Layout: {_layout}", "Continent Layout|Choose how landmasses are divided: East/West twins, Four Quadrants, North/South divide, or Super Archipelago."))
            {
                int count = Enum.GetValues(typeof(ContinentLayout)).Length;
                _layout = (ContinentLayout)(((int)_layout + 1) % count);
            }

            if (GameUiStyle.Button($"Continent A Biome: {_biomeA}", "Primary Continent Biome|Click to cycle the dominant biome painted across Continent A (grass, jungle, savanna, enchanted, permafrost, infernal, swamp)."))
            {
                int count = Enum.GetValues(typeof(BiomeTheme)).Length;
                _biomeA = (BiomeTheme)(((int)_biomeA + 1) % count);
            }

            if (GameUiStyle.Button($"Continent B Biome: {_biomeB}", "Secondary Continent Biome|Click to cycle the dominant biome painted across Continent B for contrasting civilizations."))
            {
                int count = Enum.GetValues(typeof(BiomeTheme)).Length;
                _biomeB = (BiomeTheme)(((int)_biomeB + 1) % count);
            }

            GUILayout.Space(4);
            _channelWidthFrac = GameUiStyle.SliderRow(
                $"Ocean Divide Width: {(int)(_channelWidthFrac * 100)}%",
                _channelWidthFrac,
                0.06f,
                0.30f,
                "Ocean Channel Width|Controls how wide the sea separating the continents will be. Narrower channels encourage early sea bridges and raids.");

            if (GameUiStyle.ToggleButton(
                $"Stepping-Stone Islands: {(_steppingStoneIslands ? "ON" : "OFF")}",
                _steppingStoneIslands,
                "Stepping-Stone Archipelago|Scatters small contestable islands inside the central ocean divide as naval staging points."))
            {
                _steppingStoneIslands = !_steppingStoneIslands;
            }

            if (GameUiStyle.ToggleButton(
                $"Seed Starting Settlers: {(_seedCivilizations ? "ON" : "OFF")}",
                _seedCivilizations,
                "Seed Starting Settlers|Automatically drops 12 human settlers onto each continent so rival empires start building immediately."))
            {
                _seedCivilizations = !_seedCivilizations;
            }

            GUILayout.Space(8);
            bool armed = Time.unscaledTime < _armedUntil;
            if (GameUiStyle.Button(
                armed ? "Click again to replace this world" : "Generate Multi-Continent World Now",
                "Generate New World|Replaces the current map with a freshly generated multi-continent world using the settings above.|Asks for a second click. Save your current world first if you want to keep it!"))
            {
                _statusMsg = RequestGenerate();
            }

            GUILayout.Space(4);
            GameUiStyle.Label(_statusMsg, null, isHeader: true);
            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }

        public static string CyclePresetSummary()
        {
            int layoutCount = Enum.GetValues(typeof(ContinentLayout)).Length;
            _layout = (ContinentLayout)(((int)_layout + 1) % layoutCount);
            if (_layout == ContinentLayout.TwinContinentsEastWest)
            {
                _sizeIdx = (_sizeIdx + 1) % SizePresets.Length;
            }
            var preset = SizePresets[_sizeIdx];
            return $"World Builder: {_layout} · {preset.label}";
        }

        public static string CurrentSummary()
        {
            var preset = SizePresets[_sizeIdx];
            return $"{_layout} · {preset.label}";
        }

        /// <summary>
        /// First call arms, a second call within a few seconds generates. Both the bottom-bar button and
        /// the F2 window go through this, so one stray click can't wipe a world someone has run for hours.
        /// </summary>
        public static string RequestGenerate()
        {
            if (MapBox.instance == null) return "No active MapBox instance.";
            float now = Time.unscaledTime;
            if (now >= _armedUntil)
            {
                _armedUntil = now + ConfirmWindowSeconds;
                return $"This replaces the current world with a new {CurrentSummary()} map. Click again within {(int)ConfirmWindowSeconds} seconds to go ahead.";
            }
            _armedUntil = -1f;
            GenerateNow();
            return _statusMsg;
        }

        // Generation runs through the game's own new-map pipeline (MapBox.generateNewMap), which clears
        // the world, resizes it, builds the stats database, ages and laws, and finishes loading over
        // several frames. While a request is pending, the patches below swap in our size and replace the
        // game's terrain generator with PaintContinents. (Calling clearWorld/setMapSize directly from
        // gameplay threw inside SmoothLoader and left an empty, broken world.)
        private class PendingGeneration
        {
            public int WChunks;
            public int HChunks;
            public float StartedAt;
            public bool Painted;
            public WorldTile SeedA;
            public WorldTile SeedB;
        }

        private static PendingGeneration _pending;
        private const float PendingTimeoutSeconds = 180f;

        internal static bool HasPendingSize(out int wChunks, out int hChunks)
        {
            wChunks = hChunks = 0;
            var p = _pending;
            if (p == null || p.Painted) return false;
            if (Time.unscaledTime - p.StartedAt > PendingTimeoutSeconds) { _pending = null; return false; }
            wChunks = p.WChunks;
            hChunks = p.HChunks;
            return true;
        }

        public static void GenerateNow()
        {
            var world = MapBox.instance;
            if (world == null)
            {
                _statusMsg = "No active MapBox instance.";
                return;
            }
            if (SmoothLoader.isLoading())
            {
                _statusMsg = "WorldBox is still loading a world. Try again in a moment.";
                return;
            }

            var preset = SizePresets[_sizeIdx];
            try
            {
                _pending = new PendingGeneration
                {
                    WChunks = preset.wChunks,
                    HChunks = preset.hChunks,
                    StartedAt = Time.unscaledTime
                };
                world.generateNewMap();
                _statusMsg = $"Generating {preset.wChunks}x{preset.hChunks} ({preset.wChunks * 64}x{preset.hChunks * 64} tiles)...";
                Debug.Log($"[SuiteHub] {_statusMsg}");
            }
            catch (Exception e)
            {
                _pending = null;
                _statusMsg = "Gen error: " + e.Message;
                Debug.LogError($"[SuiteHub] Multi-continent generation failed: {e}");
            }
        }

        /// <summary>Runs as a step of the game's new-map pipeline in place of its terrain generator</summary>
        internal static void PaintContinents()
        {
            var world = MapBox.instance;
            var pending = _pending;
            if (world == null || pending == null) return;

            int w = MapBox.width;
            int h = MapBox.height;
            float seedX = UnityEngine.Random.Range(10f, 999f);
            float seedY = UnityEngine.Random.Range(10f, 999f);
            float halfGap = _channelWidthFrac * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float ny = (float)y / h;
                for (int x = 0; x < w; x++)
                {
                    float nx = (float)x / w;
                    WorldTile tile = world.GetTile(x, y);
                    if (tile == null) continue;

                    float n1 = Mathf.PerlinNoise(seedX + nx * 5.2f, seedY + ny * 5.2f);
                    float n2 = Mathf.PerlinNoise(seedX * 1.7f + nx * 12.5f, seedY * 1.7f + ny * 12.5f) * 0.35f;
                    float elev = (n1 * 0.72f + n2);

                    // Outer ocean falloff
                    float edgeDist = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(ny, 1f - ny));
                    float edgeMask = Mathf.Clamp01(edgeDist / 0.08f);
                    elev *= (0.35f + 0.65f * edgeMask);

                    bool isContinentB = false;
                    float channelPenalty = 0f;

                    if (_layout == ContinentLayout.TwinContinentsEastWest)
                    {
                        isContinentB = nx > 0.5f;
                        float d = Mathf.Abs(nx - 0.5f);
                        if (d < halfGap) channelPenalty = 1f - (d / halfGap);
                    }
                    else if (_layout == ContinentLayout.NorthSouthDivide)
                    {
                        isContinentB = ny > 0.5f;
                        float d = Mathf.Abs(ny - 0.5f);
                        if (d < halfGap) channelPenalty = 1f - (d / halfGap);
                    }
                    else if (_layout == ContinentLayout.FourQuadrants)
                    {
                        isContinentB = (nx > 0.5f) ^ (ny > 0.5f);
                        float dx = Mathf.Abs(nx - 0.5f);
                        float dy = Mathf.Abs(ny - 0.5f);
                        float pX = dx < halfGap ? 1f - (dx / halfGap) : 0f;
                        float pY = dy < halfGap ? 1f - (dy / halfGap) : 0f;
                        channelPenalty = Mathf.Max(pX, pY);
                    }
                    else
                    {
                        // SuperArchipelago: raise frequency and keep more sea
                        isContinentB = nx > 0.5f;
                        elev *= 0.86f;
                    }

                    if (channelPenalty > 0f)
                    {
                        if (_steppingStoneIslands)
                        {
                            float isl = Mathf.PerlinNoise(seedX + 51f + nx * 16f, seedY + 29f + ny * 16f);
                            elev = elev * (1f - channelPenalty * 0.85f) + (isl > 0.72f ? (isl - 0.72f) * 2.1f : 0f);
                        }
                        else
                        {
                            elev *= (1f - channelPenalty * 0.92f);
                        }
                    }

                    BiomeTheme theme = isContinentB ? _biomeB : _biomeA;
                    PaintTileByElevation(tile, elev, theme);

                    if (elev > 0.54f && elev < 0.74f)
                    {
                        if (!isContinentB && pending.SeedA == null && nx > 0.16f && nx < 0.38f && ny > 0.35f && ny < 0.65f)
                            pending.SeedA = tile;
                        if (isContinentB && pending.SeedB == null && nx > 0.62f && nx < 0.84f && ny > 0.35f && ny < 0.65f)
                            pending.SeedB = tile;
                    }
                }
            }

            world.allDirty();
            pending.Painted = true;
            _statusMsg = $"Generated {pending.WChunks}x{pending.HChunks} ({w}x{h} tiles)!";
            Debug.Log($"[SuiteHub] {_statusMsg}");
        }

        /// <summary>
        /// Called from SuiteHub's Update: once the pipeline (which ends by removing every unit) has
        /// finished, drop the starting settlers onto each continent.
        /// </summary>
        public static void Tick()
        {
            var pending = _pending;
            if (pending == null || !pending.Painted || SmoothLoader.isLoading()) return;
            _pending = null;
            var world = MapBox.instance;
            if (world == null || !_seedCivilizations || world.units == null) return;
            try
            {
                SpawnSettlers(world, pending.SeedA, "human", 12);
                SpawnSettlers(world, pending.SeedB, "human", 12);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SuiteHub] Starting settlers skipped: {e.Message}");
            }
        }

        private static void SpawnSettlers(MapBox world, WorldTile center, string species, int count)
        {
            if (center == null) return;
            for (int i = 0; i < count; i++)
            {
                world.units.spawnNewUnit(species, center);
            }
        }

        private static void PaintTileByElevation(WorldTile tile, float elev, BiomeTheme theme)
        {
            if (elev < 0.30f)
            {
                tile.setTileType(TileLibrary.deep_ocean);
            }
            else if (elev < 0.39f)
            {
                tile.setTileType(TileLibrary.close_ocean);
            }
            else if (elev < 0.45f)
            {
                tile.setTileType(TileLibrary.shallow_waters);
            }
            else if (elev < 0.49f)
            {
                tile.setTileType(TileLibrary.sand);
            }
            else if (elev < 0.63f)
            {
                tile.setTileTypes(TileLibrary.soil_low, GetBiomeTop(theme, high: false));
            }
            else if (elev < 0.76f)
            {
                tile.setTileTypes(TileLibrary.soil_high, GetBiomeTop(theme, high: true));
            }
            else if (elev < 0.84f)
            {
                tile.setTileType(TileLibrary.hills);
            }
            else if (elev < 0.91f)
            {
                tile.setTileType(TileLibrary.mountains);
            }
            else
            {
                tile.setTileType(TileLibrary.summit);
            }
        }

        private static TopTileType GetBiomeTop(BiomeTheme theme, bool high)
        {
            switch (theme)
            {
                case BiomeTheme.LushJungle: return high ? TopTileLibrary.jungle_high : TopTileLibrary.jungle_low;
                case BiomeTheme.SunSavanna: return high ? TopTileLibrary.savanna_high : TopTileLibrary.savanna_low;
                case BiomeTheme.EnchantedForest: return high ? TopTileLibrary.enchanted_high : TopTileLibrary.enchanted_low;
                case BiomeTheme.FrozenPermafrost: return high ? TopTileLibrary.permafrost_high : TopTileLibrary.permafrost_low;
                case BiomeTheme.InfernalVolcanic: return high ? TopTileLibrary.infernal_high : TopTileLibrary.infernal_low;
                case BiomeTheme.MysticSwamp: return high ? TopTileLibrary.swamp_high : TopTileLibrary.swamp_low;
                default: return high ? TopTileLibrary.grass_high : TopTileLibrary.grass_low;
            }
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(MapBox))]
    internal static class MultiContinentSizePatches
    {
        [HarmonyLib.HarmonyPrefix]
        [HarmonyLib.HarmonyPatch(nameof(MapBox.addClearWorld))]
        private static void AddClearWorldPrefix(ref int pNextWidth, ref int pNextHeight)
        {
            if (MultiContinentGenerator.HasPendingSize(out int w, out int h))
            {
                pNextWidth = w;
                pNextHeight = h;
            }
        }

        [HarmonyLib.HarmonyPrefix]
        [HarmonyLib.HarmonyPatch(nameof(MapBox.setMapSize))]
        private static void SetMapSizePrefix(ref int pWidth, ref int pHeight)
        {
            if (MultiContinentGenerator.HasPendingSize(out int w, out int h))
            {
                pWidth = w;
                pHeight = h;
            }
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(MapGenerator))]
    internal static class MultiContinentTerrainPatch
    {
        // Replace the game's terrain generator with the continent painter for a World Builder request;
        // the painter runs as the next pipeline step, before the game's cleanup and redraw steps
        [HarmonyLib.HarmonyPrefix]
        [HarmonyLib.HarmonyPatch(nameof(MapGenerator.prepare))]
        private static bool PreparePrefix()
        {
            if (!MultiContinentGenerator.HasPendingSize(out _, out _)) return true;
            SmoothLoader.add(MultiContinentGenerator.PaintContinents, "Suite: Painting Continents", false, 0.001f, false);
            return false;
        }
    }
}
