# GrandWarfare

**core pack · works on its own · hotkey `F10`**

GrandWarfare gives wars more moving parts. warships fight each other and shell soldiers on the coast, enemy fleets can starve a port, armies that march too far from home wear down, and pacts pull allies into defensive wars. kingdoms get a government and a trade specialty that hand out small, steady bonuses and ship real resources between allies. and there's a spy game: physical agents who travel to a rival court, work their way up, and can end with a palace coup and a peaceful union of two realms, or get caught and start a war. it also provides four "divine intervention" god powers that you reach through SuiteHub's power bar.

## what it does

### naval warfare
* **broadsides:** every `NavalVolleyCooldown` (3 s), warships of kingdoms at war fire on enemy boats within `NavalAttackRangeTiles` (26) for `NavalDamage` (18), and can sink them.
* **coastal bombardment:** a warship with no enemy ship in range fires on enemy soldiers near the shore instead.
* **blockades:** enemy ships holding within `BlockadeRangeTiles` (24) of a hostile coastal city drain the food of its garrison. blockades are checked together with supply attrition, so they only run while supply attrition is on too.

### supply lines
every `SupplyCheckInterval` (6 s), army soldiers more than `MaxSupplyDistanceTiles` (135) from every city of their own kingdom lose 10 food and `AttritionHealthLoss` (4) health (never enough to kill them outright). only soldiers in an army count; soldiers in boats don't.

### defense pacts
* **Forge Defense Pact** (War Room) links the two biggest kingdoms that aren't enemies.
* when a kingdom with a pact is attacked, its pact partners join the war as defenders (while `EnableDefensePacts` is on).

### governments & trade (Geopolitics)
every kingdom gets a government and a trade specialty, picked from its id and species (dwarves, orcs and Wardens lean to Armory State, elves to Breadbasket or Research Hub, farm animals to Breadbasket, kingdoms with a dock are often Maritime Hubs). every 18 seconds:

| government | bonus |
|---|---|
| Monarchy | the king gets *veteran* and *strong minded* and heals 20% |
| Republic | the capital's leader gets *wise*, +6 gold; other kingdoms like Republics more (+16, or +28 between two Republics) |
| Collectivist | up to 15 citizens heal a little, get stamina and food |
| Merchant League | +12 to +26 gold to the capital (more with more cities) |
| Military Junta | up to 4 soldiers get *veteran* or *tough* and stamina |
| Technocracy | the king (or capital leader) gets *genius* or *wise*, +4 metals and +5 gold |

kingdoms with the same government like each other a little more (+8), shown as the *Diplomatic Regime* opinion.

trade specialties ship real resources between members of an **alliance** (no alliance, no trade):
* **Breadbasket:** food goes from the best-stocked (Breadbasket first) capital to the hungriest ally.
* **Armory State:** metals, wood or stone go to an ally that's at war.
* **Maritime Hub:** gold goes to the poorest ally; with a dock it also earns +8 gold each tick on its own.
* coastal kingdoms can launch trade boats with shipments (up to 6 per kingdom).
* **Research Hub** and **Balanced** do nothing here on their own (ModernAge uses Research Hub, see below).

the Geopolitics tab lists every kingdom with **Gov** and **Spec** buttons to cycle them by hand, and **Manual Trade Pulse** runs a round right away.

### espionage
* **send a spy:** with SuiteHub, the **Dispatch Covert Spy** brush on Suite: Powers: first click picks the origin kingdom, second click the target (click the origin again to cancel; a pick expires after 45 s). without SuiteHub, the War Room's **Instant Covert Operation** sends one from a weaker rival toward a stronger capital.
* the spy is a real unit who travels on foot or by boat to the target's capital, then works through **Infiltrating → Court Insider → City Leader → Usurped Throne**. every 5 seconds counter-intelligence rolls to catch them; the risk grows at each stage and as their cover wears thin.
* **caught:** the spy is executed, the target's king becomes a *Spymaster*, relations sour (−65 for 10 real minutes) and there's a ~55% chance of a retaliation war (always, if the target is a Warden kingdom).
* **coup:** at the top, the spy tries to take the throne (succession laws can block it; a botched coup costs cover). once crowned and holding the throne for a while, the two kingdoms merge in a **peaceful union**: wars involving the target are wrapped up and its cities join the spy's homeland.
* **AI spies** (`EnableAutoEspionage`, off by default) let kingdoms send their own: one try every 35 s (20 s chaotic), at most 2 AI missions at once, each kingdom waits 5 minutes between sends.
* **Chaotic** intensity makes infiltration and coups faster.
* the Intel tab shows live missions (distance, stage, influence, cover) and a log of what happened.

### divine interventions (power-bar only)
four god powers that live in GrandWarfare but are **only reachable from SuiteHub's Suite: Powers bar**:
* **Armory Blessing** (click a city or army): the city gets 35 gold, 25 metals, 25 wood, 25 stone and 30 bread, and up to 12 of its troops get forged weapons and armor (ModernAge gear if ModernAge is installed), *veteran*, *tough* and full health.
* **Anoint War Hero** (click near a unit or city): up to 2 warriors become heroes with *veteran*, *strong*, *agile* and *tough* and elite gear, and up to 10 nearby soldiers are healed.
* **Royal Dynasty Blessing** (click inside a kingdom): crowns a ruler if there's none, gives the king *wise*, *genius*, *veteran*, *tough* and *fire proof* and royal gear, blesses up to 6 royal guards and adds 50 gold to the capital.
* **Deploy Mercenary Company** (click land): 8 *veteran*, *agile* soldiers of the nearest kingdom's species, with a steel weapon if they came empty-handed.

## hotkeys & panels

* `F10`: **War Room** with three tabs:
  * **Warfare:** live counts (wars, pacts, volleys, ships sunk, attrition ticks, blockades), switches for each system, **Forge Defense Pact**.
  * **Intel & Spies:** espionage switches, **Instant Covert Operation**, active operations and the intelligence log.
  * **Geopolitics:** the trade switch, **Manual Trade Pulse**, every kingdom's government and specialty with Gov/Spec buttons, recent shipments.
* the key is `WarRoomKey`.

## suite bar buttons (with SuiteHub)

* **Suite: Powers:** Armory Blessing, Anoint War Hero, Royal Dynasty Blessing, Deploy Mercenary Company, Dispatch Covert Spy (2-click).
* **Suite: Rules → Warfare, Espionage & Alliance Trade:** one switch for naval combat, bombardment, blockades, supply, pacts, espionage and trade together.
* SuiteHub's War & Diplomacy Monitor and War Ticker show GrandWarfare's war causes ("Caught Spy …") and mark wars where a defense pact pulled allies in.

## settings

in `grandwarfare_config.json` and WorldBox Studio's settings editor. every switch in the War Room saves on its own.

| setting | default | what it does |
|---|---|---|
| `EnableNavalCombat` | on | ship-to-ship broadsides |
| `NavalAttackRangeTiles` | 26 | broadside range |
| `NavalVolleyCooldown` | 3.0 | seconds between volleys |
| `NavalDamage` | 18 | damage per volley |
| `EnableCoastalBombardment` | on | ships fire on soldiers near the shore |
| `EnableNavalBlockades` | on | enemy ships starve port garrisons (needs supply attrition on) |
| `BlockadeRangeTiles` | 24 | how close ships must hold to a port |
| `EnableSupplyAttrition` | on | far-flung armies wear down |
| `MaxSupplyDistanceTiles` | 135 | supply range from your own cities |
| `SupplyCheckInterval` | 6.0 | seconds between supply checks |
| `AttritionHealthLoss` | 4 | health lost per check out of supply |
| `EnableDefensePacts` | on | pact partners join defensive wars |
| `EnableEspionage` | on | spy missions |
| `EnableAutoEspionage` | off | AI kingdoms send spies on their own |
| `ChaoticEspionageMode` | off | faster infiltration, coups and AI spies |
| `EnableGeopoliticsAndTrade` | on | governments, specialties, alliance trade, the regime opinion |
| `WarRoomKey` | `F10` | opens the War Room |

## what's saved where

* **settings:** `grandwarfare_config.json` in the GrandWarfare mod folder.
* **in your world save:** only what the game itself keeps: traits on units (including this mod's own *Covert Agent* `suite_spy` and *Spymaster* `suite_counter_intel` traits), resources that were shipped, wars that started.
* **not saved:** defense pacts, spy missions in progress, war-cause notes and governments or specialties you changed by hand are kept in memory for the open world and start over when you load a world. governments and specialties are picked the same way again, so unchanged ones come back as they were.

<!-- 1.2 additions: TODO at merge: Flamewardens (fire containment), settings move out of the mod folder (new location), performance pass changes -->

## works alone? / pairs well with

works on its own, except that the four divine interventions and the 2-click spy brush have no button without SuiteHub.

* **SuiteHub:** the power-bar buttons above, the bundle switch, war causes and pact markers in the War Monitor and War Ticker.
* **ApexFactions:** a spy caught by a **Warden** kingdom always starts a retaliation war, started so that the Wardens' *Sleeping Giant* doctrine treats it as an attack on them. ApexFactions' rules can also block wars GrandWarfare tries to start (Wardens never declare wars, peaceful species don't, nobody fights during an alien invasion).
* **ModernAge:** reads GrandWarfare's government and specialty for every kingdom instead of rolling its own, so both mods agree; Technocracy reaches modern tech tiers 25% sooner, Military Junta fields more vehicles, Research Hub shares tech with allies. Armory Blessing hands out ModernAge weapons when ModernAge is on.
* **CoreScale:** battalion compression never merges spies.

## compatibility

* GrandWarfare adds a postfix to the game's `DiplomacyManager.startWar` (pacts). other mods that block or rewrite war declarations run alongside it; a war they block never reaches the pact step.
* the peaceful union moves cities between kingdoms and ends wars; mods that track kingdoms by their city list may need a moment to catch up.

## for modders

Harmony patches:

* `MapBox.clearWorld` (postfix, forgets pacts, missions, governments of the old world)
* `DiplomacyManager.startWar` (postfix, defense pacts)

also adds the opinions `suite_government_diplomacy` and `suite_espionage_scandal` and the traits `suite_spy` and `suite_counter_intel`.

public methods on `GrandWarfare.Main.Instance`: `GetState(key)` (`naval`, `coastal`, `blockades`, `supply`, `pacts`, `espionage`, `auto_espionage`, `espionage_chaotic`, `geopolitics`, `warfare_suite`), `ArmoryBlessingAtTile`, `AnointWarHeroAtTile`, `BlessKingAndDynastyAtTile`, `DeployMercenariesAtTile`, `SelectSpyKingdomAtTile`, `DispatchSpyNow`, `GetWarCause(warId)`, `FormTopDefensePact`, `ToggleWarfareAndIntelBundle` and one `Toggle…` per system, `ToggleHud`. static: `Main.DefensePacts`, `GeopoliticsAndTradeSystem.GetGovernmentIndex / GetSpecialtyIndex / SetGovernmentIndex`.

## known limitations

* **Forge Defense Pact** always links the two biggest non-enemy kingdoms, so pressing it again usually refreshes the same pact. there's no way to pick partners, and pacts are lost on reload.
* blockades only run while supply attrition is on.
* the **Warfare, Espionage & Alliance Trade** bundle switch shows "on" only when both espionage and trade are on, but flips all seven systems.
* the divine interventions and the spy brush need SuiteHub to be clicked.
* Research Hub has no effect without ModernAge.
* the naval, supply and spy counters in the War Room count this session only.
