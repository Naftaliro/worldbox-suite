using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace ModernAge
{
    public enum GovernmentType
    {
        Monarchy = 0,
        Republic = 1,
        Collectivist = 2,
        MerchantLeague = 3,
        MilitaryJunta = 4,
        Technocracy = 5
    }

    public enum TradeSpecialty
    {
        Balanced = 0,
        Breadbasket = 1,
        ArmoryState = 2,
        MaritimeHub = 3,
        ResearchHub = 4
    }

    [Serializable]
    public class ModernAgeConfig
    {
        public bool EnableAutoProgression = true; // Kingdoms climb tech tiers on their own
        public bool EnableHighways = true; // Tier 2+ kingdoms pave highways
        public bool EnableRadarUmbrella = true; // Tier 3 capitals shoot down enemy aircraft
        public bool ShowRadarRings = true; // Draw the radar domes
        public bool EnableTradeAndLendLease = true; // Government effects, lend-lease and shared research

        // Tier unlock population thresholds (Technocracy/Research allies unlock 25% earlier)
        public int Tier1Pop = 140; // People for tier 1 (plus 2 cities)
        public int Tier2Pop = 320; // People for tier 2 (plus 3 cities)
        public int Tier3Pop = 580; // People for tier 3 (plus 5 cities)

        // Rock-paper-scissors balance multipliers
        public float BastionBulletReduction = 0.60f; // Share of firearm damage Bastion plate stops (at most 0.85)
        public float HalberdVsGunBonus = 0.45f; // Extra damage Shock Halberds do to gunners
        public float AntiTankBonus = 1.65f; // Extra damage anti-tank weapons do to armor
        public float AntiAirBonus = 1.85f; // Extra damage flak and SAMs do to aircraft
        public float RadarRangeTiles = 44f; // Radar dome radius
        public KeyCode PanelKey = KeyCode.M; // Opens the panel together with Alt

        public static ModernAgeConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "modernage_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<ModernAgeConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ModernAge] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new ModernAgeConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "modernage_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ModernAge] Config save failed: {e.Message}");
            }
        }
    }
}
