using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace EraChronicle
{
    /// <summary>
    /// One line in a world's Hall of Legends. Written next to the snapshots in the world's chronicle file.
    /// Kinds: hero_rose, hero_died, kingdom_founded, kingdom_fell, great_war, plus whatever other mods
    /// send through Main.RecordLegendEvent (ApexFactions sends dragon_bond / dragon_fell).
    /// </summary>
    [Serializable]
    public class LegendEntry
    {
        public int Year;
        public double WorldTime;
        public string Kind;
        public string Name;
        public string Species;
        public string Kingdom;
        public int Kills;
        public int Renown;
        public int Level;
        public int Age;      // years: a kingdom's age when it fell, a war's length
        public long Deaths;  // a great war's dead
        public string Text;  // one line in plain words
    }

    /// <summary>What chronicles/index.json remembers about each world id</summary>
    [Serializable]
    public class ChronicleIndexRow
    {
        public string Name;
        public string File;
        public string ParentId;       // the world this one branched from (an older save of it was played on)
        public string Origin;         // "legacy:<file>", "branch:<parent id>" or "new"
        public double StartWorldTime; // world time when this id was handed out
        public double LastWorldTime;  // latest world time recorded under this id
        public int LastYear;
    }

    /// <summary>
    /// Chronicle files, one per world rather than one per world name. Each world gets a stable id kept
    /// in its own save (mapStats.custom_data, key erachronicle_world_id), so two different worlds that
    /// share a name no longer write into one file. Playing on from an older save of a world starts a
    /// branch: a new id whose file begins with the parent's history up to that point. A world first
    /// seen without an id adopts the old name-keyed file's history (that file is left as it was).
    /// All disk work runs on one background writer; files are swapped in whole, never half-written.
    /// </summary>
    public static class ChronicleStore
    {
        public const string WorldIdKey = "erachronicle_world_id";
        // A chronicle keeps at most this many snapshots. Past that the older half is thinned (every other
        // entry dropped), so a world run for thousands of years keeps its whole timeline at a coarser grain.
        public const int MaxChronicleEntries = 720;

        // Loading a save whose world time is this far behind what was already recorded for its id means
        // an older save of the world is being played on: a branch.
        private const double BranchSlackSeconds = 30;
        // A branch (or adoption) started from the same moment that never got further than this is reused
        // instead of starting another one: the same save loaded again after a short unsaved session.
        private const double ReuseWithinSeconds = 600;

        private static string _dir;
        private static string _indexPath;
        private static readonly Dictionary<string, ChronicleIndexRow> Index = new Dictionary<string, ChronicleIndexRow>();

        // the world being recorded (main thread)
        public static string CurrentId { get; private set; }
        public static string CurrentPath { get; private set; }
        public static string CurrentName { get; private set; }
        private static ChronicleIndexRow _currentRow;

        private static readonly object WriteLock = new object();
        private static readonly List<WriteItem> PendingWrites = new List<WriteItem>();
        // one-time work for a file the next time the writer touches it (seed from a parent, cut an abandoned run)
        private static readonly Dictionary<string, FileSetup> PendingSetup = new Dictionary<string, FileSetup>(StringComparer.OrdinalIgnoreCase);
        private static bool _writerRunning;

        private static readonly object LegendLock = new object();
        private static readonly List<LegendEntry> PendingLegends = new List<LegendEntry>();
        private static float _lastLegendFlush = -999f;
        private const float LegendFlushSeconds = 10f;

        private class FileSetup
        {
            public string SeedFrom;
            public int SeedMaxYear;
            public double SeedMaxWorldTime = -1;
            public double TruncateAfterWorldTime = -1;
            public int TruncateAfterYear;
        }

        private class WriteItem
        {
            public string Path;
            public string WorldName;
            public string WorldId;
            public string ParentId;
            public string MigratedFrom;
            public int MaxLegends;
            public ChronicleEntry Entry;
            public List<LegendEntry> Legends;
            public string IndexJson;
        }

        // ── Setup ───────────────────────────────────────────────────────────────────────────────

        public static void Init(string chroniclesDir)
        {
            _dir = chroniclesDir;
            _indexPath = Path.Combine(chroniclesDir, "index.json");
            Index.Clear();
            try
            {
                if (File.Exists(_indexPath))
                {
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, ChronicleIndexRow>>(File.ReadAllText(_indexPath));
                    if (loaded != null) foreach (var kv in loaded) if (IsId(kv.Key) && kv.Value != null && !string.IsNullOrEmpty(kv.Value.File)) Index[kv.Key] = kv.Value;
                }
                else
                {
                    RebuildIndexFromFiles();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Chronicle index unreadable, rebuilding: {e.Message}");
                Index.Clear();
                RebuildIndexFromFiles();
            }
        }

        private static void RebuildIndexFromFiles()
        {
            if (string.IsNullOrEmpty(_dir) || !Directory.Exists(_dir)) return;
            foreach (string f in Directory.GetFiles(_dir, "*_chronicle.json"))
            {
                try
                {
                    var doc = JsonConvert.DeserializeObject<WorldChronicleFile>(File.ReadAllText(f));
                    if (doc == null || !IsId(doc.WorldId)) continue;
                    double last = 0; int lastYear = 0;
                    if (doc.Entries != null) foreach (var e in doc.Entries) { if (e.WorldTime > last) last = e.WorldTime; if (e.Year > lastYear) lastYear = e.Year; }
                    if (doc.Legends != null) foreach (var l in doc.Legends) { if (l.WorldTime > last) last = l.WorldTime; if (l.Year > lastYear) lastYear = l.Year; }
                    Index[doc.WorldId] = new ChronicleIndexRow
                    {
                        Name = doc.WorldName,
                        File = Path.GetFileName(f),
                        ParentId = doc.ParentId,
                        Origin = doc.ParentId != null ? "branch:" + doc.ParentId : (doc.MigratedFrom != null ? "legacy:" + doc.MigratedFrom : "new"),
                        StartWorldTime = 0,
                        LastWorldTime = last,
                        LastYear = lastYear,
                    };
                }
                catch { /* a file we can't read is left alone */ }
            }
        }

        private static bool IsId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 32) return false;
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        public static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }

        // ── World identity (main thread) ────────────────────────────────────────────────────────

        public static string ReadWorldId(MapStats stats)
        {
            if (stats?.custom_data == null) return null;
            try
            {
                stats.custom_data.get(WorldIdKey, out string id, null);
                return IsId(id) ? id : null;
            }
            catch { return null; }
        }

        private static void WriteWorldId(MapStats stats, string id)
        {
            if (stats.custom_data == null) stats.custom_data = new SaveCustomData();
            stats.custom_data.set(WorldIdKey, id);
        }

        /// <summary>
        /// A world was loaded or generated: work out which chronicle it writes to. Pending legends of the
        /// previous world are flushed first, so nothing lands in the wrong file.
        /// </summary>
        public static void IdentifyWorld(MapStats stats)
        {
            Flush(true);
            CurrentId = null; CurrentPath = null; CurrentName = null; _currentRow = null;
            if (stats == null || string.IsNullOrEmpty(_dir)) return;

            string name = string.IsNullOrEmpty(stats.name) ? "Untitled_World" : stats.name;
            double wt = stats.world_time;
            int year = stats.history_current_year;
            string id = ReadWorldId(stats);
            string origin, seed = null, parent = null;

            if (id == null)
            {
                string legacy = Path.Combine(_dir, $"{SanitizeFileName(name)}_chronicle.json");
                if (File.Exists(legacy)) { origin = "legacy:" + Path.GetFileName(legacy); seed = legacy; }
                else origin = "new";
            }
            else if (Index.TryGetValue(id, out var known) && wt + BranchSlackSeconds < known.LastWorldTime)
            {
                origin = "branch:" + id;
                parent = id;
                seed = Path.Combine(_dir, known.File);
            }
            else
            {
                // carrying on (or a world this PC hasn't recorded yet, like one shared by a friend)
                if (!Index.TryGetValue(id, out var row))
                {
                    row = new ChronicleIndexRow { Name = name, File = NewFileName(name, id), Origin = "new", StartWorldTime = wt, LastWorldTime = wt, LastYear = year };
                    Index[id] = row;
                }
                Use(id, row, name);
                return;
            }

            // The same save loaded again after a short session that was never saved: reuse that run's id
            // (cutting the unsaved part) instead of starting yet another file
            if (origin != "new")
            {
                foreach (var kv in Index)
                {
                    var r = kv.Value;
                    if (r.Origin == origin && Math.Abs(r.StartWorldTime - wt) < 1.0 && r.LastWorldTime - wt < ReuseWithinSeconds)
                    {
                        WriteWorldId(stats, kv.Key);
                        r.LastWorldTime = wt;
                        r.LastYear = year;
                        lock (WriteLock) PendingSetup[Path.Combine(_dir, r.File)] = new FileSetup { TruncateAfterWorldTime = wt, TruncateAfterYear = year };
                        Use(kv.Key, r, name);
                        return;
                    }
                }
            }

            string newId = Guid.NewGuid().ToString("N");
            WriteWorldId(stats, newId);
            var nrow = new ChronicleIndexRow { Name = name, File = NewFileName(name, newId), ParentId = parent, Origin = origin, StartWorldTime = wt, LastWorldTime = wt, LastYear = year };
            Index[newId] = nrow;
            if (seed != null)
            {
                lock (WriteLock) PendingSetup[Path.Combine(_dir, nrow.File)] = new FileSetup { SeedFrom = seed, SeedMaxYear = year, SeedMaxWorldTime = parent != null ? wt : -1 };
            }
            Use(newId, nrow, name);
            if (parent != null) Debug.Log($"[EraChronicle] Playing on from an older save of {name}: its chronicle branches here (year {year}).");
        }

        private static string NewFileName(string name, string id) => $"{SanitizeFileName(name)}_{id.Substring(0, 12)}_chronicle.json";

        private static void Use(string id, ChronicleIndexRow row, string name)
        {
            CurrentId = id;
            CurrentName = name;
            _currentRow = row;
            row.Name = name;
            CurrentPath = Path.Combine(_dir, row.File);
        }

        // ── Queueing (main thread, except AddLegend which any thread may call) ───────────────────

        public static void EnqueueSnapshot(ChronicleEntry entry, MapStats stats, int maxLegends)
        {
            if (CurrentPath == null || entry == null) return;
            Touch(stats);
            var item = NewItem(maxLegends);
            item.Entry = entry;
            item.Legends = TakeLegends();
            Enqueue(item);
            _lastLegendFlush = Time.unscaledTime;
        }

        /// <summary>
        /// This world's Hall of Legends for the in-game viewer: what's in its chronicle file plus the
        /// lines not written yet. Reads the file, so call it off the main thread.
        /// </summary>
        public static List<LegendEntry> ReadLegends(string path)
        {
            var all = new List<LegendEntry>();
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    var doc = JsonConvert.DeserializeObject<WorldChronicleFile>(File.ReadAllText(path));
                    if (doc?.Legends != null) all.AddRange(doc.Legends);
                }
            }
            catch { /* being rewritten right now: the next refresh gets it */ }
            lock (LegendLock) all.AddRange(PendingLegends);
            all.Sort((a, b) => b.WorldTime.CompareTo(a.WorldTime));
            return all;
        }

        public static void AddLegend(LegendEntry e)
        {
            if (e == null) return;
            lock (LegendLock)
            {
                // a runaway source can't pile up memory before the next flush
                if (PendingLegends.Count < 400) PendingLegends.Add(e);
            }
        }

        /// <summary>Write waiting legends; at most every few seconds unless forced (world change)</summary>
        public static void Flush(bool force, int maxLegends = 500, MapStats stats = null)
        {
            if (!force && Time.unscaledTime - _lastLegendFlush < LegendFlushSeconds) return;
            _lastLegendFlush = Time.unscaledTime;
            if (CurrentPath == null) { TakeLegends(); return; }
            var legends = TakeLegends();
            if (legends == null) return;
            if (stats != null) Touch(stats);
            else if (_currentRow != null)
            {
                foreach (var l in legends) { if (l.WorldTime > _currentRow.LastWorldTime) _currentRow.LastWorldTime = l.WorldTime; if (l.Year > _currentRow.LastYear) _currentRow.LastYear = l.Year; }
            }
            var item = NewItem(maxLegends);
            item.Legends = legends;
            Enqueue(item);
        }

        private static List<LegendEntry> TakeLegends()
        {
            lock (LegendLock)
            {
                if (PendingLegends.Count == 0) return null;
                var list = new List<LegendEntry>(PendingLegends);
                PendingLegends.Clear();
                return list;
            }
        }

        private static void Touch(MapStats stats)
        {
            if (_currentRow == null || stats == null) return;
            _currentRow.LastWorldTime = Math.Max(_currentRow.LastWorldTime, stats.world_time);
            _currentRow.LastYear = Math.Max(_currentRow.LastYear, stats.history_current_year);
        }

        private static WriteItem NewItem(int maxLegends)
        {
            string indexJson = null;
            try { indexJson = JsonConvert.SerializeObject(Index, Formatting.None); } catch { }
            return new WriteItem
            {
                Path = CurrentPath,
                WorldName = CurrentName,
                WorldId = CurrentId,
                ParentId = _currentRow?.ParentId,
                MigratedFrom = _currentRow != null && _currentRow.Origin != null && _currentRow.Origin.StartsWith("legacy:") ? _currentRow.Origin.Substring(7) : null,
                MaxLegends = Math.Max(50, maxLegends),
                IndexJson = indexJson,
            };
        }

        private static void Enqueue(WriteItem item)
        {
            lock (WriteLock)
            {
                PendingWrites.Add(item);
                if (_writerRunning) return;
                _writerRunning = true;
            }
            Task.Run(DrainPendingWrites);
        }

        // ── Writer (background) ─────────────────────────────────────────────────────────────────

        private static void DrainPendingWrites()
        {
            while (true)
            {
                List<WriteItem> batch;
                lock (WriteLock)
                {
                    if (PendingWrites.Count == 0) { _writerRunning = false; return; }
                    batch = new List<WriteItem>(PendingWrites);
                    PendingWrites.Clear();
                }
                // one read and one write per file, however many items piled up
                var byFile = new Dictionary<string, List<WriteItem>>(StringComparer.OrdinalIgnoreCase);
                string indexJson = null;
                foreach (var item in batch)
                {
                    if (!byFile.TryGetValue(item.Path, out var list)) byFile[item.Path] = list = new List<WriteItem>();
                    list.Add(item);
                    if (item.IndexJson != null) indexJson = item.IndexJson;
                }
                foreach (var kv in byFile) WriteFile(kv.Key, kv.Value);
                if (indexJson != null && _indexPath != null)
                {
                    try { WriteAtomic(_indexPath, indexJson); }
                    catch (Exception e) { Debug.LogWarning($"[EraChronicle] Failed to write the chronicle index: {e.Message}"); }
                }
            }
        }

        private static WorldChronicleFile ReadDoc(string path)
        {
            if (!File.Exists(path)) return null;
            try { return JsonConvert.DeserializeObject<WorldChronicleFile>(File.ReadAllText(path)); }
            catch
            {
                // don't overwrite history that can't be read: keep it next to the new file
                try { File.Move(path, path + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}"); } catch { }
                return null;
            }
        }

        private static bool UpTo(double worldTime, int year, double maxWorldTime, int maxYear)
        {
            // old entries carry no world time: fall back to the year
            if (maxWorldTime >= 0 && worldTime > 0) return worldTime <= maxWorldTime + 0.5;
            return year <= maxYear;
        }

        private static void WriteFile(string path, List<WriteItem> items)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                FileSetup setup = null;
                lock (WriteLock)
                {
                    if (PendingSetup.TryGetValue(path, out setup)) PendingSetup.Remove(path);
                }

                WorldChronicleFile doc = ReadDoc(path);
                if (doc == null && setup?.SeedFrom != null && File.Exists(setup.SeedFrom))
                {
                    var seed = ReadSeed(setup.SeedFrom);
                    doc = new WorldChronicleFile();
                    if (seed?.Entries != null) foreach (var e in seed.Entries) if (e != null && UpTo(e.WorldTime, e.Year, setup.SeedMaxWorldTime, setup.SeedMaxYear)) doc.Entries.Add(e);
                    if (seed?.Legends != null) foreach (var l in seed.Legends) if (l != null && UpTo(l.WorldTime, l.Year, setup.SeedMaxWorldTime, setup.SeedMaxYear)) doc.Legends.Add(l);
                    doc.BranchedAtYear = items[0].ParentId != null ? setup.SeedMaxYear : -1;
                }
                if (doc != null && setup != null && setup.TruncateAfterWorldTime >= 0)
                {
                    doc.Entries?.RemoveAll(e => e == null || !UpTo(e.WorldTime, e.Year, setup.TruncateAfterWorldTime, setup.TruncateAfterYear));
                    doc.Legends?.RemoveAll(l => l == null || !UpTo(l.WorldTime, l.Year, setup.TruncateAfterWorldTime, setup.TruncateAfterYear));
                }
                if (doc == null) doc = new WorldChronicleFile();
                if (doc.Entries == null) doc.Entries = new List<ChronicleEntry>();
                if (doc.Legends == null) doc.Legends = new List<LegendEntry>();

                int maxLegends = 500;
                foreach (var item in items)
                {
                    doc.WorldName = item.WorldName;
                    doc.WorldId = item.WorldId;
                    if (item.ParentId != null) doc.ParentId = item.ParentId;
                    if (doc.MigratedFrom == null && item.MigratedFrom != null) doc.MigratedFrom = item.MigratedFrom;
                    if (item.Entry != null) doc.Entries.Add(item.Entry);
                    if (item.Legends != null) doc.Legends.AddRange(item.Legends);
                    maxLegends = item.MaxLegends;
                }
                ThinOldEntries(doc.Entries);
                CapLegends(doc.Legends, maxLegends);
                WriteAtomic(path, JsonConvert.SerializeObject(doc, Formatting.None));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EraChronicle] Failed to write chronicle: {e.Message}");
            }
        }

        private static WorldChronicleFile ReadSeed(string path)
        {
            try { return JsonConvert.DeserializeObject<WorldChronicleFile>(File.ReadAllText(path)); }
            catch { return null; }
        }

        private static void WriteAtomic(string path, string text)
        {
            // temp file + swap, so quitting mid-write can't leave a half-written file
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch
            {
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
        }

        public static void ThinOldEntries(List<ChronicleEntry> entries)
        {
            if (entries.Count <= MaxChronicleEntries) return;
            // keep the newest half as is; in the older half keep every other entry
            int keepRecent = MaxChronicleEntries / 2;
            int olderCount = entries.Count - keepRecent;
            var thinned = new List<ChronicleEntry>(MaxChronicleEntries);
            for (int i = 0; i < olderCount; i += 2) thinned.Add(entries[i]);
            for (int i = olderCount; i < entries.Count; i++) thinned.Add(entries[i]);
            entries.Clear();
            entries.AddRange(thinned);
        }

        /// <summary>Over the cap, "rose to fame" lines go first (oldest first), then the oldest of the rest</summary>
        /// <summary>
        /// Over the cap, the least telling lines go first so a long world keeps its real history: heroes
        /// rising (their deaths say more), then fallen heroes with the fewest kills, oldest first; only then
        /// the oldest of anything else (kingdoms, wars, other mods' moments).
        /// </summary>
        public static void CapLegends(List<LegendEntry> legends, int max)
        {
            legends.RemoveAll(l => l == null);
            if (legends.Count <= max) return;
            int over = legends.Count - max;
            for (int i = 0; i < legends.Count && over > 0;)
            {
                if (legends[i].Kind == "hero_rose") { legends.RemoveAt(i); over--; }
                else i++;
            }
            if (over > 0)
            {
                var drop = new List<int>();
                for (int i = 0; i < legends.Count; i++) if (legends[i].Kind == "hero_died") drop.Add(i);
                drop.Sort((x, y) => legends[x].Kills != legends[y].Kills ? legends[x].Kills.CompareTo(legends[y].Kills) : x.CompareTo(y));
                if (drop.Count > over) drop.RemoveRange(over, drop.Count - over);
                over -= drop.Count;
                var gone = new HashSet<int>(drop);
                int w = 0;
                for (int i = 0; i < legends.Count; i++) if (!gone.Contains(i)) legends[w++] = legends[i];
                legends.RemoveRange(w, legends.Count - w);
            }
            if (over > 0) legends.RemoveRange(0, over);
        }
    }
}
