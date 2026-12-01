using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LivingWorld
{
    /// <summary>
    /// Drives every LivingWorld system from world time (so hyper speed, pauses and slow frames all
    /// behave), and spreads the work over frames: a hard cap on tiles changed per frame and a
    /// small time budget, so even a 24x24-chunk world never hitches. Nothing scans the whole map:
    /// the climate walks its fronts, cities look at a few of their own zones, islands at their
    /// own tiles.
    /// </summary>
    public static class Engine
    {
        public const float WorldSecondsPerYear = 60f;

        public static int YearNow { get; private set; }
        public static int LandTiles { get; private set; } = 20000;
        public static int TilesChangedThisSession { get; private set; }
        /// <summary>Total real time LivingWorld has spent in its frame update, and the frames counted.</summary>
        public static double TotalMs { get; private set; }
        public static long TotalFrames { get; private set; }
        public static double WorstMs { get; private set; }
        private static readonly Stopwatch FrameClock = new Stopwatch();

        private static double _lastWorldTime = -1;
        private static float _yearAccum;
        private static System.Random _rng = new System.Random();
        private static readonly Stopwatch Clock = new Stopwatch();

        // the yearly round, spread over frames
        private struct CityJob
        {
            public Kingdom Kingdom;
            public City City;
        }

        private static readonly Queue<CityJob> Jobs = new Queue<CityJob>(256);
        private static readonly Dictionary<long, int> KingdomReclaimed = new Dictionary<long, int>();
        private static readonly HashSet<long> KingdomTriedIsland = new HashSet<long>();
        private static readonly Dictionary<long, City> LiveCities = new Dictionary<long, City>();
        private static int _worldReclaimed;
        private static int _worldFilled;
        private static int _matureCursor = int.MaxValue;
        private static bool _islandsPending;

        private static float _lastAnnounce = -999f;
        private static int _pendingRedraw;

        public static void Reset()
        {
            _lastWorldTime = -1;
            _yearAccum = 0f;
            Jobs.Clear();
            KingdomReclaimed.Clear();
            KingdomTriedIsland.Clear();
            LiveCities.Clear();
            _matureCursor = int.MaxValue;
            _islandsPending = false;
            _pendingRedraw = 0;
            ClimateSystem.OnWorldBound();
            InfernalClimate.Reset();
            Companions.OnWorldLoaded();
        }

        /// <summary>A world was loaded or generated and its state is bound.</summary>
        public static void OnWorldBound(MapBox world, WorldState s)
        {
            Reset();
            _rng = new System.Random(s.RngSeed ^ TileKit.CurrentYear(world) ^ Environment.TickCount);
            YearNow = TileKit.CurrentYear(world);
            LandTiles = EstimateLand(world);
            try { _lastWorldTime = world.getCurWorldTime(); } catch { _lastWorldTime = -1; }
        }

        public static void RefreshLand(MapBox world)
        {
            LandTiles = EstimateLand(world);
        }

        private static int EstimateLand(MapBox world)
        {
            int w = MapBox.width, h = MapBox.height;
            if (w <= 0 || h <= 0) return 20000;
            int land = 0;
            const int samples = 3000;
            for (int i = 0; i < samples; i++)
            {
                if (TileKit.IsPlainLand(world.GetTile(_rng.Next(w), _rng.Next(h)))) land++;
            }
            return Math.Max(500, (int)((long)w * h * land / samples));
        }

        public static void Announce(string msg, bool force = false)
        {
            if (string.IsNullOrEmpty(msg)) return;
            Debug.Log($"[LivingWorld] {msg}");
            float now = Time.unscaledTime;
            float cooldown = Main.Settings?.MessageCooldownSeconds ?? 20f;
            if (!force && now - _lastAnnounce < cooldown) return;
            _lastAnnounce = now;
            try { WorldTip.showNowTop(msg, false); } catch { }
        }

        public static void Tick()
        {
            FrameClock.Restart();
            try
            {
                TickInner();
            }
            finally
            {
                double ms = FrameClock.Elapsed.TotalMilliseconds;
                TotalMs += ms;
                TotalFrames++;
                if (ms > WorstMs) WorstMs = ms;
            }
        }

        private static void TickInner()
        {
            LivingWorldConfig cfg = Main.Settings;
            MapBox world = MapBox.instance;
            if (cfg == null || world == null || !Config.game_loaded) return;
            if (!cfg.EnableClimateCycles && !cfg.EnableLandReclamation && !cfg.EnableSeaReclamation && !cfg.EnableArtificialIslands && !cfg.EnableInfernalClimate) return;
            if (!TileKit.EnsureReady() || !WorldStore.EnsureBound(world)) return;
            WorldState s = WorldStore.Current;

            double now;
            try { now = world.getCurWorldTime(); } catch { return; }
            if (_lastWorldTime < 0 || now < _lastWorldTime || now - _lastWorldTime > 600.0)
            {
                _lastWorldTime = now; // first frame, a load, or a jump: don't replay it
                return;
            }
            float years = (float)((now - _lastWorldTime) / WorldSecondsPerYear);
            _lastWorldTime = now;
            if (Config.paused) return;

            YearNow = TileKit.CurrentYear(world);
            ClimateSystem.AddWork(s, cfg, years);
            InfernalClimate.Tick(world, s, cfg, years);
            _yearAccum = Math.Min(_yearAccum + years, 3f);
            if (_yearAccum >= 1f && Jobs.Count == 0)
            {
                _yearAccum -= 1f;
                StartYear(world, s, cfg);
            }

            Clock.Restart();
            int budget = cfg.MaxTileChangesPerFrame;
            int changed = 0;

            // climate gets up to half the frame's tiles and most of its time
            changed += ClimateSystem.Work(world, s, cfg, _rng, Math.Max(1, budget / 2), Clock);

            // the yearly city round
            while (Jobs.Count > 0 && changed < budget && Clock.Elapsed.TotalMilliseconds < cfg.FrameBudgetMs)
            {
                CityJob job = Jobs.Dequeue();
                changed += RunCity(world, s, cfg, job);
            }

            if (Jobs.Count == 0)
            {
                if (_islandsPending && changed < budget && Clock.Elapsed.TotalMilliseconds < cfg.FrameBudgetMs)
                {
                    _islandsPending = false;
                    changed += SeaReclamationSystem.GrowIslands(world, s, cfg, _rng, LiveCities, budget - changed + 8);
                }
                if (_matureCursor < s.Sea.Count && changed < budget && Clock.Elapsed.TotalMilliseconds < cfg.FrameBudgetMs)
                {
                    changed += SeaReclamationSystem.Mature(world, s, cfg, Math.Max(1, budget - changed), ref _matureCursor);
                }
            }

            if (changed > 0)
            {
                TilesChangedThisSession += changed;
                _pendingRedraw += changed;
            }
            if (_pendingRedraw > 0 && Time.frameCount % 15 == 0)
            {
                _pendingRedraw = 0;
                try { world.redrawTiles(); } catch { }
            }
        }

        private static void StartYear(MapBox world, WorldState s, LivingWorldConfig cfg)
        {
            ClimateSystem.YearTick(world, s, cfg, _rng, YearNow);

            KingdomReclaimed.Clear();
            KingdomTriedIsland.Clear();
            LiveCities.Clear();
            _worldReclaimed = 0;
            _worldFilled = 0;

            var live = new HashSet<long>();
            try
            {
                foreach (Kingdom k in world.kingdoms)
                {
                    if (k == null || !k.isAlive() || !k.isCiv() || k.cities == null) continue;
                    foreach (City c in k.cities)
                    {
                        if (c == null || !c.isAlive()) continue;
                        live.Add(c.id);
                        LiveCities[c.id] = c;
                        Jobs.Enqueue(new CityJob { Kingdom = k, City = c });
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LivingWorld] Year round skipped: {e.Message}");
                Jobs.Clear();
            }
            ReclamationSystem.Prune(s, live);
            _islandsPending = cfg.EnableArtificialIslands && s.Islands.Count > 0;
            _matureCursor = 0;
        }

        private static int RunCity(MapBox world, WorldState s, LivingWorldConfig cfg, CityJob job)
        {
            Kingdom k = job.Kingdom;
            City c = job.City;
            if (k == null || c == null || !k.isAlive() || !c.isAlive()) return 0;
            int changed = 0;
            try
            {
                KingdomReclaimed.TryGetValue(k.id, out int kDone);
                int allowed = Math.Min(cfg.ReclaimTilesPerKingdomPerYear - kDone, cfg.ReclaimTilesWorldPerYear - _worldReclaimed);
                int healed = ReclamationSystem.YearForCity(world, s, cfg, _rng, k, c, allowed);
                if (healed > 0)
                {
                    KingdomReclaimed[k.id] = kDone + healed;
                    _worldReclaimed += healed;
                    changed += healed;
                }

                int fillAllowed = cfg.SeaFillTilesWorldPerYear - _worldFilled;
                int filled = SeaReclamationSystem.YearForCity(world, s, cfg, _rng, k, c, fillAllowed);
                _worldFilled += filled;
                changed += filled;

                if (cfg.EnableArtificialIslands && !KingdomTriedIsland.Contains(k.id) && SeaReclamationSystem.IsCrowded(c, cfg))
                {
                    KingdomTriedIsland.Add(k.id);
                    if (SeaReclamationSystem.TryStartIsland(world, s, cfg, _rng, k, c)) _islandsPending = true;
                }
            }
            catch (Exception e)
            {
                Main.WarnOnce("city", $"City round skipped: {e.Message}");
            }
            return changed;
        }

        // ---------------- panel actions ----------------

        public static string ForceNextEra()
        {
            MapBox world = MapBox.instance;
            LivingWorldConfig cfg = Main.Settings;
            if (world == null || cfg == null || !TileKit.EnsureReady() || !WorldStore.EnsureBound(world)) return "No world is open.";
            return ClimateSystem.ForceNextEra(world, WorldStore.Current, cfg, _rng, TileKit.CurrentYear(world));
        }

        /// <summary>Runs a year's reclamation round right away (panel button).</summary>
        public static string FundNow()
        {
            MapBox world = MapBox.instance;
            LivingWorldConfig cfg = Main.Settings;
            if (world == null || cfg == null || !TileKit.EnsureReady() || !WorldStore.EnsureBound(world)) return "No world is open.";
            WorldState s = WorldStore.Current;
            int before = s.TilesReclaimed + s.SeaTilesFilled;
            StartYear(world, s, cfg);
            int guard = 4096;
            while (Jobs.Count > 0 && guard-- > 0) RunCity(world, s, cfg, Jobs.Dequeue());
            try { world.redrawTiles(); } catch { }
            int n = s.TilesReclaimed + s.SeaTilesFilled - before;
            return n > 0 ? $"Kingdoms reclaimed {n} tile(s) this round." : "No kingdom could afford (or needed) reclamation right now.";
        }
    }
}
