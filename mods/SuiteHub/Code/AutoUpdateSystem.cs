using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace SuiteHub
{
    [Serializable]
    public class SuiteHubConfig
    {
        // Hotkeys (Newtonsoft stores KeyCodes as numbers; "None" turns a key off)
        public KeyCode HubKey = KeyCode.F5; // Opens the suite hub
        public KeyCode WarMonitorKey = KeyCode.F4; // Opens the War & Diplomacy Monitor
        public KeyCode WarTickerKey = KeyCode.F3; // Turns the Live War Ticker on or off
        public KeyCode WorldBuilderKey = KeyCode.F2; // Opens the Multi-Continent World Builder

        // AutoUpdateMods (the old in-game updater's switch) is gone: nothing read it since WorldBox
        // Studio took over updates. Older files that still have it load fine (unknown keys are ignored).

        public static SuiteHubConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "suitehub_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<SuiteHubConfig>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        // a 1.1 file only had AutoUpdateMods: write it back with the hotkeys so they can be edited
                        if (!File.ReadAllText(path).Contains("\"HubKey\"")) loaded.Save(modFolder);
                        return loaded;
                    }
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
    /// Updates aren't the hub's job: the old in-game updater (it downloaded the repository unsigned
    /// and overwrote mod folders, sometimes while the game had them open) is gone. Where updates
    /// come from depends on where NeoModLoader loaded the mod from: a Steam Workshop folder is kept
    /// current by Steam; a copy in WorldBox's Mods folder by Kestrel's Nest or WorldBox Studio (or by hand).
    /// </summary>
    public static class AutoUpdateSystem
    {
        public static bool FromWorkshop(string modFolder) => !string.IsNullOrEmpty(modFolder) && SuiteData.IsWorkshopFolder(modFolder);

        public static string StatusLabel(string modFolder) =>
            FromWorkshop(modFolder) ? "Steam Workshop" : "Kestrel's Nest, WorldBox Studio or by hand";

        public static string StatusTooltip(string modFolder) =>
            FromWorkshop(modFolder)
                ? "Mod Updates|These mods came from the Steam Workshop, so Steam keeps them up to date. Your settings live outside the mod folders and survive every update."
                : "Mod Updates|These mods are in WorldBox's Mods folder. Kestrel's Nest or WorldBox Studio updates them from the suite's releases while WorldBox is closed and keeps your settings; if you installed them by hand, install a new version the same way.";

        public static string PopPendingToast() => null;
    }
}
