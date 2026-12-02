using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace WorldRelics
{
    [Serializable]
    public class WorldRelicsConfig
    {
        public bool EnableCityWalls = true; // Prosperous cities build gated stone (later iron) walls along their borders
        public int MinPopForWalls = 85; // Citizens a city needs before it builds walls (range 0 to 100000)
        public int MinPopForIronWalls = 260; // Citizens a city needs before its walls are iron (range 0 to 100000)

        public bool EnableSeaBridges = true; // Friendly coastal cities across a narrow strait build a stone causeway
        public int MaxBridgeWaterTiles = 28; // Longest stretch of water a sea bridge crosses, in tiles; at least 8 is used (range 1 to 200)

        public bool EnableImperialHighways = true; // Wide paved highways between major friendly or allied cities
        public bool EnableCitadelCompounds = true; // Big capitals get a double-walled, gated citadel

        public bool EnableRuinDecay = true; // Walls and roads of fallen cities weather over the centuries
        public int AncientStageYears = 45; // Years until a ruin turns into cracked ancient stone (range 0 to 100000)
        public int MossyStageYears = 120; // Years until a ruin is mossy (range 0 to 100000)
        public int WildOvergrowthYears = 210; // Years until a ruin is wild and overgrown (range 0 to 100000)

        public bool EnableDenseCities = false; // Tighter city footprints, roomier homes and faster upgrades (reversible)
        public KeyCode PanelKey = KeyCode.R; // Opens the panel together with Alt

        // Pangaea Drift, Tectonic Rift and their three settings moved to LivingWorld in 1.2, which
        // carries the values over once. Keys this version doesn't know (those three, in an older
        // file) are kept here and written back untouched, so nothing in the file is lost.
        [JsonExtensionData]
        private IDictionary<string, JToken> _otherKeys;

        public static WorldRelicsConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "worldrelics_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<WorldRelicsConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldRelics] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new WorldRelicsConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "worldrelics_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldRelics] Config save failed: {e.Message}");
            }
        }
    }
}
