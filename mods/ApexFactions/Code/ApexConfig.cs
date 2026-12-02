using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace ApexFactions
{
    [Serializable]
    public class ApexFactionsConfig
    {
        // Warden "Sleeping Giant" Doctrine & Anti-Alien Countermeasures
        public bool EnableWardenDoctrine = true; // Wardens never declare war and retaliate when attacked
        public bool EnableAlienCountermeasures = true; // Anti-alien coalition and xeno salvage
        public float MercyThresholdPercent = 15f; // Stop retaliation once aggressor drops to 15% of pre-war pop
        public int MinSurvivorsFloor = 4; // Fewest people a retaliation leaves

        // Auto-Founding Literal Animal Kingdoms
        public bool AutoFoundAnimalKingdoms = true; // Wild animal packs found kingdoms
        public int ClusterSizeToFound = 10; // range 4..25
        public float ClusterRadiusTiles = 18f; // How close together they must be (range 8 to 40)
        public string AnimalFoundingPreset = "AllEligible"; // "AllEligible", "ApexAndSmart", "Custom"
        public bool DeceitfulSnakesMode = true; // true = Serpent's Guile backstabbers, false = Peaceful Ambush isolationists
        public Dictionary<string, bool> SpeciesAllowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // Per-animal switches (used by Custom)

        // Wild Sovereignty / Feral Pack Domains
        public bool EnableFeralDomains = true; // Alphas and named hunting grounds
        public int MinPackSizeForDomain = 5; // Pack size for a domain (3 or more)
        public float FeralDomainRadiusTiles = 26f; // Domain size

        // Living Kingdoms: every living creature with a species of its own (demons, mages, cold ones,
        // fire elementals, bandits, fairies, angels, ghosts, skeletons, aliens, insects...) can found a kingdom
        public bool EnableLivingKingdoms = true; // Creatures found kingdoms
        public int CreatureClusterSize = 8; // range 3..25
        public bool SolitaryAscension = true; // lone mages, necromancers and druids found a kingdom once they are old or battle-hardened
        public int SolitaryAscensionAgeYears = 25; // range 1..300
        public int SolitaryAscensionKills = 6; // range 1..200
        public int SolitaryFollowers = 4; // range 0..12
        public bool KinMuster = true; // wild kin near a creature or animal city join it while it has free housing, so they live under its population limit
        public int MaxLivingKingdoms = 40; // range 5..200
        // Making a horde sapient turned every member into kingdoms at once (Balance Lab: a 22k wild ghost
        // horde became 13 realms holding two thirds of all people within a year)
        public int MaxAwakenHorde = 600; // A wild subspecies bigger than this isn't awakened; CoreScale's limits thin it first, then it can found kingdoms (range 50 to 20000)
        // Balance Lab: a lone necromancer's realm bred from 5 to 1,222 people (95% of everyone) on a fresh Pangaea.
        // Most ascended realms stay orders and covens; now and then one becomes a legend and is left unbound.
        public int AscendedRealmMaxPopulation = 600; // Soft cap for a realm founded by a lone mage, necromancer, druid or plague doctor: its births slow from 80% of this and stop at it. 0 = no cap (range 0 to 5000)
        public float AscendedLegendaryChance = 0.1f; // Chance that an ascension is a Legendary Ascension: no cap at all, announced, and written into the Hall of Legends (range 0 to 1)
        public Dictionary<string, bool> CreatureAllowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // Per-creature switches

        // Order of White Mages: answers when fire elementals and demons seriously threaten a city
        public bool EnableWhiteMageOrder = true; // A small band of white mages appears at a city that fire elementals and demons seriously threaten and fights them; a mage who slays enough may later found a realm of its own
        public int WhiteMageThreat = 16; // Fire elementals and demons around a city (every 8 burning tiles in it count as one more) before the order answers (range 2 to 500)
        public int WhiteMageBandSize = 3; // White mages in one band (range 1 to 12)
        public int WhiteMageMaxServing = 9; // Most white mages serving the order at once in the whole world (range 1 to 200)
        public float WhiteMageKingdomCooldownYears = 50f; // Years before the order answers the same kingdom again (range 0 to 1000)
        public float WhiteMageWorldCooldownYears = 20f; // Years between any two bands anywhere in the world (range 0 to 500)

        public KeyCode PanelKey = KeyCode.A; // Opens the panel: a letter or number key together with Alt (Alt+A), an F key on its own

        // Up to 1.2 the panel key was HudToggleKey = F12, which is also Steam's screenshot key. An
        // older file's F12 becomes the new default (Alt+A); any other key a player chose is kept.
        // ShowFeralDomainRings (never drawn) is gone; an old file's key is ignored.
        [JsonProperty("HudToggleKey")]
        private KeyCode LegacyHudToggleKey { set { if (value != KeyCode.F12 && value != KeyCode.None) PanelKey = value; } }

        public void EnsureDefaults()
        {
            ClusterSizeToFound = Mathf.Clamp(ClusterSizeToFound, 4, 25);
            ClusterRadiusTiles = Mathf.Clamp(ClusterRadiusTiles, 8f, 40f);
            MercyThresholdPercent = Mathf.Clamp(MercyThresholdPercent, 0f, 50f);
            CreatureClusterSize = Mathf.Clamp(CreatureClusterSize, 3, 25);
            SolitaryAscensionAgeYears = Mathf.Clamp(SolitaryAscensionAgeYears, 1, 300);
            SolitaryAscensionKills = Mathf.Clamp(SolitaryAscensionKills, 1, 200);
            SolitaryFollowers = Mathf.Clamp(SolitaryFollowers, 0, 12);
            MaxLivingKingdoms = Mathf.Clamp(MaxLivingKingdoms, 5, 200);
            AscendedRealmMaxPopulation = Mathf.Clamp(AscendedRealmMaxPopulation, 0, 5000);
            AscendedLegendaryChance = Mathf.Clamp01(AscendedLegendaryChance);

            var creatures = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (CreatureAllowed != null)
            {
                foreach (var kv in CreatureAllowed)
                {
                    if (!string.IsNullOrEmpty(kv.Key)) creatures[kv.Key.Trim()] = kv.Value;
                }
            }
            CreatureAllowed = creatures;

            if (string.IsNullOrEmpty(AnimalFoundingPreset) ||
                (AnimalFoundingPreset != "AllEligible" && AnimalFoundingPreset != "ApexAndSmart" && AnimalFoundingPreset != "Custom"))
            {
                AnimalFoundingPreset = "AllEligible";
            }

            // Re-wrap with case-insensitive comparer after JSON deserialization
            var normalized = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (SpeciesAllowed != null)
            {
                foreach (var kv in SpeciesAllowed)
                {
                    if (!string.IsNullOrEmpty(kv.Key))
                        normalized[SpeciesPersonalityRegistry.NormalizeSpecies(kv.Key)] = kv.Value;
                }
            }
            SpeciesAllowed = normalized;

            // Ensure all 30 verified normal animal species exist in SpeciesAllowed
            foreach (string sp in SpeciesPersonalityRegistry.AllSpeciesIds)
            {
                if (!SpeciesAllowed.ContainsKey(sp))
                {
                    SpeciesAllowed[sp] = DefaultAllowedForPreset(sp, AnimalFoundingPreset);
                }
            }
        }

        private static bool DefaultAllowedForPreset(string speciesId, string preset)
        {
            if (preset == "ApexAndSmart")
            {
                return SpeciesPersonalityRegistry.TryGetProfile(speciesId, out var p) && p.IsApexOrSmart;
            }
            return true;
        }

        public void ApplyPreset(string preset)
        {
            AnimalFoundingPreset = preset;
            if (preset == "AllEligible" || preset == "ApexAndSmart")
            {
                foreach (string sp in SpeciesPersonalityRegistry.AllSpeciesIds)
                {
                    SpeciesAllowed[sp] = DefaultAllowedForPreset(sp, preset);
                }
            }
        }

        public bool IsSpeciesAllowedToFound(string speciesId)
        {
            string norm = SpeciesPersonalityRegistry.NormalizeSpecies(speciesId);
            if (string.IsNullOrEmpty(norm)) return false;
            if (!SpeciesPersonalityRegistry.IsAnimalSpecies(norm)) return false;

            if (AnimalFoundingPreset == "AllEligible") return true;
            if (AnimalFoundingPreset == "ApexAndSmart")
                return SpeciesPersonalityRegistry.TryGetProfile(norm, out var p) && p.IsApexOrSmart;

            return SpeciesAllowed != null && SpeciesAllowed.TryGetValue(norm, out bool allowed) && allowed;
        }

        public void SetSpeciesAllowed(string speciesId, bool allowed)
        {
            string norm = SpeciesPersonalityRegistry.NormalizeSpecies(speciesId);
            if (string.IsNullOrEmpty(norm)) return;
            if (SpeciesAllowed == null)
                SpeciesAllowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            // Sync current effective values before flipping into Custom mode
            if (AnimalFoundingPreset != "Custom")
            {
                foreach (string sp in SpeciesPersonalityRegistry.AllSpeciesIds)
                {
                    SpeciesAllowed[sp] = IsSpeciesAllowedToFound(sp);
                }
                AnimalFoundingPreset = "Custom";
            }

            SpeciesAllowed[norm] = allowed;
        }

        /// <summary>
        /// Adds every creature the game offers (found at runtime) to CreatureAllowed with its default,
        /// so the in-game panel and the app's settings editor list them all. Returns true if any was added.
        /// </summary>
        public bool EnsureCreatureDefaults(IEnumerable<KeyValuePair<string, bool>> creatureDefaults)
        {
            if (CreatureAllowed == null)
                CreatureAllowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            bool added = false;
            foreach (var kv in creatureDefaults)
            {
                if (string.IsNullOrEmpty(kv.Key) || CreatureAllowed.ContainsKey(kv.Key)) continue;
                CreatureAllowed[kv.Key] = kv.Value;
                added = true;
            }
            return added;
        }

        public bool IsCreatureAllowed(string creatureId)
        {
            if (!EnableLivingKingdoms || string.IsNullOrEmpty(creatureId) || CreatureAllowed == null) return false;
            return CreatureAllowed.TryGetValue(creatureId, out bool allowed) && allowed;
        }

        public static ApexFactionsConfig LoadOrCreate(string modFolder)
        {
            string path = SuiteData.ReadPath(modFolder, "apexfactions_config.json");
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<ApexFactionsConfig>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        loaded.EnsureDefaults();
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Config load failed, using defaults: {e.Message}");
            }

            var cfg = new ApexFactionsConfig();
            cfg.EnsureDefaults();
            cfg.Save(modFolder);
            return cfg;
        }

        public void Save(string modFolder)
        {
            try
            {
                File.WriteAllText(
                    SuiteData.WritePath(modFolder, "apexfactions_config.json"),
                    JsonConvert.SerializeObject(this, Formatting.Indented)
                );
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Config save failed: {e.Message}");
            }
        }
    }
}
