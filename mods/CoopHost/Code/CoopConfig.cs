using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace CoopHost
{
    [Serializable]
    public class CoopHostConfig
    {
        public int Port = 27777; // Local port the co-op app (Kestrel's Nest or WorldBox Studio) talks to the game on; only this PC can reach it (range 1024 to 65535)
        public bool ShowGuestCursorInGame = true; // Show each guest's cursor and name in your game
        public KeyCode PanelKey = KeyCode.C; // Opens the panel together with Alt
        public int MaxStreamedUnits = 3000; // Units sent to guests a few times a second; more is busier on a slow connection (range 200 to 20000)

        public static CoopHostConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "coophost_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<CoopHostConfig>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (loaded.Port < 1024 || loaded.Port > 65535) loaded.Port = 27777;
                        loaded.MaxStreamedUnits = Mathf.Clamp(loaded.MaxStreamedUnits, 200, 20000);
                        // up to 1.2 the file also held a join PIN and a browser-server switch; saving drops them
                        loaded.Save(modFolder);
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoopHost] Config load failed, using defaults: {e.Message}");
            }
            var cfg = new CoopHostConfig();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(SuiteData.WritePath(modFolder, "coophost_config.json"), JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoopHost] Config save failed: {e.Message}");
            }
        }

        /// <summary>A fresh random token for the local link (64 hex characters).</summary>
        public static string NewToken()
        {
            var bytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
