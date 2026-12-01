# CoopHost

**core pack · works on its own · hotkey `Alt+C`**

CoopHost turns your game into a small co-op server. a friend opens a web page from your computer in any browser and gets the **Co-Op God Console**: a live map of your world with their own camera, plus brushes to spawn creatures, paint terrain and call down disasters, all happening in your game for real. your game stays in charge (the friend's actions are queued and carried out by your WorldBox), and a join PIN keeps strangers out. it works over your home network, Tailscale or a playit.gg tunnel; nobody else needs WorldBox or the mod.

## what it does

### the server
* a small built-in web server on port `Port` (27777) that needs no admin rights. start and stop it from the `Alt+C` panel, from SuiteHub's power bar, or have it start with the game (`AutoStartServer`).
* the panel shows your **LAN URL** (`http://<your-ip>:27777`) and the **join PIN**. for a friend outside your network, share the port with Tailscale or playit.gg.
* the guest's browser polls a snapshot of the world about 3 times a second: world name, year, paused state, kingdoms, cities, wars, and up to `MaxStreamedUnits` (1,200) sampled units, plus a terrain picture that's resent when the map changes or you paint on it. nothing is prepared while no browser is connected.

### what the guest can do
* **spawn:** humans, elves, orcs, dwarves, wolves, Wolfkin, bears, dragons (up to 12 at a time, by brush size). with ModernAge installed, also light tanks, main tanks, attack helicopters and jets. boats can't be spawned.
* **paint terrain:** grassland, sand, deep ocean, mountains, jungle, permafrost, road / bridge, stone wall (brush radius 1–14).
* **powers:** bless & heal, lightning, meteor, fire, rain.
* **global:** pause / resume the world, world peace (ends all wars), start a war between the two biggest kingdoms (through the game's normal war start, so other mods' war rules apply: ApexFactions can refuse it, GrandWarfare's pacts pull allies in).
* their own camera (pan and zoom in the browser), independent of yours.
* their cursor shows up in your game as a golden crosshair with their name (`ShowGuestCursorInGame`), and the panel keeps a feed of their last 10 actions.

### security
* every request needs the join PIN. a new install gets a random 6-digit PIN; a blank, too-short or non-numeric PIN in the settings file is replaced with a fresh one. **Rotate Join PIN** makes a new one and older sessions have to enter it again.
* after 10 wrong PINs within 5 minutes, joining is refused for everyone for 5 minutes, and the panel says so.
* the PIN is kept out of `Player.log` (people paste that into bug reports).
* the API sends no cross-site headers, so other websites you have open can't use it; names are escaped; at most 16 requests are handled at once; slow or oversized requests are dropped. guest actions are queued and run at most 24 per frame.

## hotkeys & panels

`Alt+C` opens the **CoopHost panel**: status, LAN URL, join PIN, server on/off, **Rotate Join PIN**, guest cursor on/off, **Resend Full Terrain Map** (after big terrain changes) and the recent co-op activity feed. the key isn't configurable.

## suite bar buttons (with SuiteHub)

* **Suite: Rules → Co-Op God Console Host**: starts or stops the server and shows the URL and PIN in a message.
* SuiteHub's `F5` hub has a button that opens `Alt+C`.

## settings

in `coophost_config.json` and WorldBox Studio's settings editor.

| setting | default | range | what it does |
|---|---|---|---|
| `Port` | 27777 | 1024–65535 | port the server listens on |
| `JoinPin` | random 6 digits | 4–12 digits | the PIN guests must enter |
| `AutoStartServer` | off | | start the server when the game starts |
| `ShowGuestCursorInGame` | on | | show the guest's crosshair in your game |
| `MaxStreamedUnits` | 1200 | 200 or more | units sent to the browser per snapshot |

## what's saved where

* **settings:** `coophost_config.json` in `mods_config/DEV_3HZ_WORLDBOX_COOPHOST/`, in WorldBox's data folder next to your saves (on Windows `%USERPROFILE%\AppData\LocalLow\mkarpenko\WorldBox\mods_config\DEV_3HZ_WORLDBOX_COOPHOST\`), including the join PIN. a Workshop update or reinstall never touches it. up to 1.1 it lived in the mod folder; the first 1.2 start copies it over (checked byte for byte) and keeps the original in the mod folder's `.pre-1.2` folder.
* **the console page:** `WebClient/index.html` in the CoopHost mod folder; the server serves it from there.
* **in your world save:** nothing of its own; whatever the guest did is ordinary world changes.

## new in 1.2

* the guest's "start a war" goes through the game's own `DiplomacyManager.startWar`, so ApexFactions' doctrines and truces and GrandWarfare's defense pacts see it (it used to call `WarManager.newWar` directly).
* settings moved out of the mod folder into `mods_config/DEV_3HZ_WORLDBOX_COOPHOST/` (see above).
* on the Steam Workshop it's its own item; it needs only NeoModLoader.

## works alone? / pairs well with

works completely on its own.

* **ModernAge:** the console shows a ModernAge section (tanks, helicopters, jets) when ModernAge is loaded.
* **SuiteHub:** the server switch on the power bar.

## compatibility

* no Harmony patches. it only uses the game's own spawn, terraform and power calls, so other mods' units, kingdoms and tiles show up in the console like any others (units are sent as positions with their kingdom, not sprites).
* another program already using port 27777 stops the server from starting; the panel/message shows the error, and you can pick another `Port`.

## for modders

no Harmony patches.

public methods on `CoopHost.Main.Instance`: `GetState("server")`, `ToggleServer`, `ToggleHud`.

HTTP endpoints live under `/api/*` and all check the PIN; the page itself is served at `/`.

## known limitations

* one guest console at a time is what it's built for; several browsers can connect, but they share one guest cursor and one activity feed.
* the PIN lockout is for everyone, because playit.gg tunnels arrive from one shared address: someone guessing can lock your real friend out for 5 minutes. rotate the PIN if that happens.
* the server speaks plain HTTP. on a LAN or Tailscale that's fine; over the open internet the PIN travels unencrypted.
* turning the server on from SuiteHub's power bar shows the PIN on screen, so mind it if you're streaming.
* the guest's spawn list is fixed (it doesn't list creatures from other mods, except ModernAge's vehicles).
