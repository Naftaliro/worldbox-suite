using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace SuiteHub
{
    [Serializable]
    public class SuiteHubConfig
    {
        // Unused since WorldBox Studio took over updates; kept so older config files still load
        public bool AutoUpdateMods = false;

        public static SuiteHubConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "suitehub_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<SuiteHubConfig>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch { }

            var cfg = new SuiteHubConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "suitehub_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch { }
        }
    }

    /// <summary>
    /// Updates are WorldBox Studio's job now: it installs the suite from signed releases while the game
    /// is closed, keeping each mod's settings. The old in-game updater downloaded the repository's
    /// main.zip unsigned and ran a hidden PowerShell / python script that overwrote the mod folders
    /// (sometimes while the game had them open), so it's gone; this only reports that.
    /// AutoUpdateMods stays in SuiteHubConfig so existing config files keep loading.
    /// </summary>
    public static class AutoUpdateSystem
    {
        public const string StatusLabel = "Managed by WorldBox Studio";

        public static string PopPendingToast() => null;
    }
}
