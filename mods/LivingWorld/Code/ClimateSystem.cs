using System;
using System.Collections.Generic;
using UnityEngine;

namespace LivingWorld
{
    /// <summary>
    /// Slow world-wide climate eras. Each era spreads from where it would naturally start (the
    /// poles for an Ice Age, existing deserts for a Drought, lava and mountains for a Volcanic Era)
    /// as a moving front, holds for a while, then fades: every tile it changed is remembered and
    /// handed back in reverse order, so glaciers retreat and deserts shrink the way they came.
    /// A Verdant Age is the exception: it heals ruined land for good.
    ///
    /// Only the biome layer moves, only on open soil: houses, farms, roads, walls and anything a
    /// city built are never touched, and special or magical biomes stay where they are. Habitats
    /// move with the biomes, so CoreScale's carrying capacity (which measures biome area) lets
    /// cold creatures thrive in an Ice Age and shrink back after it on its own.
    /// </summary>
    public static class ClimateSystem
    {
        private static readonly List<int> Anchors = new List<int>(256);
        // A new era's camera shot waits for the first tile its front changes, so WorldBox TV looks somewhere real
        private static bool _eraShotPending;
        private static float _workCredit;
        private static float _recoveryCredit;

        public static void OnWorldBound()
        {
            _eraShotPending = false;
            _lastSpreadTile = null;
            Anchors.Clear();
            // a reloaded world mid-era: its front is wherever the era already reached
            WorldState s = WorldStore.Current;
            if (s != null && (s.Phase == ClimatePhase.Advancing || s.Phase == ClimatePhase.Peak))
            {
                int step = Math.Max(1, s.Climate.Count / 2048);
                for (int i = s.Climate.Count - 1; i >= 0 && Anchors.Count < 2048; i -= step) Anchors.Add(s.Climate[i].TileId);
            }
            _workCredit = 0f;
            _recoveryCredit = 0f;
        }

        public static string EraName(ClimateEra e)
        {
            switch (e)
            {
                case ClimateEra.IceAge: return Loc.T("lw_era_ice", "Ice Age");
                case ClimateEra.Drought: return Loc.T("lw_era_drought", "Great Drought");
                case ClimateEra.Volcanic: return Loc.T("lw_era_volcanic", "Volcanic Era");
                case ClimateEra.Verdant: return Loc.T("lw_era_verdant", "Verdant Age");
                default: return Loc.T("lw_era_calm", "Temperate");
            }
        }

        public static string StatusLabel(WorldState s, int year)
        {
            if (s == null) return Loc.T("lw_era_calm", "Temperate");
            int span = Math.Max(1, s.PhaseEndYear - s.PhaseStartYear);
            int done = Mathf.Clamp(year - s.PhaseStartYear, 0, span);
            switch (s.Phase)
            {
                case ClimatePhase.Advancing:
                case ClimatePhase.Peak:
                    return $"{EraName(s.Era)} · {(s.Phase == ClimatePhase.Advancing ? Loc.T("lw_phase_spreading", "spreading") : Loc.T("lw_phase_peak", "at its height"))} ({done}/{span}y)";
                case ClimatePhase.Receding:
                    return $"{EraName(s.Era)} · {Loc.T("lw_phase_fading", "fading")} ({done}/{span}y)";
                default:
                    return $"{Loc.T("lw_era_calm", "Temperate")} · {Loc.T("lw_next_era_in", "next era in")} {Math.Max(0, s.PhaseEndYear - year)}y";
            }
        }

        /// <summary>Called once per in-game year: moves phases along.</summary>
        public static void YearTick(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, int year)
        {
            if (!cfg.EnableClimateCycles) return;
            if (year < s.PhaseEndYear) return;

            switch (s.Phase)
            {
                case ClimatePhase.Calm:
                    StartEra(world, s, cfg, rng, year, PickEra(world, s, cfg, rng));
                    break;
                case ClimatePhase.Advancing:
                    s.Phase = ClimatePhase.Peak;
                    s.PhaseStartYear = year;
                    s.PhaseEndYear = year + Math.Max(5, (int)((cfg.EraYearsMin + cfg.EraYearsMax) * 0.5f * 0.4f));
                    break;
                case ClimatePhase.Peak:
                    BeginRecovery(s, cfg, year);
                    break;
                case ClimatePhase.Receding:
                    if (CountMarks(s, s.Era) > 0)
                    {
                        // still thawing: give it a few more years rather than leaving scars behind
                        s.PhaseEndYear = year + 5;
                        break;
                    }
                    EndToCalm(s, cfg, rng, year);
                    break;
            }
        }

        public static ClimateEra PickEra(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng)
        {
            bool gaia = cfg.RespectGaiasCovenant && TileKit.LawEnabled(world, "world_law_gaias_covenant");
            // a big fire elemental outbreak during the calm makes the cold (and the rains) likelier
            InfernalClimate.OutbreakWeights(s, cfg, out float iceTilt, out float verdantTilt);
            var bag = new List<KeyValuePair<ClimateEra, int>>
            {
                new KeyValuePair<ClimateEra, int>(ClimateEra.IceAge, gaia ? 0 : Mathf.RoundToInt(cfg.IceAgeWeight * iceTilt)),
                new KeyValuePair<ClimateEra, int>(ClimateEra.Drought, gaia ? 0 : cfg.DroughtWeight),
                new KeyValuePair<ClimateEra, int>(ClimateEra.Volcanic, gaia ? 0 : cfg.VolcanicWeight),
                new KeyValuePair<ClimateEra, int>(ClimateEra.Verdant, Mathf.RoundToInt(cfg.VerdantWeight * verdantTilt)),
            };
            if (iceTilt > 1f) Debug.Log($"[LivingWorld] {s.InfernalPeak} fire elementals at the height of the outbreak: the next era leans toward an Ice Age.");
            int total = 0;
            foreach (var kv in bag) if (kv.Key != s.LastEra) total += kv.Value;
            if (total <= 0)
            {
                foreach (var kv in bag) total += kv.Value;
                if (total <= 0) return ClimateEra.None;
                int r0 = rng.Next(total);
                foreach (var kv in bag) { if (r0 < kv.Value) return kv.Key; r0 -= kv.Value; }
                return ClimateEra.None;
            }
            int r = rng.Next(total);
            foreach (var kv in bag)
            {
                if (kv.Key == s.LastEra) continue;
                if (r < kv.Value) return kv.Key;
                r -= kv.Value;
            }
            return ClimateEra.None;
        }

        public static void StartEra(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, int year, ClimateEra era)
        {
            if (era == ClimateEra.None)
            {
                s.PhaseEndYear = year + cfg.CalmYearsMin;
                return;
            }
            Engine.RefreshLand(world);
            int length = rng.Next(cfg.EraYearsMin, cfg.EraYearsMax + 1);
            s.Era = era;
            s.Phase = ClimatePhase.Advancing;
            s.PhaseStartYear = year;
            s.PhaseEndYear = year + Math.Max(5, (int)(length * 0.6f));
            s.EraChanged = 0;
            s.InfernalPeak = 0;
            s.EraTargetTiles = Mathf.Clamp(
                (int)(Engine.LandTiles * cfg.EraLandShare * cfg.ClimateIntensity),
                50,
                cfg.MaxClimateTiles);
            s.ErasSeen++;
            Anchors.Clear();
            _workCredit = 0f;
            Engine.Announce(StartMessage(era), force: true);
            _eraShotPending = true;
            Companions.Legend("climate_era", EraName(era), "", StartMessage(era));
            Debug.Log($"[LivingWorld] Year {year}: {EraName(era)} begins (target {s.EraTargetTiles} tiles over {s.PhaseEndYear - year}y).");
        }

        public static void BeginRecovery(WorldState s, LivingWorldConfig cfg, int year)
        {
            if (s.Era == ClimateEra.None || s.Phase == ClimatePhase.Calm) return;
            s.Phase = ClimatePhase.Receding;
            s.PhaseStartYear = year;
            s.PhaseEndYear = year + cfg.RecoveryYears;
            _recoveryCredit = 0f;
            Engine.Announce(EndMessage(s.Era), force: true);
            _eraShotPending = false;
            WorldTile endAt = s.Climate.Count > 0 ? TileKit.TileById(MapBox.instance, s.Climate[s.Climate.Count - 1].TileId) : _lastSpreadTile;
            int marks = CountMarks(s, s.Era);
            Companions.TvEvent(EndMessage(s.Era), marks > 0 ? $"{marks} tiles begin to recover" : $"Year {year}", endAt, 55);
            Companions.Legend("climate_era_end", EraName(s.Era), "", EndMessage(s.Era));
            Debug.Log($"[LivingWorld] Year {year}: {EraName(s.Era)} ends; {CountMarks(s, s.Era)} tiles recover over {cfg.RecoveryYears}y.");
        }

        private static void EndToCalm(WorldState s, LivingWorldConfig cfg, System.Random rng, int year)
        {
            s.LastEra = s.Era;
            s.Era = ClimateEra.None;
            s.Phase = ClimatePhase.Calm;
            s.PhaseStartYear = year;
            s.PhaseEndYear = year + rng.Next(cfg.CalmYearsMin, cfg.CalmYearsMax + 1);
            Anchors.Clear();
        }

        /// <summary>Ends whatever is happening right now and starts the next era (panel button).</summary>
        public static string ForceNextEra(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, int year)
        {
            if (s.Phase == ClimatePhase.Advancing || s.Phase == ClimatePhase.Peak)
            {
                BeginRecovery(s, cfg, year);
                return $"{EraName(s.Era)}: {Loc.T("lw_now_fading", "now fading")}";
            }
            if (s.Phase == ClimatePhase.Receding)
            {
                // drop the remaining scars into the next era's memory as they are: fast-forward
                RecoverAllNow(world, s);
                EndToCalm(s, cfg, rng, year);
            }
            ClimateEra next = PickEra(world, s, cfg, rng);
            StartEra(world, s, cfg, rng, year, next);
            return next == ClimateEra.None ? Loc.T("lw_no_era", "No climate era is allowed right now") : EraName(next);
        }

        private static string StartMessage(ClimateEra e)
        {
            switch (e)
            {
                case ClimateEra.IceAge: return Loc.T("lw_msg_ice_start", "An Ice Age begins: glaciers creep down from the poles.");
                case ClimateEra.Drought: return Loc.T("lw_msg_drought_start", "A Great Drought begins: the deserts are spreading.");
                case ClimateEra.Volcanic: return Loc.T("lw_msg_volcanic_start", "A Volcanic Era begins: ash and fire spread from the mountains.");
                case ClimateEra.Verdant: return Loc.T("lw_msg_verdant_start", "A Verdant Age begins: ruined land turns green again.");
                default: return "";
            }
        }

        private static string EndMessage(ClimateEra e)
        {
            switch (e)
            {
                case ClimateEra.IceAge: return Loc.T("lw_msg_ice_end", "The Ice Age is ending: the glaciers retreat.");
                case ClimateEra.Drought: return Loc.T("lw_msg_drought_end", "The rains return: the Great Drought is over.");
                case ClimateEra.Volcanic: return Loc.T("lw_msg_volcanic_end", "The volcanoes quiet down: the ash begins to clear.");
                case ClimateEra.Verdant: return Loc.T("lw_msg_verdant_end", "The Verdant Age draws to a close.");
                default: return "";
            }
        }

        public static int CountMarks(WorldState s, ClimateEra era)
        {
            int n = 0;
            byte e = (byte)era;
            for (int i = 0; i < s.Climate.Count; i++) if (s.Climate[i].Era == e) n++;
            return n;
        }

        // ---------------- per-frame work ----------------

        /// <summary>Adds work for the world time that passed. Called every frame with years elapsed.</summary>
        public static void AddWork(WorldState s, LivingWorldConfig cfg, float years)
        {
            if (!cfg.EnableClimateCycles || years <= 0f) return;
            if (s.Phase == ClimatePhase.Advancing)
            {
                float span = Math.Max(1, s.PhaseEndYear - s.PhaseStartYear);
                _workCredit += s.EraTargetTiles / span * years;
            }
            else if (s.Phase == ClimatePhase.Receding)
            {
                float span = Math.Max(1, s.PhaseEndYear - s.PhaseStartYear);
                int marks = Math.Max(1, s.Climate.Count);
                // aim to finish within the recovery window, never slower than a trickle
                _recoveryCredit += Math.Max(marks / Math.Max(1f, span - (Engine.YearNow - s.PhaseStartYear)), 2f) * years;
            }
            _workCredit = Math.Min(_workCredit, 400f);
            _recoveryCredit = Math.Min(_recoveryCredit, 400f);
        }

        /// <summary>Spends work credit within the frame's budget. Returns tiles changed.</summary>
        public static int Work(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng, int budget, System.Diagnostics.Stopwatch clock)
        {
            if (!cfg.EnableClimateCycles || budget <= 0) return 0;
            int changed = 0;
            if (s.Phase == ClimatePhase.Advancing && s.EraChanged < s.EraTargetTiles && s.Climate.Count < cfg.MaxClimateTiles * 2)
            {
                int attempts = 0;
                double limit = cfg.FrameBudgetMs * 0.6;
                while (_workCredit >= 1f && changed < budget && attempts < budget * 6 && clock.Elapsed.TotalMilliseconds < limit)
                {
                    attempts++;
                    if (TrySpread(world, s, cfg, rng))
                    {
                        changed++;
                        _workCredit -= 1f;
                        s.EraChanged++;
                        if (_eraShotPending && _lastSpreadTile != null)
                        {
                            _eraShotPending = false;
                            Companions.TvEvent(StartMessage(s.Era), $"Year {Engine.YearNow}", _lastSpreadTile, 70);
                        }
                        if (s.EraChanged >= s.EraTargetTiles) break;
                    }
                }
                if (attempts >= budget * 6) _workCredit = Math.Max(0f, _workCredit - 1f); // a stuck front shouldn't pile up credit
            }
            else if (s.Phase == ClimatePhase.Receding)
            {
                double limit = cfg.FrameBudgetMs * 0.6;
                int steps = 0;
                while (_recoveryCredit >= 1f && changed < budget && steps++ < budget * 4 && clock.Elapsed.TotalMilliseconds < limit)
                {
                    int r = RecoverOne(world, s);
                    if (r < 0) break; // nothing left for this era
                    _recoveryCredit -= 1f;
                    changed += r;
                }
            }
            return changed;
        }

        private static bool TrySpread(MapBox world, WorldState s, LivingWorldConfig cfg, System.Random rng)
        {
            WorldTile t = PickCandidate(world, s, rng);
            if (t == null) return false;
            bool changed;
            switch (s.Era)
            {
                case ClimateEra.IceAge: changed = SpreadIce(world, s, rng, t); break;
                case ClimateEra.Drought: changed = SpreadDrought(world, s, rng, t); break;
                case ClimateEra.Volcanic: changed = SpreadVolcanic(world, s, rng, t); break;
                case ClimateEra.Verdant: changed = SpreadVerdant(world, s, rng, t); break;
                default: changed = false; break;
            }
            if (changed) _lastSpreadTile = t;
            return changed;
        }

        // The last tile any era changed (verdant healing isn't kept as a climate mark), for WorldBox TV
        private static WorldTile _lastSpreadTile;

        /// <summary>
        /// Most candidates come from next to a tile the era already changed (a front), the rest
        /// from where this kind of era naturally starts.
        /// </summary>
        private static WorldTile PickCandidate(MapBox world, WorldState s, System.Random rng)
        {
            // walk the front: a tile next to one the era already reached that it can still take
            for (int tries = 0; tries < 3 && Anchors.Count > 0 && rng.NextDouble() < 0.9; tries++)
            {
                int ai = rng.Next(Anchors.Count);
                WorldTile a = TileKit.TileById(world, Anchors[ai]);
                WorldTile n = a != null ? ConvertibleNeighbour(world, s.Era, a, rng) : null;
                if (n != null) return n;
                // nothing left to take around it: drop it from the front
                Anchors[ai] = Anchors[Anchors.Count - 1];
                Anchors.RemoveAt(Anchors.Count - 1);
            }
            int w = MapBox.width, h = MapBox.height;
            if (w <= 0 || h <= 0) return null;
            switch (s.Era)
            {
                case ClimateEra.IceAge:
                {
                    // nucleate near the poles, a band that widens as the era goes on
                    float progress = Mathf.Clamp01(s.EraTargetTiles > 0 ? (float)s.EraChanged / s.EraTargetTiles : 0f);
                    int band = Math.Max(3, (int)(h * (0.06f + 0.22f * progress)));
                    int y = rng.Next(2) == 0 ? rng.Next(band) : h - 1 - rng.Next(band);
                    return world.GetTile(rng.Next(w), y);
                }
                default:
                    return world.GetTile(rng.Next(w), rng.Next(h));
            }
        }

        private static readonly int[] RingX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        private static readonly int[] RingY = { 0, 1, 1, 1, 0, -1, -1, -1 };

        private static WorldTile ConvertibleNeighbour(MapBox world, ClimateEra era, WorldTile a, System.Random rng)
        {
            int start = rng.Next(8);
            for (int k = 0; k < 8; k++)
            {
                int i = (start + k) & 7;
                WorldTile n = world.GetTile(a.x + RingX[i], a.y + RingY[i]);
                if (Convertible(era, n)) return n;
            }
            return null;
        }

        /// <summary>Could this era still change this tile (ignoring its neighbours)?</summary>
        private static bool Convertible(ClimateEra era, WorldTile t)
        {
            if (!OpenSoil(t)) return false;
            string b = TileKit.BiomeOf(t);
            switch (era)
            {
                case ClimateEra.IceAge: return b == null || IsTemperate(b);
                case ClimateEra.Drought: return b == null || IsTemperate(b) || b == "savanna";
                case ClimateEra.Volcanic: return b == null || IsTemperate(b) || b == "desert";
                case ClimateEra.Verdant: return b == "wasteland" || b == "desert" || b == "savanna";
                default: return false;
            }
        }

        /// <summary>Keep an era-type tile on the front only if it borders land the era can still take.</summary>
        private static void AddFrontier(MapBox world, ClimateEra era, WorldTile t)
        {
            for (int i = 0; i < 8; i++)
            {
                if (Convertible(era, world.GetTile(t.x + RingX[i], t.y + RingY[i])))
                {
                    AddAnchor(t.tile_id);
                    return;
                }
            }
        }

        private static void AddAnchor(int tileId)
        {
            if (Anchors.Count < 4096) Anchors.Add(tileId);
            else Anchors[UnityEngine.Random.Range(0, Anchors.Count)] = tileId;
        }

        private static bool Mark(WorldState s, WorldTile t)
        {
            // first change wins: the original is what the land was before any era touched it
            if (s.MarkedIds.Contains(t.tile_id))
            {
                s.ClimateTilesChanged++;
                AddAnchor(t.tile_id);
                return true;
            }
            s.Climate.Add(new ClimateMark { TileId = t.tile_id, Original = s.PaletteIndex(t.top_type), Era = (byte)s.Era });
            s.MarkedIds.Add(t.tile_id);
            s.ClimateTilesChanged++;
            AddAnchor(t.tile_id);
            return true;
        }

        private static bool IsTemperate(string biome)
        {
            if (biome == null) return false;
            for (int i = 0; i < TileKit.TemperateBiomes.Length; i++) if (TileKit.TemperateBiomes[i] == biome) return true;
            return false;
        }

        private static bool OpenSoil(WorldTile t) => t != null && TileKit.IsSoil(t) && !TileKit.IsProtected(t);

        private static bool SpreadIce(MapBox world, WorldState s, System.Random rng, WorldTile t)
        {
            if (!OpenSoil(t)) return false;
            string b = TileKit.BiomeOf(t);
            if (b == "permafrost") { AddFrontier(world, s.Era, t); return false; }
            if (b != null && !IsTemperate(b)) return false;
            bool front = TileKit.CountRing(world, t, n => TileKit.BiomeOf(n) == "permafrost") > 0;
            bool polar = t.y < 3 || t.y >= MapBox.height - 3;
            if (!front && !polar && rng.NextDouble() > 0.06) return false;
            TopTileType top = TileKit.TopFor("permafrost", t);
            if (top == null) return false;
            Mark(s, t);
            TileKit.SetTop(t, top);
            return true;
        }

        private static bool SpreadDrought(MapBox world, WorldState s, System.Random rng, WorldTile t)
        {
            if (!OpenSoil(t)) return false;
            string b = TileKit.BiomeOf(t);
            if (b == "desert") { AddFrontier(world, s.Era, t); return false; }
            if (b != "savanna" && !IsTemperate(b) && b != null) return false;
            int dry = TileKit.CountRing(world, t, n => { string nb = TileKit.BiomeOf(n); return nb == "desert" || nb == "savanna"; });
            bool desertNext = TileKit.CountRing(world, t, n => TileKit.BiomeOf(n) == "desert") > 0;
            if (dry == 0 && rng.NextDouble() > 0.03) return false;
            // wet land first dries to savanna, savanna next to desert becomes desert
            string target = (b == "savanna" && (desertNext || rng.NextDouble() < 0.15)) ? "desert" : "savanna";
            if (b == "swamp" || b == "jungle") target = "savanna";
            TopTileType top = TileKit.TopFor(target, t);
            if (top == null || top == t.top_type) return false;
            Mark(s, t);
            TileKit.SetTop(t, top);
            return true;
        }

        private static bool SpreadVolcanic(MapBox world, WorldState s, System.Random rng, WorldTile t)
        {
            if (t == null) return false;
            if (t.Type != null && (t.Type.lava || t.Type.mountains || t.Type.summit))
            {
                AddFrontier(world, s.Era, t);
                return false;
            }
            if (!OpenSoil(t)) return false;
            string b = TileKit.BiomeOf(t);
            if (b == "infernal") { AddFrontier(world, s.Era, t); return false; }
            if (b == "wasteland") { AddFrontier(world, s.Era, t); return false; }
            if (b != null && !IsTemperate(b) && b != "desert") return false;
            int hot = TileKit.CountRing(world, t, n => n?.Type != null && (n.Type.lava || n.Type.mountains || n.Type.summit || TileKit.BiomeOf(n) == "infernal"));
            int ash = TileKit.CountRing(world, t, n => TileKit.BiomeOf(n) == "wasteland");
            if (hot == 0 && ash == 0 && rng.NextDouble() > 0.01) return false;
            string target = hot >= 2 || (hot == 1 && rng.NextDouble() < 0.6) ? "infernal" : "wasteland";
            TopTileType top = TileKit.TopFor(target, t);
            if (top == null) return false;
            Mark(s, t);
            TileKit.SetTop(t, top);
            return true;
        }

        private static bool SpreadVerdant(MapBox world, WorldState s, System.Random rng, WorldTile t)
        {
            if (!OpenSoil(t)) return false;
            string b = TileKit.BiomeOf(t);
            string target = null;
            if (b == "wasteland") target = "grass";
            else if (b == "desert" && TileKit.CountOrthogonal(world, t, n => IsTemperate(TileKit.BiomeOf(n))) >= 2) target = "savanna";
            else if (b == "savanna" && TileKit.CountOrthogonal(world, t, n => TileKit.BiomeOf(n) == "grass") >= 3) target = "grass";
            else if (IsTemperate(b)) { AddFrontier(world, s.Era, t); return false; }
            if (target == null) return false;
            TopTileType top = TileKit.TopFor(target, t);
            if (top == null) return false;
            DropMark(s, t.tile_id); // healed for good
            TileKit.SetTop(t, top);
            s.VerdantTilesHealed++;
            AddAnchor(t.tile_id);
            return true;
        }

        /// <summary>
        /// Gives back the newest tile the fading era changed. Returns 1 if a tile changed, 0 if an
        /// entry was dropped (the land changed since), -1 when the era has nothing left.
        /// </summary>
        private static int RecoverOne(MapBox world, WorldState s)
        {
            byte era = (byte)s.Era;
            for (int i = s.Climate.Count - 1; i >= 0; i--)
            {
                if (s.Climate[i].Era != era) continue;
                ClimateMark m = s.Climate[i];
                s.Climate.RemoveAt(i);
                s.MarkedIds.Remove(m.TileId);
                WorldTile t = TileKit.TileById(world, m.TileId);
                if (t == null || !TileKit.IsSoil(t) || TileKit.IsProtected(t)) return 0;
                string b = TileKit.BiomeOf(t);
                if (!EraResult(s.Era, b)) return 0; // someone else changed it since (or a kingdom reclaimed it)
                TopTileType original = s.PaletteTop(m.Original);
                string ob = original != null && TileKit.EnsureReady() ? BiomeOfTop(original) : null;
                TopTileType back = (ob != null ? TileKit.TopFor(ob, t) : null) ?? original;
                if (m.Original == 0) back = null;
                TileKit.SetTop(t, back);
                s.ClimateTilesRecovered++;
                return 1;
            }
            return -1;
        }

        private static string BiomeOfTop(TopTileType top)
        {
            string id = top?.id;
            if (string.IsNullOrEmpty(id)) return null;
            int cut = id.LastIndexOf('_');
            return cut > 0 ? id.Substring(0, cut) : id;
        }

        private static bool EraResult(ClimateEra era, string biome)
        {
            switch (era)
            {
                case ClimateEra.IceAge: return biome == "permafrost";
                case ClimateEra.Drought: return biome == "desert" || biome == "savanna";
                case ClimateEra.Volcanic: return biome == "infernal" || biome == "wasteland";
                default: return false;
            }
        }

        /// <summary>Instantly gives back everything the current era changed (fast-forward).</summary>
        public static int RecoverAllNow(MapBox world, WorldState s)
        {
            int n = 0;
            int guard = s.Climate.Count + 1;
            while (guard-- > 0)
            {
                int r = RecoverOne(world, s);
                if (r < 0) break;
                n += r;
            }
            if (n > 0) world.redrawTiles();
            return n;
        }

        public static bool HasMark(WorldState s, int tileId) => s.MarkedIds.Contains(tileId);

        /// <summary>A kingdom reclaimed this tile: the climate no longer owns it.</summary>
        public static void DropMark(WorldState s, int tileId)
        {
            if (!s.MarkedIds.Remove(tileId)) return;
            for (int i = s.Climate.Count - 1; i >= 0; i--)
            {
                if (s.Climate[i].TileId == tileId)
                {
                    s.Climate.RemoveAt(i);
                    return;
                }
            }
        }
    }
}
