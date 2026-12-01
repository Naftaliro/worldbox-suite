using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LivingWorld
{
    public enum ClimateEra
    {
        None = 0,
        IceAge = 1,
        Drought = 2,
        Volcanic = 3,
        Verdant = 4,
    }

    public enum ClimatePhase
    {
        Calm = 0,
        Advancing = 1,
        Peak = 2,
        Receding = 3,
    }

    /// <summary>A tile the climate changed, so it can be given back when the era fades.</summary>
    public struct ClimateMark
    {
        public int TileId;
        public byte Original; // index into WorldState.Palette ("" = bare soil)
        public byte Era;
    }

    /// <summary>A shallow tile turned into sand by a city or an island, so it can mature into soil.</summary>
    public struct SeaMark
    {
        public int TileId;
        public int Year;
        public byte Island; // 0 = coastal fill
    }

    public class ReclaimProject
    {
        public long CityId;
        public long KingdomId;
        public int ZoneX;
        public int ZoneY;
        public float Funds;
        public int TilesDone;
        public int ZonesDone;
        public int StartedYear;
    }

    public class IslandProject
    {
        public int Id;
        public long CityId;
        public long KingdomId;
        public string Name = "";
        public int SeedTileId;
        public int TargetTiles;
        public int LandTiles;
        public int StartedYear;
        public bool Finished;
        public List<int> Tiles = new List<int>();
    }

    /// <summary>
    /// Everything LivingWorld knows about the world that's open. It lives inside the save itself
    /// (MapStats.custom_data, key "livingworld.state"), so an era, its scars and every project
    /// come back exactly when the world is loaded again, and a different world never sees them.
    /// </summary>
    public class WorldState
    {
        public const string CustomDataKey = "livingworld.state";
        public const int FormatVersion = 1;

        public int Version = FormatVersion;
        public ClimateEra Era = ClimateEra.None;
        public ClimatePhase Phase = ClimatePhase.Calm;
        public ClimateEra LastEra = ClimateEra.None;
        public int PhaseStartYear;
        public int PhaseEndYear;
        public int EraTargetTiles;
        public int EraChanged;
        public int RngSeed;

        public List<string> Palette = new List<string> { "" };
        [JsonIgnore] public List<ClimateMark> Climate = new List<ClimateMark>();
        [JsonIgnore] public HashSet<int> MarkedIds = new HashSet<int>();
        [JsonIgnore] public List<SeaMark> Sea = new List<SeaMark>();
        public string ClimateData = "";
        public string SeaData = "";

        public List<ReclaimProject> Projects = new List<ReclaimProject>();
        public List<IslandProject> Islands = new List<IslandProject>();
        public int NextIslandId = 1;

        // lifetime counters for this world
        public int TilesReclaimed;
        public int SeaTilesFilled;
        public int SandMatured;
        public int IslandsRaised;
        public int ClimateTilesChanged;
        public int ClimateTilesRecovered;
        public int VerdantTilesHealed;
        public int ErasSeen;
        // most fire elementals alive at once since the last era began (an outbreak tilts the next era)
        public int InfernalPeak;

        public byte PaletteIndex(TopTileType top)
        {
            string id = top?.id ?? "";
            int i = Palette.IndexOf(id);
            if (i < 0)
            {
                if (Palette.Count >= 250) return 0;
                Palette.Add(id);
                i = Palette.Count - 1;
            }
            return (byte)i;
        }

        public TopTileType PaletteTop(byte index)
        {
            if (index >= Palette.Count) return null;
            string id = Palette[index];
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                return AssetManager.top_tiles?.get(id);
            }
            catch
            {
                return null;
            }
        }

        // ---------- persistence ----------

        public string Serialize()
        {
            ClimateData = PackClimate(Climate);
            SeaData = PackSea(Sea);
            return JsonConvert.SerializeObject(this, Formatting.None);
        }

        public static WorldState Deserialize(string json)
        {
            var s = JsonConvert.DeserializeObject<WorldState>(json);
            if (s == null) return null;
            s.Climate = UnpackClimate(s.ClimateData);
            s.MarkedIds = new HashSet<int>();
            foreach (var m in s.Climate) s.MarkedIds.Add(m.TileId);
            s.Sea = UnpackSea(s.SeaData);
            s.ClimateData = "";
            s.SeaData = "";
            if (s.Palette == null || s.Palette.Count == 0) s.Palette = new List<string> { "" };
            if (s.Projects == null) s.Projects = new List<ReclaimProject>();
            if (s.Islands == null) s.Islands = new List<IslandProject>();
            foreach (var isl in s.Islands) if (isl.Tiles == null) isl.Tiles = new List<int>();
            return s;
        }

        private static string PackClimate(List<ClimateMark> marks)
        {
            if (marks.Count == 0) return "";
            var bytes = new byte[marks.Count * 6];
            for (int i = 0; i < marks.Count; i++)
            {
                int o = i * 6;
                Buffer.BlockCopy(BitConverter.GetBytes(marks[i].TileId), 0, bytes, o, 4);
                bytes[o + 4] = marks[i].Original;
                bytes[o + 5] = marks[i].Era;
            }
            return Convert.ToBase64String(bytes);
        }

        private static List<ClimateMark> UnpackClimate(string data)
        {
            var list = new List<ClimateMark>();
            if (string.IsNullOrEmpty(data)) return list;
            byte[] bytes = Convert.FromBase64String(data);
            for (int o = 0; o + 6 <= bytes.Length; o += 6)
            {
                list.Add(new ClimateMark { TileId = BitConverter.ToInt32(bytes, o), Original = bytes[o + 4], Era = bytes[o + 5] });
            }
            return list;
        }

        private static string PackSea(List<SeaMark> marks)
        {
            if (marks.Count == 0) return "";
            var bytes = new byte[marks.Count * 9];
            for (int i = 0; i < marks.Count; i++)
            {
                int o = i * 9;
                Buffer.BlockCopy(BitConverter.GetBytes(marks[i].TileId), 0, bytes, o, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(marks[i].Year), 0, bytes, o + 4, 4);
                bytes[o + 8] = marks[i].Island;
            }
            return Convert.ToBase64String(bytes);
        }

        private static List<SeaMark> UnpackSea(string data)
        {
            var list = new List<SeaMark>();
            if (string.IsNullOrEmpty(data)) return list;
            byte[] bytes = Convert.FromBase64String(data);
            for (int o = 0; o + 9 <= bytes.Length; o += 9)
            {
                list.Add(new SeaMark { TileId = BitConverter.ToInt32(bytes, o), Year = BitConverter.ToInt32(bytes, o + 4), Island = bytes[o + 8] });
            }
            return list;
        }
    }

    /// <summary>
    /// Binds a WorldState to whichever world is open. A new MapStats object means a different
    /// world (loaded or generated); its saved state is read back, or a fresh one starts.
    /// </summary>
    public static class WorldStore
    {
        public static WorldState Current { get; private set; }
        private static MapStats _boundStats;

        public static bool Ready => Current != null && _boundStats != null;

        /// <summary>
        /// False from MapBox.clearWorld until the game calls finishMakingWorld (the last step of
        /// both loading and generating). A load that fails halfway never gets there, so nothing
        /// is ever done to a half-built world.
        /// </summary>
        public static bool WorldReady { get; set; } = true;

        public static void Reset()
        {
            Current = null;
            _boundStats = null;
        }

        /// <summary>Called every frame; cheap unless the world changed.</summary>
        public static bool EnsureBound(MapBox world)
        {
            if (!WorldReady) return false;
            MapStats stats = TileKit.Stats(world);
            if (stats == null) return false;
            if (ReferenceEquals(stats, _boundStats) && Current != null) return true;
            _boundStats = stats;
            Current = ReadFrom(stats) ?? NewState(world);
            Engine.OnWorldBound(world, Current);
            return true;
        }

        private static WorldState ReadFrom(MapStats stats)
        {
            try
            {
                if (stats.custom_data == null) return null;
                stats.custom_data.get(WorldState.CustomDataKey, out string json, null);
                if (string.IsNullOrEmpty(json)) return null;
                var s = WorldState.Deserialize(json);
                if (s != null) Debug.Log($"[LivingWorld] Restored world state: {s.Era} ({s.Phase}), {s.Climate.Count} climate tiles, {s.Projects.Count} projects, {s.Islands.Count} islands.");
                return s;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Saved state unreadable, starting fresh: {e.Message}");
                return null;
            }
        }

        private static WorldState NewState(MapBox world)
        {
            var s = new WorldState
            {
                RngSeed = Environment.TickCount,
                Phase = ClimatePhase.Calm,
            };
            int year = TileKit.CurrentYear(world);
            s.PhaseStartYear = year;
            s.PhaseEndYear = year + Math.Max(0, Main.Settings?.FirstEraDelayYears ?? 60);
            return s;
        }

        /// <summary>Writes the state into the save right before the game serialises the world.</summary>
        public static void WriteToSave()
        {
            try
            {
                MapBox world = MapBox.instance;
                MapStats stats = TileKit.Stats(world);
                if (stats == null || Current == null || !ReferenceEquals(stats, _boundStats)) return;
                if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
                stats.custom_data.set(WorldState.CustomDataKey, Current.Serialize());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Could not store world state in the save: {e.Message}");
            }
        }
    }
}
