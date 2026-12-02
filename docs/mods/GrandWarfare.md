# GrandWarfare

**core pack · works on its own · window: Suite: Windows tab or `F10`**

GrandWarfare gives wars more moving parts. warships fight each other and shell soldiers on the coast, enemy fleets can starve a port, armies that march too far from home wear down, and pacts pull allies into defensive wars. kingdoms get a government and a trade specialty that hand out small, steady bonuses and ship real resources between allies. and there's a spy game: physical agents who travel to a rival court, work their way up, and can end with a palace coup and a peaceful union of two realms, or get caught and start a war. it also provides four "divine intervention" god powers that you reach through SuiteHub's power bar.

## what it does

### naval warfare
* **broadsides:** every `NavalVolleyCooldown` (3 s), warships of kingdoms at war fire on enemy boats within `NavalAttackRangeTiles` (26) for `NavalDamage` (18), and can sink them.
* **coastal bombardment:** a warship with no enemy ship in range fires on enemy soldiers near the shore instead.
* **blockades:** enemy ships holding within `BlockadeRangeTiles` (24) of a hostile coastal city drain the food of its garrison. blockades run on their own clock (every `SupplyCheckInterval`), with or without supply attrition.

### supply lines
every `SupplyCheckInterval` (6 s), army soldiers more than `MaxSupplyDistanceTiles` (135) from every city of their own kingdom lose 10 food and `AttritionHealthLoss` (4) health (never enough to kill them outright). only soldiers in an army count; soldiers in boats don't.

### defense pacts
* **Forge Next Defense Pact** (War Room, Warfare tab): the biggest kingdom with the fewest pacts signs with its best partner, so pressing it again moves on to other kingdoms. **Forge Defense Pact** on the Powers tab lets you click the kingdom yourself.
* the best partner is never an enemy or an existing partner: a member of its own alliance first, then a kingdom it thinks well of, then the closest capital (size breaks ties).
* pacts are kept in the save since 1.2.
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
* **Research Hub** schools its people: every pulse 6 of the kingdom's units gain a little experience (ModernAge also lets it share tech tiers with allies, see below). **Balanced** has no special effect.

the Geopolitics tab lists every kingdom with **Gov** and **Spec** buttons to cycle them by hand, and **Manual Trade Pulse** runs a round right away.

### espionage
* **send a spy:** with SuiteHub, the **Dispatch Covert Spy** brush on Suite: Powers: first click picks the origin kingdom, second click the target (click the origin again to cancel; a pick expires after 45 s). the War Room's Powers tab does the same without SuiteHub (**Dispatch Spy**: then click the origin and the target on the map), and **Instant Covert Operation** sends one from a weaker rival toward a stronger capital.
* the spy is a real unit who travels on foot or by boat to the target's capital, then works through **Infiltrating → Court Insider → City Leader → Usurped Throne**. every 5 seconds counter-intelligence rolls to catch them; the risk grows at each stage and as their cover wears thin.
* **caught:** the spy is executed, the target's king becomes a *Spymaster*, relations sour (−65 for 10 real minutes) and there's a ~55% chance of a retaliation war (always, if the target is a Warden kingdom).
* **coup:** at the top, the spy tries to take the throne (succession laws can block it; a botched coup costs cover). once crowned and holding the throne for a while, the two kingdoms merge in a **peaceful union**: wars involving the target are wrapped up and its cities join the spy's homeland.
* **AI spies** (`EnableAutoEspionage`, off by default) let kingdoms send their own: one try every 35 s (20 s chaotic), at most 2 AI missions at once, each kingdom waits 5 minutes between sends.
* **Chaotic** intensity makes infiltration and coups faster.
* the Intel tab shows live missions (distance, stage, influence, cover) and a log of what happened.

### divine interventions
four god powers, on the War Room's **Powers** tab (press one, then click the map; right-click or `Esc` cancels) and, with SuiteHub, on the Suite: Powers bar too:
* **Armory Blessing** (click a city or army): the city gets 35 gold, 25 metals, 25 wood, 25 stone and 30 bread, and up to 12 of its troops get forged weapons and armor (ModernAge gear if ModernAge is installed), *veteran*, *tough* and full health.
* **Anoint War Hero** (click near a unit or city): up to 2 warriors become heroes with *veteran*, *strong*, *agile* and *tough* and elite gear, and up to 10 nearby soldiers are healed.
* **Royal Dynasty Blessing** (click inside a kingdom): crowns a ruler if there's none, gives the king *wise*, *genius*, *veteran*, *tough* and *fire proof* and royal gear, blesses up to 6 royal guards and adds 50 gold to the capital.
* **Deploy Mercenary Company** (click land): 8 *veteran*, *agile* soldiers of the nearest kingdom's species, with a steel weapon if they came empty-handed.

### Flamewardens (since 1.2)
a kingdom that keeps losing people and cities to fire, fire elementals or demons (each person lost counts 1, each badly burning city 5, fading over a few decades; past `FlamewardenGriefThreshold`, 15) trains Flamewardens, announced once: every few seconds `FlamewardensPerCheck` (2) of its warriors fighting near the flames or on infernal land become fire-proof (the game's own trait). when the fire is long gone they stand down and lose it again (babies who inherited it the game's way keep it). a kingdom whose city burned also hunts fire creatures with vengeance for `VengeanceYears` (12): its people deal `VengeanceDamageBonus` (30%) extra damage to fire elementals and demons. both show up on WorldBox TV and in the Hall of Legends.

## windows & keys

* **War Room** (**Suite: Windows → GrandWarfare: War Room** with SuiteHub, or `F10`) with four tabs:
  * **Warfare:** live counts (wars, pacts, volleys, ships sunk, attrition ticks, blockades), switches for each system and Flamewardens, **Forge Next Defense Pact**.
  * **Intel & Spies:** espionage switches, **Instant Covert Operation**, active operations and the intelligence log.
  * **Geopolitics:** the trade switch, **Manual Trade Pulse**, every kingdom's government and specialty with Gov/Spec buttons, recent shipments.
  * **Powers:** Armory Blessing, Anoint War Hero, Royal Dynasty Blessing, Deploy Mercenary Company, Dispatch Spy (origin, then target) and Forge Defense Pact (click a kingdom). each arms for the next map click.
* the key is `WarRoomKey`.

## suite bar buttons (with SuiteHub)

* **Suite: Powers:** Armory Blessing, Anoint War Hero, Royal Dynasty Blessing, Deploy Mercenary Company, Dispatch Covert Spy (2-click).
* **Suite: Rules → Warfare, Espionage & Alliance Trade:** one switch for naval combat, bombardment, blockades, supply, pacts, espionage and trade together. it shows as on while any of the seven is on (Flamewardens aren't part of it).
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
| `EnableNavalBlockades` | on | enemy ships starve port garrisons (checked every `SupplyCheckInterval`) |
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
| `EnableFlamewardens` | on | kingdoms hurt by fire train fire-proof Flamewardens and take vengeance |
| `FlamewardenGriefThreshold` | 15 | losses to fire before a kingdom trains Flamewardens (5–500) |
| `FlamewardensPerCheck` | 2 | warriors trained per check (1–20) |
| `VengeanceYears` | 12 | years of vengeance after a city burned; 0 = off (0–200) |
| `VengeanceDamageBonus` | 0.3 | extra damage against fire elementals and demons meanwhile (0–3) |
| `WarRoomKey` | `F10` | opens the War Room (`None`: no key) |

## what's saved where

* **settings:** `grandwarfare_config.json` in `mods_config/DEV_3HZ_WORLDBOX_GRANDWARFARE/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_GRANDWARFARE\`). a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** what the game itself keeps (traits on units, including this mod's own *Covert Agent* `suite_spy` and *Spymaster* `suite_counter_intel`, shipped resources, wars), and since 1.2 the **defense pacts**, in the map's custom data (`grandwarfare.pacts`). a new world starts with none; pacts of kingdoms that are gone are dropped when you save.
* **not saved:** spy missions in progress, war-cause notes, Flamewarden grief and vengeance, and governments or specialties you changed by hand start over when you load a world. governments and specialties are picked the same way again, so unchanged ones come back as they were.
* **a save with spies, loaded without GrandWarfare:** it loads. the game drops trait ids it doesn't know while loading a unit (no error), so those units simply lose *Covert Agent* / *Spymaster*; save again and they're gone for good. checked in Balance Lab.

## new in 1.2

* the War Room's **Powers** tab: the four divine interventions, the 2-click spy and the pact forge work without SuiteHub.
* blockades no longer depend on supply attrition.
* defense pacts are kept in the save; Forge Defense Pact picks sensible partners instead of always the top two.
* Research Hub does something on its own.
* the bundle switch on SuiteHub's Rules bar shows as on while any of its seven systems is.
* Flamewardens (above).
* waits for a world to finish loading before its periodic ticks.
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_GRANDWARFARE/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own: every power is on the War Room's Powers tab.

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
* `MapBox.finishMakingWorld` (postfix, reads the loaded world's pacts back)
* `SaveManager.currentWorldToSavedMap` (prefix, writes the pacts into the map's custom data)
* `DiplomacyManager.startWar` (postfix, defense pacts)
* `Actor.die`, `Actor.newKillAction`, `Actor.getHit` (Flamewardens: losses to fire, vengeance damage)

also adds the opinions `suite_government_diplomacy` and `suite_espionage_scandal` and the traits `suite_spy` and `suite_counter_intel`.

public methods on `GrandWarfare.Main.Instance`: `GetState(key)` (`naval`, `coastal`, `blockades`, `supply`, `pacts`, `espionage`, `auto_espionage`, `espionage_chaotic`, `geopolitics`, `flamewardens`, `warfare_suite`), `ArmoryBlessingAtTile`, `AnointWarHeroAtTile`, `BlessKingAndDynastyAtTile`, `DeployMercenariesAtTile`, `SelectSpyKingdomAtTile`, `DispatchSpyNow`, `GetWarCause(warId)`, `FormTopDefensePact` (the next pact, see above), `ForgeDefensePactAtTile`, `ToggleWarfareAndIntelBundle` and one `Toggle…` per system, `ToggleHud`. static: `Main.DefensePacts`, `GeopoliticsAndTradeSystem.GetGovernmentIndex / GetSpecialtyIndex / SetGovernmentIndex`.

## known limitations

* a pact can't be broken by hand; it ends when one of the kingdoms falls.
* a click on a War Room power also does whatever the game does with a left click there (selecting a unit, say).
* the naval, supply and spy counters in the War Room count this session only.
