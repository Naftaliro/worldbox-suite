using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CoreScale
{
    [HarmonyPatch(typeof(MapBox))]
    public static class MapBoxParallelPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch("Awake")]
        private static void AwakePostfix()
        {
            try { SimulationLodPatches.ApplyParallelSettings(); } catch { }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.finishingUpLoading))]
        private static void FinishLoadingPostfix()
        {
            try { SimulationLodPatches.ApplyParallelSettings(); } catch { }
            try { PopulationGuard.OnWorldLoaded(); } catch { }
            try { CarryingCapacity.OnWorldLoaded(); } catch { }
            try { PerformanceSafety.OnWorldLoaded(); } catch { }
            try { PerformanceTip.OnWorldLoaded(); } catch { }
            try { PerformanceLod.OnWorldLoaded(); } catch { }
            try { FireBudget.OnWorldLoaded(); } catch { }
            try { SmoothSpeed.OnWorldLoaded(); } catch { }
            try { PathfindingShortcuts.OnWorldLoaded(); } catch { }
            // after every system has reset for the new world
            try { PopulationGuard.ThinOnLoad(Main.Settings); } catch { }
        }

        // One call per simulation tick (hyper speed runs two or three ticks per frame)
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MapBox.updateSimulation))]
        private static void UpdateSimulationPrefix()
        {
            SimulationLodPatches.SimTick++;
        }
    }

    [HarmonyPatch(typeof(BatchActors))]
    public static class SimulationLodPatches
    {
        private static readonly FieldInfo QualityChangerField =
            AccessTools.Field(typeof(MapBox), "quality_changer");

        /// <summary>Simulation ticks so far. Behaviour throttles take turns per tick, not per frame:
        /// at 60x a frame is three ticks, and skipping whole frames held a unit up to three ticks.</summary>
        public static int SimTick;

        private static QualityChanger _cachedQualityChanger;
        private static MapBox _cachedWorld;

        private static QualityChanger GetQualityChanger(MapBox world)
        {
            if (world == null || QualityChangerField == null) return null;
            return QualityChangerField.GetValue(world) as QualityChanger;
        }

        private static int _strategicFrame = -1;
        private static bool _strategic;

        // Asked by every throttled batch job on every tick; the zoom only changes between frames, so
        // look it up once per frame (isLowRes is itself patched by other mods, which made these
        // calls one of the suite's biggest costs on big worlds)
        public static bool IsStrategicZoom()
        {
            int frame = Main.CurrentFrameCount;
            if (frame == _strategicFrame) return _strategic;
            _strategicFrame = frame;
            _strategic = false;
            var world = MapBox.instance;
            if (world == null) return false;
            if (!ReferenceEquals(world, _cachedWorld) || _cachedQualityChanger == null)
            {
                _cachedWorld = world;
                _cachedQualityChanger = GetQualityChanger(world);
            }
            _strategic = _cachedQualityChanger != null && _cachedQualityChanger.isLowRes();
            return _strategic;
        }

        public static void ApplyParallelSettings()
        {
            var world = MapBox.instance;
            if (world != null)
            {
                _cachedWorld = world;
                _cachedQualityChanger = GetQualityChanger(world);
            }
            if (Main.Settings == null || !Main.Settings.ShortGcSlices) return;

            // Unity's incremental GC slice: 2 ms instead of the game's 3 (boot.config gc-max-time-slice)
            try
            {
                Type gcType = AccessTools.TypeByName("UnityEngine.Scripting.GarbageCollector");
                PropertyInfo sliceProp = gcType?.GetProperty("incrementalTimeSliceNanoseconds", BindingFlags.Public | BindingFlags.Static);
                if (sliceProp != null && sliceProp.CanWrite)
                {
                    sliceProp.SetValue(null, 2000000UL);
                }
            }
            catch { }
        }

        /// <summary>The game sets Config.parallel_jobs_updater from its own debug option at the start
        /// of every MapBox.Update (on by default), so turning it off once never lasted. With
        /// ForceParallelJobsOff it's turned off again right before each frame's simulation runs.
        /// (Config.parallel_chunk_manager is never read by the game.)</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MapBox), "checkMainSimulationUpdate")]
        [HarmonyPriority(Priority.First)]
        private static void ForceParallelOffPrefix()
        {
            if (Main.Settings != null && Main.Settings.ForceParallelJobsOff) Config.parallel_jobs_updater = false;
        }

        // Skip micro-sprite frame updates when zoomed far out into strategic/low-res view (zero reflection)
        [HarmonyPrefix]
        [HarmonyPatch("u3_spriteAnimation")]
        private static bool SpriteAnimationPrefix(BatchActors __instance)
        {
            if (__instance == null || Main.Settings == null) return true;
            if (Main.Settings.SkipAnimationsInStrategicZoom && IsStrategicZoom())
            {
                return false;
            }
            bool turbo = Main.Settings.TurboMode;
            int tier = Main.EffectiveLodTier;
            // at hyper speed a frame runs two or three ticks but only one picture is ever drawn:
            // a batch animates on the first tick of a frame only
            if (OncePerFrame() && !FirstTickThisFrame(ref _animFrame, __instance.batch_id)) return false;
            if (turbo || tier >= 2)
            {
                return ((Main.CurrentFrameCount + __instance.batch_id) & 1) == 0;
            }
            return true;
        }

        // Whether to see on screen: also only needed once per frame
        [HarmonyPrefix]
        [HarmonyPatch("updateVisibility")]
        private static bool ActorVisibilityPrefix(BatchActors __instance)
        {
            if (__instance == null || Main.Settings == null) return true;
            if (!OncePerFrame()) return true;
            return FirstTickThisFrame(ref _visFrame, __instance.batch_id);
        }

        private static int[] _animFrame = new int[64], _visFrame = new int[64];

        /// <summary>Work that only feeds the picture (animation frames, what's on screen, the
        /// map's unit pixels) runs once per frame instead of once per tick while Adaptive or Turbo
        /// is on. One tick per frame (up to 20x) changes nothing; at 40x and 60x the same picture
        /// costs half or a third. Both off: exactly vanilla.</summary>
        public static bool OncePerFrame()
        {
            var s = Main.Settings;
            return s != null && (s.EnableAdaptiveLOD || s.TurboMode);
        }

        /// <summary>True for a batch's first call in this frame (per job, by batch id).</summary>
        public static bool FirstTickThisFrame(ref int[] frames, int batchId)
        {
            if (batchId < 0) return true;
            if (batchId >= frames.Length) Array.Resize(ref frames, Math.Max(batchId + 1, frames.Length * 2));
            int frame = Time.frameCount + 1; // +1 so the array's zeroes never match frame 0
            if (frames[batchId] == frame) return false;
            frames[batchId] = frame;
            return true;
        }

        /// <summary>Cosmetic building wobble is trimmed: in strategic zoom, at tier 1+, or in Turbo Mode.</summary>
        public static bool TrimShakes()
        {
            var s = Main.Settings;
            if (s == null) return false;
            return s.TurboMode || Main.EffectiveLodTier >= 1 || (s.SkipAnimationsInStrategicZoom && IsStrategicZoom());
        }

        // Hovering and pollinating are left alone: the hover height feeds the game's in-liquid and
        // falling checks, and timing showed them far too cheap to be worth trimming

        // Stagger expensive target-search scans in mega-wars
        [HarmonyPrefix]
        [HarmonyPatch("b3_findEnemyTarget")]
        private static bool FindEnemyTargetPrefix(BatchActors __instance)
        {
            if (__instance == null) return true;
            int tier = Main.EffectiveLodTier;
            if (tier < 2 && (Main.Settings == null || !Main.Settings.TurboMode)) return true;
            return ((SimTick + __instance.batch_id) & 1) == 0;
        }

        // Time-slice heavy AI decisions across batches at LOD Tier 2+ (smoothly staggered by batch_id)
        [HarmonyPrefix]
        [HarmonyPatch("b6_0_updateDecision")]
        private static bool UpdateDecisionPrefix(BatchActors __instance)
        {
            if (__instance == null) return true;
            int tier = Main.EffectiveLodTier;
            if (tier < 2) return true;
            int stride = tier >= 3 ? 4 : 2;
            return ((SimTick + __instance.batch_id) % stride) == 0;
        }

        [HarmonyPrefix]
        [HarmonyPatch("b6_updateAI")]
        private static bool UpdateAiPrefix(BatchActors __instance)
        {
            if (__instance == null || Main.EffectiveLodTier < 3) return true;
            return ((SimTick + __instance.batch_id) & 1) == 0;
        }
    }

    // Building wobble (purely cosmetic): while trimmed, new shakes don't start; shakes already
    // running always finish, so nothing is left frozen half-way off its spot.
    // A unit's shake is NOT cosmetic: while it shakes it can't take tile damage (water, blocks)
    // or another skip-if-shaking hit, so unit shakes always run exactly as in vanilla. An earlier
    // version skipped the unit shake update while trimming, which left every unit that had been
    // hit once immune to that damage for good.
    [HarmonyPatch]
    public static class ShakeLodPatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(Building), nameof(Building.startShake))]
        private static bool BuildingStartShakePrefix() => !SimulationLodPatches.TrimShakes();
    }

    // Stagger flora spread across batches on giant maps without slowing it down
    [HarmonyPatch(typeof(BatchBuildings))]
    public static class BuildingLodPatches
    {
        private static readonly AccessTools.FieldRef<BatchBuildings, float> ElapsedRef = Ref("_elapsed");
        private static readonly AccessTools.FieldRef<BatchBuildings, float> TreesRef = Ref("_timer_spread_trees");
        private static readonly AccessTools.FieldRef<BatchBuildings, float> PlantsRef = Ref("_timer_spread_plants");
        private static readonly AccessTools.FieldRef<BatchBuildings, float> FungiRef = Ref("_timer_spread_fungi");

        private static AccessTools.FieldRef<BatchBuildings, float> Ref(string name)
        {
            try { return AccessTools.FieldRefAccess<BatchBuildings, float>(name); }
            catch { return null; }
        }

        private static int[] _visFrame = new int[64];

        // Whether to see on screen: only needed once per frame, however many ticks it runs
        [HarmonyPrefix]
        [HarmonyPatch("updateVisibility")]
        private static bool BuildingVisibilityPrefix(BatchBuildings __instance)
        {
            if (__instance == null || Main.Settings == null) return true;
            if (!SimulationLodPatches.OncePerFrame()) return true;
            return SimulationLodPatches.FirstTickThisFrame(ref _visFrame, __instance.batch_id);
        }

        [HarmonyPrefix]
        [HarmonyPatch("updateResourceShaker")]
        private static bool ResourceShakePrefix()
        {
            if (Main.Settings == null) return true;
            return !Main.Settings.TurboMode && Main.EffectiveLodTier < 1 && !(Main.Settings.SkipAnimationsInStrategicZoom && SimulationLodPatches.IsStrategicZoom());
        }

        // Each batch spreads its trees (plants, fungi) once per interval, all batches on the same
        // tick. Under load a batch only spreads on its own turn of every 2nd or 4th frame, which
        // spreads that spike out; its interval clock keeps running in between, so forests grow
        // exactly as fast as in vanilla (an earlier version paused the clock: 2 to 4 times slower)
        private static bool Stagger(BatchBuildings b, AccessTools.FieldRef<BatchBuildings, float> timer)
        {
            if (b == null || timer == null || ElapsedRef == null) return true;
            var s = Main.Settings;
            int tier = Main.EffectiveLodTier;
            bool turbo = s != null && s.TurboMode;
            if (tier < 1 && !turbo) return true;
            int stride = tier >= 2 || turbo ? 4 : 2;
            if (((Main.CurrentFrameCount + b.batch_id) % stride) == 0) return true;
            ref float t = ref timer(b);
            if (t >= 0f)
            {
                t -= ElapsedRef(b);
                if (t <= 0f) t = 0.0001f; // due: goes off on this batch's next turn
            }
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch("updateSpreadTrees")]
        private static bool SpreadTreesPrefix(BatchBuildings __instance) => Stagger(__instance, TreesRef);

        [HarmonyPrefix]
        [HarmonyPatch("updateSpreadPlants")]
        private static bool SpreadPlantsPrefix(BatchBuildings __instance) => Stagger(__instance, PlantsRef);

        [HarmonyPrefix]
        [HarmonyPatch("updateSpreadFungi")]
        private static bool SpreadFungiPrefix(BatchBuildings __instance) => Stagger(__instance, FungiRef);
    }

    // The map layer that paints every unit as a pixel (what you see zoomed out) repaints when its
    // short interval runs out; at hyper speed that's every tick, two or three times per drawn
    // frame. Paint at most once per frame: a due repaint waits for the next frame's first tick.
    [HarmonyPatch(typeof(UnitLayer), "UpdateDirty")]
    public static class UnitLayerOncePerFrame
    {
        private static readonly AccessTools.FieldRef<MapLayer, float> TimerRef = InitTimer();
        private static int _paintedFrame = -1;

        private static AccessTools.FieldRef<MapLayer, float> InitTimer()
        {
            try { return AccessTools.FieldRefAccess<MapLayer, float>("timer"); }
            catch { return null; }
        }

        [HarmonyPrefix]
        private static bool Prefix(UnitLayer __instance)
        {
            if (__instance == null || TimerRef == null || !SimulationLodPatches.OncePerFrame()) return true;
            if (TimerRef(__instance) > 0f) return true; // just counting down: vanilla
            int frame = Time.frameCount;
            if (frame == _paintedFrame) return false;    // already painted this frame; stays due
            _paintedFrame = frame;
            return true;
        }
    }

    // Prevent CPU->GPU texture re-uploads from tile flash spam in strategic view / Turbo Mode
    [HarmonyPatch(typeof(PixelFlashEffects))]
    public static class PixelFlashThrottlePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch("flashPixel")]
        private static bool FlashPixelPrefix()
        {
            if (Main.Settings == null || !Main.Settings.ThrottleParticlesAndFlashes) return true;
            if (Main.Settings.TurboMode || Main.EffectiveLodTier >= 2) return false;
            if (Main.Settings.SkipAnimationsInStrategicZoom && SimulationLodPatches.IsStrategicZoom()) return false;
            return true;
        }
    }

    // Cap cosmetic war-time particle bursts & status sparkles so big battles stay smooth
    [HarmonyPatch(typeof(EffectsLibrary))]
    public static class EffectsThrottlePatches
    {
        private static int _lastFrame = -1;
        private static int _frameCount = 0;

        [HarmonyPrefix]
        [HarmonyPatch("canShowSlashEffect")]
        private static bool CanShowSlashPrefix(ref bool __result)
        {
            if (Main.Settings == null || !Main.Settings.ThrottleParticlesAndFlashes) return true;
            if (Main.Settings.TurboMode || Main.EffectiveLodTier >= 1 || (Main.Settings.SkipAnimationsInStrategicZoom && SimulationLodPatches.IsStrategicZoom()))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch("spawnStatusParticle")]
        private static bool StatusParticlePrefix(ref BaseEffect __result)
        {
            if (Main.Settings == null || !Main.Settings.ThrottleParticlesAndFlashes) return true;
            if (Main.Settings.TurboMode || Main.EffectiveLodTier >= 1 || (Main.Settings.SkipAnimationsInStrategicZoom && SimulationLodPatches.IsStrategicZoom()))
            {
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch("spawnAt", new[] { typeof(string), typeof(Vector2), typeof(float) })]
        private static bool SpawnAt2DPrefix(ref BaseEffect __result)
        {
            if (Main.Settings == null || !Main.Settings.ThrottleParticlesAndFlashes) return true;
            int tier = Main.EffectiveLodTier;
            bool turbo = Main.Settings.TurboMode;
            if (tier < 1 && !turbo) return true;

            int frame = Time.frameCount;
            if (frame != _lastFrame)
            {
                _lastFrame = frame;
                _frameCount = 0;
            }
            int budget = turbo ? 6 : (tier >= 2 ? 12 : 24);
            if (_frameCount >= budget)
            {
                __result = null;
                return false;
            }
            _frameCount++;
            return true;
        }
    }

    // Guard EnemyFinderContainer.getData against disposed/null kingdoms so it never throws NRE
    [HarmonyPatch(typeof(EnemyFinderContainer))]
    public static class EnemyFinderSafetyPatch
    {
        private static readonly AccessTools.FieldRef<EnemyFinderContainer, Kingdom> KingdomRef = InitKingdomRef();

        private static AccessTools.FieldRef<EnemyFinderContainer, Kingdom> InitKingdomRef()
        {
            try
            {
                return AccessTools.FieldRefAccess<EnemyFinderContainer, Kingdom>("_kingdom");
            }
            catch
            {
                return null;
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemyFinderContainer.getData))]
        private static bool GetDataPrefix(EnemyFinderContainer __instance, MapChunk pChunk, ref EnemyFinderData __result)
        {
            try
            {
                if (__instance == null || pChunk == null)
                {
                    __result = new EnemyFinderData();
                    return false;
                }

                if (KingdomRef != null)
                {
                    Kingdom kingdom = KingdomRef(__instance);
                    if (kingdom == null || kingdom.asset == null)
                    {
                        __result = new EnemyFinderData();
                        return false;
                    }
                }
            }
            catch
            {
                __result = new EnemyFinderData();
                return false;
            }
            return true;
        }
    }
}

