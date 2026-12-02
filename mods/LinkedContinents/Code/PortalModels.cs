using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LinkedContinents
{
    public enum OceanEdge
    {
        East = 0,
        West = 1,
        North = 2,
        South = 3
    }

    [Serializable]
    public class PortalUnitRecord
    {
        public string SpeciesId;
        public string Name;
        public List<string> Traits = new List<string>();
        public int Level;
        public int Health;
    }

    [Serializable]
    public class PortalFleetPacket
    {
        public string Id;
        public string SourceWorld;
        public string TargetWorld;
        public string KingdomName;
        public OceanEdge ArrivalEdge;
        public string TimestampUtc;
        public List<PortalUnitRecord> Units = new List<PortalUnitRecord>();
    }

    [Serializable]
    public class LinkedContinentsConfig
    {
        // Off until the player picks a target world: when on, every passenger boat of a kingdom that
        // reaches the outbound edge is removed from this world (with its passengers) and queued.
        public bool AutoEdgeTransfers = false; // Boats reaching the outbound edge leave for the target world (needs a target)
        public bool AutoReceiveOnLoad = true; // Land waiting fleets when a world is open
        public int EdgeBandTiles = 6; // How close to the edge a boat must sail (2 or more)
        public float ScanIntervalSeconds = 4.0f; // Seconds between edge checks
        public OceanEdge OutboundEdge = OceanEdge.East; // Which map edge leads to the target world
        public string LinkedTargetWorld = ""; // Exact name of the destination world
        public KeyCode PortalHudKey = KeyCode.F11; // Opens the window (also a button on SuiteHub's Suite: Windows tab; None: no key)
        // 2: auto edge transfers became opt-in and the old built-in target world name was dropped.
        // Defaults to 0 so a file written before this field existed reads as old (a 2 here would be
        // filled in for missing fields and the migration would never run); new files are saved with 2.
        public int ConfigVersion = 0; // Internal: used to update older settings files, don't change it

        public static LinkedContinentsConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "linked_continents_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<LinkedContinentsConfig>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (loaded.ConfigVersion < 2)
                        {
                            // Version 1 shipped with auto transfers ON toward a world called "Never Box",
                            // which quietly removed boats (and their passengers) at the east edge of
                            // every world. Turn it off once; players who want it turn it back on.
                            loaded.AutoEdgeTransfers = false;
                            if (loaded.LinkedTargetWorld == "Never Box") loaded.LinkedTargetWorld = "";
                            loaded.ConfigVersion = 2;
                            loaded.Save(modFolder);
                        }
                        loaded.EdgeBandTiles = Math.Max(2, Math.Min(64, loaded.EdgeBandTiles));
                        if (loaded.ScanIntervalSeconds < 1f) loaded.ScanIntervalSeconds = 1f;
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LinkedContinents] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new LinkedContinentsConfig { ConfigVersion = 2 };
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "linked_continents_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LinkedContinents] Config save failed: {e.Message}");
            }
        }
    }
}
