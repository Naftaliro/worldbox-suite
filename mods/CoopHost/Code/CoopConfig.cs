using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace CoopHost
{
    [Serializable]
    public class CoopHostConfig
    {
        public int Port = 27777;
        public string JoinPin = "";
        public bool AutoStartServer = false;
        public bool ShowGuestCursorInGame = true;
        public int MaxStreamedUnits = 1200;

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
                        // A blank, too-short or non-numeric PIN (hand-edited, or an old file without one,
                        // which would fall back to the same built-in value for everyone) gets a fresh random one
                        if (!IsValidPin(loaded.JoinPin))
                        {
                            loaded.JoinPin = NewPin();
                            loaded.Save(modFolder);
                        }
                        if (loaded.Port < 1024 || loaded.Port > 65535) loaded.Port = 27777;
                        if (loaded.MaxStreamedUnits < 200) loaded.MaxStreamedUnits = 200;
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoopHost] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new CoopHostConfig
            {
                JoinPin = NewPin()
            };
            cfg.Save(modFolder);
            return cfg;
        }

        /// <summary>At least 4 digits, digits only. New PINs have 6.</summary>
        public static bool IsValidPin(string pin)
        {
            if (string.IsNullOrEmpty(pin) || pin.Length < 4 || pin.Length > 12) return false;
            foreach (char c in pin)
            {
                if (c < '0' || c > '9') return false;
            }
            return true;
        }

        /// <summary>A random 6-digit join PIN from the system's secure random source</summary>
        public static string NewPin()
        {
            var bytes = new byte[4];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            uint n = BitConverter.ToUInt32(bytes, 0) % 900000u;
            return (100000u + n).ToString();
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "coophost_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[CoopHost] Config save failed: {e.Message}");
            }
        }
    }
}
