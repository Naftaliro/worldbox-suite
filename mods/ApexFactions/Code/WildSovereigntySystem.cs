using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ApexFactions
{
    public class FeralPackDomain
    {
        public string SpeciesId;
        public string DomainTitle;
        public Actor Alpha;
        public float CenterX;
        public float CenterY;
        public float Radius;
        public int PackCount;
    }

    [HarmonyPatch]
    public static class WildSovereigntySystem
    {
        public static readonly List<FeralPackDomain> ActiveDomains = new List<FeralPackDomain>();

        private static readonly HashSet<string> ExcludedFeralSpecies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "butterfly", "beetle", "fly", "grasshopper", "ant_blue", "ant_green", "ant_red", "ant_black", "bee", "piranha"
        };

        private static readonly MethodInfo SpeciesIdGetter =
            AccessTools.PropertyGetter(typeof(Subspecies), "species_id");

        public static bool EnsureValidArchitecture(ActorAsset asset)
        {
            if (asset == null) return false;
            if (asset.architecture_asset != null) return true;

            ArchitectureAsset arch = null;
            var archLib = AssetManager.architecture_library;
            if (archLib != null)
            {
                if (!string.IsNullOrEmpty(asset.architecture_id))
                    arch = archLib.get(asset.architecture_id);

                if (arch == null)
                    arch = archLib.get("civ_bandit") ?? archLib.get("human");
            }

            if (arch == null) return false;

            asset.architecture_asset = arch;
            if (string.IsNullOrEmpty(asset.architecture_id))
                asset.architecture_id = arch.id;
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BuildOrder), nameof(BuildOrder.getBuildingAsset))]
        private static void BuildOrderEnsureArchPrefix(City pCity)
        {
            try
            {
                ActorAsset asset = pCity?.getActorAsset();
                if (asset != null && asset.architecture_asset == null)
                {
                    EnsureValidArchitecture(asset);
                }
            }
            catch { }
        }

        private static bool IsEligibleWildAnimal(ActorAsset asset)
        {
            if (asset == null || asset.is_boat || asset.civ) return false;
            if (ExcludedFeralSpecies.Contains(asset.id)) return false;
            return asset.default_animal;
        }

        public static string PluralizeSpecies(string id)
        {
            if (string.IsNullOrEmpty(id)) return "Beasts";
            string norm = SpeciesPersonalityRegistry.NormalizeSpecies(id);
            if (string.IsNullOrEmpty(norm)) return "Beasts";
            switch (norm)
            {
                case "wolf": return "Wolves";
                case "fox": return "Foxes";
                case "sheep": return "Sheep";
                case "deer": return "Deer";
                case "fish": return "Fish";
                case "mouse": return "Mice";
                case "monkey": return "Monkeys";
                case "butterfly": return "Butterflies";
                case "buffalo": return "Buffalo";
                case "ostrich": return "Ostriches";
                case "rhino": return "Rhinos";
                case "hyena": return "Hyenas";
                case "alpaca": return "Alpacas";
                case "capybara": return "Capybaras";
                case "piranha": return "Piranhas";
            }
            string clean = norm.Replace('_', ' ');
            string titled = char.ToUpper(clean[0]) + clean.Substring(1);
            if (titled.EndsWith("s") || titled.EndsWith("x") || titled.EndsWith("ch") || titled.EndsWith("sh"))
                return titled + "es";
            return titled + "s";
        }

        private static bool IsUnclaimedBuildableLand(WorldTile tile)
        {
            if (tile == null || tile.Type == null) return false;
            if (tile.Type.liquid || !tile.Type.ground) return false;
            if (tile.zone == null || tile.zone.hasCity() || tile.zone.city != null) return false;
            if (!tile.zone.canStartCityHere() || !tile.zone.isGoodForNewCity()) return false;
            return true;
        }

        /// <summary>
        /// Scans unaligned wild animals and auto-founds literal animal kingdoms when enough
        /// same-species animals gather on unclaimed buildable land. Walks each species' own unit list
        /// and buckets them on a grid, so a map with tens of thousands of animals stays cheap.
        /// </summary>
        public static int ScanAndAutoFoundAnimalKingdoms()
        {
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world == null || settings == null || !settings.AutoFoundAnimalKingdoms || AssetManager.actor_library == null)
                return 0;

            int minCluster = Mathf.Clamp(settings.ClusterSizeToFound, 4, 25);
            float radius = Mathf.Clamp(settings.ClusterRadiusTiles, 8f, 40f);

            int foundedCount = 0;
            const int maxFoundedPerScan = 2;

            for (int s = 0; s < SpeciesPersonalityRegistry.AllSpeciesIds.Count && foundedCount < maxFoundedPerScan; s++)
            {
                string sp = SpeciesPersonalityRegistry.AllSpeciesIds[s];
                if (!settings.IsSpeciesAllowedToFound(sp)) continue;
                ActorAsset asset = AssetManager.actor_library.get(sp);
                if (asset?.units == null || asset.units.Count < minCluster || asset.is_boat) continue;

                List<Actor> beasts = LivingKingdomsSystem.CollectWild(asset, 4000);
                if (beasts.Count < minCluster) continue;

                List<Actor> cluster = PackFinder.FindCluster(beasts, minCluster, radius, IsUnclaimedBuildableLand);
                if (cluster == null) continue;

                // Leader: a member with a subspecies standing on unclaimed buildable land
                Actor leader = null;
                for (int c = 0; c < cluster.Count; c++)
                {
                    Actor cand = cluster[c];
                    if (cand.subspecies != null && IsUnclaimedBuildableLand(cand.current_tile))
                    {
                        leader = cand;
                        break;
                    }
                }
                if (leader == null) continue;

                if (TryFoundAnimalKingdomFromCluster(leader, cluster, sp))
                {
                    foundedCount++;
                }
            }

            return foundedCount;
        }

        private static bool TryFoundAnimalKingdomFromCluster(Actor leader, List<Actor> cluster, string speciesId)
        {
            try
            {
                Subspecies sub = leader.subspecies;
                if (sub == null) return false;
                if (!EnsureValidArchitecture(leader.asset)) return false;

                // Keep literal animal sprite — only awaken sapience on the animal's own subspecies
                if (!sub.isSapient())
                {
                    sub.makeSapient();
                }

                SpeciesPersonalityRegistry.ApplyProfileToSubspecies(sub, speciesId);
                for (int i = 0; i < cluster.Count; i++)
                {
                    Actor member = cluster[i];
                    if (member != null && member.isAlive())
                    {
                        SpeciesPersonalityRegistry.ApplyProfileToActor(member, speciesId);
                    }
                }

                if (!leader.buildCityAndStartCivilization() || leader.city == null || leader.kingdom == null || !leader.kingdom.isCiv())
                {
                    return false;
                }

                City newCity = leader.city;
                Kingdom newKingdom = leader.kingdom;

                for (int i = 0; i < cluster.Count; i++)
                {
                    Actor member = cluster[i];
                    if (member == null || member == leader || !member.isAlive()) continue;
                    if (member.subspecies != sub)
                    {
                        try { member.setSubspecies(sub); } catch { }
                    }
                    try
                    {
                        member.joinCity(newCity);
                        member.setMetasFromCity(newCity);
                    }
                    catch { }
                }

                if (newKingdom.culture != null)
                {
                    SpeciesPersonalityRegistry.ApplyProfileToCulture(newKingdom.culture, speciesId);
                }

                string plural = PluralizeSpecies(speciesId);
                string toast = $"{cluster.Count} {plural} banded together to found {newKingdom.name}!";
                Debug.Log($"[ApexFactions] {toast}");
                try { WorldTip.showNowTop(toast, false); } catch { }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Auto-founding {speciesId} kingdom failed: {e.Message}");
                return false;
            }
        }

        public static int SpawnWolfkinKingdomAtCamera(int count = 12)
        {
            return SpawnWolfkinAtTile(WardenSystem.FindSafeLandNearCamera(), count, out _);
        }

        public static int SpawnWolfkinAtTile(WorldTile center, int count, out string foundedKingdomName)
        {
            foundedKingdomName = null;
            var world = MapBox.instance;
            if (world?.units == null || center == null) return 0;

            string speciesId = (AssetManager.actor_library != null && AssetManager.actor_library.has("civ_wolf"))
                ? "civ_wolf"
                : "wolf";

            ActorAsset wolfAsset = AssetManager.actor_library?.get(speciesId);
            EnsureValidArchitecture(wolfAsset);

            var settlers = new List<Actor>(count);
            for (int i = 0; i < count; i++)
            {
                WorldTile spawnTile = center;
                if (i > 0)
                {
                    int ox = (i % 3) - 1;
                    int oy = ((i / 3) % 3) - 1;
                    WorldTile cand = world.GetTile(center.x + ox, center.y + oy);
                    if (cand != null && cand.Type != null && !cand.Type.liquid && cand.Type.ground)
                        spawnTile = cand;
                }

                Actor u = world.units.spawnNewUnit(speciesId, spawnTile);
                if (u != null)
                {
                    SpeciesPersonalityRegistry.ApplyProfileToActor(u, "wolf");
                    settlers.Add(u);
                }
            }

            if (settlers.Count == 0) return 0;

            Actor leader = settlers[0];
            try
            {
                EnsureValidArchitecture(leader.asset);
                if (leader.subspecies != null)
                {
                    if (!leader.subspecies.isSapient())
                    {
                        leader.subspecies.makeSapient();
                    }
                    SpeciesPersonalityRegistry.ApplyProfileToSubspecies(leader.subspecies, "wolf");
                }

                if (leader.buildCityAndStartCivilization() && leader.city != null && leader.kingdom != null && leader.kingdom.isCiv())
                {
                    City newCity = leader.city;
                    for (int i = 1; i < settlers.Count; i++)
                    {
                        try
                        {
                            settlers[i].joinCity(newCity);
                            settlers[i].setMetasFromCity(newCity);
                        }
                        catch { }
                    }
                    if (leader.kingdom.culture != null)
                    {
                        SpeciesPersonalityRegistry.ApplyProfileToCulture(leader.kingdom.culture, "wolf");
                    }
                    foundedKingdomName = leader.kingdom.name;
                    Debug.Log($"[ApexFactions] Founded Wolfkin Kingdom '{foundedKingdomName}' at ({center.x},{center.y}) with {settlers.Count} settlers.");
                    return settlers.Count;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Wolfkin immediate city founding deferred: {e.Message}");
            }

            Debug.Log($"[ApexFactions] Spawned {settlers.Count} sapient Wolfkin at ({center.x},{center.y}).");
            return settlers.Count;
        }

        public static int SpawnWolfkinAtTile(WorldTile center, int count = 12)
        {
            return SpawnWolfkinAtTile(center, count, out _);
        }

        /// <summary>
        /// Instantly grants sapience (Subspecies.makeSapient) to wild animal subspecies on the map
        /// and applies their species personality profile.
        /// </summary>
        public static int AwakenWildSubspecies(string filterSpecies = null)
        {
            var world = MapBox.instance;
            if (world?.subspecies == null) return 0;

            string normFilter = string.IsNullOrEmpty(filterSpecies)
                ? null
                : SpeciesPersonalityRegistry.NormalizeSpecies(filterSpecies);

            int awakened = 0;
            var subs = new List<Subspecies>(world.subspecies);
            for (int i = 0; i < subs.Count; i++)
            {
                Subspecies sub = subs[i];
                if (sub == null || !sub.isAlive() || sub.isSapient()) continue;
                string rawSid = SpeciesIdGetter?.Invoke(sub, null) as string ?? "";
                string normSid = SpeciesPersonalityRegistry.NormalizeSpecies(rawSid);

                // Only awaken our 30 verified normal animal species
                if (string.IsNullOrEmpty(normSid) || !SpeciesPersonalityRegistry.Profiles.ContainsKey(normSid))
                    continue;
                if (!string.IsNullOrEmpty(normFilter) && !string.Equals(normSid, normFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                ActorAsset asset = AssetManager.actor_library?.get(rawSid);
                if (!EnsureValidArchitecture(asset))
                    continue;

                try
                {
                    sub.makeSapient();
                    SpeciesPersonalityRegistry.ApplyProfileToSubspecies(sub, normSid);
                    awakened++;
                    Debug.Log($"[ApexFactions] Awakened wild subspecies '{sub.name}' ({rawSid}) into sapience!");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[ApexFactions] Could not awaken {sub.name}: {e.Message}");
                }
            }
            return awakened;
        }

        /// <summary>
        /// Scans wild beast packs and crowns Alphas + Feral Pack Domains ("Land of the Wolves").
        /// Grid-bucketed per species and capped, so it stays cheap on crowded maps.
        /// </summary>
        public static void ScanFeralDomains()
        {
            ActiveDomains.Clear();
            var world = MapBox.instance;
            var settings = Main.Settings;
            if (world == null || settings == null || !settings.EnableFeralDomains || AssetManager.actor_library == null) return;

            float radius = Mathf.Max(12f, settings.FeralDomainRadiusTiles);
            float radSq = radius * radius;
            int minPack = Math.Max(3, settings.MinPackSizeForDomain);
            const int maxDomains = 24;
            int cellSize = Mathf.Max(4, Mathf.CeilToInt(radius));

            var assets = AssetManager.actor_library.list;
            for (int a = 0; a < assets.Count && ActiveDomains.Count < maxDomains; a++)
            {
                ActorAsset asset = assets[a];
                if (!IsEligibleWildAnimal(asset) || asset.units == null || asset.units.Count < minPack) continue;

                List<Actor> beasts = LivingKingdomsSystem.CollectWild(asset, 3000);
                if (beasts.Count < minPack) continue;

                var grid = new Dictionary<long, List<Actor>>();
                for (int i = 0; i < beasts.Count; i++)
                {
                    Actor b = beasts[i];
                    long key = ((long)(b.current_tile.x / cellSize) << 32) | (uint)(b.current_tile.y / cellSize);
                    if (!grid.TryGetValue(key, out var l)) { l = new List<Actor>(8); grid[key] = l; }
                    l.Add(b);
                }

                var used = new HashSet<Actor>();
                foreach (var kv in grid)
                {
                    if (ActiveDomains.Count >= maxDomains) break;
                    int cx = (int)(kv.Key >> 32), cy = (int)(kv.Key & 0xffffffffL);
                    Actor seed = null;
                    for (int i = 0; i < kv.Value.Count; i++) if (!used.Contains(kv.Value[i])) { seed = kv.Value[i]; break; }
                    if (seed == null) continue;

                    var cluster = new List<Actor> { seed };
                    float sumX = seed.current_tile.x, sumY = seed.current_tile.y;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            long nk = ((long)(cx + dx) << 32) | (uint)(cy + dy);
                            if (!grid.TryGetValue(nk, out var l)) continue;
                            for (int i = 0; i < l.Count; i++)
                            {
                                Actor other = l[i];
                                if (other == seed || used.Contains(other)) continue;
                                float ddx = seed.current_tile.x - other.current_tile.x;
                                float ddy = seed.current_tile.y - other.current_tile.y;
                                if (ddx * ddx + ddy * ddy <= radSq)
                                {
                                    cluster.Add(other);
                                    sumX += other.current_tile.x;
                                    sumY += other.current_tile.y;
                                }
                            }
                        }

                    if (cluster.Count < minPack) continue;

                    Actor alpha = cluster[0];
                    foreach (Actor b in cluster)
                    {
                        used.Add(b);
                        if (b.getHealth() > alpha.getHealth()) alpha = b;
                    }

                    // Crown the Alpha once; re-adding every scan only churned its stats
                    if (!alpha.hasTrait("veteran"))
                    {
                        alpha.addTrait("giant", false);
                        alpha.addTrait("strong", false);
                        alpha.addTrait("tough", false);
                        alpha.addTrait("veteran", false);
                        alpha.setStatsDirty();
                    }

                    ActiveDomains.Add(new FeralPackDomain
                    {
                        SpeciesId = asset.id,
                        DomainTitle = $"Land of the {PluralizeSpecies(asset.id)}",
                        Alpha = alpha,
                        CenterX = sumX / cluster.Count,
                        CenterY = sumY / cluster.Count,
                        Radius = radius,
                        PackCount = cluster.Count
                    });
                }
            }

            DefendDomainBorders();
        }

        private static void DefendDomainBorders()
        {
            if (ActiveDomains.Count == 0) return;
            var alive = MapBox.instance?.units?.units_only_alive;
            if (alive == null) return;

            for (int d = 0; d < ActiveDomains.Count; d++)
            {
                var domain = ActiveDomains[d];
                if (domain.Alpha == null || !domain.Alpha.isAlive()) continue;
                float rSq = domain.Radius * domain.Radius * 0.65f;

                // a few trespassers per domain; collect first, then hurt (no changes while iterating)
                var trespassers = new List<Actor>(4);
                int looked = 0;
                foreach (Actor u in alive)
                {
                    if (trespassers.Count >= 4 || ++looked > 20000) break;
                    if (u == null || !u.isAlive() || u.current_tile == null) continue;
                    if (u.kingdom == null || !u.kingdom.isCiv()) continue;
                    if (u.asset != null && u.asset.is_boat) continue;

                    float dx = u.current_tile.x - domain.CenterX;
                    float dy = u.current_tile.y - domain.CenterY;
                    if (dx * dx + dy * dy <= rSq) trespassers.Add(u);
                }
                for (int i = 0; i < trespassers.Count; i++)
                {
                    trespassers[i].changeHealth(-4);
                    trespassers[i].startShake(0.2f, 0.06f, true, true);
                }
            }
        }

        /// <summary>The actor asset id a subspecies belongs to (e.g. "wolf", "demon")</summary>
        public static string SubspeciesAssetId(Subspecies sub)
        {
            if (sub == null) return "";
            try { return SpeciesIdGetter?.Invoke(sub, null) as string ?? ""; }
            catch { return ""; }
        }
    }
}
