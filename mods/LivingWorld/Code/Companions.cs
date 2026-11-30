using System;
using System.Reflection;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Optional links to other suite mods, found by reflection so LivingWorld never needs them:
    ///   VisualPolish's WorldBox TV (WorldTv.ReportEvent) shows climate eras, islands and finished
    ///   reclamations as camera shots, and EraChronicle's Hall of Legends (Main.RecordLegendEvent)
    ///   remembers them. Finding another mod's type walks every loaded assembly (~0.1 s in this game),
    ///   so a missing mod is looked for a few times with a back-off and then never again.
    /// </summary>
    public static class Companions
    {
        private sealed class Link
        {
            private readonly string _type;
            private readonly string _method;
            private MethodInfo _found;
            private int _tries;
            private float _next;

            public Link(string type, string method)
            {
                _type = type;
                _method = method;
            }

            public void Reset()
            {
                // a mod can only appear after a restart, so a found method stays valid; only retry misses
                if (_found == null) { _tries = 0; _next = 0f; }
            }

            public MethodInfo Get()
            {
                if (_found != null) return _found;
                if (_tries >= 4 || Time.unscaledTime < _next) return null;
                _tries++;
                _next = Time.unscaledTime + 60f;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t;
                    try { t = asm.GetType(_type, false); } catch { continue; }
                    var m = t?.GetMethod(_method, BindingFlags.Public | BindingFlags.Static);
                    if (m != null) { _found = m; break; }
                }
                return _found;
            }
        }

        private static readonly Link Tv = new Link("VisualPolish.WorldTv", "ReportEvent");
        private static readonly Link Legends = new Link("EraChronicle.Main", "RecordLegendEvent");

        public static void OnWorldLoaded()
        {
            Tv.Reset();
            Legends.Reset();
        }

        /// <summary>A camera shot for WorldBox TV (priority 0-100); quietly nothing without VisualPolish.</summary>
        public static void TvEvent(string title, string subtitle, WorldTile tile, int priority)
        {
            if (tile == null || string.IsNullOrEmpty(title)) return;
            try
            {
                Tv.Get()?.Invoke(null, new object[] { title, subtitle ?? "", (float)tile.x, (float)tile.y, priority });
            }
            catch { }
        }

        /// <summary>A line in the Hall of Legends; quietly nothing without EraChronicle.</summary>
        public static void Legend(string kind, string name, string kingdom, string text)
        {
            try
            {
                Legends.Get()?.Invoke(null, new object[] { kind, name ?? "", "", kingdom ?? "", text ?? "" });
            }
            catch { }
        }
    }
}
