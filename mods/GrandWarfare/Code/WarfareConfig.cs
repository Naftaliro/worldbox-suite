using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace GrandWarfare
{
    [Serializable]
    public class GrandWarfareConfig
    {
        public bool EnableNavalCombat = true;
        public float NavalAttackRangeTiles = 26f;
        public float NavalVolleyCooldown = 3.0f;
        public int NavalDamage = 18;
        public bool EnableCoastalBombardment = true;
        public bool EnableNavalBlockades = true;
        public float BlockadeRangeTiles = 24f;

        public bool EnableSupplyAttrition = true;
        public float MaxSupplyDistanceTiles = 135f;
        public float SupplyCheckInterval = 6.0f;
        public int AttritionHealthLoss = 4;

        public bool EnableDefensePacts = true;
        public bool EnableEspionage = true;
        public bool EnableAutoEspionage = false;
        public bool ChaoticEspionageMode = false;
        public bool EnableGeopoliticsAndTrade = true;

        // Flamewardens: kingdoms that keep losing to fire learn to fight it
        public bool EnableFlamewardens = true; // Kingdoms that keep losing people and cities to fire, fire elementals or demons train fire-proof Flamewardens, and a kingdom whose city burned takes vengeance for a while
        public float FlamewardenGriefThreshold = 15f; // Losses to fire before a kingdom trains Flamewardens: each person lost counts 1, each badly burning city 5, and it fades over a few decades (range 5 to 500)
        public int FlamewardensPerCheck = 2; // Warriors fighting near fire one kingdom trains every few seconds (range 1 to 20)
        public float VengeanceYears = 12f; // Years a kingdom whose city burned hunts fire creatures with extra fury; 0 turns vengeance off (range 0 to 200)
        public float VengeanceDamageBonus = 0.3f; // Extra damage its people deal to fire elementals and demons meanwhile (range 0 to 3)

        public KeyCode WarRoomKey = KeyCode.F10;

        public static GrandWarfareConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "grandwarfare_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<GrandWarfareConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new GrandWarfareConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "grandwarfare_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] Config save failed: {e.Message}");
            }
        }
    }
}
