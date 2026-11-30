using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ApexFactions
{
    public enum CreatureKind
    {
        Pack,     // breeding creatures: a gathering of the same kind founds a kingdom
        Solitary, // lone beings (mages, necromancers, druids): one founds a kingdom once old or battle-hardened
        Servant   // the game won't let it think for itself (fire elementals): it serves another kind's kingdom
    }

    public class CreatureEntry
    {
        public string Id;
        public CreatureKind Kind;
        public bool DefaultAllowed;
        public string Serves;      // Servant: the creature whose kingdoms it joins
        public bool Unsupported;   // the game refused to make it sapient this session; skipped from then on
    }

    /// <summary>
    /// Living Kingdoms: every living creature with a species of its own can found a kingdom, not just
    /// the 30 animals and the civilized races. The game already has a "miniciv" kingdom, architecture
    /// and build order for most creatures (demons, mages, necromancers, druids, plague doctors, cold
    /// ones, fairies, angels, snowmen, ghosts, skeletons, bandits, aliens, insects, Greg and the odd
    /// little folk); their cities work once the founders' species is sapient.
    ///
    /// Fire elementals are servants: the game refuses to make their species sapient, so instead of
    /// founding they join nearby demon kingdoms (Infernal Bond) and live under those cities' limits.
    ///
    /// Left out on purpose: boats; zombies/mush/tumor units (an infection trait forces their kingdom);
    /// creatures with no build order (pumpkins, biomass, assimilators: the game's city code throws on
    /// them); beings with no species (dragons, UFOs, crabzilla, the god finger, living plants and
    /// houses, ants, worms), which the game cannot make sapient.
    ///
    /// Kingdom members breed under their city's housing limit, so creatures living in kingdoms can't
    /// explode the way wild ones do; Kin Muster draws wild kin near a creature city into it while it
    /// has room.
    /// </summary>
    public static class LivingKingdomsSystem
    {
        public static readonly List<CreatureEntry> Catalog = new List<CreatureEntry>();
        private static readonly Dictionary<string, CreatureEntry> CatalogById = new Dictionary<string, CreatureEntry>(StringComparer.OrdinalIgnoreCase);
        private static bool _catalogBuilt;

        private static readonly HashSet<string> SolitaryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "evil_mage", "white_mage", "necromancer", "druid", "plague_doctor"
        };

        /// <summary>Lone beings that found a kingdom by ascension instead of as a pack</summary>
        public static IEnumerable<string> SolitarySpecies => SolitaryIds;

        // servant -> the creature whose kingdoms it serves
        private static readonly Dictionary<string, string> ServantOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "fire_elemental", "demon" },
            { "fire_elemental_horse", "demon" },
            { "fire_elemental_snake", "demon" },
            { "fire_elemental_blob", "demon" },
            { "fire_elemental_slug", "demon" },
        };

        private static readonly AccessTools.FieldRef<Actor, ActorData> ActorDataRef = InitActorDataRef();

        private static AccessTools.FieldRef<Actor, ActorData> InitActorDataRef()
        {
            try { return AccessTools.FieldRefAccess<Actor, ActorData>("data"); }
            catch { return null; }
        }

        public static int LastFoundedCount { get; private set; }
        public static int TotalFounded { get; private set; }
        public static int TotalMustered { get; private set; }

        /// <summary>A creature that can found its own kingdom (not a servant)</summary>
        public static bool IsCreature(string assetId) =>
            !string.IsNullOrEmpty(assetId) && CatalogById.TryGetValue(assetId, out var e) && e.Kind != CreatureKind.Servant;

        public static bool TryGetEntry(string assetId, out CreatureEntry entry)
        {
            entry = null;
            return !string.IsNullOrEmpty(assetId) && CatalogById.TryGetValue(assetId, out entry);
        }

        /// <summary>Every creature that can found or serve a kingdom, built once the game's assets are ready</summary>
        public static bool EnsureCatalog()
        {
            if (_catalogBuilt) return true;
            var lib = AssetManager.actor_library;
            var kingdoms = AssetManager.kingdoms;
            if (lib?.list == null || kingdoms?.list == null || !lib.has("human") || kingdoms.list.Count == 0) return false;

            try
            {
                Catalog.Clear();
                CatalogById.Clear();
                for (int i = 0; i < lib.list.Count; i++)
                {
                    ActorAsset a = lib.list[i];
                    if (!IsLivingCreature(a)) continue;

                    CreatureEntry entry = null;
                    if (ServantOf.TryGetValue(a.id, out string master))
                    {
                        if (lib.has(master)) entry = new CreatureEntry { Id = a.id, Kind = CreatureKind.Servant, Serves = master, DefaultAllowed = true };
                    }
                    else if (CanFoundCities(a))
                    {
                        entry = new CreatureEntry
                        {
                            Id = a.id,
                            Kind = SolitaryIds.Contains(a.id) ? CreatureKind.Solitary : CreatureKind.Pack,
                            DefaultAllowed = true
                        };
                    }
                    if (entry == null) continue;
                    Catalog.Add(entry);
                    CatalogById[a.id] = entry;
                }
                _catalogBuilt = true;
                Debug.Log($"[ApexFactions] Living Kingdoms: {Catalog.Count} creatures can found or serve kingdoms.");
                SyncConfig();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Living Kingdoms catalog failed: {e.Message}");
            }
            return _catalogBuilt;
        }

        private static void SyncConfig()
        {
            var settings = Main.Settings;
            if (settings == null) return;
            var defaults = new List<KeyValuePair<string, bool>>(Catalog.Count);
            for (int i = 0; i < Catalog.Count; i++)
                defaults.Add(new KeyValuePair<string, bool>(Catalog[i].Id, Catalog[i].DefaultAllowed));
            if (settings.EnsureCreatureDefaults(defaults))
                Main.SaveSettings();
        }

        private static bool IsLivingCreature(ActorAsset a)
        {
            if (a == null || string.IsNullOrEmpty(a.id)) return false;
            if (a.civ || a.is_boat || a.skip_save || a.unit_zombie) return false;
            if (!a.can_have_subspecies) return false; // the game can only make a species sapient
            if (SpeciesPersonalityRegistry.IsAnimalSpecies(a.id)) return false; // the 30 animals have their own rules
            if (a.id == WardenSpeciesRegistry.WardenAssetId) return false;
            string id = a.id;
            if (id.StartsWith("zombie", StringComparison.Ordinal) || id.StartsWith("mush_", StringComparison.Ordinal) ||
                id.StartsWith("tumor_", StringComparison.Ordinal) || id.StartsWith("skeleton_", StringComparison.Ordinal))
                return false;

            KingdomAsset wild = string.IsNullOrEmpty(a.kingdom_id_wild) ? null : AssetManager.kingdoms.get(a.kingdom_id_wild);
            if (wild != null && wild.is_forced_by_trait) return false;
            return true;
        }

        /// <summary>
        /// The game's own civilization kingdom and a build order: without them its city code has
        /// nothing to build and throws every tick (seen with pumpkins, biomass and assimilators).
        /// </summary>
        private static bool CanFoundCities(ActorAsset a)
        {
            if (string.IsNullOrEmpty(a.build_order_template_id)) return false;
            if (string.IsNullOrEmpty(a.kingdom_id_civilization)) return false;
            KingdomAsset k = AssetManager.kingdoms.get(a.kingdom_id_civilization);
            return k != null && k.civ;
        }

        // ---------------------------------------------------------------------------------------
        // Founding scan (every few seconds)
        // ---------------------------------------------------------------------------------------

        public static int Scan()
        {
            LastFoundedCount = 0;
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world == null || settings == null || !settings.EnableLivingKingdoms) return 0;
            if (!EnsureCatalog()) return 0;

            int living = CountLivingKingdoms(world);
            int room = Mathf.Max(0, settings.MaxLivingKingdoms - living);
            int founded = 0;
            const int maxPerScan = 2;

            int minPack = Mathf.Clamp(settings.CreatureClusterSize, 3, 25);
            float radius = Mathf.Clamp(settings.ClusterRadiusTiles, 8f, 40f);

            for (int i = 0; i < Catalog.Count && founded < maxPerScan && founded < room; i++)
            {
                CreatureEntry entry = Catalog[i];
                if (entry.Kind == CreatureKind.Servant || entry.Unsupported) continue;
                if (!settings.IsCreatureAllowed(entry.Id)) continue;
                ActorAsset asset = AssetManager.actor_library.get(entry.Id);
                if (asset?.units == null || asset.units.Count == 0) continue;

                List<Actor> wild = CollectWild(asset, 4000);
                if (wild.Count == 0) continue;

                if (entry.Kind == CreatureKind.Solitary)
                {
                    if (settings.SolitaryAscension && TryAscendSolitary(entry, wild, settings)) founded++;
                }
                else if (wild.Count >= minPack)
                {
                    List<Actor> cluster = PackFinder.FindCluster(wild, minPack, radius, IsUnclaimedBuildableLand);
                    if (cluster == null) continue;
                    // Making a subspecies sapient wakes every member of it at once, so a horde would
                    // turn into a swarm of kingdoms overnight; leave hordes to CoreScale's limits
                    Subspecies sub = cluster[0].subspecies;
                    int horde = 0;
                    if (sub != null) for (int w = 0; w < wild.Count; w++) if (wild[w].subspecies == sub) horde++;
                    if (horde > Mathf.Max(50, settings.MaxAwakenHorde))
                    {
                        NoteFailure(entry.Id, $"a wild horde of {horde} is too big to awaken");
                        continue;
                    }
                    if (TryFoundCreatureKingdom(entry, cluster)) founded++;
                }
            }

            LastFoundedCount = founded;
            TotalFounded += founded;
            return founded;
        }

        /// <summary>Wild (no city, no civilized kingdom) living units of one creature, up to a cap</summary>
        public static List<Actor> CollectWild(ActorAsset asset, int cap)
        {
            var result = new List<Actor>(Mathf.Min(cap, asset.units.Count));
            foreach (Actor u in asset.units)
            {
                if (result.Count >= cap) break;
                if (!IsWildAndPlaceable(u)) continue;
                result.Add(u);
            }
            return result;
        }

        private static bool IsWildAndPlaceable(Actor u)
        {
            if (u == null || !u.isAlive() || u.current_tile == null || u.asset == null) return false;
            if (u.city != null) return false;
            if (u.kingdom != null && u.kingdom.isCiv()) return false;
            return true;
        }

        public static bool IsUnclaimedBuildableLand(WorldTile tile)
        {
            if (tile == null || tile.Type == null) return false;
            if (tile.Type.liquid || !tile.Type.ground) return false;
            if (tile.zone == null || tile.zone.hasCity() || tile.zone.city != null) return false;
            if (!tile.zone.canStartCityHere() || !tile.zone.isGoodForNewCity()) return false;
            return true;
        }

        private static bool TryAscendSolitary(CreatureEntry entry, List<Actor> wild, ApexFactionsConfig settings)
        {
            for (int i = 0; i < wild.Count; i++)
            {
                Actor u = wild[i];
                if (!u.isAdult()) continue;
                int kills = 0;
                try
                {
                    ActorData d = ActorDataRef != null ? ActorDataRef(u) : null;
                    if (d != null) kills = d.kills;
                }
                catch { }
                bool worthy = u.getAge() >= settings.SolitaryAscensionAgeYears || kills >= settings.SolitaryAscensionKills;
                if (!worthy || !IsUnclaimedBuildableLand(u.current_tile)) continue;

                var founders = new List<Actor> { u };
                // Followers: apprentices of its own kind gather to the new seat
                int followers = Mathf.Clamp(settings.SolitaryFollowers, 0, 12);
                var world = MapBox.instance;
                for (int f = 0; f < followers; f++)
                {
                    WorldTile t = world.GetTile(u.current_tile.x + (f % 3) - 1, u.current_tile.y + ((f / 3) % 3) - 1) ?? u.current_tile;
                    if (t.Type == null || t.Type.liquid || !t.Type.ground) t = u.current_tile;
                    try
                    {
                        Actor follower = world.units.spawnNewUnit(entry.Id, t);
                        if (follower != null) founders.Add(follower);
                    }
                    catch { }
                }
                return TryFoundCreatureKingdom(entry, founders);
            }
            return false;
        }

        private static bool TryFoundCreatureKingdom(CreatureEntry entry, List<Actor> founders)
        {
            Actor leader = null;
            for (int i = 0; i < founders.Count; i++)
            {
                Actor c = founders[i];
                if (c != null && c.isAlive() && c.subspecies != null && IsUnclaimedBuildableLand(c.current_tile))
                {
                    leader = c;
                    break;
                }
            }
            if (leader == null)
            {
                NoteFailure(entry.Id, "no founder with a species on free land");
                return false;
            }

            string profileId = entry.Id;
            try
            {
                if (!WildSovereigntySystem.EnsureValidArchitecture(leader.asset)) return false;
                Subspecies sub = leader.subspecies;
                if (!sub.isSapient()) sub.makeSapient();
                if (!sub.isSapient())
                {
                    // the game keeps this species from thinking for itself: stop trying for this session
                    entry.Unsupported = true;
                    NoteFailure(entry.Id, "the game won't make this species sapient");
                    return false;
                }
                SpeciesPersonalityRegistry.ApplyProfileToSubspecies(sub, profileId);

                if (!leader.buildCityAndStartCivilization() || leader.city == null || leader.kingdom == null || !leader.kingdom.isCiv())
                {
                    NoteFailure(entry.Id, "the game would not start a city here");
                    return false;
                }

                City city = leader.city;
                Kingdom kingdom = leader.kingdom;
                // The game already pulls same-species units around the founder into the new city;
                // bring in the rest of the founders and count everyone who ended up in it
                int joined = 0;
                for (int i = 0; i < founders.Count; i++)
                {
                    Actor m = founders[i];
                    if (m == null || !m.isAlive()) continue;
                    if (m.city == null)
                    {
                        try
                        {
                            if (m.subspecies != sub) m.setSubspecies(sub);
                            m.joinCity(city);
                            m.setMetasFromCity(city);
                        }
                        catch { }
                    }
                    if (m.city == city)
                    {
                        if (m != leader) SpeciesPersonalityRegistry.ApplyProfileToActor(m, profileId);
                        joined++;
                    }
                }
                SpeciesPersonalityRegistry.ApplyProfileToActor(leader, profileId);
                if (kingdom.culture != null) SpeciesPersonalityRegistry.ApplyProfileToCulture(kingdom.culture, profileId);

                string what = entry.Kind == CreatureKind.Solitary
                    ? $"A lone {PrettyName(entry.Id)} ascended and founded {kingdom.name} with {Mathf.Max(0, joined - 1)} followers!"
                    : $"{joined} {WildSovereigntySystem.PluralizeSpecies(entry.Id)} banded together to found {kingdom.name}!";
                Debug.Log($"[ApexFactions] {what}");
                try { WorldTip.showNowTop(what, false); } catch { }
                if (entry.Kind == CreatureKind.Solitary)
                {
                    try { AscendedRealms.OnAscended(leader, sub, kingdom, entry.Id); } catch { }
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Founding a {entry.Id} kingdom failed: {e.Message}");
                return false;
            }
        }

        // One line per creature per few minutes, so a creature that keeps failing is visible in Player.log
        private static readonly Dictionary<string, float> _lastFailureLog = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        private static void NoteFailure(string id, string why)
        {
            float now = Time.unscaledTime;
            if (_lastFailureLog.TryGetValue(id, out float last) && now - last < 180f) return;
            _lastFailureLog[id] = now;
            Debug.Log($"[ApexFactions] Living Kingdoms: a {id} kingdom could not be founded yet ({why}).");
        }

        public static string PrettyName(string id)
        {
            if (SpeciesPersonalityRegistry.TryGetProfile(id, out var p) && !string.IsNullOrEmpty(p.DisplayName))
            {
                // a variant (fire_elemental_horse) keeps its own words
                if (string.Equals(p.Id, SpeciesPersonalityRegistry.NormalizeSpecies(id), StringComparison.OrdinalIgnoreCase))
                    return p.DisplayName;
            }
            if (string.IsNullOrEmpty(id)) return "Creature";
            string clean = id.Replace('_', ' ');
            return char.ToUpper(clean[0]) + clean.Substring(1);
        }

        public static int CountLivingKingdoms(MapBox world)
        {
            if (world?.kingdoms == null) return 0;
            int n = 0;
            foreach (Kingdom k in world.kingdoms)
            {
                if (k == null || !k.isAlive() || !k.isCiv()) continue;
                if (IsCreature(k.data?.original_actor_asset)) n++;
            }
            return n;
        }

        // ---------------------------------------------------------------------------------------
        // Kin Muster (every ~10 s): wild kin near a creature or animal city join it while it has
        // free housing, so they breed under its population limit instead of without one
        // ---------------------------------------------------------------------------------------

        public static int MusterKin()
        {
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world?.kingdoms == null || settings == null || !settings.KinMuster) return 0;

            const float radius = 30f;
            const float radSq = radius * radius;
            const int perCity = 12;
            const int perTick = 60;
            int total = 0;

            var kingdoms = new List<Kingdom>(world.kingdoms);
            for (int ki = 0; ki < kingdoms.Count && total < perTick; ki++)
            {
                Kingdom k = kingdoms[ki];
                if (k == null || !k.isAlive() || !k.isCiv() || k.cities == null) continue;
                string origin = k.data?.original_actor_asset;
                if (string.IsNullOrEmpty(origin)) continue;
                bool creature = IsCreature(origin) && settings.IsCreatureAllowed(origin);
                bool animal = SpeciesPersonalityRegistry.IsAnimalSpecies(origin) && settings.AutoFoundAnimalKingdoms;
                if (!creature && !animal) continue;

                // the kingdom's own kind (an animal kingdom founded from wild wolves has origin "wolf"),
                // plus servants bound to that kind (fire elementals serve demon kingdoms)
                var kinds = new List<ActorAsset>(2);
                ActorAsset own = AssetManager.actor_library.get(origin);
                if (own?.units != null && own.units.Count > 0) kinds.Add(own);
                for (int s = 0; s < Catalog.Count; s++)
                {
                    CreatureEntry ce = Catalog[s];
                    if (ce.Kind != CreatureKind.Servant || !string.Equals(ce.Serves, origin, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!settings.IsCreatureAllowed(ce.Id)) continue;
                    ActorAsset sa = AssetManager.actor_library.get(ce.Id);
                    if (sa?.units != null && sa.units.Count > 0) kinds.Add(sa);
                }
                if (kinds.Count == 0) continue;
                Subspecies main = null;
                try { main = k.getMainSubspecies(); } catch { }

                var cities = new List<City>(k.cities);
                for (int ci = 0; ci < cities.Count && total < perTick; ci++)
                {
                    City city = cities[ci];
                    if (city == null || !city.isAlive() || !city.hasFreeHouseSlots()) continue;
                    WorldTile ct = city.getTile();
                    if (ct == null) continue;

                    int joined = 0;
                    var candidates = new List<Actor>();
                    for (int kIdx = 0; kIdx < kinds.Count; kIdx++)
                    {
                        int looked = 0;
                        foreach (Actor u in kinds[kIdx].units)
                        {
                            if (candidates.Count >= perCity * 2 || ++looked > 6000) break;
                            if (!IsWildAndPlaceable(u)) continue;
                            float dx = u.current_tile.x - ct.x, dy = u.current_tile.y - ct.y;
                            if (dx * dx + dy * dy <= radSq) candidates.Add(u);
                        }
                    }
                    for (int i = 0; i < candidates.Count && joined < perCity; i++)
                    {
                        if (!city.hasFreeHouseSlots()) break;
                        Actor u = candidates[i];
                        try
                        {
                            // only the kingdom's own kind takes on its subspecies; servants stay what they are
                            if (main != null && u.subspecies != main && own != null && u.asset == own) u.setSubspecies(main);
                            u.joinCity(city);
                            u.setMetasFromCity(city);
                            joined++;
                        }
                        catch { }
                    }
                    total += joined;
                }
            }
            TotalMustered += total;
            return total;
        }

        // ---------------------------------------------------------------------------------------
        // Player actions
        // ---------------------------------------------------------------------------------------

        /// <summary>Make every allowed creature species sapient; the game then lets them settle on their own</summary>
        public static int AwakenAllCreatures()
        {
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world?.subspecies == null || settings == null || !EnsureCatalog()) return 0;
            int awakened = 0;
            var subs = new List<Subspecies>(world.subspecies);
            for (int i = 0; i < subs.Count; i++)
            {
                Subspecies sub = subs[i];
                if (sub == null || !sub.isAlive() || sub.isSapient()) continue;
                string sid = WildSovereigntySystem.SubspeciesAssetId(sub);
                if (!IsCreature(sid) || !settings.IsCreatureAllowed(sid)) continue;
                ActorAsset asset = AssetManager.actor_library.get(sid);
                if (!WildSovereigntySystem.EnsureValidArchitecture(asset)) continue;
                try
                {
                    sub.makeSapient();
                    SpeciesPersonalityRegistry.ApplyProfileToSubspecies(sub, sid);
                    awakened++;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[ApexFactions] Could not awaken {sub.name}: {e.Message}");
                }
            }
            if (awakened > 0) Debug.Log($"[ApexFactions] Awakened {awakened} creature subspecies.");
            return awakened;
        }

        public static void ResetWorldState()
        {
            LastFoundedCount = 0;
        }
    }

    /// <summary>
    /// Finds a gathering of at least N units within a radius in roughly linear time: units are
    /// bucketed into grid cells one radius wide, so only the 3x3 cells around a seed are compared.
    /// </summary>
    public static class PackFinder
    {
        public static List<Actor> FindCluster(List<Actor> units, int minCount, float radius, Func<WorldTile, bool> seedOk)
        {
            if (units == null || units.Count < minCount) return null;
            int cell = Mathf.Max(4, Mathf.CeilToInt(radius));
            var grid = new Dictionary<long, List<Actor>>();
            for (int i = 0; i < units.Count; i++)
            {
                Actor u = units[i];
                if (u?.current_tile == null) continue;
                long key = Key(u.current_tile.x / cell, u.current_tile.y / cell);
                if (!grid.TryGetValue(key, out var list)) { list = new List<Actor>(8); grid[key] = list; }
                list.Add(u);
            }

            float radSq = radius * radius;
            int checkedSeeds = 0;
            foreach (var kv in grid)
            {
                int cx = (int)(kv.Key >> 32), cy = (int)(kv.Key & 0xffffffffL);
                int near = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue(Key(cx + dx, cy + dy), out var l)) near += l.Count;
                if (near < minCount) continue;

                // seed: a unit in this cell standing where a city can start
                Actor seed = null;
                for (int i = 0; i < kv.Value.Count && i < 16; i++)
                {
                    if (seedOk == null || seedOk(kv.Value[i].current_tile)) { seed = kv.Value[i]; break; }
                }
                if (seed == null) continue;
                if (++checkedSeeds > 64) break;

                var cluster = new List<Actor>(minCount + 4) { seed };
                int sx = seed.current_tile.x, sy = seed.current_tile.y;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!grid.TryGetValue(Key(cx + dx, cy + dy), out var l)) continue;
                        for (int i = 0; i < l.Count; i++)
                        {
                            Actor o = l[i];
                            if (o == seed) continue;
                            int ox = sx - o.current_tile.x, oy = sy - o.current_tile.y;
                            if (ox * ox + oy * oy <= radSq) cluster.Add(o);
                        }
                    }
                if (cluster.Count >= minCount) return cluster;
            }
            return null;
        }

        private static long Key(int x, int y) => ((long)x << 32) | (uint)y;
    }
}
