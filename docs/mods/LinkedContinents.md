# LinkedContinents

**core pack · works on its own · window: Suite: Windows tab or `F11`**

LinkedContinents lets separate WorldBox saves act like neighbouring continents. soldiers who sail off one edge of a world (or a band you send on purpose) are written into a shared queue and land on the opposite coast of another world the next time you open it. it's a way to have an "across the sea" without one enormous map: each world stays its own size, and only the travellers move between them.

## what it does

### manual expeditions
**Send Manual Expedition** takes up to 12 soldiers from the strongest kingdom (never kings, city leaders, army captains or favorites), removes them from this world and queues them for the target world.

### automatic ocean portals (off by default)
with **Auto Ocean Portals** on *and* a target world set, every `ScanIntervalSeconds` (4 s) the mod looks at kingdom boats with passengers within `EdgeBandTiles` (6) of the outbound edge (`OutboundEdge`, East by default). each one leaves this world, boat and passengers removed, and its passengers are queued. a boat carrying a king, city leader, army captain or favorite never leaves.

### arrivals
* when you open a world, fleets queued for it (by world name) land on the coast **opposite** the edge they left from: the mod scans inward from that edge for the first solid ground.
* a fleet queued with no target name lands in whichever world you open next.
* arrivals are respawned as new units of the same species (humans if the species doesn't exist there) with their name and traits. if a kingdom with the same name exists in the arrival world, they join it.
* with `AutoReceiveOnLoad` on (default) this happens on its own; **Receive Waiting Fleets** does it by hand.

### safe queue
* the queue (`portal_queue.json`) is the only copy of everyone in transit. it's written to a temp file and swapped in, so quitting mid-write can't leave half a queue.
* a queue file that can't be read is set aside as `portal_queue.corrupt-<time>.json` instead of being overwritten.
* at most 200 fleets wait in the queue; beyond that the oldest are dropped.

## windows & keys

the **Ocean Portal window** opens from **Suite: Windows → LinkedContinents: Portal** (with SuiteHub), or with `F11` if you like keys (`PortalHudKey`; `None` turns it off): the current world's name, fleets sent / landed / waiting, a text box for the **target world name**, the outbound edge (click to cycle East / West / North / South), Auto Ocean Portals, **Send Manual Expedition** and **Receive Waiting Fleets**.

## suite bar buttons (with SuiteHub)

* **Suite: Powers → Dispatch Ocean Expedition**: the same as Send Manual Expedition.
* **Suite: Windows → LinkedContinents: Portal** opens the window.

## settings

in `linked_continents_config.json` and WorldBox Studio's settings editor.

| setting | default | range | what it does |
|---|---|---|---|
| `AutoEdgeTransfers` | off | | boats reaching the outbound edge leave for the target world (needs a target) |
| `AutoReceiveOnLoad` | on | | land waiting fleets when a world is open |
| `EdgeBandTiles` | 6 | 2 or more | how close to the edge a boat must sail |
| `ScanIntervalSeconds` | 4.0 | | seconds between edge checks |
| `OutboundEdge` | East | East, West, North, South | which edge leads to the target world |
| `LinkedTargetWorld` | (empty) | | exact name of the destination world |
| `PortalHudKey` | `F11` | | opens the window (`None`: no key) |
| `ConfigVersion` | | | internal, used to migrate old config files |

## what's saved where

* **settings:** `linked_continents_config.json` in `mods_config/DEV_3HZ_WORLDBOX_LINKEDCONTINENTS/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_LINKEDCONTINENTS\`).
* **units in transit:** `portal_queue.json` in the same folder (species, name, traits, level and health of each traveller, the kingdom name, source and target world, arrival edge). it's the only copy of everyone in transit, which is why it had to leave the mod folder: a Workshop update replaces the mod folder. the first 1.2 start copies the old queue over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **in your world save:** nothing of its own; arrivals are ordinary units once they land.

## new in 1.2

* travellers arrive with the level and health they left with (up to the most their species can reach).
* settings and the portal queue moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_LINKEDCONTINENTS/` (see above).
* waits for a world to finish loading before its periodic ticks.
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **SuiteHub:** the Dispatch Ocean Expedition button. SuiteHub's Multi-Continent World Builder is a different thing (several continents on one map), but its worlds make good portal targets too.
* WorldBox Studio's **world stitcher** goes the other way: it merges separate worlds into one map.

## compatibility

* no Harmony patches, so it doesn't clash with other mods' code. it does remove and spawn units, so mods that track specific units (by id) will see travellers as new units on arrival.

## for modders

no Harmony patches.

public methods on `LinkedContinents.Main.Instance`: `GetState("auto")`, `ToggleAutoTransfers`, `SendExpeditionNow`, `ReceiveFleetsNow`, `ToggleHud`.

the queue is a JSON list of packets: `Id`, `SourceWorld`, `TargetWorld`, `KingdomName`, `ArrivalEdge` (0 East, 1 West, 2 North, 3 South), `TimestampUtc`, `Units[]` (`SpeciesId`, `Name`, `Traits[]`, `Level`, `Health`).

## known limitations

* worlds are matched **by name**. two saves with the same name are the same destination, and renaming a world changes where its fleets go.
* travellers keep their species, name, traits, level and health, but not their items, family or memories.
* units that leave are really removed from the source world. a target name that's never opened keeps them in the queue (and past 200 waiting fleets the oldest are lost).
* it's one queue shared by all your worlds on this PC; it doesn't sync between computers.
