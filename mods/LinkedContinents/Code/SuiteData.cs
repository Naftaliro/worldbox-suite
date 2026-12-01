// Where this mod keeps the player's own files (its settings, and for some mods saved data):
//   <persistentDataPath>/mods_config/<UID>/
// That's NeoModLoader's own folder for mod settings (it keeps BasicMod configs there as
// <UID>.config), keyed by the same UID, so it's the same folder whether the mod came from the app,
// a zip or the Steam Workshop (whose folders are named by item id). Steam Cloud doesn't sync it,
// a Workshop update or a reinstall never replaces it, and NML's uploader never publishes it.
//
// Up to 1.1 these files lived in the mod's own folder. The first load copies them over (checked
// byte for byte), then moves the originals into the mod folder's ".pre-1.2" subfolder: nothing
// reads that, NML's Workshop uploader skips dot folders, and moving them back restores 1.1 exactly.
// A Workshop copy is never migrated from (anything in it came from the uploader, not the player).
// Files the mod ships in its folder are still read as defaults when there's no saved copy yet.
//
// Every suite mod has this same file; only the namespace and the two lines after the class line
// differ (mods can't share code). scripts/validate_suite.py checks they stay in step.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LinkedContinents
{
    internal static class SuiteData
    {
        internal const string Uid = "DEV_3HZ_WORLDBOX_LINKEDCONTINENTS";
        private static readonly string[] Legacy = { "linked_continents_config.json", "portal_queue.json", "portal_queue.json.tmp", "portal_queue.corrupt-*.json" }; // folders end with '/'

        internal const string LegacyBackupFolder = ".pre-1.2";
        internal const string MarkerFile = "migrated.json";

        private static readonly object Gate = new object();
        private static string _dir;

        /// <summary>This mod's player-data folder (created, and the old files migrated, on first use).</summary>
        internal static string Folder(string modFolder)
        {
            lock (Gate)
            {
                if (_dir != null) return _dir;
                string dir;
                try
                {
                    dir = Path.Combine(Application.persistentDataPath, "mods_config", Uid);
                    Directory.CreateDirectory(dir);
                }
                catch (Exception e)
                {
                    // no usable data folder: keep using the mod folder like 1.1 did
                    Debug.LogWarning($"[{Uid}] can't use the data folder, keeping files in the mod folder: {e.Message}");
                    return _dir = modFolder;
                }
                try { Migrate(modFolder, dir); }
                catch (Exception e) { Debug.LogWarning($"[{Uid}] moving old files to the data folder: {e.Message}"); }
                return _dir = dir;
            }
        }

        /// <summary>Where to read a file: the saved copy, else a default shipped in the mod folder.</summary>
        internal static string ReadPath(string modFolder, string fileName)
        {
            string own = Path.Combine(Folder(modFolder), fileName);
            if (File.Exists(own) || string.IsNullOrEmpty(modFolder)) return own;
            string shipped = Path.Combine(modFolder, fileName);
            return File.Exists(shipped) ? shipped : own;
        }

        /// <summary>Where to write a file.</summary>
        internal static string WritePath(string modFolder, string fileName) => Path.Combine(Folder(modFolder), fileName);

        /// <summary>A subfolder of the data folder (created).</summary>
        internal static string SubFolder(string modFolder, string name)
        {
            string d = Path.Combine(Folder(modFolder), name);
            Directory.CreateDirectory(d);
            return d;
        }

        internal static bool IsWorkshopFolder(string folder)
        {
            string[] s = folder.Replace('\\', '/').Split('/');
            for (int i = 0; i + 2 < s.Length; i++)
                if (s[i] == "workshop" && s[i + 1] == "content" && s[i + 2] == "1206560") return true;
            return false;
        }

        private static void Migrate(string modFolder, string dir)
        {
            if (string.IsNullOrEmpty(modFolder) || !Directory.Exists(modFolder)) return;
            if (SamePath(modFolder, dir)) return;
            string marker = Path.Combine(dir, MarkerFile);
            if (File.Exists(marker) || IsWorkshopFolder(modFolder)) return;

            var copied = new List<string>();
            var kept = new List<string>();
            var failed = new List<string>();
            foreach (string rel in LegacyFiles(modFolder))
            {
                string src = Path.Combine(modFolder, rel);
                string dst = Path.Combine(dir, rel);
                try
                {
                    // a copy already in the data folder (written by WorldBox Studio, say) is newer: it wins
                    if (File.Exists(dst)) kept.Add(rel);
                    else { CopyVerified(src, dst); copied.Add(rel); }
                }
                catch (Exception e) { failed.Add(rel + ": " + e.Message); continue; }
                try { MoveAside(modFolder, rel); }
                catch (Exception e) { Debug.LogWarning($"[{Uid}] left {rel} in the mod folder: {e.Message}"); }
            }
            foreach (string entry in Legacy)
            {
                if (!entry.EndsWith("/")) continue;
                try { DeleteEmptyFolders(Path.Combine(modFolder, entry.TrimEnd('/'))); } catch { }
            }
            if (failed.Count > 0)
            {
                // try again next start; until then the old files are still read where they are
                Debug.LogWarning($"[{Uid}] couldn't copy {failed.Count} old file(s) to {dir}: {string.Join("; ", failed)}");
                return;
            }
            var lines = new List<string>
            {
                "{",
                $"  \"from\": {Quote(modFolder)},",
                $"  \"at\": {Quote(DateTime.Now.ToString("o"))},",
                $"  \"movedTo\": {Quote(LegacyBackupFolder)},",
                $"  \"copied\": [{string.Join(", ", copied.ConvertAll(Quote))}],",
                $"  \"alreadyThere\": [{string.Join(", ", kept.ConvertAll(Quote))}]",
                "}",
            };
            File.WriteAllText(marker, string.Join("\n", lines) + "\n");
            if (copied.Count + kept.Count > 0)
                Debug.Log($"[{Uid}] moved {copied.Count + kept.Count} player file(s) from the mod folder to {dir} (originals kept in {LegacyBackupFolder})");
        }

        private static IEnumerable<string> LegacyFiles(string modFolder)
        {
            string root = modFolder.TrimEnd('/', '\\');
            foreach (string entry in Legacy)
            {
                if (entry.EndsWith("/"))
                {
                    string sub = Path.Combine(root, entry.TrimEnd('/'));
                    if (!Directory.Exists(sub)) continue;
                    foreach (string f in Directory.GetFiles(sub, "*", SearchOption.AllDirectories))
                        yield return f.Substring(root.Length + 1);
                }
                else if (entry.Contains("*"))
                {
                    foreach (string f in Directory.GetFiles(root, entry)) yield return Path.GetFileName(f);
                }
                else if (File.Exists(Path.Combine(root, entry))) yield return entry;
            }
        }

        private static void CopyVerified(string src, string dst)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            string tmp = dst + ".migrating";
            File.Copy(src, tmp, true);
            byte[] a = File.ReadAllBytes(src), b = File.ReadAllBytes(tmp);
            bool same = a.Length == b.Length;
            for (int i = 0; same && i < a.Length; i++) same = a[i] == b[i];
            if (!same) { File.Delete(tmp); throw new IOException("the copy doesn't match the original"); }
            File.Move(tmp, dst);
            File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(src));
        }

        private static void MoveAside(string modFolder, string rel)
        {
            string src = Path.Combine(modFolder, rel);
            string dst = Path.Combine(modFolder, LegacyBackupFolder, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (File.Exists(dst)) dst += "." + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Move(src, dst);
        }

        private static void DeleteEmptyFolders(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string sub in Directory.GetDirectories(dir)) DeleteEmptyFolders(sub);
            if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('/', '\\'), Path.GetFullPath(b).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);

        private static string Quote(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
