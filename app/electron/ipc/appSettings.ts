import { ipcMain, app } from 'electron'
import { join } from 'path'
import { existsSync, readFileSync, writeFileSync, mkdirSync, renameSync } from 'fs'

// App-wide settings, kept in the app's own folder (userData/settings.json)
export interface AppSettings {
  // download and install app updates by themselves (on unless turned off)
  autoUpdate: boolean
  // how Play starts the game: through Steam (achievements, overlay, cloud saves) or the game's exe
  launchVia: 'steam' | 'exe'
  // the WorldBox folder picked by hand, when detection didn't find it
  gameDir?: string
  // the old WorldBox Suite install (WorldBox Studio.bat) was cleaned up, or the user said no
  legacyHandled?: 'cleaned' | 'dismissed'
  // mod profiles and per-world bindings brought over from the old studio_config.json
  importedProfiles?: Record<string, string[]>
  importedWorldProfiles?: Record<string, string>
  // bring the suite mods up to the version bundled with the app, by itself (on unless turned off)
  autoUpdateMods: boolean
  // the one-time "turn on Experimental Mode" note was read
  experimentalNoticeDone?: boolean
  // suite mods the player removed, so automatic updates don't put them back
  uninstalledSuite?: string[]
  // co-op: the name guests see, the port to host on, whether to open it on the router, and new guests' permission
  coopName?: string
  coopPort?: number
  coopInternet?: boolean
  coopLevel?: 'watch' | 'build' | 'all'
}

export const DEFAULT_SETTINGS: AppSettings = {
  autoUpdate: true,
  launchVia: 'steam',
  autoUpdateMods: true,
}

// Only the fields the window may set, with the right types. Anything else is dropped
export function cleanPatch(patch: unknown): Partial<AppSettings> {
  if (!patch || typeof patch !== 'object') return {}
  const p = patch as Record<string, unknown>
  const out: Partial<AppSettings> = {}
  if (typeof p.autoUpdate === 'boolean') out.autoUpdate = p.autoUpdate
  if (typeof p.autoUpdateMods === 'boolean') out.autoUpdateMods = p.autoUpdateMods
  if (typeof p.experimentalNoticeDone === 'boolean') out.experimentalNoticeDone = p.experimentalNoticeDone
  if (p.launchVia === 'steam' || p.launchVia === 'exe') out.launchVia = p.launchVia
  // an empty value (or null) clears it, back to detection
  if ('gameDir' in p && (typeof p.gameDir === 'string' || p.gameDir == null)) out.gameDir = (p.gameDir as string) || undefined
  if (p.legacyHandled === 'cleaned' || p.legacyHandled === 'dismissed') out.legacyHandled = p.legacyHandled
  return out
}

function settingsPath(): string {
  return join(app.getPath('userData'), 'settings.json')
}

export function loadSettings(): AppSettings {
  try {
    if (existsSync(settingsPath())) {
      return { ...DEFAULT_SETTINGS, ...JSON.parse(readFileSync(settingsPath(), 'utf-8')) }
    }
  } catch { /* fall through to defaults */ }
  return { ...DEFAULT_SETTINGS }
}

// Written to a temp file first and moved into place, so a crash mid-write can't leave half a file
export function saveSettings(patch: Partial<AppSettings>): AppSettings {
  const next = { ...loadSettings(), ...patch }
  const dir = app.getPath('userData')
  if (!existsSync(dir)) mkdirSync(dir, { recursive: true })
  const tmp = `${settingsPath()}.tmp`
  writeFileSync(tmp, JSON.stringify(next, null, 2), 'utf-8')
  renameSync(tmp, settingsPath())
  return next
}

export function setupAppSettingsHandlers() {
  ipcMain.handle('settings:get', async () => loadSettings())
  ipcMain.handle('settings:set', async (_event, patch: unknown) => saveSettings(cleanPatch(patch)))
}
