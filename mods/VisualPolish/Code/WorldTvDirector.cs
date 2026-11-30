using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace VisualPolish
{
    /// <summary>
    /// WorldBox TV: a hands-off cinematic camera for worlds left running on a second monitor.
    /// An auto-director picks the most interesting thing happening (battles, sieges, kingdoms rising
    /// and falling, disasters, dragons, events other mods report), eases the camera there, lingers,
    /// then moves on, and drifts over the land when nothing is going on. Any real input pauses it.
    ///
    /// Event detection is cheap: battles come from the game's own BattleKeeperManager set, sieges
    /// from a city sweep every few seconds, everything else from WorldLog hooks (pushed, never polled).
    ///
    /// Other mods can feed it without referencing VisualPolish: find the type "VisualPolish.WorldTv"
    /// by name and call the static ReportEvent(string title, string subtitle, float x, float y, int priority)
    /// (priority 0..100, x/y in tiles). SuiteHub-style callers can use Main.ReportSpectatorEvent.
    /// </summary>
    public static class WorldTv
    {
        private enum ShotKind { Scenic, Battle, Siege, Founding, Fall, CityLost, Disaster, War, Dragon, Revolt, Crown, External }

        private sealed class Shot
        {
            public ShotKind Kind;
            public string Key;
            public string Title;
            public string Subtitle;
            public Vector2 Pos;
            public Actor Follow;
            public BattleContainer Battle;
            public City SiegeCity;
            public Kingdom SiegeOwner;
            public Kingdom SiegeAttacker;
            public float Zoom;
            public float Score;   // live score (events: decayed from Base each pass)
            public float Base;    // events only: score when it happened
            public float CreatedAt;
            public float LifeSeconds;
            public bool HasAccent;
            public Color AccentA;
            public Color AccentB;
        }

        public static bool Active { get; private set; }

        private const int MaxQueuedEvents = 32;
        private const float RescoreInterval = 1.0f;
        private const float CitySweepInterval = 3.0f;
        private const float EndedGrace = 4.0f;

        private static readonly List<Shot> _events = new List<Shot>(MaxQueuedEvents);
        private static readonly List<Shot> _candidates = new List<Shot>(48);
        private static readonly List<City> _besieged = new List<City>(16);
        private static readonly Dictionary<string, float> _recent = new Dictionary<string, float>();
        private static readonly List<string> _recentScratch = new List<string>();
        private static readonly Dictionary<long, Vector2> _kingdomHome = new Dictionary<long, Vector2>();

        private static Shot _current;
        private static float _shotStartedAt;
        private static float _invalidSince = -1f;
        private static float _rescoreTimer;
        private static float _citySweepTimer;
        private static float _pausedUntil;
        private static float _activatedAt;
        private static bool _hudChangedByTv;
        private static float _lastWarnAt = -99f;

        // camera motion
        private static Vector2 _panFrom;
        private static float _zoomFrom;
        private static float _panElapsed;
        private static float _panDuration = 1f;
        private static Vector2 _followVel;
        private static float _zoomVel;
        private static Vector2 _driftDir = Vector2.right;
        private static System.Random _rng = new System.Random();

        // caption fade
        private static string _captionKey;
        private static float _captionChangedAt;

        private static readonly AccessTools.FieldRef<City, Kingdom> CityKingdomRef = TryFieldRef<City, Kingdom>("kingdom");
        private static readonly AccessTools.FieldRef<MoveCamera, Vector2> CamVelocityRef = TryFieldRef<MoveCamera, Vector2>("_move_velocity");
        private static readonly AccessTools.FieldRef<MoveCamera, float> CamTargetZoomRef = TryFieldRef<MoveCamera, float>("_target_zoom");
        private static readonly AccessTools.FieldRef<MoveCamera, float> CamZoomMaxRef = TryFieldRef<MoveCamera, float>("orthographic_size_max");
        private static readonly FieldInfo CamZoomMinField = AccessTools.Field(typeof(MoveCamera), "ORTHOGRAPHIC_SIZE_MIN");
        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static MoveCamera _camera;

        private static AccessTools.FieldRef<TObj, TField> TryFieldRef<TObj, TField>(string name)
        {
            try { return AccessTools.FieldRefAccess<TObj, TField>(name); }
            catch { return null; }
        }

        private static VisualPolishConfig Cfg => Main.Settings;
        private static float Now => Time.unscaledTime;

        // ── on / off ─────────────────────────────────────────────────────────────────────────

        public static string Toggle()
        {
            SetActive(!Active);
            return Active
                ? "WorldBox TV: ON (Alt+N next shot · any input pauses it)"
                : "WorldBox TV: OFF";
        }

        public static void SetActive(bool on)
        {
            if (on == Active) return;
            Active = on;
            if (on)
            {
                _current = null;
                _rescoreTimer = 0f;
                _citySweepTimer = 0f;
                _pausedUntil = Now + 0.5f;
                _activatedAt = Now;
                if (Cfg != null && Cfg.WorldTvHideHud && !Config.ui_main_hidden)
                {
                    Config.ui_main_hidden = true;
                    _hudChangedByTv = true;
                }
            }
            else
            {
                _current = null;
                if (_hudChangedByTv)
                {
                    Config.ui_main_hidden = false;
                    _hudChangedByTv = false;
                }
            }
            Main.Instance?.SyncTvRunners();
        }

        public static string Skip()
        {
            if (!Active) return "WorldBox TV is off (Alt+T turns it on).";
            if (_current != null) MarkRecent(_current.Key);
            _pausedUntil = 0f;
            float score;
            Shot next = PickBest(_current?.Key, out score);
            // skipping means "show me something else": nothing seen recently, else drift for a bit
            if (next != null && _recent.ContainsKey(next.Key)) next = null;
            Cut(next ?? MakeScenic());
            return _current != null && !string.IsNullOrEmpty(_current.Title) ? $"WorldBox TV: {_current.Title}" : "WorldBox TV: next shot";
        }

        /// <summary>Clears everything tied to the old world (MapBox.clearWorld runs for loads and new worlds).</summary>
        public static void ResetWorld()
        {
            _events.Clear();
            _candidates.Clear();
            _besieged.Clear();
            _recent.Clear();
            _kingdomHome.Clear();
            _current = null;
            _invalidSince = -1f;
            _captionKey = null;
            if (Cfg != null && Cfg.WorldTvStartOnWorldLoad && !Active) SetActive(true);
        }

        // ── events pushed by hooks and other mods ────────────────────────────────────────────

        /// <summary>Public, loosely-coupled entry point for other mods (call by reflection).</summary>
        public static void ReportEvent(string title, string subtitle, float x, float y, int priority)
        {
            if (!Active || string.IsNullOrEmpty(title)) return;
            int px = Mathf.RoundToInt(x), py = Mathf.RoundToInt(y);
            Enqueue(new Shot
            {
                Kind = ShotKind.External,
                Key = $"ext:{title}:{px / 16},{py / 16}",
                Title = title,
                Subtitle = subtitle ?? "",
                Pos = new Vector2(x, y),
                Zoom = Cfg != null ? Cfg.WorldTvEventZoom : 32f,
                Score = Mathf.Clamp(priority, 0, 100),
                LifeSeconds = 45f
            });
        }

        internal static void OnNewKingdom(Kingdom k)
        {
            if (!Active || k == null) return;
            Vector2 pos = new Vector2(k.location.x, k.location.y);
            string species = SpeciesName(k);
            bool creature = !string.IsNullOrEmpty(species) && !IsCommonCiv(species);
            Enqueue(new Shot
            {
                Kind = ShotKind.Founding,
                Key = $"found:{k.getID()}",
                Title = creature ? $"A {species} kingdom rises: {k.name}" : $"A new kingdom rises: {k.name}",
                Subtitle = YearLine("founded"),
                Pos = pos,
                Zoom = Cfg.WorldTvEventZoom * 0.8f,
                Score = creature ? 68f : 58f,
                LifeSeconds = 50f
            }, k, null);
        }

        internal static void OnKingdomDestroyed(Kingdom k)
        {
            if (!Active || k == null) return;
            Vector2 pos;
            if (!_kingdomHome.TryGetValue(k.getID(), out pos)) pos = new Vector2(k.location.x, k.location.y);
            Enqueue(new Shot
            {
                Kind = ShotKind.Fall,
                Key = $"fall:{k.getID()}",
                Title = $"The fall of {k.name}",
                Subtitle = YearLine("the kingdom is no more"),
                Pos = pos,
                Zoom = Cfg.WorldTvEventZoom,
                Score = 80f,
                LifeSeconds = 40f
            }, k, null);
        }

        internal static void OnCityDestroyed(City c)
        {
            if (!Active || c == null) return;
            WorldTile t = SafeCityTile(c);
            if (t == null) return;
            Kingdom owner = CityKingdom(c);
            Enqueue(new Shot
            {
                Kind = ShotKind.CityLost,
                Key = $"citylost:{c.getID()}",
                Title = $"{c.name} lies in ruins",
                Subtitle = owner != null && owner.isAlive() && owner.isCiv() ? $"a city of {owner.name} is lost" : "the city is lost",
                Pos = new Vector2(t.x, t.y),
                Zoom = Cfg.WorldTvEventZoom * 0.8f,
                Score = 52f,
                LifeSeconds = 35f
            }, owner, null);
        }

        internal static void OnDisaster(DisasterAsset asset, WorldTile tile, Actor unit)
        {
            if (!Active || tile == null) return;
            string id = asset != null ? asset.id : "disaster";
            bool dragon = id.IndexOf("dragon", StringComparison.OrdinalIgnoreCase) >= 0;
            Enqueue(new Shot
            {
                Kind = ShotKind.Disaster,
                Key = $"disaster:{id}:{tile.x / 24},{tile.y / 24}",
                Title = DisasterTitle(id),
                Subtitle = NearPlace(tile),
                Pos = new Vector2(tile.x, tile.y),
                Follow = unit != null && unit.isAlive() ? unit : null,
                Zoom = Cfg.WorldTvEventZoom,
                Score = dragon ? 74f : 66f,
                LifeSeconds = 45f
            });
        }

        internal static void OnNewWar(Kingdom attacker, Kingdom defender)
        {
            if (!Active || attacker == null || defender == null) return;
            Vector2 pos = HomeOf(defender);
            Enqueue(new Shot
            {
                Kind = ShotKind.War,
                Key = $"war:{attacker.getID()}:{defender.getID()}",
                Title = $"War! {attacker.name} marches on {defender.name}",
                Subtitle = YearLine("war declared"),
                Pos = pos,
                Zoom = Cfg.WorldTvEventZoom * 1.2f,
                Score = 48f,
                LifeSeconds = 40f
            }, attacker, defender);
        }

        internal static void OnKingMurdered(Kingdom k, Actor king)
        {
            if (!Active || k == null) return;
            Vector2 pos = king != null ? king.current_position : HomeOf(k);
            Enqueue(new Shot
            {
                Kind = ShotKind.Crown,
                Key = $"regicide:{k.getID()}",
                Title = $"The king of {k.name} is slain",
                Subtitle = king != null ? $"{king.getName()} falls" : YearLine(""),
                Pos = pos,
                Zoom = Cfg.WorldTvEventZoom * 0.7f,
                Score = 58f,
                LifeSeconds = 30f
            }, k, null);
        }

        internal static void OnCityRevolt(City c)
        {
            if (!Active || c == null) return;
            WorldTile t = SafeCityTile(c);
            if (t == null) return;
            Enqueue(new Shot
            {
                Kind = ShotKind.Revolt,
                Key = $"revolt:{c.getID()}",
                Title = $"{c.name} rises in revolt",
                Subtitle = YearLine("rebellion"),
                Pos = new Vector2(t.x, t.y),
                Zoom = Cfg.WorldTvEventZoom * 0.8f,
                Score = 55f,
                LifeSeconds = 35f
            }, CityKingdom(c), null);
        }

        internal static void OnKingdomShattered(Kingdom k, bool fractured)
        {
            if (!Active || k == null) return;
            Enqueue(new Shot
            {
                Kind = ShotKind.Crown,
                Key = $"shatter:{k.getID()}",
                Title = fractured ? $"{k.name} fractures" : $"The crown of {k.name} shatters",
                Subtitle = YearLine("the realm splits apart"),
                Pos = HomeOf(k),
                Zoom = Cfg.WorldTvEventZoom * 1.2f,
                Score = 62f,
                LifeSeconds = 35f
            }, k, null);
        }

        private static void Enqueue(Shot s, Kingdom a = null, Kingdom b = null)
        {
            if (s == null || !IsInsideMap(s.Pos)) return;
            s.CreatedAt = Now;
            s.Base = s.Score;
            SetAccent(s, a, b);
            for (int i = 0; i < _events.Count; i++)
            {
                if (_events[i].Key == s.Key) { _events[i] = s; return; }
            }
            if (_events.Count >= MaxQueuedEvents)
            {
                // drop the weakest
                int weakest = 0;
                for (int i = 1; i < _events.Count; i++) if (EventScore(_events[i]) < EventScore(_events[weakest])) weakest = i;
                _events.RemoveAt(weakest);
            }
            _events.Add(s);
        }

        // ── per-frame driving (LateUpdate, after the game's own camera update) ──────────────

        internal static void LateTick(float dt)
        {
            if (!Active || Cfg == null) return;
            try
            {
                MapBox world = MapBox.instance;
                if (world == null || MapBox.width <= 0 || MapBox.height <= 0) return;
                MoveCamera cam = Camera();
                if (cam == null) return;

                // the click or key that switched TV on doesn't count as taking the camera back
                if (Now - _activatedAt > 0.75f && PlayerIsDoingSomething()) _pausedUntil = Now + Mathf.Max(0.5f, Cfg.WorldTvInputPauseSeconds);

                _rescoreTimer -= dt;
                if (_rescoreTimer <= 0f)
                {
                    _rescoreTimer = RescoreInterval;
                    Direct();
                }

                if (Now < _pausedUntil || _current == null) return;
                DriveCamera(cam, dt);
            }
            catch (Exception e)
            {
                if (Now - _lastWarnAt > 30f)
                {
                    _lastWarnAt = Now;
                    Debug.LogWarning($"[VisualPolish] WorldBox TV tick skipped: {e.Message}");
                }
            }
        }

        private static bool PlayerIsDoingSomething()
        {
            // Alt combos are ours (Alt+T / Alt+N); plain mouse movement never pauses (second-monitor viewing)
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (!alt && Input.anyKeyDown) return true;
            if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2)) return true;
            if (Mathf.Abs(Input.mouseScrollDelta.y) > 0.01f) return true;
            if (Input.touchCount > 0) return true;
            try
            {
                if (MoveCamera.hasFocusUnit()) return true;
                if (ScrollWindow.isWindowActive()) return true;
            }
            catch { }
            return false;
        }

        public static bool IsPaused => Active && Now < _pausedUntil;
        public static float PausedSecondsLeft => Mathf.Max(0f, _pausedUntil - Now);

        // ── the director ─────────────────────────────────────────────────────────────────────

        private static void Direct()
        {
            ExpireRecent();
            _citySweepTimer -= RescoreInterval;
            if (_citySweepTimer <= 0f)
            {
                _citySweepTimer = CitySweepInterval;
                SweepCities();
            }

            GatherCandidates();
            if (Now < _pausedUntil) return;

            float minShot = Mathf.Clamp(Cfg.WorldTvMinShotSeconds, 2f, 60f);
            float shotLen = Mathf.Max(minShot, Cfg.WorldTvShotSeconds);
            float elapsed = Now - _shotStartedAt;

            if (_current == null)
            {
                float first;
                Shot opener = PickBest(null, out first);
                Cut(opener != null && first >= 20f ? opener : MakeScenic());
                return;
            }

            bool valid = RefreshCurrent();
            if (!valid)
            {
                if (_invalidSince < 0f) _invalidSince = Now;
                if (Now - _invalidSince >= EndedGrace)
                {
                    MarkRecent(_current.Key);
                    float after;
                    Shot next = PickBest(_current.Key, out after);
                    Cut(next != null && after >= 20f ? next : MakeScenic());
                }
                return;
            }
            _invalidSince = -1f;

            if (elapsed < minShot) return;

            float bestScore;
            Shot best = PickBest(_current.Key, out bestScore);
            float currentScore = _current.Kind == ShotKind.Scenic ? 0f : CurrentScore();

            // something clearly better is happening right now
            if (best != null && bestScore >= currentScore + 25f)
            {
                MarkRecent(_current.Key);
                Cut(best);
                return;
            }

            if (_current.Kind == ShotKind.Scenic)
            {
                if (best != null && bestScore >= 20f) { Cut(best); return; }
                if (elapsed >= shotLen * 2f) Cut(MakeScenic());
                return;
            }

            if (elapsed >= shotLen)
            {
                // a raging battle or siege may hold the screen a while longer, if nothing else competes
                bool keep = currentScore >= 70f && elapsed < shotLen * 2f && (best == null || bestScore < currentScore * 0.8f);
                if (keep) return;
                MarkRecent(_current.Key);
                Cut(best != null && bestScore >= 20f ? best : MakeScenic());
            }
        }

        private static float CurrentScore()
        {
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_candidates[i].Key == _current.Key) return _candidates[i].Score;
            }
            return _current.Kind == ShotKind.Battle || _current.Kind == ShotKind.Siege || _current.Kind == ShotKind.Dragon
                ? 0f
                : EventScore(_current);
        }

        private static Shot PickBest(string excludeKey)
        {
            float ignored;
            return PickBest(excludeKey, out ignored);
        }

        private static Shot PickBest(string excludeKey, out float bestScore)
        {
            Shot best = null;
            bestScore = float.MinValue;
            for (int i = 0; i < _candidates.Count; i++)
            {
                Shot c = _candidates[i];
                if (c.Key == excludeKey) continue;
                float s = c.Score;
                if (_recent.ContainsKey(c.Key)) s *= 0.15f; // seen it recently: don't ping-pong
                if (_current != null && _current.Kind != ShotKind.Scenic && Vector2.Distance(c.Pos, CurrentTargetPos()) < 10f) s *= 0.6f;
                if (s > bestScore) { bestScore = s; best = c; }
            }
            if (best == null) bestScore = 0f;
            return best;
        }

        private static void GatherCandidates()
        {
            _candidates.Clear();

            // 1. battles, straight from the game's battle keeper
            try
            {
                HashSet<BattleContainer> battles = BattleKeeperManager.get();
                if (battles != null)
                {
                    foreach (BattleContainer bc in battles)
                    {
                        if (bc == null || bc.tile == null) continue;
                        int deaths = bc.getDeathsTotal();
                        if (deaths < 3) continue;
                        _candidates.Add(MakeBattleShot(bc, deaths));
                    }
                }
            }
            catch { }

            // 2. sieges, from the last city sweep
            for (int i = 0; i < _besieged.Count; i++)
            {
                Shot s = MakeSiegeShot(_besieged[i]);
                if (s != null) _candidates.Add(s);
            }

            // 3. dragons in the sky
            AddDragons("dragon");
            AddDragons("zombie_dragon");

            // 4. logged events, fading with age
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                Shot e = _events[i];
                float score = EventScore(e);
                if (score <= 1f) { _events.RemoveAt(i); continue; }
                e.Score = score;
                _candidates.Add(e);
            }
        }

        private static float EventScore(Shot e)
        {
            float age = Now - e.CreatedAt;
            float life = Mathf.Max(5f, e.LifeSeconds);
            if (age >= life || e.Base <= 0f) return 0f;
            return e.Base * (1f - age / life * 0.7f);
        }

        private static Shot MakeBattleShot(BattleContainer bc, int deaths)
        {
            WorldTile t = bc.tile;
            City city = t.zone != null ? t.zone.city : null;
            Kingdom owner = city != null ? CityKingdom(city) : null;
            Kingdom a = null, b = null;
            War war = FindWarAround(owner, city, out a, out b);

            string title = city != null && city.isAlive() ? $"Battle near {city.name}" : "Battle in the wilds";
            string sub;
            if (war != null && a != null && b != null) sub = $"{a.name} vs {b.name} · {deaths:N0} dead here";
            else if (owner == null) sub = $"beasts and monsters clash · {deaths:N0} dead";
            else sub = $"{deaths:N0} dead here";

            var s = new Shot
            {
                Kind = ShotKind.Battle,
                Key = $"battle:{t.x / 24},{t.y / 24}",
                Title = title,
                Subtitle = sub,
                Pos = new Vector2(t.x, t.y),
                Battle = bc,
                Zoom = Cfg.WorldTvBattleZoom + Mathf.Clamp(deaths / 25f, 0f, 14f),
                Score = 28f + Mathf.Min(deaths, 400) * 0.6f,
                CreatedAt = Now
            };
            SetAccent(s, a, b);
            return s;
        }

        private static Shot MakeSiegeShot(City city)
        {
            if (city == null || !city.isAlive()) return null;
            bool sieged;
            try { sieged = city.isGettingCaptured(); } catch { sieged = false; }
            if (!sieged) return null;
            WorldTile t = SafeCityTile(city);
            if (t == null) return null;
            Kingdom owner = CityKingdom(city);
            Kingdom attacker = null;
            try { attacker = city.getCapturingKingdom(); } catch { }
            bool capital = false;
            try { capital = city.isCapitalCity(); } catch { }

            int dead = 0;
            War war = null;
            try
            {
                if (owner != null && attacker != null)
                {
                    war = MapBox.instance.wars.getWar(attacker, owner, false) ?? MapBox.instance.wars.getWar(owner, attacker, false);
                }
                if (war != null) dead = war.getDeadAttackers() + war.getDeadDefenders();
            }
            catch { }

            string title = capital && owner != null ? $"The Siege of {city.name}, capital of {owner.name}" : $"The Siege of {city.name}";
            string sub = attacker != null && owner != null
                ? (dead > 0 ? $"{attacker.name} vs {owner.name} · {dead:N0} dead in this war" : $"{attacker.name} vs {owner.name}")
                : "the city is under attack";

            var s = new Shot
            {
                Kind = ShotKind.Siege,
                Key = $"siege:{city.getID()}",
                Title = title,
                Subtitle = sub,
                Pos = new Vector2(t.x, t.y),
                SiegeCity = city,
                SiegeOwner = owner,
                SiegeAttacker = attacker,
                Zoom = Cfg.WorldTvBattleZoom + 8f,
                Score = 55f + (capital ? 25f : 0f),
                CreatedAt = Now
            };
            SetAccent(s, attacker, owner);
            return s;
        }

        private static void AddDragons(string assetId)
        {
            try
            {
                ActorAsset asset = AssetManager.actor_library.get(assetId);
                if (asset == null || asset.units == null || asset.units.Count == 0) return;
                foreach (Actor d in asset.units)
                {
                    if (d == null || !d.isAlive()) continue;
                    WorldTile t = d.current_tile;
                    City near = t != null && t.zone != null ? t.zone.city : null;
                    _candidates.Add(new Shot
                    {
                        Kind = ShotKind.Dragon,
                        Key = $"dragon:{d.getID()}",
                        Title = assetId == "zombie_dragon" ? "An undead dragon stalks the land" : "A dragon takes to the skies",
                        Subtitle = near != null && near.isAlive() ? $"over {near.name}" : "over the wilds",
                        Pos = d.current_position,
                        Follow = d,
                        Zoom = Cfg.WorldTvEventZoom,
                        Score = near != null ? 62f : 44f,
                        CreatedAt = Now
                    });
                    return; // one per kind is plenty
                }
            }
            catch { }
        }

        private static void SweepCities()
        {
            _besieged.Clear();
            MapBox w = MapBox.instance;
            if (w == null || w.cities == null || w.cities.list == null) return;
            List<City> cities = w.cities.list;
            for (int i = 0; i < cities.Count; i++)
            {
                City c = cities[i];
                if (c == null || !c.isAlive()) continue;
                try
                {
                    if (c.isGettingCaptured()) _besieged.Add(c);
                    if (c.isCapitalCity())
                    {
                        Kingdom k = CityKingdom(c);
                        WorldTile t = c.getTile(false);
                        if (k != null && t != null) _kingdomHome[k.getID()] = new Vector2(t.x, t.y);
                    }
                }
                catch { }
            }
        }

        /// <summary>Refreshes the live shot's caption and position; false once its subject is gone.</summary>
        private static bool RefreshCurrent()
        {
            Shot s = _current;
            switch (s.Kind)
            {
                case ShotKind.Scenic:
                    return true;
                case ShotKind.Battle:
                    {
                        HashSet<BattleContainer> battles = null;
                        try { battles = BattleKeeperManager.get(); } catch { }
                        if (battles == null || s.Battle == null || !battles.Contains(s.Battle)) return false;
                        for (int i = 0; i < _candidates.Count; i++)
                        {
                            if (_candidates[i].Battle == s.Battle) { s.Subtitle = _candidates[i].Subtitle; break; }
                        }
                        return true;
                    }
                case ShotKind.Siege:
                    {
                        City c = s.SiegeCity;
                        if (c == null || !c.isAlive()) return false;
                        bool still = false;
                        try { still = c.isGettingCaptured(); } catch { }
                        if (still) return true;
                        // the siege is over: say how it ended, once, then let the grace period run out
                        Kingdom nowOwner = CityKingdom(c);
                        if (s.SiegeAttacker != null && nowOwner == s.SiegeAttacker && !s.Title.StartsWith(c.name, StringComparison.Ordinal))
                        {
                            s.Title = $"{c.name} falls to {s.SiegeAttacker.name}";
                            s.Subtitle = YearLine("the city changes hands");
                            _captionChangedAt = Now;
                        }
                        return false;
                    }
                case ShotKind.Dragon:
                    return s.Follow != null && s.Follow.isAlive();
                default:
                    // one-off events last for the shot length; the director's timing rules handle that
                    if (s.Follow != null && !s.Follow.isAlive()) s.Follow = null;
                    return true;
            }
        }

        private static void Cut(Shot next)
        {
            if (next == null) return;
            MoveCamera cam = Camera();
            Vector2 from = cam != null ? (Vector2)cam.transform.position : next.Pos;
            _panFrom = from;
            _zoomFrom = CurrentZoom(cam);
            _panElapsed = 0f;
            float dist = Vector2.Distance(from, next.Pos);
            // short hops are quick, long trips take up to twice the configured pan time
            _panDuration = Mathf.Clamp(Cfg.WorldTvPanSeconds * (0.6f + dist / 300f), 0.4f, Cfg.WorldTvPanSeconds * 2f);
            _followVel = Vector2.zero;
            _zoomVel = 0f;
            _current = next;
            _shotStartedAt = Now;
            _invalidSince = -1f;
            if (next.Key != _captionKey)
            {
                _captionKey = next.Key;
                _captionChangedAt = Now;
            }
        }

        private static Shot MakeScenic()
        {
            Vector2 pos = ScenicSpot();
            float ang = (float)(_rng.NextDouble() * Math.PI * 2.0);
            _driftDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            WorldTile t = MapBox.instance != null ? MapBox.instance.GetTileSimple(Mathf.Clamp((int)pos.x, 0, MapBox.width - 1), Mathf.Clamp((int)pos.y, 0, MapBox.height - 1)) : null;
            City c = t != null && t.zone != null ? t.zone.city : null;
            Kingdom k = c != null ? CityKingdom(c) : null;
            string title = k != null && k.isAlive() ? $"Over the lands of {k.name}" : WorldName();
            var s = new Shot
            {
                Kind = ShotKind.Scenic,
                Key = $"scenic:{(int)pos.x / 32},{(int)pos.y / 32}",
                Title = title,
                Subtitle = YearLine(""),
                Pos = pos,
                Zoom = Cfg.WorldTvScenicZoom,
                Score = 0f,
                CreatedAt = Now
            };
            SetAccent(s, k, null);
            return s;
        }

        private static Vector2 ScenicSpot()
        {
            MapBox w = MapBox.instance;
            if (w != null && w.cities != null && w.cities.list != null && w.cities.list.Count > 0 && _rng.NextDouble() < 0.7)
            {
                List<City> cities = w.cities.list;
                for (int tries = 0; tries < 6; tries++)
                {
                    City c = cities[_rng.Next(cities.Count)];
                    if (c == null || !c.isAlive()) continue;
                    WorldTile t = SafeCityTile(c);
                    if (t != null) return new Vector2(t.x, t.y);
                }
            }
            return new Vector2((float)_rng.NextDouble() * MapBox.width, (float)_rng.NextDouble() * MapBox.height);
        }

        // ── camera ───────────────────────────────────────────────────────────────────────────

        private static MoveCamera Camera()
        {
            if (_camera == null) _camera = UnityEngine.Object.FindObjectOfType<MoveCamera>();
            return _camera;
        }

        private static float CurrentZoom(MoveCamera cam)
        {
            UnityEngine.Camera c = UnityEngine.Camera.main;
            return c != null ? c.orthographicSize : (cam != null && CamTargetZoomRef != null ? CamTargetZoomRef(cam) : 30f);
        }

        private static Vector2 CurrentTargetPos()
        {
            if (_current == null) return Vector2.zero;
            if (_current.Follow != null && _current.Follow.isAlive()) return _current.Follow.current_position;
            return _current.Pos;
        }

        private static void DriveCamera(MoveCamera cam, float dt)
        {
            UnityEngine.Camera uc = UnityEngine.Camera.main;
            if (uc == null) return;

            Vector2 target = CurrentTargetPos();
            if (_current.Kind == ShotKind.Scenic)
            {
                // slow drift, gently turned back inward near the map edge
                float speed = Mathf.Max(1f, Cfg.WorldTvScenicZoom * 0.04f);
                Vector2 next = _current.Pos + _driftDir * speed * dt;
                if (next.x < 20f || next.x > MapBox.width - 20f) _driftDir.x = -_driftDir.x;
                if (next.y < 20f || next.y > MapBox.height - 20f) _driftDir.y = -_driftDir.y;
                _current.Pos = ClampToMap(_current.Pos + _driftDir * speed * dt);
                target = _current.Pos;
            }

            float targetZoom = ClampZoom(cam, _current.Zoom);
            Vector3 p = cam.transform.position;
            Vector2 pos;
            float zoom;
            if (_panElapsed < _panDuration)
            {
                _panElapsed += dt;
                float t = Mathf.Clamp01(_panElapsed / _panDuration);
                float e = t * t * (3f - 2f * t); // smoothstep: eased in and out
                pos = Vector2.Lerp(_panFrom, target, e);
                // pull out a little mid-flight on long trips so the move reads as travel
                float dist = Vector2.Distance(_panFrom, target);
                float hop = dist > 60f ? Mathf.Sin(t * Mathf.PI) * Mathf.Min(dist * 0.08f, 25f) : 0f;
                zoom = Mathf.Lerp(_zoomFrom, targetZoom, e) + hop;
            }
            else
            {
                pos = Vector2.SmoothDamp(new Vector2(p.x, p.y), target, ref _followVel, 1.1f, Mathf.Infinity, dt);
                zoom = Mathf.SmoothDamp(uc.orthographicSize, targetZoom, ref _zoomVel, 1.4f, Mathf.Infinity, dt);
            }

            pos = ClampToMap(pos);
            zoom = ClampZoom(cam, zoom);
            cam.transform.position = new Vector3(pos.x, pos.y, p.z);
            uc.orthographicSize = zoom;
            if (CamTargetZoomRef != null) CamTargetZoomRef(cam) = zoom;
            if (CamVelocityRef != null) CamVelocityRef(cam) = Vector2.zero;
        }

        private static float ClampZoom(MoveCamera cam, float z)
        {
            float min = 2.5f;
            float max = 400f;
            try
            {
                if (CamZoomMinField != null) min = Mathf.Max(min, (float)CamZoomMinField.GetValue(null));
                if (CamZoomMaxRef != null && cam != null)
                {
                    float m = CamZoomMaxRef(cam);
                    if (m > min) max = m;
                }
            }
            catch { }
            return Mathf.Clamp(z, min, max);
        }

        private static Vector2 ClampToMap(Vector2 v)
        {
            return new Vector2(Mathf.Clamp(v.x, 0f, Mathf.Max(1, MapBox.width)), Mathf.Clamp(v.y, 0f, Mathf.Max(1, MapBox.height)));
        }

        private static bool IsInsideMap(Vector2 v)
        {
            return v.x >= 0f && v.y >= 0f && v.x <= MapBox.width && v.y <= MapBox.height && !(v.x == 0f && v.y == 0f);
        }

        // ── caption (lower third) ────────────────────────────────────────────────────────────

        private static GUIStyle _boxStyle, _titleStyle, _subStyle, _tagStyle;
        private static Texture2D _boxTex, _pixel;
        private static readonly GUIContent _tmp = new GUIContent();

        internal static void DrawCaption()
        {
            if (!Active || Cfg == null || Event.current.type != EventType.Repaint) return;
            if (!Cfg.WorldTvCaptions && !IsPaused) return;
            EnsureStyles();

            // IMGUI draws in raw pixels: scale with the screen so the caption reads the same at 1080p and 4K
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            try { DrawCaptionScaled(Screen.width / scale, Screen.height / scale); }
            finally { GUI.matrix = prevMatrix; }
        }

        private static void DrawCaptionScaled(float screenW, float screenH)
        {
            float w = Mathf.Min(560f, screenW - 48f);
            float h = 66f;
            float x = 24f;
            // the game's power bar takes roughly the bottom sixth of the screen; sit just above it
            float y = Config.ui_main_hidden ? screenH - h - 26f : screenH * 0.81f - h;

            if (IsPaused)
            {
                Rect pr = new Rect(x, y + h - 26f, 260f, 26f);
                GUI.Box(pr, GUIContent.none, _boxStyle);
                _tmp.text = $"WORLDBOX TV · PAUSED · RESUMES IN {Mathf.CeilToInt(PausedSecondsLeft)}s";
                GUI.Label(new Rect(pr.x + 10f, pr.y + 5f, pr.width - 14f, 18f), _tmp, _tagStyle);
                return;
            }

            Shot s = _current;
            if (s == null || string.IsNullOrEmpty(s.Title) || !Cfg.WorldTvCaptions) return;

            float a = Mathf.Clamp01((Now - _captionChangedAt - 0.15f) / 0.45f);
            if (a <= 0.01f) return;
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);

            Rect r = new Rect(x, y, w, h);
            GUI.Box(r, GUIContent.none, _boxStyle);

            // kingdom colour accent down the left edge
            Color top = s.HasAccent ? s.AccentA : new Color(0.85f, 0.67f, 0.34f, 1f);
            Color bottom = s.HasAccent ? s.AccentB : top;
            DrawRect(new Rect(r.x + 4f, r.y + 4f, 5f, (h - 8f) * 0.5f), top, a);
            DrawRect(new Rect(r.x + 4f, r.y + 4f + (h - 8f) * 0.5f, 5f, (h - 8f) * 0.5f), bottom, a);

            float tx = r.x + 18f;
            float tw = r.width - 28f;
            _tmp.text = s.Kind == ShotKind.Scenic ? "WORLDBOX TV" : $"WORLDBOX TV · {KindLabel(s.Kind)}";
            GUI.Label(new Rect(tx, r.y + 5f, tw, 14f), _tmp, _tagStyle);
            _tmp.text = s.Title;
            GUI.Label(new Rect(tx, r.y + 18f, tw, 22f), _tmp, _titleStyle);
            if (!string.IsNullOrEmpty(s.Subtitle))
            {
                _tmp.text = s.Subtitle;
                GUI.Label(new Rect(tx, r.y + 41f, tw, 18f), _tmp, _subStyle);
            }
            GUI.color = prev;
        }

        private static string KindLabel(ShotKind k)
        {
            switch (k)
            {
                case ShotKind.Battle: return "BATTLE";
                case ShotKind.Siege: return "SIEGE";
                case ShotKind.Founding: return "NEW KINGDOM";
                case ShotKind.Fall: return "FALL OF A KINGDOM";
                case ShotKind.CityLost: return "CITY LOST";
                case ShotKind.Disaster: return "DISASTER";
                case ShotKind.War: return "WAR";
                case ShotKind.Dragon: return "DRAGON";
                case ShotKind.Revolt: return "REVOLT";
                case ShotKind.Crown: return "THE CROWN";
                case ShotKind.External: return "EVENT";
                default: return "";
            }
        }

        private static void DrawRect(Rect r, Color c, float alpha)
        {
            Color prev = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * alpha);
            GUI.DrawTexture(r, _pixel);
            GUI.color = prev;
        }

        private static void EnsureStyles()
        {
            if (_boxStyle != null && _boxTex != null) return;
            // same wood-and-gold palette as GameUiStyle
            Color outline = Hex(0x14, 0x0F, 0x0B, 1f);
            Color fill = Hex(0x28, 0x20, 0x1A, 0.90f);
            Color hi = Hex(0x9E, 0x7A, 0x42, 1f);
            Color lo = Hex(0x5E, 0x47, 0x28, 1f);
            _boxTex = MakeBevelTex(fill, outline, hi, lo);
            _pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            _pixel.SetPixel(0, 0, Color.white);
            _pixel.Apply();

            _boxStyle = new GUIStyle(GUI.skin.box) { border = new RectOffset(4, 4, 4, 4) };
            _boxStyle.normal.background = _boxTex;

            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
            _titleStyle.normal.textColor = Hex(0xF2, 0xD3, 0x8A, 1f);
            _subStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = false, clipping = TextClipping.Clip };
            _subStyle.normal.textColor = Hex(0xEC, 0xE0, 0xC8, 1f);
            _tagStyle = new GUIStyle(GUI.skin.label) { fontSize = 9, fontStyle = FontStyle.Bold, wordWrap = false };
            _tagStyle.normal.textColor = Hex(0xB8, 0xA4, 0x82, 1f);
        }

        private static Color Hex(byte r, byte g, byte b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

        private static Texture2D MakeBevelTex(Color fill, Color outline, Color hi, Color lo)
        {
            const int sz = 16;
            var t = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int yy = 0; yy < sz; yy++)
            {
                for (int xx = 0; xx < sz; xx++)
                {
                    Color c = fill;
                    if (xx == 0 || yy == 0 || xx == sz - 1 || yy == sz - 1) c = outline;
                    else if (yy == sz - 2 || xx == 1) c = hi;
                    else if (yy == 1 || xx == sz - 2) c = lo;
                    t.SetPixel(xx, yy, c);
                }
            }
            t.Apply();
            return t;
        }

        // ── helpers ──────────────────────────────────────────────────────────────────────────

        private static void MarkRecent(string key)
        {
            if (string.IsNullOrEmpty(key) || key.StartsWith("scenic:", StringComparison.Ordinal)) return;
            _recent[key] = Now;
        }

        private static void ExpireRecent()
        {
            if (_recent.Count == 0) return;
            float cooldown = Mathf.Max(0f, Cfg.WorldTvRevisitCooldownSeconds);
            _recentScratch.Clear();
            foreach (var kv in _recent) if (Now - kv.Value > cooldown) _recentScratch.Add(kv.Key);
            for (int i = 0; i < _recentScratch.Count; i++) _recent.Remove(_recentScratch[i]);
            if (_recent.Count > 200) _recent.Clear();
        }

        private static Kingdom CityKingdom(City c)
        {
            if (c == null || CityKingdomRef == null) return null;
            try
            {
                Kingdom k = CityKingdomRef(c);
                return k != null && k.isAlive() ? k : null;
            }
            catch { return null; }
        }

        private static WorldTile SafeCityTile(City c)
        {
            try { return c != null ? c.getTile(false) : null; } catch { return null; }
        }

        private static Vector2 HomeOf(Kingdom k)
        {
            if (k == null) return Vector2.zero;
            try
            {
                if (k.capital != null && k.capital.isAlive())
                {
                    WorldTile t = SafeCityTile(k.capital);
                    if (t != null) return new Vector2(t.x, t.y);
                }
            }
            catch { }
            Vector2 cached;
            if (_kingdomHome.TryGetValue(k.getID(), out cached)) return cached;
            return new Vector2(k.location.x, k.location.y);
        }

        private static War FindWarAround(Kingdom owner, City city, out Kingdom a, out Kingdom b)
        {
            a = null;
            b = null;
            if (owner == null) return null;
            try
            {
                Kingdom capturer = city != null ? city.getCapturingKingdom() : null;
                WarManager wars = MapBox.instance.wars;
                if (capturer != null)
                {
                    War w = wars.getWar(capturer, owner, false) ?? wars.getWar(owner, capturer, false);
                    if (w != null) { a = capturer; b = owner; return w; }
                }
                War best = null;
                int bestDead = -1;
                foreach (War w in wars.getActiveWars())
                {
                    if (w == null || !w.isAlive()) continue;
                    if (!w.isAttacker(owner) && !w.isDefender(owner)) continue;
                    int dead = w.getDeadAttackers() + w.getDeadDefenders();
                    if (dead > bestDead) { bestDead = dead; best = w; }
                }
                if (best != null)
                {
                    a = best.main_attacker;
                    b = best.main_defender;
                    if (a == null || b == null || !a.isAlive() || !b.isAlive()) { a = null; b = null; }
                }
                return best;
            }
            catch { return null; }
        }

        private static void SetAccent(Shot s, Kingdom a, Kingdom b)
        {
            Color ca, cb;
            bool hasA = TryKingdomColor(a, out ca);
            bool hasB = TryKingdomColor(b, out cb);
            if (!hasA && !hasB) return;
            s.HasAccent = true;
            s.AccentA = hasA ? ca : cb;
            s.AccentB = hasB ? cb : ca;
        }

        private static bool TryKingdomColor(Kingdom k, out Color c)
        {
            c = Color.white;
            if (k == null) return false;
            try
            {
                ColorAsset col = k.getColor();
                if (col == null) return false;
                c = col.getColorMain();
                c.a = 1f;
                return true;
            }
            catch { return false; }
        }

        private static string SpeciesName(Kingdom k)
        {
            try
            {
                ActorAsset asset = k.getActorAsset();
                if (asset == null || string.IsNullOrEmpty(asset.id)) return null;
                return Pretty(asset.id);
            }
            catch { return null; }
        }

        private static bool IsCommonCiv(string species)
        {
            switch (species)
            {
                case "Human":
                case "Elf":
                case "Orc":
                case "Dwarf":
                    return true;
                default:
                    return false;
            }
        }

        private static string DisasterTitle(string id)
        {
            string name = Pretty(id.StartsWith("disaster_", StringComparison.Ordinal) ? id.Substring(9) : id);
            return name.IndexOf("dragon", StringComparison.OrdinalIgnoreCase) >= 0 ? "A dragon descends" : $"Disaster: {name}";
        }

        private static string NearPlace(WorldTile t)
        {
            City c = t != null && t.zone != null ? t.zone.city : null;
            if (c != null && c.isAlive())
            {
                Kingdom k = CityKingdom(c);
                return k != null ? $"near {c.name}, {k.name}" : $"near {c.name}";
            }
            return "in the wilds";
        }

        private static string Pretty(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string s = id.Replace('_', ' ').Trim();
            if (s.Length == 0) return "";
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        private static string WorldName()
        {
            try
            {
                MapStats ms = MapStatsField?.GetValue(MapBox.instance) as MapStats;
                if (ms != null && !string.IsNullOrEmpty(ms.name)) return ms.name;
            }
            catch { }
            return "The world";
        }

        private static string YearLine(string what)
        {
            int year = 0;
            try { year = Date.getCurrentYear(); } catch { }
            string y = year > 0 ? $"year {year:N0}" : "";
            if (string.IsNullOrEmpty(what)) return y;
            return string.IsNullOrEmpty(y) ? what : $"{what} · {y}";
        }
    }

    /// <summary>Drives the director after the game's own camera code has run for the frame.</summary>
    public class WorldTvRunner : MonoBehaviour
    {
        private void LateUpdate()
        {
            WorldTv.LateTick(Time.unscaledDeltaTime);
        }
    }

    /// <summary>Event hooks: the game already announces everything worth watching through WorldLog.</summary>
    [HarmonyPatch(typeof(WorldLog))]
    public static class WorldTvLogHooks
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logNewKingdom))]
        private static void NewKingdom(Kingdom pKingdom) { Safe(() => WorldTv.OnNewKingdom(pKingdom)); }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(WorldLog.logKingdomDestroyed))]
        private static void KingdomDestroyed(Kingdom pKingdom) { Safe(() => WorldTv.OnKingdomDestroyed(pKingdom)); }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(WorldLog.logCityDestroyed))]
        private static void CityDestroyed(City pCity) { Safe(() => WorldTv.OnCityDestroyed(pCity)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logDisaster))]
        private static void Disaster(DisasterAsset pAsset, WorldTile pTile, Actor pUnit) { Safe(() => WorldTv.OnDisaster(pAsset, pTile, pUnit)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logNewWar))]
        private static void NewWar(Kingdom pKingdom1, Kingdom pKingdom2) { Safe(() => WorldTv.OnNewWar(pKingdom1, pKingdom2)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logKingMurder))]
        private static void KingMurder(Kingdom pKingdom, Actor pActor) { Safe(() => WorldTv.OnKingMurdered(pKingdom, pActor)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logCityRevolt))]
        private static void CityRevolt(City pCity) { Safe(() => WorldTv.OnCityRevolt(pCity)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logShatteredCrown))]
        private static void ShatteredCrown(Kingdom pKingdom) { Safe(() => WorldTv.OnKingdomShattered(pKingdom, false)); }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(WorldLog.logFracturedKingdom))]
        private static void FracturedKingdom(Kingdom pKingdom) { Safe(() => WorldTv.OnKingdomShattered(pKingdom, true)); }

        private static void Safe(Action a)
        {
            if (!WorldTv.Active) return;
            try { a(); } catch { }
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class WorldTvResetPatch
    {
        // Loading a save and generating a world both queue MapBox.clearWorld
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.clearWorld))]
        private static void ClearWorldPostfix()
        {
            try { WorldTv.ResetWorld(); }
            catch (Exception e) { Debug.LogWarning($"[VisualPolish] WorldBox TV reset skipped: {e.Message}"); }
        }
    }
}
