# ApexFactions

**core pack · works on its own · window: Suite: Windows tab or `Alt+A`**

ApexFactions is about who gets to have a kingdom, and how they behave once they do. it adds the **Warden**, a sentinel species of rare, very strong peacekeepers who never start wars but come down hard on whoever attacks them. it lets **30 kinds of animals** wake up and found real kingdoms, each with its own temperament. it lets almost **every other creature** (demons, mages, cold ones, ghosts, skeletons, angels, fairies, bandits, aliens, insects and more) found one too. and it adds **dragon protectors**: a wild dragon that lives peacefully near a kingdom long enough adopts it as its own.

## what it does

### Wardens and the Sleeping Giant doctrine
* the **Warden** is its own species (a clone of humans with its own name, golden color, stats tuned so one Warden can hold off about 30 ordinary fighters, and its own animated sprites for citizens, warriors and leaders).
* drop a colony of 10 Wardens with **Spawn Warden Settlers** (ApexFactions window, at the camera center) or the **Drop Sentinel Wardens** brush on SuiteHub's power bar. on unclaimed buildable land they found a Warden kingdom right away. **Anoint Existing Empire** turns the biggest non-Warden kingdom into Wardens' doctrine instead.
* **Wardens never declare wars.** (rebellions, spite, Whisper of War and inspire still happen; those aren't declarations.)
* **attack them and the Sleeping Giant wakes:** the Wardens refuse peace until the aggressor has shrunk to a share of the population it had when the war started, then call a merciful ceasefire. three strikes per aggressor: the 1st time down to `MercyThresholdPercent` (15%), the 2nd time 5%, from the 3rd time no mercy. at least `MinSurvivorsFloor` (4) people are always left.
* **tradition lock:** wandering Wardens don't move into other species' cities or join their kingdoms, and a Warden kingdom always crowns a Warden if one is alive.

### anti-alien coalition
* while an alien kingdom is active, every other kingdom gets +85 opinion of each other and doesn't start petty wars among themselves (rebellions and the like still happen).
* units that kill aliens or UFOs become *fire proof*, their city salvages mythril and adamantine, and after 3 kills a unit reverse-engineers a salvaged **Alien Blaster**.

### animal kingdoms (the 30 animals)
* **auto-founding:** every 4 seconds, when `ClusterSizeToFound` (10) wild animals of an allowed species gather within `ClusterRadiusTiles` (18) on unclaimed land, they become sapient and found a kingdom.
* the 30 species: penguin, snake, raccoon, fox, wolf, bear, hyena, crocodile, rhino, buffalo, monkey, cat, dog, capybara, turtle, armadillo, crab, seal, frog, scorpion, rat, rabbit, sheep, cow, alpaca, goat, chicken, ostrich, unicorn, piranha.
* **founding presets:** *All Eligible* (all 30), *Apex & Smart* (apex predators, clever mammals, penguins, snakes and unicorns), or *Custom* (per-species switches in the Species Manager).
* **personalities:** each species has an archetype, a diplomatic opinion modifier, birth traits and culture traits. some never start wars. penguins have the **Tux Pact** that shields them from casual AI wars. raccoons and foxes **raid** rival cities' stockpiles and pickpocket nearby units every ~27 seconds. snakes follow the **Snake Doctrine**: *Serpent's Guile* (−25 opinion, they backstab weaker or distracted allies) or *Peaceful Ambush* (defensive isolationists).
* **Wolfkin:** **Spawn Wolfkin Settlers** drops 12 sapient Wolfkin (also a brush on SuiteHub's power bar). **Awaken Wild Wolves** / **Awaken Every Wild Species** make wild subspecies sapient on the spot.

### feral pack domains
every 10 seconds, wild packs of at least `MinPackSizeForDomain` (5) within `FeralDomainRadiusTiles` (26) get an **Alpha** and a named hunting ground ("Land of the Wolves"), listed in the panel with Go buttons.

### living kingdoms (every other creature)
* the mod looks through every creature the game has at startup and lets each one that can have a species of its own found or serve a kingdom. that's demons, evil and white mages, necromancers, druids, plague doctors, cold ones, snowmen, fairies, angels, ghosts, skeletons (and fire skulls), bandits, aliens, insects, Greg, the odd little folk and more. each has its own switch, all on by default.
* **packs:** `CreatureClusterSize` (8) of one kind gathered on free land found a kingdom.
* **solitary ascension:** a lone mage, necromancer, druid or plague doctor who is `SolitaryAscensionAgeYears` (25) years old or has `SolitaryAscensionKills` (6) kills founds a realm with `SolitaryFollowers` (4) followers.
* **ascended orders:** those lone-founded realms usually stay orders and covens: their births slow from 80% of `AscendedRealmMaxPopulation` (600) of their own kind and stop there. but each ascension has an `AscendedLegendaryChance` (10%) of being a **Legendary Ascension** with no cap at all, announced to the world.
* **fire elementals** can't become sapient in the game, so they serve demon kingdoms instead (*Infernal Bond*) and live under those cities' limits.
* **kin muster:** wild kin near a creature or animal city join it while it has free housing, so they breed under its population limit instead of without one.
* `MaxLivingKingdoms` (40) creature kingdoms at most, and a wild horde bigger than `MaxAwakenHorde` (600) isn't awakened at all (a 22k ghost horde once became 13 realms in a year).
* creatures get light personalities too (demons are *Infernal Legion* conquerors at −30 opinion, and so on).
* left out on purpose: boats, zombies/mush/tumor units, creatures the game can't build cities for (pumpkins, biomass, assimilators) and beings without a species (dragons, UFOs, crabzilla, ants, worms…).
* fix included: creature citizens that can't hold items are kept out of the blacksmith job, which used to throw errors as soon as a creature city had spare resources.

### dragon protectors
* a wild dragon that rests (asleep or idle) within `BondRadiusTiles` (30) of a kingdom's cities spares that kingdom while it "courts" it. after `BondAfterYears` (5) peaceful years it **bonds**: it joins the kingdom, never burns its land or buildings, and hunts enemies that come within `DefendRadiusTiles` (24) of its cities.
* with `RaidEnemyCities` on, a protector with nothing to defend flies off to burn the nearest city of a kingdom its kingdom is at war with.
* other kingdoms think twice about crossing a kingdom with a dragon (+`ProtectorOpinionBonus` opinion).
* attack a courting dragon and it holds a 10-year grudge against that kingdom.
* when a protector falls, its kingdom mourns (a message, and a Hall of Legends line with EraChronicle).
* **Bless the Dragons** (ApexFactions window) bonds every wild dragon with the kingdom of its nearest city right away; **Bless Dragon** on SuiteHub's power bar does it for the dragon nearest your click.

## windows & keys

the **ApexFactions window** opens from **Suite: Windows → ApexFactions: Species** (with SuiteHub), or with `Alt+A` if you like keys (`PanelKey`; `None` turns it off). it has three tabs:
* **Wardens & Rules:** Warden doctrine and anti-alien switches, the mercy slider (0–50%), Spawn Warden Settlers, Anoint Existing Empire, active retaliations with their strike number, feral domains with Go buttons, wild-realm buttons (auto-founding, snake mode, Wolfkin, awaken).
* **Species Manager:** founding preset, cluster size (4–25), snake doctrine, the living animal kingdoms on the map, and a switch for each of the 30 species (hover for its archetype and diplomacy).
* **Living Kingdoms:** creature kingdom count, the ascended-order cap, switches for living kingdoms, kin muster and solitary ascension, pack size (3–25), **Awaken Every Creature**, a switch per creature, and the dragon protector section.

up to 1.1 the panel was on `F12`, which is also Steam's screenshot key. since 1.2 it's `Alt+A`: a letter or number key in `PanelKey` is pressed with `Alt`, an F key on its own. an older settings file that still says `F12` moves to the new default; any other key you picked is kept.

## suite bar buttons (with SuiteHub)

* **Suite: Powers:** Drop Sentinel Wardens (brush), Drop Wolfkin Settlers (brush), Bless Dragon (brush), Awaken All Wild Animals.
* **Suite: Windows → ApexFactions: Species** opens the window.
* **Suite: Rules:** Auto Animal Kingdoms, Living Kingdoms.
* SuiteHub's War & Diplomacy Monitor and War Ticker show ApexFactions' war causes (Warden retaliations, species doctrines).

## settings

two files: `apexfactions_config.json` (everything except dragons) and `apexfactions_dragons_config.json`. both are in WorldBox Studio's settings editor, including every species and creature switch. values outside a range are pulled back when the file loads.

| setting | default | range | what it does |
|---|---|---|---|
| `EnableWardenDoctrine` | on | | Wardens never declare war and retaliate when attacked |
| `EnableAlienCountermeasures` | on | | anti-alien coalition and xeno salvage |
| `MercyThresholdPercent` | 15 | 0–50 | 1st-strike ceasefire point, % of the aggressor's population at war start |
| `MinSurvivorsFloor` | 4 | | fewest people a retaliation leaves |
| `AutoFoundAnimalKingdoms` | on | | wild animal packs found kingdoms |
| `ClusterSizeToFound` | 10 | 4–25 | animals needed to found one |
| `ClusterRadiusTiles` | 18 | 8–40 | how close together they must be |
| `AnimalFoundingPreset` | AllEligible | AllEligible, ApexAndSmart, Custom | which animals may found |
| `DeceitfulSnakesMode` | on | | on = Serpent's Guile, off = Peaceful Ambush |
| `SpeciesAllowed` | all on | | per-animal switches (used by Custom) |
| `EnableFeralDomains` | on | | Alphas and named hunting grounds |
| `MinPackSizeForDomain` | 5 | 3 or more | pack size for a domain |
| `FeralDomainRadiusTiles` | 26 | | domain size |
| `EnableLivingKingdoms` | on | | creatures found kingdoms |
| `CreatureClusterSize` | 8 | 3–25 | creatures needed to found one |
| `SolitaryAscension` | on | | lone mages, necromancers, druids, plague doctors found realms |
| `SolitaryAscensionAgeYears` | 25 | 1–300 | age that qualifies |
| `SolitaryAscensionKills` | 6 | 1–200 | or kills that qualify |
| `SolitaryFollowers` | 4 | 0–12 | followers they found with |
| `KinMuster` | on | | wild kin join nearby creature cities with room |
| `MaxLivingKingdoms` | 40 | 5–200 | most creature kingdoms at once |
| `MaxAwakenHorde` | 600 | 50–20,000 | a wild subspecies bigger than this isn't awakened |
| `AscendedRealmMaxPopulation` | 600 | 0–5,000 | soft cap for lone-founded realms (0 = no cap) |
| `AscendedLegendaryChance` | 0.1 | 0–1 | chance an ascension is legendary (no cap) |
| `CreatureAllowed` | all on | | per-creature switches |
| `EnableWhiteMageOrder` | on | | white mages answer cities threatened by fire elementals and demons |
| `WhiteMageThreat` | 16 | 2–500 | fire elementals and demons around a city (8 burning tiles count as one) before they answer |
| `WhiteMageBandSize` | 3 | 1–12 | white mages in one band |
| `WhiteMageMaxServing` | 9 | 1–200 | most serving at once in the world |
| `WhiteMageKingdomCooldownYears` | 50 | 0–1,000 | years before the same kingdom is helped again |
| `WhiteMageWorldCooldownYears` | 20 | 0–500 | years between any two bands |
| `PanelKey` | `A` | | opens the panel (with Alt; an F key works on its own) |
| `EnableDragonProtectors` | on | | dragons can bond (turning it off frees every protector) |
| `BondAfterYears` | 5 | 1–300 | peaceful years before a dragon bonds |
| `BondRadiusTiles` | 30 | 10–80 | how near a city counts as "near" |
| `MaxProtectorsPerKingdom` | 1 | 1–5 | dragons per kingdom |
| `DefendRadiusTiles` | 24 | 8–60 | enemies this close to its cities draw the dragon |
| `RaidEnemyCities` | off | | protectors also raid enemy cities |
| `ProtectorOpinionBonus` | 20 | 0–100 | how much more others respect a dragon's kingdom |

## what's saved where

* **settings:** `apexfactions_config.json` and `apexfactions_dragons_config.json` in `mods_config/DEV_3HZ_WORLDBOX_APEXFACTIONS/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_APEXFACTIONS\`). a Workshop update or reinstall never touches them. up to 1.1 they lived in the mod folder; the first 1.2 start copies them over (checked byte for byte) and keeps the originals in the mod folder's `.pre-1.2` folder.
* **in your world save:** Warden units and kingdoms, creature and animal kingdoms, a dragon's bond (`apex_protector_of` in the dragon's own data, so a world saved with a bond loads fine without the mod and picks the bond back up with it), and the Legendary Ascension mark on a subspecies.
* **not saved:** Warden grudge strikes and active retaliations, feral domains, courtships and dragon grudges start over when a world loads.

## new in 1.2

* **the Order of White Mages:** when fire elementals and demons seriously threaten a city (`WhiteMageThreat`, 16 of them around it, every 8 burning tiles in it counting as one more), a band of `WhiteMageBandSize` (3) white mages appears at the edge of town and hunts them. they're not warded against fire, so a band can lose to a big horde. one band at a time, at most `WhiteMageMaxServing` (9) serving, `WhiteMageKingdomCooldownYears` (50) before the same kingdom is helped again and `WhiteMageWorldCooldownYears` (20) between any two bands. they're wild white mages, so one who slays enough may ascend and found a white mage realm under the usual Living Kingdoms rules. on WorldBox TV and in the Hall of Legends. `EnableWhiteMageOrder` turns it off.
* the panel moved from `F12` to `Alt+A` (see above). the unused `ShowFeralDomainRings` setting is gone (feral domains themselves are unchanged).
* waits for a world to finish loading before its periodic ticks (it could throw on a half-loaded world).
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_APEXFACTIONS/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **SuiteHub:** the power-bar brushes (Wardens and Wolfkin where you click, Bless Dragon for one dragon), the two Rules switches, war causes in the War Monitor.
* **CoreScale:** carrying capacity and the population guard bring a huge wild horde down below `MaxAwakenHorde` so it can found kingdoms instead of becoming 13 realms at once; the ascended-order cap stacks with carrying capacity.
* **EraChronicle:** dragon bonds, fallen protectors and Legendary Ascensions go into the Hall of Legends.
* **VisualPolish:** a Legendary Ascension is a WorldBox TV shot; TV also captions creature kingdoms as they rise.
* **GrandWarfare:** a spy caught by a Warden kingdom always triggers a Warden retaliation. Warden kingdoms lean toward the Armory State specialty.

## compatibility

* **a world with Wardens or creature kingdoms expects ApexFactions to be on when it loads.** WorldBox Studio's Save Slots can check a world and tell you which mod it needs.
* ApexFactions decides whether wars may start (`DiplomacyManager.startWar`), whether a war may end in peace (`WarManager.endWar`), and whether some units may have babies (`BabyMaker`). other mods that change war declarations or births in the same places will stack with it, and the strictest rule wins.
* the "Force Peace" button in SuiteHub's War Monitor can't end a Warden retaliation war before its mercy point (the monitor tells you so).

## for modders

Harmony patches:

* `DiplomacyManager.startWar`: prefixes from the Warden doctrine, species doctrines and the alien coalition (each can cancel a declaration), postfix from the Warden doctrine (starts a retaliation)
* `WarManager.endWar` (prefix, holds off peace in a retaliation war)
* `Actor.joinCity`, `Actor.setKingdom` (prefix, can refuse: Warden tradition lock), `Kingdom.setKing` (prefix, Warden kingdoms crown Wardens)
* `Actor.newKillAction` (postfix, xeno salvage)
* `Actor.calculateMainSprite` (postfix, Warden sprites only)
* `Actor.canProduceBabies` (postfix), `BabyMaker.makeBabiesViaSexual`, `makeBabyFromPregnancy`, `makeBabyViaParthenogenesis`, `startSoulborneBirth`, `startMiracleBirth`, `spawnBabyFromSpore` (prefix), `Subspecies.hasReachedPopulationLimit` (postfix), all for the ascended-order cap and all only turn "yes" into "no"
* `ItemCrafting.craftItem` (prefix, creature crafting fix)
* `BuildOrder.getBuildingAsset` (prefix, gives an awakened species' city an architecture to build with if it has none)
* `Dragon.getIgnoredKingdom`, `Dragon.hasTarget`, `Dragon.attackTile`, `Dragon.getHit` (dragon protectors)

also hooks `MapBox.on_world_loaded`, adds the `warden` actor asset and several opinions (`suite_penguin_tux_pact`, `suite_species_temperament`, `suite_dragon_protector`, the alien coalition).

public methods on `ApexFactions.Main.Instance`: `GetState(key)` (`wardens`, `auto_kingdoms`, `snake_mode`, `domain_rings`, `alien_defense`, `living_kingdoms`, `dragon_protectors`), `SpawnWardenAtTile`, `SpawnWolfkinAtTile`, `BlessDragonAtTile`, `AwakenWolves`, `AwakenAllAnimals`, `AwakenAllCreatures`, `AnointTopKingdom`, `GetWarCause(warId)`, `ToggleAutoAnimalKingdoms`, `ToggleLivingKingdoms`, `ToggleSnakeMode`, `CycleFoundingPreset`, `ToggleAlienCountermeasures`, `ToggleHud`.

## known limitations

* this is the biggest mod in the pack; you get Wardens, animal kingdoms, creature kingdoms, alien rules and dragons together. most of it can be switched off one piece at a time.
* Warden grudges and active retaliations are forgotten when you reload a world; a Warden war in progress carries on as an ordinary war.
* the 1v30 Warden balance is tuned for vanilla stats; mods that boost other species a lot will shift it.
