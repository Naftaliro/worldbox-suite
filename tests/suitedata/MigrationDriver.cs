// Offline check of Code/SuiteData.cs (compiled together with a UnityEngine stub; see run.ps1)
using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace UnityEngine
{
    public static class Application { public static string persistentDataPath; }
    public static class Debug
    {
        public static StringBuilder Out = new StringBuilder();
        public static void Log(object m) { Out.AppendLine("log: " + m); }
        public static void LogWarning(object m) { Out.AppendLine("warn: " + m); }
    }
}

public static class MigrationDriver
{
    static readonly StringBuilder R = new StringBuilder();
    static int _fails;

    static void Check(bool ok, string what) { R.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) _fails++; }

    static void Reset()
    {
        typeof(EraChronicle.SuiteData).GetField("_dir", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, null);
    }

    static string NewRoot(string tmp, string name)
    {
        string root = Path.Combine(tmp, name);
        Directory.CreateDirectory(root);
        UnityEngine.Application.persistentDataPath = Path.Combine(root, "user");
        Reset();
        return root;
    }

    static string Data(string root) => Path.Combine(root, "user", "mods_config", "DEV_3HZ_WORLDBOX_ERACHRONICLE");

    public static string Run(string tmp)
    {
        // 1. a 1.1 install with settings and chronicles
        R.AppendLine("1. fresh migration");
        string root = NewRoot(tmp, "s1");
        string mod = Path.Combine(root, "Mods", "EraChronicle");
        Directory.CreateDirectory(Path.Combine(mod, "chronicles", "sub"));
        File.WriteAllText(Path.Combine(mod, "mod.json"), "{}");
        File.WriteAllText(Path.Combine(mod, "erachronicle_config.json"), "{\"A\": 1}");
        File.WriteAllText(Path.Combine(mod, "chronicles", "Blue_chronicle.json"), new string('x', 200000));
        File.WriteAllText(Path.Combine(mod, "chronicles", "sub", "index.json"), "{}");
        var old = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(mod, "chronicles", "Blue_chronicle.json"), old);
        string dir = EraChronicle.SuiteData.Folder(mod);
        Check(dir == Data(root), "data folder is mods_config/<UID>");
        Check(File.ReadAllText(Path.Combine(dir, "erachronicle_config.json")) == "{\"A\": 1}", "config copied");
        Check(new FileInfo(Path.Combine(dir, "chronicles", "Blue_chronicle.json")).Length == 200000, "chronicle copied");
        Check(File.GetLastWriteTimeUtc(Path.Combine(dir, "chronicles", "Blue_chronicle.json")) == old, "chronicle keeps its time");
        Check(File.Exists(Path.Combine(dir, "chronicles", "sub", "index.json")), "nested file copied");
        Check(!File.Exists(Path.Combine(mod, "erachronicle_config.json")), "original config moved out of the mod folder");
        Check(File.ReadAllText(Path.Combine(mod, ".pre-1.2", "erachronicle_config.json")) == "{\"A\": 1}", "original kept in .pre-1.2");
        Check(File.Exists(Path.Combine(mod, ".pre-1.2", "chronicles", "Blue_chronicle.json")), "original chronicle kept in .pre-1.2");
        Check(!Directory.Exists(Path.Combine(mod, "chronicles")), "empty chronicles folder removed");
        Check(File.Exists(Path.Combine(mod, "mod.json")), "mod.json untouched");
        Check(File.Exists(Path.Combine(dir, "migrated.json")), "marker written");
        Check(!File.Exists(Path.Combine(dir, "erachronicle_config.json.migrating")), "no temp files left");
        Check(EraChronicle.SuiteData.ReadPath(mod, "erachronicle_config.json") == Path.Combine(dir, "erachronicle_config.json"), "reads the data folder");
        R.AppendLine("  marker: " + File.ReadAllText(Path.Combine(dir, "migrated.json")).Replace("\n", " "));

        // 2. later starts: a stale file showing up in the mod folder is ignored, never migrated again
        R.AppendLine("2. second start");
        Reset();
        File.WriteAllText(Path.Combine(mod, "erachronicle_config.json"), "{\"stale\": true}");
        EraChronicle.SuiteData.Folder(mod);
        Check(File.ReadAllText(Path.Combine(dir, "erachronicle_config.json")) == "{\"A\": 1}", "data copy not overwritten");
        Check(File.Exists(Path.Combine(mod, "erachronicle_config.json")), "stale file left alone");
        Check(EraChronicle.SuiteData.ReadPath(mod, "erachronicle_config.json") == Path.Combine(dir, "erachronicle_config.json"), "still reads the data folder");

        // 3. the app already wrote the new folder before the mod started: its copy wins
        R.AppendLine("3. data folder already has a newer copy");
        root = NewRoot(tmp, "s3");
        mod = Path.Combine(root, "Mods", "EraChronicle");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, "erachronicle_config.json"), "{\"old\": 1}");
        Directory.CreateDirectory(Data(root));
        File.WriteAllText(Path.Combine(Data(root), "erachronicle_config.json"), "{\"new\": 1}");
        Directory.CreateDirectory(Path.Combine(mod, ".pre-1.2"));
        File.WriteAllText(Path.Combine(mod, ".pre-1.2", "erachronicle_config.json"), "{\"older\": 1}");
        dir = EraChronicle.SuiteData.Folder(mod);
        Check(File.ReadAllText(Path.Combine(dir, "erachronicle_config.json")) == "{\"new\": 1}", "newer copy kept");
        Check(!File.Exists(Path.Combine(mod, "erachronicle_config.json")), "old copy moved aside");
        Check(Directory.GetFiles(Path.Combine(mod, ".pre-1.2")).Length == 2 && File.ReadAllText(Path.Combine(mod, ".pre-1.2", "erachronicle_config.json")) == "{\"older\": 1}", "an earlier backup isn't overwritten");
        Check(File.ReadAllText(Path.Combine(dir, "migrated.json")).Contains("\"alreadyThere\": [\"erachronicle_config.json\"]"), "marker says it was already there");

        // 4. a Workshop copy: nothing migrated, shipped files are read as defaults, writes go to the data folder
        R.AppendLine("4. Workshop copy");
        root = NewRoot(tmp, "s4");
        mod = Path.Combine(root, "steamapps", "workshop", "content", "1206560", "3400000001");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, "erachronicle_config.json"), "{\"shipped\": 1}");
        dir = EraChronicle.SuiteData.Folder(mod);
        Check(EraChronicle.SuiteData.IsWorkshopFolder(mod), "recognized as a Workshop folder");
        Check(File.Exists(Path.Combine(mod, "erachronicle_config.json")), "Steam's folder untouched");
        Check(!Directory.Exists(Path.Combine(mod, ".pre-1.2")), "nothing moved aside in Steam's folder");
        Check(!File.Exists(Path.Combine(dir, "migrated.json")), "no marker");
        Check(EraChronicle.SuiteData.ReadPath(mod, "erachronicle_config.json") == Path.Combine(mod, "erachronicle_config.json"), "shipped file read as the default");
        Check(EraChronicle.SuiteData.WritePath(mod, "erachronicle_config.json") == Path.Combine(dir, "erachronicle_config.json"), "writes go to the data folder");
        Check(EraChronicle.SuiteData.SubFolder(mod, "chronicles") == Path.Combine(dir, "chronicles") && Directory.Exists(Path.Combine(dir, "chronicles")), "chronicles folder in the data folder");

        // 5. a fresh install: nothing to move, a marker so it never looks again
        R.AppendLine("5. fresh install");
        root = NewRoot(tmp, "s5");
        mod = Path.Combine(root, "Mods", "EraChronicle");
        Directory.CreateDirectory(mod);
        dir = EraChronicle.SuiteData.Folder(mod);
        Check(File.Exists(Path.Combine(dir, "migrated.json")), "marker written");
        Check(!Directory.Exists(Path.Combine(mod, ".pre-1.2")), "no .pre-1.2 folder");
        Check(EraChronicle.SuiteData.ReadPath(mod, "erachronicle_config.json") == Path.Combine(dir, "erachronicle_config.json"), "reads (missing) data file");

        // 6. no usable data folder: falls back to the mod folder like 1.1
        R.AppendLine("6. data folder unusable");
        root = NewRoot(tmp, "s6");
        mod = Path.Combine(root, "Mods", "EraChronicle");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(root, "user"), "a file where the folder should be");
        dir = EraChronicle.SuiteData.Folder(mod);
        Check(dir == mod, "uses the mod folder");

        R.AppendLine(_fails == 0 ? "ALL OK" : _fails + " FAILED");
        R.AppendLine(UnityEngine.Debug.Out.ToString());
        return R.ToString();
    }
}
