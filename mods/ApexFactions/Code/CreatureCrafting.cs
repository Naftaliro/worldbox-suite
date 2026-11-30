using System;
using HarmonyLib;
using UnityEngine;

namespace ApexFactions
{
    /// <summary>
    /// Creature citizens can't smith.
    ///
    /// The game hands its city "make_items" decision (the blacksmith job) to every civilized city member
    /// with a house, and the crafting code then reaches straight into the crafter's equipment. Only units
    /// whose asset has use_items get an equipment object at all, which is every vanilla civ but not the
    /// creatures Living Kingdoms awakens (demons, mages, ghosts, ...). So as soon as one of their cities had
    /// spare resources, each of its citizens crashed in ItemCrafting.craftItem every time it tried
    /// (Balance Lab: 396 NullReferenceExceptions in one run, right after a demon kingdom and a white-mage
    /// order were founded).
    ///
    /// The fix is at the decision: make_items is only offered to units that can actually hold items. The
    /// prefix on craftItem is a second line for any other route into crafting (another mod, a future game
    /// version): a unit without equipment simply crafts nothing instead of throwing.
    /// </summary>
    public static class CreatureCrafting
    {
        private static bool _guarded;

        public static void EnsureGuarded()
        {
            if (_guarded) return;
            try
            {
                DecisionAsset d = AssetManager.decisions_library?.get("make_items");
                if (d == null) return;
                DecisionAction original = d.action_check_launch;
                d.action_check_launch = pActor => CanCraft(pActor) && (original == null || original(pActor));
                _guarded = true;
                Debug.Log("[ApexFactions] Item crafting guarded: only units that can hold items take the blacksmith job.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ApexFactions] Could not guard item crafting for creature citizens: {e.Message}");
            }
        }

        public static bool CanCraft(Actor pActor)
        {
            return pActor != null && pActor.asset != null && pActor.canUseItems() && pActor.hasEquipment();
        }
    }

    [HarmonyPatch(typeof(ItemCrafting), nameof(ItemCrafting.craftItem))]
    public static class CreatureCraftingGuardPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Actor pActor, ref bool __result)
        {
            if (CreatureCrafting.CanCraft(pActor)) return true;
            __result = false;
            return false;
        }
    }
}
