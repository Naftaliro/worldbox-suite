using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// 1.2 moved Lock Age of Hope (from VisualPolish) and the tectonics settings (from WorldRelics)
    /// into LivingWorld. The first time LivingWorld 1.2 starts it copies the player's values over
    /// from those mods' config files, once. Their files are only read, never changed: VisualPolish
    /// and WorldRelics keep the old keys in their files and simply stop using them.
    /// A marker file in LivingWorld's data folder records that the import ran (and what it found).
    /// </summary>
    internal static class LegacyImport
    {
        private const string Marker = "imported_1.2_settings.json";

        private static readonly (string uid, string folder, string file, string[] keys)[] Sources =
        {
            ("DEV_3HZ_WORLDBOX_VISUALPOLISH", "VisualPolish", "visualpolish_config.json", new[] { "LockAgeOfHope" }),
            ("DEV_3HZ_WORLDBOX_WORLDRELICS", "WorldRelics", "worldrelics_config.json",
                new[] { "TectonicSlowGeological", "TectonicMaxDriftSteps", "EnableNaturalTectonicEvents" }),
        };

        internal static void Run(LivingWorldConfig cfg, string modFolder)
        {
            if (cfg == null) return;
            try
            {
                string markerPath = SuiteData.WritePath(modFolder, Marker);
                if (File.Exists(markerPath)) return;

                var found = new List<string>();
                foreach (var src in Sources)
                {
                    JObject old = ReadOld(modFolder, src.uid, src.folder, src.file, src.keys, out string from);
                    if (old == null) continue;
                    foreach (string key in src.keys)
                    {
                        JToken v = old[key];
                        if (v == null || v.Type == JTokenType.Null) continue;
                        if (Apply(cfg, key, v)) found.Add($"{key}={v} ({src.folder}: {from})");
                    }
                }
                if (found.Count > 0)
                {
                    cfg.Clamp();
                    cfg.Save(modFolder);
                    Debug.Log($"[LivingWorld] Carried over {found.Count} setting(s) that moved into LivingWorld in 1.2: {string.Join("; ", found)}");
                }
                var marker = new JObject
                {
                    ["at"] = DateTime.Now.ToString("o"),
                    ["imported"] = new JArray(found.ToArray()),
                };
                File.WriteAllText(markerPath, marker.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Could not carry over settings from VisualPolish/WorldRelics: {e.Message}");
            }
        }

        private static bool Apply(LivingWorldConfig cfg, string key, JToken v)
        {
            try
            {
                switch (key)
                {
                    case "LockAgeOfHope": cfg.LockAgeOfHope = v.Value<bool>(); return true;
                    case "TectonicSlowGeological": cfg.TectonicSlowGeological = v.Value<bool>(); return true;
                    case "TectonicMaxDriftSteps": cfg.TectonicMaxDriftSteps = v.Value<int>(); return true;
                    case "EnableNaturalTectonicEvents": cfg.EnableNaturalTectonicEvents = v.Value<bool>(); return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// The other mod's settings, from the newest copy that still has any of the moved keys: its
        /// 1.2 data folder, else its mod folder next to ours (1.1, not moved yet), else that
        /// folder's ".pre-1.2" backup.
        /// </summary>
        private static JObject ReadOld(string modFolder, string uid, string folderName, string file, string[] keys, out string from)
        {
            from = null;
            var candidates = new List<string>();
            try { candidates.Add(Path.Combine(Application.persistentDataPath, "mods_config", uid, file)); } catch { }
            try
            {
                string parent = string.IsNullOrEmpty(modFolder) ? null : Path.GetDirectoryName(modFolder.TrimEnd('/', '\\'));
                if (!string.IsNullOrEmpty(parent))
                {
                    candidates.Add(Path.Combine(parent, folderName, file));
                    candidates.Add(Path.Combine(parent, folderName, SuiteData.LegacyBackupFolder, file));
                }
            }
            catch { }
            foreach (string path in candidates)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var obj = JObject.Parse(File.ReadAllText(path));
                    bool any = false;
                    foreach (string k in keys) any |= obj[k] != null;
                    if (!any) continue;
                    from = path;
                    return obj;
                }
                catch { }
            }
            return null;
        }
    }
}
