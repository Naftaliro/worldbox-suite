using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace LivingWorld
{
    /// <summary>Text for era names and news messages, read from Locales/en.json (with built-in fallbacks).</summary>
    public static class Loc
    {
        private static Dictionary<string, string> _text = new Dictionary<string, string>(StringComparer.Ordinal);

        public static void Load(string modFolder)
        {
            try
            {
                string path = Path.Combine(modFolder, "Locales", "en.json");
                if (!File.Exists(path)) return;
                var d = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
                if (d != null) _text = new Dictionary<string, string>(d, StringComparer.Ordinal);
            }
            catch
            {
                // fallbacks keep working
            }
        }

        public static string T(string key, string fallback)
        {
            return _text.TryGetValue(key, out string v) && !string.IsNullOrEmpty(v) ? v : fallback;
        }

        /// <summary>Template with {0}, {1}, ... placeholders.</summary>
        public static string F(string key, string fallback, params object[] args)
        {
            try
            {
                return string.Format(T(key, fallback), args);
            }
            catch (FormatException)
            {
                return string.Format(fallback, args);
            }
        }
    }
}
