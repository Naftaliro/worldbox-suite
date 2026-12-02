# CoopHost

**core pack · works on its own in the game, hosted from WorldBox Studio · window: Suite: Windows → CoopHost: Co-op**

CoopHost lets friends play god in your world with you. you host from **WorldBox Studio**'s **Co-op** page; your friends paste your invite code into their Studio and get a live map of your world with every god power the game has (the game's own toolbar tabs, including creatures and powers other mods add). what they do happens in your game for real, as if you'd clicked it, and you decide what each guest may do. they don't need your mods or your world, only WorldBox Studio.

new in 1.2.3: CoopHost was rebuilt. up to 1.2.2 it ran a small web server in the game with a join PIN and a browser page with a dozen hand-picked powers; now the game only talks to Studio on your own PC, and Studio does the hosting, with an encrypted connection.

## how it fits together

* **your game (CoopHost):** opens a link for Studio on `127.0.0.1` only (port `Port`, 27777), so nothing outside your PC can reach the game. Studio proves it's yours with a fresh random token the game writes to `coop_bridge.json` in its data folder every start. while you host, the game sends Studio its map picture (the same pixels it draws zoomed out), kingdom borders, the year, kingdoms, cities, wars, a sample of up to `MaxStreamedUnits` units and where your camera is; and carries out your guests' powers, at most 32 a frame.
* **your Studio (hosting):** listens for guests on its own port (27780 by default), makes the invite code, checks every guest action against what you allowed, sends each guest the world, and keeps a chat and activity feed.
* **your friend's Studio (joining):** connects with the invite code, draws your world and sends their powers, cursor and chat.

## hosting

1. start WorldBox with CoopHost on, then open Studio's **Co-op** page (**Host my world**).
2. pick your name, what new guests may do, and whether friends outside your home network may join (below), then **Start hosting**. Windows may ask to let WorldBox Studio through the firewall: allow it on private networks.
3. **Copy** the invite code and send it to your friends. it's hidden on screen unless you press the eye (handy when streaming). **New code** makes a fresh one: the old code stops working, guests already in stay.
4. the page shows each guest with their color; change what they may do at any time, or remove them.

you can also start and stop hosting from the game: the CoopHost window and SuiteHub's power-bar button ask Studio to do it (the code shows in Studio, never in the game).

### what a guest may do

| level | what it allows |
|---|---|
| **Watch** | sees the world, changes nothing |
| **Build** (default) | every power that doesn't hurt: creatures, terrain, blessings, rain, seeds, buildings... |
| **Everything** | every power, disasters and bombs too, and pausing the world |

a power counts as harmful when its id names a disaster, bomb, curse, plague, fire, acid, lava, a demon, dragon, alien, zombie, eraser and so on (the guest's palette marks them with a red dot). powers that open windows, toggle world laws or select units aren't offered at all: everything a guest can use acts on a tile, like a click of your mouse. each guest may use at most 30 powers a second.

### reaching your friends

the invite code lists every address your friends might reach you on, and their Studio tries them all at once:

* **your home network:** friends on the same Wi-Fi or LAN.
* **Tailscale:** if you and your friends use [Tailscale](https://tailscale.com), it works from anywhere with nothing to set up. the most reliable way over the internet.
* **the internet (opt-in):** **Let friends join over the internet** asks your router to forward the port (UPnP) while you host, and removes the forward when you stop (or after 4 hours, if Studio closes without cleaning up). this needs UPnP on in your router, and doesn't work when your internet provider shares one address between many homes (carrier NAT); Studio says so when that's the case. you can also forward the port (TCP 27780) by hand.

## joining

open Studio's **Co-op** page, **Join a friend**, paste the invite code, pick your name and **Join**.

* **the map:** scroll to zoom, drag with the right mouse button to move. units show in their kingdom's color (wild creatures grey, kings bigger), city names appear as you zoom in, the dashed box is what the host is looking at (**Go to the host's view** jumps there), and other guests' cursors show with their names.
* **powers:** the host's toolbar tabs with the game's own icons. pick one and click (or drag, for powers you can hold) on the map; brush sizes work like in the game. powers you aren't allowed are greyed out.
* **chat** goes to the host and every guest; the host's game shows it in its activity feed too.

## security

* the game's link only listens on `127.0.0.1` and needs the token from your data folder.
* every connection between Studios is encrypted and authenticated (AES-256-GCM, keys derived with HKDF-SHA256 from the invite's 128-bit secret and both sides' fresh random values). someone without the code can't read, change or replay anything, and can't guess their way in: a wrong code fails the first encrypted message and the connection is dropped. there's no PIN and no lockout to trip.
* names are cleaned, messages are size-limited, at most 8 guests at a time, and every guest action is checked on your side before the game sees it.

## windows & keys

the **CoopHost window** opens from **Suite: Windows → CoopHost: Co-op** (with SuiteHub), or with `Alt+C` if you like keys: whether Studio is connected and hosting, the guests and their levels, **Start/Stop hosting** (through Studio), guest cursors on/off and the recent activity (powers used, chat). the key is `PanelKey` (pressed together with Alt; `None` turns it off).

## suite bar buttons (with SuiteHub)

* **Suite: Rules → Co-op (hosted from Studio)**: asks Studio to start or stop hosting.
* **Suite: Windows → CoopHost: Co-op** opens the CoopHost window.

## settings

in `coophost_config.json` and WorldBox Studio's settings editor.

| setting | default | range | what it does |
|---|---|---|---|
| `Port` | 27777 | 1024–65535 | local port Studio talks to the game on (only this PC can reach it) |
| `ShowGuestCursorInGame` | on | | show each guest's cursor and name in your game |
| `PanelKey` | C | | opens the panel together with Alt |
| `MaxStreamedUnits` | 3000 | 200–20000 | units sent to guests a few times a second |

Studio keeps the hosting choices (your name, port, internet, new guests' level) in its own settings.

## what's saved where

* **settings:** `coophost_config.json` in `mods_config/DEV_3HZ_WORLDBOX_COOPHOST/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_COOPHOST\`). 1.2.2's `JoinPin` and `AutoStartServer` are dropped the first time 1.2.3 starts.
* **`coop_bridge.json`** in the same folder: the local port and this session's token, rewritten every start.
* **in your world save:** nothing of its own; whatever guests did is ordinary world changes.

## works alone? / pairs well with

the game side works on its own (any mods' powers show up), but hosting and joining need WorldBox Studio.

* **SuiteHub:** the hosting switch on the power bar.

## compatibility

* no Harmony patches. guest powers go through the game's own power actions (what `PlayerControl.clickedFinal` calls), with the guest's brush size set for that one use and the host's brush put back right after.
* another program on port 27777 stops the local link; the CoopHost window shows the error, and you can pick another `Port`.

## for modders

no Harmony patches.

public methods on `CoopHost.Main.Instance`: `GetState("server")` (hosting), `ToggleServer` (asks Studio), `ToggleHud`.

the local link: frames of a 4-byte little-endian length, a kind byte (1 JSON, 2 deflated map blocks) and the payload. Studio's side is `app/electron/ipc/coopHost.ts`; the guest protocol is in `coopCore.ts`.

## known limitations

* guests see the map picture, units as dots and city names, not the game's sprites and animations.
* a power that needs a held mouse drag in a particular direction (like moving units around) isn't offered.
* the host's PC does the work for everyone: a huge world at 60x is as slow for guests as it is for the host.
