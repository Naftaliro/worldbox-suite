using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ModernAge
{
    public class KingdomModernState
    {
        public long KingdomId;
        public int TechTier; // 0 = Medieval, 1 = Blackpowder, 2 = Industrial/Cold War, 3 = Modern
        public GovernmentType Government;
        public TradeSpecialty Specialty;
        public int LendLeaseDeliveries;
    }

    [HarmonyPatch(typeof(Actor))]
    public static class ModernCombatPatches
    {
        public static int BulletsDeflected { get; private set; }
        public static int ArmorKillsCountered { get; private set; }
        public static int AirIntercepts { get; private set; }

        private static readonly MethodInfo AddStatusMethod =
            AccessTools.Method(typeof(BaseSimObject), "addStatusEffect", new[] { typeof(string), typeof(float), typeof(bool) });

        private static readonly Dictionary<long, float> AegisCooldowns = new Dictionary<long, float>();

        public static void ResetWorldState()
        {
            AegisCooldowns.Clear();
        }

        public static EquipmentAsset GetWeapon(Actor a)
        {
            if (a?.equipment == null) return null;
            ActorEquipmentSlot slot = a.equipment.getSlot(EquipmentType.Weapon);
            if (slot == null || slot.isEmpty()) return null;
            return slot.getItem()?.getAsset();
        }

        private static bool HasSlotId(Actor a, EquipmentType slotType, string id)
        {
            if (a?.equipment == null) return false;
            ActorEquipmentSlot slot = a.equipment.getSlot(slotType);
            if (slot == null || slot.isEmpty()) return false;
            return slot.getItem()?.getAsset()?.id == id;
        }

        [HarmonyPrefix]
        [HarmonyPatch("getHit")]
        private static void ActorGetHitPrefix(Actor __instance, ref float pDamage, BaseSimObject pAttacker)
        {
            if (__instance == null || pDamage <= 0f || Main.Settings == null) return;
            Actor attacker = pAttacker as Actor;
            if (attacker == null) return;

            try
            {
                EquipmentAsset atkW = GetWeapon(attacker);
                EquipmentAsset defW = GetWeapon(__instance);
                string atkWeaponId = atkW?.id ?? "";
                string defAssetId = __instance.asset?.id ?? "";

                bool atkIsGun = attacker.isWeaponFirearm() || ModernIds.FirearmIds.Contains(atkWeaponId);
                bool defIsTank = ModernIds.ArmorVehicleIds.Contains(defAssetId);
                bool defIsAir = ModernIds.AircraftIds.Contains(defAssetId);

                // Tier 1 counter-play: Bastion Plate & Aegis Amulet vs firearms; Shock Halberd vs gunners
                if (atkIsGun)
                {
                    if (HasSlotId(__instance, EquipmentType.Armor, ModernIds.BastionPlate))
                    {
                        pDamage *= (1f - Mathf.Clamp(Main.Settings.BastionBulletReduction, 0f, 0.85f));
                        BulletsDeflected++;
                    }
                    if (HasSlotId(__instance, EquipmentType.Amulet, ModernIds.AegisAmulet))
                    {
                        float now = Time.unscaledTime;
                        if (AegisCooldowns.Count > 512) AegisCooldowns.Clear();
                        if (!AegisCooldowns.TryGetValue(__instance.id, out float readyAt) || now >= readyAt)
                        {
                            AegisCooldowns[__instance.id] = now + 12f;
                            AddStatusMethod?.Invoke(__instance, new object[] { "shield", 4.0f, true });
                            pDamage *= 0.5f;
                        }
                    }
                }
                else if (atkWeaponId == ModernIds.ShockHalberd && (defW != null && ModernIds.FirearmIds.Contains(defW.id)))
                {
                    pDamage *= (1f + Main.Settings.HalberdVsGunBonus);
                }

                // Tier 2 & 3 Rock-Paper-Scissors:
                // Small arms bounce off Tanks; Anti-Tank weapons shred Tanks; Flak/SAM shreds Aircraft!
                if (defIsTank)
                {
                    if (atkWeaponId == ModernIds.AtRifle || atkWeaponId == ModernIds.GuidedAt)
                    {
                        pDamage *= (1f + Main.Settings.AntiTankBonus);
                        ArmorKillsCountered++;
                    }
                    else if (atkIsGun || atkWeaponId == "arrow" || atkWeaponId == ModernIds.Warbow)
                    {
                        pDamage *= 0.35f; // Heavy tank armor shrugs off small arms
                    }
                }

                if (defIsAir)
                {
                    if (atkWeaponId == ModernIds.FlakGun || atkWeaponId == ModernIds.SamLauncher)
                    {
                        pDamage *= (1f + Main.Settings.AntiAirBonus);
                        AirIntercepts++;
                    }
                }
            }
            catch { }
        }
    }

    public static class GeopoliticsAndTradeSystem
    {
        public static readonly Dictionary<long, KingdomModernState> States = new Dictionary<long, KingdomModernState>();
        public static int VehiclesDeployed { get; private set; }
        public static int RadarSamShots { get; private set; }
        public static int HighwaysBuilt { get; private set; }

        private static readonly MethodInfo SetKingdomMethod =
            AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) });

        private static MethodInfo _gwGetGovMethod;
        private static MethodInfo _gwGetSpecMethod;
        private static MethodInfo _gwSetGovMethod;
        private static bool _gwBridgeResolved;
        private static float _gwBridgeRetryAt;
        private static int _gwBridgeAttempts;

        private static Texture2D _radarTex;
        private static GUIStyle _radarLabelStyle;

        /// <summary>
        /// Forget the previous world: kingdom and actor ids start over in every loaded or generated
        /// world, so leftover tech tiers would hand tanks and jets to unrelated medieval kingdoms.
        /// </summary>
        public static void ResetWorldState()
        {
            _catchingUp = true;
            States.Clear();
            SpawnedVehicles.Clear();
            ModernCombatPatches.ResetWorldState();
        }

        // Vehicles this mod deployed, by kingdom id. A vehicle that ends up outside its kingdom
        // (or with none) still counts against that kingdom's cap, so the cap can't leak into endless spawns.
        private static readonly Dictionary<long, HashSet<long>> SpawnedVehicles = new Dictionary<long, HashSet<long>>();

        // Hard ceiling on automatically deployed vehicles in the whole world
        private const int MaxAutoVehiclesWorld = 96;

        /// <summary>Everything a tick needs from the unit list, gathered in one pass.</summary>
        private sealed class TickIndex
        {
            public readonly Dictionary<Kingdom, List<Actor>> Members = new Dictionary<Kingdom, List<Actor>>();
            public readonly Dictionary<Kingdom, int> OwnedVehicles = new Dictionary<Kingdom, int>();
            public readonly Dictionary<long, Kingdom> VehicleKingdom = new Dictionary<long, Kingdom>();
            public readonly List<Actor> Aircraft = new List<Actor>();
            public int TotalVehicles;

            public List<Actor> MembersOf(Kingdom k)
            {
                return k != null && Members.TryGetValue(k, out List<Actor> list) ? list : NoUnits;
            }
        }

        private static readonly List<Actor> NoUnits = new List<Actor>(0);

        private static bool IsModernVehicle(Actor u)
        {
            string id = u?.asset?.id;
            return id != null && (ModernIds.ArmorVehicleIds.Contains(id) || ModernIds.AircraftIds.Contains(id));
        }

        private static TickIndex BuildIndex(MapBox world)
        {
            var index = new TickIndex();
            var alive = world?.units?.units_only_alive;
            if (alive == null) return index;

            foreach (Actor u in new List<Actor>(alive))
            {
                if (u == null || !u.isAlive() || u.asset == null) continue;
                if (IsModernVehicle(u))
                {
                    index.TotalVehicles++;
                    index.VehicleKingdom[u.id] = u.kingdom;
                    if (u.kingdom != null)
                    {
                        index.OwnedVehicles.TryGetValue(u.kingdom, out int n);
                        index.OwnedVehicles[u.kingdom] = n + 1;
                    }
                    if (ModernIds.AircraftIds.Contains(u.asset.id)) index.Aircraft.Add(u);
                    continue;
                }
                if (u.kingdom == null || u.asset.is_boat) continue;
                if (!index.Members.TryGetValue(u.kingdom, out List<Actor> list))
                {
                    list = new List<Actor>();
                    index.Members[u.kingdom] = list;
                }
                list.Add(u);
            }
            return index;
        }

        private static bool AreAllied(Kingdom a, Kingdom b)
        {
            if (a == null || b == null || a == b) return false;
            try
            {
                return a.hasAlliance() && b.hasAlliance() && a.getAlliance() == b.getAlliance();
            }
            catch
            {
                return false;
            }
        }

        /// <summary>How many vehicles a kingdom may have at once (a Military Junta keeps more).</summary>
        public static int VehicleCap(KingdomModernState st) => st != null && st.Government == GovernmentType.MilitaryJunta ? 6 : 4;

        /// <summary>Free vehicle slots a kingdom has right now, for drops from the power bar or the panel.</summary>
        public static int FreeVehicleSlots(MapBox world, Kingdom k)
        {
            if (world == null || k == null) return 0;
            TickIndex index = BuildIndex(world);
            int free = VehicleCap(GetOrCreateState(k)) - CountKingdomVehicles(index, k);
            return Math.Max(0, Math.Min(free, MaxAutoVehiclesWorld - index.TotalVehicles));
        }

        /// <summary>Vehicles counting against a kingdom: its own, plus ones it was given that drifted elsewhere.</summary>
        private static int CountKingdomVehicles(TickIndex index, Kingdom k)
        {
            index.OwnedVehicles.TryGetValue(k, out int count);
            if (SpawnedVehicles.TryGetValue(k.id, out HashSet<long> ids) && ids.Count > 0)
            {
                ids.RemoveWhere(id => !index.VehicleKingdom.ContainsKey(id));
                foreach (long id in ids)
                {
                    if (index.VehicleKingdom.TryGetValue(id, out Kingdom owner) && owner != k) count++;
                }
            }
            return count;
        }

        private static bool EnsureGrandWarfareBridge()
        {
            if (_gwBridgeResolved) return _gwGetGovMethod != null && _gwGetSpecMethod != null;
            if (Time.unscaledTime < _gwBridgeRetryAt) return false;

            Type gwType = AccessTools.TypeByName("GrandWarfare.GeopoliticsAndTradeSystem");
            if (gwType != null)
            {
                _gwGetGovMethod = AccessTools.Method(gwType, "GetGovernmentIndex", new[] { typeof(Kingdom) });
                _gwGetSpecMethod = AccessTools.Method(gwType, "GetSpecialtyIndex", new[] { typeof(Kingdom) });
                _gwSetGovMethod = AccessTools.Method(gwType, "SetGovernmentIndex", new[] { typeof(Kingdom), typeof(int) });
                _gwBridgeResolved = true;
                return _gwGetGovMethod != null && _gwGetSpecMethod != null;
            }

            // GrandWarfare isn't installed. TypeByName scans every loaded assembly (~0.1 s on this game),
            // so back off and then stop asking instead of stuttering every few seconds forever.
            if (++_gwBridgeAttempts >= 4)
            {
                _gwBridgeResolved = true;
                return false;
            }
            _gwBridgeRetryAt = Time.unscaledTime + 30f * _gwBridgeAttempts;
            return false;
        }

        public static KingdomModernState GetOrCreateState(Kingdom k)
        {
            if (k == null) return null;
            int govCount = Enum.GetValues(typeof(GovernmentType)).Length;
            int specCount = Enum.GetValues(typeof(TradeSpecialty)).Length;

            if (!States.TryGetValue(k.id, out var st))
            {
                st = new KingdomModernState
                {
                    KingdomId = k.id,
                    TechTier = 0,
                    Government = (GovernmentType)((int)(Math.Abs(k.id) % govCount)),
                    Specialty = (TradeSpecialty)(1 + (int)(Math.Abs(k.id * 3) % (specCount - 1)))
                };
                States[k.id] = st;
            }

            // When GrandWarfare is loaded, read the authoritative government & specialty from it
            if (EnsureGrandWarfareBridge())
            {
                try
                {
                    if (_gwGetGovMethod.Invoke(null, new object[] { k }) is int gIdx && gIdx >= 0 && gIdx < govCount)
                    {
                        st.Government = (GovernmentType)gIdx;
                    }
                    if (_gwGetSpecMethod.Invoke(null, new object[] { k }) is int sIdx && sIdx >= 0 && sIdx < specCount)
                    {
                        st.Specialty = (TradeSpecialty)sIdx;
                    }
                }
                catch { }
            }

            return st;
        }

        public static void CycleGovernment(Kingdom k)
        {
            var st = GetOrCreateState(k);
            if (st == null) return;
            int n = Enum.GetValues(typeof(GovernmentType)).Length;
            int next = ((int)st.Government + 1) % n;
            st.Government = (GovernmentType)next;

            if (EnsureGrandWarfareBridge() && _gwSetGovMethod != null)
            {
                try
                {
                    _gwSetGovMethod.Invoke(null, new object[] { k, next });
                }
                catch { }
            }
        }

        public static void TickAll()
        {
            // the first pass after a world opens only catches tiers up to the kingdoms' size: no legends for that
            _quietPass = _catchingUp;
            try { TickAllPass(); }
            finally
            {
                _quietPass = false;
                FlushTaught();
            }
        }

        private static void TickAllPass()
        {
            var world = MapBox.instance;
            var cfg = Main.Settings;
            if (world?.kingdoms == null || cfg == null) return;

            var civs = new List<Kingdom>();
            var kingdomsSnapshot = new List<Kingdom>(world.kingdoms);
            for (int i = 0; i < kingdomsSnapshot.Count; i++)
            {
                Kingdom k = kingdomsSnapshot[i];
                if (k != null && k.isCiv() && k.isAlive()) civs.Add(k);
            }
            if (civs.Count > 0) _catchingUp = false;

            // One pass over the units for the whole tick (this used to rescan every unit per kingdom,
            // per lend-lease partner and per radar, stalling big worlds every 9 seconds)
            TickIndex index = BuildIndex(world);

            foreach (Kingdom k in civs)
            {
                var st = GetOrCreateState(k);

                // 1. Evaluate Tier Progression (Technocracy unlocks 25% earlier)
                if (cfg.EnableAutoProgression)
                {
                    float techMult = st.Government == GovernmentType.Technocracy ? 0.75f : 1.0f;
                    int pop = k.getPopulationPeople();
                    int cities = k.cities != null ? k.cities.Count : 0;

                    int targetTier = st.TechTier;
                    if (pop >= cfg.Tier3Pop * techMult && cities >= 5) targetTier = Math.Max(targetTier, 3);
                    else if (pop >= cfg.Tier2Pop * techMult && cities >= 3) targetTier = Math.Max(targetTier, 2);
                    else if (pop >= cfg.Tier1Pop * techMult && cities >= 2) targetTier = Math.Max(targetTier, 1);

                    if (targetTier > st.TechTier)
                    {
                        RaiseTier(k, st, targetTier, null);
                    }
                }

                // 2. Equip infantry & deploy tier-appropriate vehicles (capped per kingdom so battles stay balanced)
                if (st.TechTier >= 1)
                {
                    EquipTierInfantry(world, index.MembersOf(k), k, st.TechTier, 5);
                }
                if (st.TechTier >= 2)
                {
                    EnsureKingdomVehicles(world, k, st, index);
                    if (cfg.EnableHighways) BuildInterCityHighway(world, k);
                }

                // 3. Government & International Trade / Lend-Lease effects
                if (cfg.EnableTradeAndLendLease)
                {
                    ApplyGovernmentAndTrade(world, k, st, civs, index);
                }
            }

            // 4. Tier 3 Capital Radar & SAM Umbrella Defense
            if (cfg.EnableRadarUmbrella)
            {
                TickRadarSamDefense(world, civs, cfg, index);
            }
        }

        private static void ApplyGovernmentAndTrade(MapBox world, Kingdom k, KingdomModernState st, List<Kingdom> allCivs, TickIndex index)
        {
            bool gwActive = EnsureGrandWarfareBridge();

            // Fallback base government buffs when ModernAge runs solo without GrandWarfare
            if (!gwActive && st.Government == GovernmentType.Collectivist)
            {
                List<Actor> alive = index.MembersOf(k);
                int healed = 0;
                for (int i = 0; i < alive.Count && healed < 15; i++)
                {
                    Actor u = alive[i];
                    if (u != null && u.isAlive() && u.kingdom == k)
                    {
                        u.restoreHealthPercent(0.15f);
                        healed++;
                    }
                }
            }

            // Modern-era International Cooperation & Tier 1-3 Lend-Lease with peaceful partners
            foreach (Kingdom partner in allCivs)
            {
                if (partner == k || k.isEnemy(partner)) continue;
                var pState = GetOrCreateState(partner);

                // Fallback breadbasket vitality boost when GrandWarfare is not installed
                if (!gwActive && st.Specialty == TradeSpecialty.Breadbasket && partner.king != null && partner.king.isAlive())
                {
                    partner.king.restoreHealthPercent(0.25f);
                }

                // Lend-lease and shared research go to alliance members only (any non-enemy kingdom
                // used to qualify, so one Research Hub pulled the whole world to its tier)
                bool allied = AreAllied(k, partner);

                // Armory State sends Modern Tier 1-3 Lend-Lease gear to allied nations currently fighting a war
                if (allied && st.Specialty == TradeSpecialty.ArmoryState && partner.hasEnemies() && st.TechTier >= 1)
                {
                    EquipTierInfantry(world, index.MembersOf(partner), partner, st.TechTier, 3);
                    st.LendLeaseDeliveries++;
                }

                // Research Hub helps peaceful allies advance modern tech tiers faster
                // one tier per tick, so an alliance catches up over a minute or so instead of all at once
                if (allied && st.Specialty == TradeSpecialty.ResearchHub && st.TechTier > pState.TechTier)
                {
                    RaiseTier(partner, pState, pState.TechTier + 1, k);
                }
            }
        }

        private static bool _catchingUp = true;
        private static bool _quietPass;
        private static readonly Dictionary<KeyValuePair<string, int>, List<string>> _taught = new Dictionary<KeyValuePair<string, int>, List<string>>();

        private static void FlushTaught()
        {
            if (_taught.Count == 0) return;
            try
            {
                foreach (var kv in _taught)
                {
                    var names = kv.Value;
                    string who = names.Count == 1 ? names[0]
                        : names.Count == 2 ? $"{names[0]} and {names[1]}"
                        : $"{string.Join(", ", names.GetRange(0, names.Count - 1))} and {names[names.Count - 1]}";
                    string text = names.Count == 1
                        ? $"{who} entered {TierNames[kv.Key.Value]}, taught by its ally {kv.Key.Key}."
                        : $"{kv.Key.Key}'s research brought its allies {who} into {TierNames[kv.Key.Value]}.";
                    Companions.Legend("modern_age", kv.Key.Key, "", kv.Key.Key, text);
                }
            }
            catch { }
            _taught.Clear();
        }

        public static readonly string[] TierNames = { "the Medieval Age", "the Blackpowder Age", "the Industrial Age", "the Modern Age" };

        /// <summary>
        /// A kingdom's tech tier goes up (tiers never go down): the log, a line in EraChronicle's Hall of
        /// Legends and, for the first kingdom of the world to get there or for the modern age, a WorldBox TV
        /// shot. <paramref name="helper"/> is the Research Hub ally that shared its research, if any.
        /// </summary>
        public static void RaiseTier(Kingdom k, KingdomModernState st, int tier, Kingdom helper)
        {
            if (k == null || st == null) return;
            tier = Math.Max(0, Math.Min(3, tier));
            if (tier <= st.TechTier) return;
            bool first = true;
            foreach (var kv in States)
            {
                if (kv.Value != null && kv.Value != st && kv.Value.TechTier >= tier) { first = false; break; }
            }
            st.TechTier = tier;
            Debug.Log($"[ModernAge] {k.name} ({st.Government}) reached Modern Tier {tier}!");
            if (_quietPass) return;
            if (helper != null && !first)
            {
                // shared research: one line per teacher and age at the end of the pass
                var key = new KeyValuePair<string, int>(helper.name ?? "", tier);
                if (!_taught.TryGetValue(key, out var names)) _taught[key] = names = new List<string>();
                names.Add(k.name ?? "?");
                return;
            }
            try
            {
                string age = TierNames[tier];
                string how = helper != null ? $", taught by its ally {helper.name}"
                    : tier == 1 ? ": its soldiers carry muskets and pistols"
                    : tier == 2 ? ": it fields tanks, fighters and its first helicopters"
                    : ": jets, battle tanks and a radar dome over its capital";
                string text = first
                    ? $"{k.name} became the first kingdom of the world to enter {age}{how}."
                    : $"{k.name} entered {age}{how}.";
                Companions.Legend("modern_age", k.name, k.getSpecies(), k.name, text);
                if (first || tier == 3)
                {
                    WorldTile cap = k.capital?.getTile();
                    Companions.TvEvent(first ? $"{k.name}: first into {age}" : $"{k.name} enters {age}", age.Substring(4), cap, tier == 3 ? 70 : 55);
                }
            }
            catch { }
        }

        public static int EquipTierInfantry(MapBox world, Kingdom k, int tier, int maxSoldiers)
        {
            if (world?.units?.units_only_alive == null) return 0;
            return EquipTierInfantry(world, new List<Actor>(world.units.units_only_alive), k, tier, maxSoldiers);
        }

        private static int EquipTierInfantry(MapBox world, List<Actor> alive, Kingdom k, int tier, int maxSoldiers)
        {
            if (alive == null || world?.items == null) return 0;
            int issued = 0;

            for (int i = 0; i < alive.Count && issued < maxSoldiers; i++)
            {
                Actor u = alive[i];
                if (u == null || !u.isAlive() || u.kingdom != k || u.army == null || u.equipment == null) continue;
                if (u.asset == null || u.asset.is_boat) continue;
                if (ModernIds.ArmorVehicleIds.Contains(u.asset.id) || ModernIds.AircraftIds.Contains(u.asset.id)) continue;

                EquipmentAsset cur = ModernCombatPatches.GetWeapon(u);
                if (cur != null && cur.id.StartsWith("modern_")) continue;

                int roll = (int)((u.id + issued) % 10);
                if (tier == 1)
                {
                    if (roll < 3) Give(world, u, ModernIds.Musket);
                    else if (roll < 5) Give(world, u, ModernIds.Flintlock);
                    else if (roll == 5) Give(world, u, ModernIds.Blunderbuss);
                    else if (roll == 6) Give(world, u, ModernIds.Culverin);
                    else if (roll < 9) { Give(world, u, ModernIds.ShockHalberd); Give(world, u, ModernIds.BastionPlate); }
                    else { Give(world, u, ModernIds.Warbow); Give(world, u, ModernIds.AegisAmulet); }
                }
                else if (tier == 2)
                {
                    if (roll < 3) Give(world, u, ModernIds.Musket);
                    else if (roll < 6) { Give(world, u, ModernIds.AtRifle); Give(world, u, ModernIds.BastionPlate); }
                    else if (roll < 9) Give(world, u, ModernIds.FlakGun);
                    else { Give(world, u, ModernIds.ShockHalberd); Give(world, u, ModernIds.AegisAmulet); }
                }
                else
                {
                    if (roll < 4) { Give(world, u, ModernIds.GuidedAt); Give(world, u, ModernIds.BastionPlate); }
                    else if (roll < 7) Give(world, u, ModernIds.SamLauncher);
                    else { Give(world, u, ModernIds.Culverin); Give(world, u, ModernIds.AegisAmulet); }
                }
                issued++;
            }
            return issued;
        }

        private static void Give(MapBox world, Actor u, string assetId)
        {
            if (AssetManager.items == null || !AssetManager.items.has(assetId)) return;
            EquipmentAsset eq = AssetManager.items.get(assetId);
            if (eq == null) return;
            Item item = world.items.newItem(eq);
            if (item == null) return;
            u.equipment.setItem(item, u);
            u.setStatsDirty();
        }

        private static void EnsureKingdomVehicles(MapBox world, Kingdom k, KingdomModernState st, TickIndex index)
        {
            if (world?.units == null || k.capital?.getTile() == null) return;
            if (index.TotalVehicles >= MaxAutoVehiclesWorld) return;

            int capLimit = VehicleCap(st);
            int currentVehicles = CountKingdomVehicles(index, k);

            if (currentVehicles >= capLimit) return;

            string spawnId;
            if (st.TechTier >= 3)
            {
                spawnId = (currentVehicles % 3 == 0) ? ModernIds.MainBattleTank
                    : (currentVehicles % 3 == 1 ? ModernIds.AttackHeli : ModernIds.SupersonicJet);
            }
            else
            {
                spawnId = (currentVehicles % 3 == 0) ? ModernIds.LightTank
                    : (currentVehicles % 3 == 1 ? ModernIds.PropFighter : ModernIds.EarlyHeli);
            }

            Actor spawned = SpawnVehicleForKingdom(world, k, spawnId, k.capital.getTile());
            if (spawned != null)
            {
                index.TotalVehicles++;
                index.VehicleKingdom[spawned.id] = spawned.kingdom;
                if (spawned.kingdom != null)
                {
                    index.OwnedVehicles.TryGetValue(spawned.kingdom, out int n);
                    index.OwnedVehicles[spawned.kingdom] = n + 1;
                }
            }
        }

        public static Actor SpawnVehicleForKingdom(MapBox world, Kingdom k, string unitAssetId, WorldTile tile)
        {
            if (world?.units == null || tile == null || AssetManager.actor_library == null || !AssetManager.actor_library.has(unitAssetId))
                return null;

            Actor unit = world.units.spawnNewUnit(unitAssetId, tile);
            if (unit == null) return null;

            if (k != null)
            {
                if (SetKingdomMethod != null)
                {
                    SetKingdomMethod.Invoke(unit, new object[] { k });
                }
                if (!SpawnedVehicles.TryGetValue(k.id, out HashSet<long> ids))
                {
                    ids = new HashSet<long>();
                    SpawnedVehicles[k.id] = ids;
                }
                ids.Add(unit.id);
            }
            VehiclesDeployed++;
            return unit;
        }

        private static void BuildInterCityHighway(MapBox world, Kingdom k)
        {
            if (k.cities == null || k.cities.Count < 2) return;
            City a = k.cities[0];
            City b = k.cities[k.cities.Count - 1];
            WorldTile ta = a?.getTile();
            WorldTile tb = b?.getTile();
            if (ta == null || tb == null) return;

            int steps = Mathf.CeilToInt(Vector2.Distance(new Vector2(ta.x, ta.y), new Vector2(tb.x, tb.y)));
            if (steps < 8 || steps > 180) return;

            int laid = 0;
            for (int s = 1; s < steps; s++)
            {
                float t = (float)s / steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(ta.x, tb.x, t));
                int y = Mathf.RoundToInt(Mathf.Lerp(ta.y, tb.y, t));
                WorldTile tile = world.GetTile(x, y);
                // Leave buildings, walls (WorldRelics fortifications) and farm fields alone
                if (tile != null && tile.Type != null && !tile.Type.liquid && tile.Type.ground && tile.top_type != TopTileLibrary.road
                    && tile.building == null && !tile.Type.wall && !tile.Type.farm_field && !tile.Type.block)
                {
                    MapAction.terraformTop(tile, TopTileLibrary.road, false);
                    laid++;
                }
            }
            if (laid > 0)
            {
                HighwaysBuilt += laid;
                world.redrawTiles();
            }
        }

        private static void TickRadarSamDefense(MapBox world, List<Kingdom> civs, ModernAgeConfig cfg, TickIndex index)
        {
            if (index.Aircraft.Count == 0) return;
            float rSq = cfg.RadarRangeTiles * cfg.RadarRangeTiles;
            List<Actor> alive = index.Aircraft;

            foreach (Kingdom k in civs)
            {
                var st = GetOrCreateState(k);
                if (st.TechTier < 3) continue;
                WorldTile cap = k.capital?.getTile();
                if (cap == null) continue;

                for (int i = 0; i < alive.Count; i++)
                {
                    Actor u = alive[i];
                    if (u == null || !u.isAlive() || u.current_tile == null || u.asset == null) continue;
                    if (!ModernIds.AircraftIds.Contains(u.asset.id)) continue;
                    if (u.kingdom == null || !k.isEnemy(u.kingdom)) continue;

                    float dx = u.current_tile.x - cap.x;
                    float dy = u.current_tile.y - cap.y;
                    if (dx * dx + dy * dy <= rSq)
                    {
                        u.changeHealth(-65);
                        u.startShake(0.3f, 0.1f, true, true);
                        RadarSamShots++;
                    }
                }
            }
        }

        public static void DrawRadarUmbrellas()
        {
            if (Main.Settings == null || !Main.Settings.ShowRadarRings || Event.current.type != EventType.Repaint) return;
            var world = MapBox.instance;
            Camera cam = Camera.main;
            if (world?.kingdoms == null || cam == null) return;

            if (_radarTex == null)
            {
                const int sz = 64;
                _radarTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dist = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                        float alpha = (dist >= 0.88f && dist <= 0.98f) ? 0.65f : (dist < 0.88f ? 0.05f : 0f);
                        // Catppuccin Sapphire (#74c7ec)
                        _radarTex.SetPixel(x, y, new Color(0.455f, 0.780f, 0.925f, alpha));
                    }
                }
                _radarTex.Apply();
                _radarLabelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 10, fontStyle = FontStyle.Bold };
                _radarLabelStyle.normal.textColor = new Color(0.455f, 0.780f, 0.925f);
            }

            var kingdomsSnapshot = new List<Kingdom>(world.kingdoms);
            for (int i = 0; i < kingdomsSnapshot.Count; i++)
            {
                Kingdom k = kingdomsSnapshot[i];
                if (k == null || !k.isCiv() || !k.isAlive()) continue;
                // Read-only lookup: this runs every repaint, so no state creation or cross-mod reflection here
                if (!States.TryGetValue(k.id, out KingdomModernState st) || st == null || st.TechTier < 3) continue;
                WorldTile cap = k.capital?.getTile();
                if (cap == null) continue;

                Vector3 cScr = cam.WorldToScreenPoint(new Vector3(cap.x, cap.y, 0f));
                if (cScr.z < 0f) continue;
                Vector3 eScr = cam.WorldToScreenPoint(new Vector3(cap.x + Main.Settings.RadarRangeTiles, cap.y, 0f));
                float rPx = Mathf.Clamp(Mathf.Abs(eScr.x - cScr.x), 24f, 450f);
                float sx = cScr.x;
                float sy = Screen.height - cScr.y;

                GUI.DrawTexture(new Rect(sx - rPx, sy - rPx, rPx * 2f, rPx * 2f), _radarTex);
                GUI.Label(new Rect(sx - 80f, sy - rPx - 14f, 160f, 16f), $"RADAR SAM ({k.name})", _radarLabelStyle);
            }
        }
    }

    [HarmonyPatch(typeof(MapBox))]
    public static class WorldResetPatches
    {
        // Loading a save and generating a world both queue MapBox.clearWorld
        [HarmonyPostfix]
        [HarmonyPatch(nameof(MapBox.clearWorld))]
        private static void ClearWorldPostfix()
        {
            try
            {
                GeopoliticsAndTradeSystem.ResetWorldState();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ModernAge] World reset skipped: {e.Message}");
            }
        }
    }
}
