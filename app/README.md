# WorldBox Studio (desktop app)

Electron + React + TypeScript + Vite + Tailwind + Zustand. Catppuccin Mocha, dark only.

```bash
npm install
npm run dev          # the app with live reload
npm test             # vitest
npm run typecheck
npm run build:win    # or build:mac / build:linux, into release/
```

## Layout

- `electron/main.ts` – the window, single-instance lock, navigation lockdown, dialogs
- `electron/preload.ts` – the only API the page gets (`window.electronAPI`); its type is the page's type too
- `electron/ipc/` – one file per area. `*Core.ts` files have no Electron in them and are what the tests cover
  - `updateCore.ts`, `updateController.ts`, `updater.ts`, `winScripts.ts` – updates from this repo's GitHub releases
  - `game.ts`, `gameCore.ts` – Play (through Steam, or the game's program) and "is WorldBox running"
  - `legacy.ts`, `legacyIpc.ts` – finds and cleans up the old PowerShell/Python install
  - `allowedPaths.ts` – which folders the page may open
  - `mapEditor.ts`, `mapEditorCore.ts`, `mapEditorWorker.ts`, `mapEditorProtocol.ts` – the Map Editor's file side: opening worlds (slots, autosaves, files, templates, blank), saving to slots (snapshot first) or files, stitching. Runs in a worker thread so a giant world never stalls the main process; `mapEditorTypes.ts` and `mapMaterial.ts` are shared with the page
  - `slotLock.ts` – one slot writer at a time (Save Slots and the Map Editor both go through it)
- `shared/` – pure TypeScript used by both sides (save files, mods)
- `src/` – the page: `App.tsx`, `pages/`, `components/`, `store/useAppStore.ts`
  - Map Editor: `pages/MapEditor.tsx` + `pages/MapEditor/` (paint view, stitcher, open/save dialogs, store), `components/map/` (canvas, minimap, tile palette), `lib/map/` (painting, undo history, viewport maths, rasterising; all unit-tested)
- `scripts/make-icon.mjs` – `build/icon.png` from SuiteHub's 64×64 icon, scaled 8× nearest-neighbour

## Security model

- The page has no Node, runs sandboxed with context isolation, and can only load the app's own files (CSP in `vite.config.mts`, `will-navigate` and `setWindowOpenHandler` in `main.ts`). Web links open in the browser.
- No local web server. Everything goes through fixed IPC channels that check their arguments.
- Every permission request (camera, notifications, ...) is refused and the window can't download files (`ipc/session.ts`).
- "Open folder" only opens folders inside the app's own, WorldBox's data folder, the game folder, or a folder the user picked.

## Updates and releases

Releases are tagged `vX.Y.Z` and the tag has to match `package.json`'s version (and every suite mod's `mod.json`, which `scripts/validate_suite.py` checks). `.github/workflows/app.yml` builds Windows, macOS and Linux and makes a draft release. The Windows files are signed with Microsoft Artifact Signing (Mitchell Berg) when the repo has the Azure secrets; without them the release is built unsigned.

How each copy updates:

| Copy | How |
| --- | --- |
| Windows, installed | downloads the new `WorldBox-Studio-Setup-x.y.z.exe` in the background (size-capped to what `latest.yml` says), checks it's an NSIS installer and that its sha512 matches the release's `latest.yml` (which has to be for that version), then runs it silently when the app closes (or right away with "Restart to update"). A **signed** app also requires the installer to be validly signed and timestamped by Mitchell Berg through Artifact Signing, and never goes back to unsigned updates. An **unsigned** app (Windows says its exe is NotSigned) takes an unsigned installer on the checksum alone; see `installerTrust` / `installerProblem` in `winScripts.ts` |
| Linux AppImage | downloads the new AppImage next to the running one, checks it against `latest-linux.yml`'s sha512, swaps it in |
| Windows portable zip, macOS, `.deb` | shows the update and links the release page. The portable zip isn't updated in place: only its exe is signed, and the app's code (`app.asar`) and the bundled mod packs can't carry a signature |

Automatic updates can be turned off in Settings.
