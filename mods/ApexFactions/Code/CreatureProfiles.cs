using System;
using System.Collections.Generic;

namespace ApexFactions
{
    // Light personalities for the Living Kingdoms creatures (demons, mages, cold ones, spirits, ...).
    // They live in the same Profiles table as the 30 animals so diplomacy, war doctrines and raids
    // pick them up, but they are not part of the animal Species Manager list or its presets.
    public static partial class SpeciesPersonalityRegistry
    {
        private static readonly Dictionary<string, string> CreatureAliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "fire_elemental_horse", "fire_elemental" },
                { "fire_elemental_snake", "fire_elemental" },
                { "fire_elemental_blob", "fire_elemental" },
                { "fire_elemental_slug", "fire_elemental" },
                { "jumpy_skull", "skeleton" },
                { "fire_skull", "skeleton" },
                { "bee", "insect" },
                { "fly", "insect" },
                { "butterfly", "insect" },
                { "grasshopper", "insect" },
                { "beetle", "insect" },
                { "crystal_sword", "oddkin" },
                { "smore", "oddkin" },
                { "acid_blob", "oddkin" },
                { "flower_bud", "oddkin" },
                { "lemon_snail", "oddkin" },
                { "garl", "oddkin" },
            };

        private static string CreatureProfileAlias(string normalizedId)
        {
            if (string.IsNullOrEmpty(normalizedId)) return null;
            return CreatureAliases.TryGetValue(normalizedId, out string alias) ? alias : null;
        }

        private static void RegisterCreature(SpeciesProfile profile)
        {
            // Not added to AllSpeciesIds: that list is the 30 animals of the Species Manager
            Profiles[profile.Id] = profile;
        }

        private static void RegisterCreatureProfiles()
        {
            RegisterCreature(new SpeciesProfile
            {
                Id = "demon",
                DisplayName = "Demon",
                ArchetypeTitle = "Infernal Legion",
                Description = "Hellborn conquerors (-30 opinion) who answer every border dispute with fire.",
                OpinionModifier = -30,
                BirthTraits = new[] { "fire_proof", "strong", "savage" },
                CultureTraits = new[] { "join_or_die" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "fire_elemental",
                DisplayName = "Fire Elemental",
                ArchetypeTitle = "Ember Tribes",
                Description = "Living flame (-20 opinion): restless, quick to anger and impossible to burn.",
                OpinionModifier = -20,
                BirthTraits = new[] { "fire_proof", "fast" },
                CultureTraits = new[] { "xenophobic" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "cold_one",
                DisplayName = "Cold One",
                ArchetypeTitle = "Frost Court",
                Description = "Ice spirits (-10 opinion) who keep to the frozen north and guard it fiercely.",
                OpinionModifier = -10,
                BirthTraits = new[] { "freeze_proof", "tough" },
                SubspeciesTraits = new[] { "adaptation_permafrost", "cold_resistance" },
                CultureTraits = new[] { "ethnocentric_guard" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "evil_mage",
                DisplayName = "Evil Mage",
                ArchetypeTitle = "Dark Tower Covenant",
                Description = "Scheming sorcerers (-35 opinion) hungry for power and forbidden knowledge.",
                OpinionModifier = -35,
                IsBetrayer = true,
                BirthTraits = new[] { "genius", "ambitious", "deceitful" },
                CultureTraits = new[] { "reading_lovers" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "white_mage",
                DisplayName = "White Mage",
                ArchetypeTitle = "Radiant Conclave",
                Description = "Healers and scholars (+25 opinion) who keep the peace with their magic.",
                OpinionModifier = 25,
                BirthTraits = new[] { "wise", "honest", "blessed" },
                CultureTraits = new[] { "reading_lovers", "diplomatic_ascension" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "necromancer",
                DisplayName = "Necromancer",
                ArchetypeTitle = "Undying Dominion",
                Description = "Masters of the dead (-40 opinion) whose kingdoms swell with raised skeletons.",
                OpinionModifier = -40,
                BirthTraits = new[] { "genius", "ambitious" },
                CultureTraits = new[] { "join_or_die" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "druid",
                DisplayName = "Druid",
                ArchetypeTitle = "Grove Circle",
                Description = "Keepers of the wild (+20 opinion) who never start wars but defend their groves.",
                OpinionModifier = 20,
                NeverStartsWars = true,
                BirthTraits = new[] { "wise", "peaceful", "content" },
                CultureTraits = new[] { "true_roots", "serenity_now" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "plague_doctor",
                DisplayName = "Plague Doctor",
                ArchetypeTitle = "Masked Physicians",
                Description = "Grim healers (+5 opinion) who fear no sickness.",
                OpinionModifier = 5,
                BirthTraits = new[] { "immune", "wise" },
                CultureTraits = new[] { "reading_lovers" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "bandit",
                DisplayName = "Bandit",
                ArchetypeTitle = "Outlaw Clans",
                Description = "Thieves and raiders (-25 opinion) who plunder the stockpiles of their neighbours.",
                OpinionModifier = -25,
                IsThiefRaider = true,
                BirthTraits = new[] { "greedy", "deceitful", "agile" },
                CultureTraits = new[] { "shattered_crown" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "fairy",
                DisplayName = "Fairy",
                ArchetypeTitle = "Fae Courts",
                Description = "Capricious and charming (+30 opinion), quick on the wing.",
                OpinionModifier = 30,
                BirthTraits = new[] { "attractive", "lucky", "fast" },
                CultureTraits = new[] { "xenophiles" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "angle",
                DisplayName = "Angel",
                ArchetypeTitle = "Celestial Choir",
                Description = "Heavenly hosts (+40 opinion) who never start wars and are loved by all.",
                OpinionModifier = 40,
                NeverStartsWars = true,
                BirthTraits = new[] { "blessed", "wise", "honest" },
                CultureTraits = new[] { "serenity_now", "diplomatic_ascension" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "snowman",
                DisplayName = "Snowman",
                ArchetypeTitle = "Frostbound Folk",
                Description = "Cheerful winter folk (+15 opinion) who would rather build than fight.",
                OpinionModifier = 15,
                BirthTraits = new[] { "freeze_proof", "content" },
                CultureTraits = new[] { "xenophiles" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "ghost",
                DisplayName = "Ghost",
                ArchetypeTitle = "Spectral Host",
                Description = "Restless spirits (-15 opinion) bound to the lands they haunt.",
                OpinionModifier = -15,
                CultureTraits = new[] { "ethnocentric_guard" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "skeleton",
                DisplayName = "Skeleton",
                ArchetypeTitle = "Bone Legion",
                Description = "Rattling undead warbands (-25 opinion) that march without rest.",
                OpinionModifier = -25,
                CultureTraits = new[] { "join_or_die" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "alien",
                DisplayName = "Alien",
                ArchetypeTitle = "Xeno Collective",
                Description = "Visitors from beyond (-20 opinion) who settled down and stayed.",
                OpinionModifier = -20,
                BirthTraits = new[] { "genius" },
                CultureTraits = new[] { "fast_learners" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "insect",
                DisplayName = "Insect",
                ArchetypeTitle = "Swarm Hives",
                Description = "Busy hive realms (0 opinion) that grow wherever there is food.",
                OpinionModifier = 0,
                BirthTraits = new[] { "fast" },
                CultureTraits = new[] { "roads" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "oddkin",
                DisplayName = "Oddkin",
                ArchetypeTitle = "Oddkin Commons",
                Description = "Strange little folk (+10 opinion): crystal swords, s'mores, acid blobs, snails and garlic.",
                OpinionModifier = 10,
                BirthTraits = new[] { "lucky" },
                CultureTraits = new[] { "xenophiles" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "lil_pumpkin",
                DisplayName = "Pumpkin",
                ArchetypeTitle = "Pumpkin Patch",
                Description = "Mischievous gourds (+10 opinion) who mostly want to be left alone.",
                OpinionModifier = 10,
                CultureTraits = new[] { "true_roots" }
            });
            RegisterCreature(new SpeciesProfile
            {
                Id = "greg",
                DisplayName = "Greg",
                ArchetypeTitle = "Greg Republic",
                Description = "It's Greg. Many Gregs (0 opinion).",
                OpinionModifier = 0
            });
        }
    }
}
