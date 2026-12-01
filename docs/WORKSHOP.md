# publishing the suite on the steam workshop

every mod in the suite can go on the Workshop as its own item. NeoModLoader (NML) has an uploader built into the game, so there's nothing extra to install. this page walks through it once, from a clean folder to a finished Workshop page, and then how to update later.

each mod runs on its own (checked one at a time in the game, see [the table below](#each-mod-on-its-own)), so subscribers can pick just the ones they want. the only thing every item needs is NeoModLoader itself.

## before the first upload

you need:

* WorldBox on Steam with **Experimental Mode** on (game settings), and NeoModLoader installed. WorldBox Studio sets that up, or subscribe to [NeoModLoader on the Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3080294469).
* the suite mods installed in the game's `Mods` folder, at the version you want to publish. WorldBox Studio's **Update suite mods** does that (it only replaces the mod's own files and keeps the Workshop id NML writes into `mod.json`).
* to have accepted the Steam Workshop agreement at least once (Steam opens it for you the first time if you haven't).

### make sure no personal files go up

NML's uploader publishes the folder the mod was loaded from, as it is. since 1.2 the mods keep your settings and chronicles in WorldBox's data folder instead (`<WorldBox data>/mods_config/<mod id>/`), and on their first start they move the old copies out of the mod folder into a `.pre-1.2` folder, which NML's uploader skips. so:

1. start WorldBox once with the new version and quit. every mod moves its old files out.
2. check what would go up:

   ```bash
   python scripts/workshop_stage.py check "C:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods/CoreScale"
   ```

   pass as many mod folders as you like. `[ok]` means only the mod's own files would be published. if it lists `*_config.json`, `chronicles/` or `portal_queue.json`, that mod hasn't started since the update yet (start the game once more), or move those files somewhere else by hand.

`python scripts/workshop_stage.py stage <some folder>` builds the clean upload folders from the repo, if you want to see exactly what an item will contain, and runs the same checks (title and description length, tags, preview image). it never touches the game.

the preview Steam shows is the mod's `preview.png` (512×512; `mod.json`'s `iconPath`). Steam takes PNG, JPG or GIF under 1 MB, and NML draws a small authorship badge on one corner.

## uploading a mod (the first time)

1. start WorldBox through Steam (Steam has to be running, or NML can't upload).
2. in a world, on the first tab of the bottom power bar, click the **NeoModLoader** button (NML's icon). the **Manage Mods** window opens.
3. find the mod in the list and **click its icon 8 times quickly**, then wait about 3 seconds. that's NML's hidden way in: the **Steam Workshop** window opens with **Upload**, **Update**, **View Workshop** and **Back**.
4. click **Upload**. the upload window shows:
   * a text box at the top: the **Workshop title**. it starts as the mod's name; something like `CoreScale (WorldBox Suite)` is easier to find. (don't type a number here: on an upload a number means "update this item".)
   * the mod's icon, name, author, version and description, as `mod.json` has them.
   * **Category Tags**: already ticked from `mod.json` (`tags`). click one to switch it.
   * **Change log** (optional): `first release` is fine.
5. click the red **Upload Mod** button. NML opens **AI Disclosure & Preview** first: answer it truthfully (Steam requires accurate disclosure, and NML adds a matching tag, badge and short note to the page), pick the badge corner and style, **Continue**, and confirm.
6. the upload window shows progress. when it's done, NML writes the new item's id into the mod's `mod.json` (`"steam_id"`). if Steam wants the Workshop agreement accepted, it opens that page; accept it and the item goes live.

do the others the same way. each one is a separate item.

## finishing the workshop page

open the item (**View Workshop** in the same NML window, or your Workshop files in Steam) and:

* **Required items** (*Add/Remove Required Items* on the right): add **NeoModLoader** (`3080294469`). Steam then asks subscribers to subscribe to NML too. no suite mod needs another suite mod, so that's the only one.
* **Visibility**: set it under *Visibility* on the right. hidden or friends-only is a good way to check the page first; public when you're happy.
* **Description** (*Edit title & description*): NML writes "<name> Uploaded by NeoModLoader", the `mod.json` description, its authorship note and its own link. replace it with a proper page (the "what to say" column below is a start: what it does, its hotkey, what it pairs well with, a link to the repo and the other items). NML keeps your text when you update later; it only swaps its authorship note.
* **Images**: *Add/edit images & videos* takes screenshots (`docs/screenshots/` has a few).
* **Tags**: NML adds `Mod`, its authorship tag, and the categories from step 4.

when all of them are up, a Steam **collection** called *WorldBox Suite* holding every item (with NML) gives people one place to subscribe to the lot.

then write the Workshop ids into the repo, so every copy of the next release (from the app, a zip or the Workshop) knows its item:

```bash
python scripts/workshop_stage.py harvest-ids "C:/Program Files (x86)/Steam/steamapps/common/worldbox/Mods"
```

it copies each `steam_id` NML wrote into the installed `mod.json` into the repo's `mod.json`. commit that. (WorldBox Studio ignores `steam_id`, `tags` and the disclosure fields when it decides whether a mod needs updating, and keeps them when it updates, so they never get lost.)

## updating later

1. install the new version into `Mods` (WorldBox Studio's **Update suite mods**), start the game once, quit, and run the `check` above.
2. start WorldBox, **Manage Mods**, click the mod's icon 8 times, wait.
3. click **Update**. NML asks **Do you want to change anything?**
   * **No**: it reminds you to change the AI disclosure if that changed. **Update** uploads the new files right away, with the item's existing page text.
   * **Yes**: the upload window opens again (the top box shows the name; NML uses the saved id), so you can change tags, the disclosure or add a change log, then **Update Mod**. an update never changes the page's title or text.
4. Steam pushes the new version to subscribers by itself.

if a mod says **New Upload** although it's already on the Workshop (its `mod.json` lost the id), click **Update**, then **Enter ID**, and type the item's number into the top box.

## upload order

start with the mods that are easiest to enjoy on their own, so early subscribers get a good first impression, and finish with SuiteHub, whose page can then link everything else:

1. **CoreScale**: giant maps and hyper speed help any world.
2. **VisualPolish**
3. **EraChronicle**
4. **WorldRelics**
5. **LivingWorld**
6. **GrandWarfare**
7. **ApexFactions**
8. **LinkedContinents**
9. **CoopHost**
10. **ModernAge** (the expansion: say clearly that it brings guns, tanks and jets)
11. **SuiteHub** last
12. the *WorldBox Suite* collection

## each mod on its own

every mod was loaded by itself (just it and NeoModLoader), ran a fresh world for a minute at speed with its panels open, and logged no errors. no mod declares a dependency in `mod.json`; the ones that talk to each other look each other up at runtime and skip what isn't there.

| mod | works alone | pairs well with | what the page should say |
|---|---|---|---|
| **CoreScale** (`F8`) | yes | everything, especially LivingWorld and ApexFactions on big maps | giant map sizes, hyper speed, performance safety and the Population Guard. a good base for any long world. |
| **VisualPolish** (`F9`, `F6`, `Alt+T`) | yes | EraChronicle and LivingWorld (more for WorldBox TV to show) | lighting, borders, colors, photo mode, WorldBox TV. purely visual; safe to add or remove any time. |
| **EraChronicle** (`F7`) | yes | ApexFactions (dragon bonds), LivingWorld (climate eras), WorldBox Studio (charts the chronicle) | kingdom eras and the Hall of Legends, one chronicle per world. chronicles are kept in WorldBox's data folder, so they survive updates. |
| **WorldRelics** (`Alt+R`) | yes | GrandWarfare | highways, bridges, citadels, walls, dense cities, ruins and tectonic events. |
| **LivingWorld** (`Alt+L`) | yes | CoreScale, EraChronicle, VisualPolish | climate eras, land and sea reclamation, new islands; stored in the save. |
| **GrandWarfare** (`F10`) | yes | ApexFactions (spies avoid Wardens), ModernAge (governments) | governments, trade, espionage, naval combat, supply lines, defense pacts. |
| **ApexFactions** (`Alt+A`) | yes | GrandWarfare, EraChronicle, CoreScale (keeps big creature kingdoms in check) | Wardens, living kingdoms for almost every creature, dragon protectors. |
| **LinkedContinents** (`F11`) | yes, but it needs two or more saved worlds to link | GrandWarfare (fleets) | links separate worlds across ocean edges; expeditions wait in a queue kept in WorldBox's data folder. |
| **CoopHost** (`Alt+C`) | yes | anything (guests see whatever the host runs) | co-op god mode in a browser over LAN, Tailscale or playit.gg, with a join PIN. the host needs the mod; guests only a browser. |
| **ModernAge** (`Alt+M`) | yes, but its governments and trade come from GrandWarfare | GrandWarfare (needed for the government systems), CoreScale | the opt-in modern warfare expansion: 3 tech tiers, vehicles, radar and SAMs. not for medieval-only worlds. |
| **SuiteHub** (`F2`–`F5`) | yes, as a war monitor and world builder; most of its buttons drive the other mods | all of them | the suite's bottom-bar tabs. alone it gives the War Ticker, War & Diplomacy Monitor, Battle Radar and Multi-Continent World Builder; buttons for mods you don't have just say so. |

## if someone has the same mod from the app and the workshop

(this includes you: there's no need to subscribe to your own items. if you do, Steam downloads a second copy that NML skips while the `Mods` copy is there.)

NML loads the first copy of a mod it finds and skips the rest, and it looks in the game's `Mods` folder before the Workshop. so a copy WorldBox Studio installed wins over a Workshop subscription. WorldBox Studio shows both copies and where each one comes from, never writes into Steam's Workshop folders, and never installs a `Mods` copy of a mod you only have from the Workshop. settings and chronicles live in WorldBox's data folder under the mod's id, so they're the same whichever copy loads.
