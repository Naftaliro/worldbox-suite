// The window's side of the mods library: finding the game, NeoModLoader, the suite, on/off,
// profiles, mod settings and Player.log diagnostics. Every change goes through one queue so two
// clicks can't write NML's records at the same time, and every change refuses while WorldBox runs.

import { app, ipcMain, clipboard, type BrowserWindow } from 'electron'
import { join } from 'path'
import os from 'os'
import { existsSync, watchFile, unwatchFile, promises as fs } from 'fs'
import { execFile } from 'child_process'
import {
  defaultHost, detectUserData, discoverMods, fetchLatestNmlRelease, findGameInstalls, gameInstallFromPath,
  normalizeProfilesState, saveProfileFromCurrent, deleteProfile, bindWorld, importLegacyStudioConfig,
  readNmlStatus, installNml, UNITY_KEYCODES, restoreNmlBackup, migrateLegacyDisabled, recoverInterruptedInstalls,
  appEventsScript, parseAppEvents, lastSessionEnd, describeSessionEnd, type AppEvent, type SessionEnd,
  gameAssetIds, installedModAssets,
  type GameInstall, type NmlRelease, type ProfilesState, type UserDataPaths, type Diagnostics,
} from '../../shared/mods'
import type { CatalogInput } from '../../shared/wbox/repair'
import {
  applyProfile, activeProfileName, autoUpdateSuite, bundledMods, diagnosticsReportText, friendlyError,
  installFromBundle, modRows, modsStatus, outdatedSuiteFolders, readLegacyStudioConfig, readModSettings,
  readProfilesFile, runDiagnostics, runSetup, saveModSettings, setEnabled, suiteDataLines, uninstallSuiteMod,
  writeProfilesFile, type ModsDeps,
} from './modsCore'
import { loadSettings, saveSettings } from './appSettings'
import { isGameRunning, onGameRunningChange, setDetectedGameProvider } from './game'
import { httpsGetBuffer, httpsGetJson } from './https'
import { legacyPreview } from './legacyIpc'
import { autosaveCensus, newestAutosave } from './slots'
import { psJson } from './winScripts'
import { CROWDED_UNITS } from '../../shared/wbox/constants'
import type { CreatureRow } from './slotsCore'
import { applyPreset, listPresetBackups, listPresets, previewPreset, undoLastPreset } from './presetsCore'

const host = defaultHost()

// ---------- where things are ----------

export function modPacksDir(): string {
  // packaged: resources/mod-packs (electron-builder extraResources); dev: the repo itself
  return app.isPackaged ? join(process.resourcesPath, 'mod-packs') : join(app.getAppPath(), '..')
}

const archiveDir = () => join(app.getPath('userData'), 'mod-archives')
const profilesFile = () => join(app.getPath('userData'), 'mod-profiles.json')
const presetBackupsDir = () => join(app.getPath('userData'), 'preset-backups')

export interface InstallInfo {
  root: string
  source: 'settings' | 'steam'
  buildId?: string
  modsDir: string
  others: string[]
}

let cached: { install: GameInstall; source: 'settings' | 'steam'; others: string[] } | null = null
let detectedOnce = false
let lastPicked: string | undefined

/** Find the game: the folder picked in Settings wins, otherwise Steam's libraries. */
export async function resolveInstall(force = false): Promise<typeof cached> {
  const picked = loadSettings().gameDir
  if (detectedOnce && !force && picked === lastPicked) return cached
  lastPicked = picked
  let next: typeof cached = null
  const found = await findGameInstalls(host).catch(() => [])
  if (picked) {
    const inst = await gameInstallFromPath(host.platform, picked)
    if (inst) next = { install: inst, source: 'settings', others: found.map(f => f.root).filter(r => r.toLowerCase() !== inst.root.toLowerCase()) }
  }
  if (!next && found[0]) next = { install: found[0], source: 'steam', others: found.slice(1).map(f => f.root) }
  cached = next
  detectedOnce = true
  return cached
}

/** The game folder last found (sync, for the folder checks and Play). */
export function detectedGameRoot(): string | null {
  return cached?.install.root ?? null
}

export function detectedSource(): 'settings' | 'steam' | null {
  return cached?.source ?? null
}

async function userDataPaths(): Promise<UserDataPaths> {
  return detectUserData(host, cached ? [cached.install] : [])
}

function info(c: NonNullable<typeof cached>): InstallInfo {
  return { root: c.install.root, source: c.source, buildId: c.install.manifest?.buildId, modsDir: c.install.modsDir, others: c.others }
}

/** The game's mods_config folder (where suite mods keep their files), if the game's data folder is known. */
export async function modsConfigDir(): Promise<string | undefined> {
  return (await userDataPaths().catch(() => null))?.modsConfigDir
}

async function deps(): Promise<ModsDeps | null> {
  const c = await resolveInstall()
  if (!c) return null
  // the suite mods' settings and chronicles live in the game's data folder (mods_config/<UID>/)
  const ud = await userDataPaths().catch(() => null)
  return { install: c.install, resourcesDir: modPacksDir(), archiveDir: archiveDir(), isGameRunning, modsConfigDir: ud?.modsConfigDir }
}

const NO_GAME = { success: false, message: "WorldBox wasn't found. Pick its folder in Settings." }

// ---------- one change at a time ----------

let queue: Promise<unknown> = Promise.resolve()
let busyLabel: string | null = null
let getWin: () => BrowserWindow | null = () => null

function send(channel: string, payload: unknown) {
  const w = getWin()
  if (w && !w.isDestroyed()) w.webContents.send(channel, payload)
}

function exclusive<T>(label: string, fn: () => Promise<T>): Promise<T> {
  const run = queue.then(async () => {
    busyLabel = label
    send('mods:busy', label)
    try { return await fn() } finally {
      busyLabel = null
      send('mods:busy', null)
      send('mods:changed', null)
    }
  })
  queue = run.catch(() => undefined)
  return run
}

// ---------- NeoModLoader's latest release (cached a while: GitHub limits anonymous calls) ----------

let releaseCache: { at: number; release: NmlRelease | null; error?: string } | null = null
const RELEASE_TTL = 30 * 60 * 1000

async function latestNml(force = false): Promise<{ release: NmlRelease | null; error?: string }> {
  if (!force && releaseCache && Date.now() - releaseCache.at < (releaseCache.release ? RELEASE_TTL : 60000)) return releaseCache
  try {
    releaseCache = { at: Date.now(), release: await fetchLatestNmlRelease(httpsGetJson) }
  } catch (e) {
    releaseCache = { at: Date.now(), release: null, error: friendlyError(e) }
  }
  return releaseCache
}

const fetchBytes = (url: string) => httpsGetBuffer(url, { maxBytes: 16 * 1024 * 1024, timeoutMs: 120000 })

// ---------- profiles ----------

async function loadProfiles(): Promise<ProfilesState> {
  return normalizeProfilesState(await readProfilesFile(profilesFile()), await bundledMods(modPacksDir()))
}

// ---------- diagnostics ----------

export interface CrowdedAutosave {
  id: string
  name: string
  year?: number
  /** unix ms */
  savedAt: number
  units: number
  creatures: CreatureRow[]
}

export interface LastSession {
  end: SessionEnd
  text: string
  /** The newest autosave, when it holds enough units to explain a freeze */
  crowded: CrowdedAutosave | null
}

// Windows' hang/crash events for worldbox.exe; read once per finished session, not on every log change
let eventsCache: { key: string; events: AppEvent[] } | null = null
function windowsAppEvents(key: string): Promise<AppEvent[]> {
  if (process.platform !== 'win32') return Promise.resolve([])
  if (eventsCache?.key === key) return Promise.resolve(eventsCache.events)
  return new Promise(resolve => {
    execFile('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', appEventsScript(72)], { windowsHide: true, timeout: 30000, maxBuffer: 1024 * 1024 }, (err, stdout) => {
      let events: AppEvent[] = []
      if (!err) { try { events = parseAppEvents(psJson(stdout)) } catch { /* unreadable: say nothing */ } }
      eventsCache = { key, events }
      resolve(events)
    })
  })
}

const clock = (ms: number) => new Date(ms).toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit' })

async function lastSession(diag: Diagnostics): Promise<LastSession | null> {
  if (!diag.found || diag.endedCleanly) return null
  const running = await isGameRunning()
  if (running) return null
  const events = await windowsAppEvents(`${diag.logPath}|${diag.modifiedAt ?? 0}`)
  const end = lastSessionEnd({ endedCleanly: diag.endedCleanly, totalLines: diag.totalLines, logModifiedAt: diag.modifiedAt, gameRunning: running, events })
  if (!end) return null
  let crowded: CrowdedAutosave | null = null
  const a = await newestAutosave().catch(() => null)
  if (a && a.units !== undefined && a.units >= CROWDED_UNITS) {
    const census = await autosaveCensus(a)
    crowded = { id: a.id, name: a.name, year: a.year, savedAt: a.timestamp * 1000, units: census?.units ?? a.units, creatures: census?.creatures ?? [] }
  }
  return { end, text: describeSessionEnd(end, clock), crowded }
}

function lastSessionLines(s: LastSession | null): string[] {
  if (!s) return []
  const out = [`Last session: ${s.text}`]
  if (s.crowded) {
    const top = s.crowded.creatures.slice(0, 5).map(c => `${c.species} ${c.total.toLocaleString('en-US')}`).join(', ')
    out.push(`Newest autosave: ${s.crowded.name}${s.crowded.year !== undefined ? ` (year ${s.crowded.year})` : ''}, ${s.crowded.units.toLocaleString('en-US')} units${top ? ` (most: ${top})` : ''}`)
  }
  return out
}

async function diagnostics(): Promise<{ diag: Diagnostics; report: string; userData: UserDataPaths; session: LastSession | null }> {
  await resolveInstall()
  const ud = await userDataPaths()
  const diag = await runDiagnostics(cached?.install ?? null, ud)
  const nml = cached ? await readNmlStatus(cached.install).catch(() => null) : null
  const session = await lastSession(diag).catch(() => null)
  const report = diagnosticsReportText(diag, {
    appVersion: app.getVersion(),
    home: os.homedir(),
    platform: `${process.platform} ${os.release()} ${process.arch}`,
    gameBuild: cached?.install.manifest?.buildId,
    nml,
    extra: [...lastSessionLines(session), ...(await deps().then(d => (d ? suiteDataLines(d) : [])).catch(() => [] as string[]))],
  })
  return { diag, report, userData: ud, session }
}

let watching: string | null = null
function watchLog(on: boolean, file?: string) {
  if (watching) { unwatchFile(watching); watching = null }
  if (on && file) {
    watching = file
    watchFile(file, { interval: 2000 }, () => send('mods:logChanged', null))
  }
}

// ---------- automatic suite updates ----------

let autoRunning = false

/**
 * After an app update the bundled suite can be newer than what's in the game. Update it the
 * next time the game isn't running, unless turned off, or while the old PowerShell updater is
 * still installed (it pulls the repo's main branch, and the two would undo each other).
 */
export async function maybeAutoUpdateMods(): Promise<void> {
  if (autoRunning || loadSettings().autoUpdateMods === false) return
  autoRunning = true
  try {
    const d = await deps()
    if (!d || await isGameRunning()) return
    if (process.platform === 'win32') {
      // couldn't tell whether the old updater is there: wait, rather than race it
      const legacy = await legacyPreview(false).catch(() => 'unknown' as const)
      if (legacy === 'unknown' || legacy?.finding.task) return
    }
    if (!(await outdatedSuiteFolders(d)).length && !(await needsCoreAdditions(d))) return
    const res = await exclusive('Updating the WorldBox Suite mods...', () => autoUpdateSuite(d, { uninstalled: loadSettings().uninstalledSuite ?? [] }))
    if (res.updated.length || res.installed.length || res.failed.length) send('mods:autoUpdated', res)
  } catch { /* try again next time */ } finally {
    autoRunning = false
  }
}

async function needsCoreAdditions(d: ModsDeps): Promise<boolean> {
  const status = await modsStatus(d, { release: null, diag: null })
  const hub = status.suite.find(r => /SUITEHUB$/.test(r.uid))
  const uninstalled = loadSettings().uninstalledSuite ?? []
  return !!hub?.installed && status.suite.some(r => r.tier === 'core' && !r.installed && !uninstalled.includes(r.uid))
}

// ---------- handlers ----------

const bool = (v: unknown) => v === true
const str = (v: unknown, max = 300) => (typeof v === 'string' && v.length <= max ? v : null)

export function setupModsHandlers(getWindow: () => BrowserWindow | null) {
  getWin = getWindow
  setDetectedGameProvider(() => (cached ? { root: cached.install.root, source: cached.source } : null))

  // finish (or undo) an install that was cut off last time, then catch up the suite
  void resolveInstall().then(async c => {
    if (c && !(await isGameRunning())) await recoverInterruptedInstalls(c.install).catch(() => [])
    setTimeout(() => void maybeAutoUpdateMods(), 8000)
  })
  onGameRunningChange(running => { if (!running) setTimeout(() => void maybeAutoUpdateMods(), 3000) })

  ipcMain.handle('mods:status', async (_e, opts?: { refresh?: boolean; checkOnline?: boolean }) => {
    const c = await resolveInstall(bool(opts?.refresh))
    const ud = await userDataPaths()
    if (!c) return { game: null, status: null, running: await isGameRunning(), busy: busyLabel, userData: ud.dir }
    const d = (await deps())!
    const rel = opts?.checkOnline === false ? (releaseCache ?? { release: null }) : await latestNml(bool(opts?.refresh))
    const diag = await runDiagnostics(c.install, ud).catch(() => null)
    const status = await modsStatus(d, { release: rel.release, releaseError: rel.error, diag })
    return { game: info(c), status, running: await isGameRunning(), busy: busyLabel, userData: ud.dir }
  })

  ipcMain.handle('mods:list', async () => {
    const d = await deps()
    if (!d) return null
    const bundled = await bundledMods(d.resourcesDir)
    const inv = await discoverMods(d.install)
    const profiles = await loadProfiles()
    return {
      mods: await modRows(inv, bundled),
      pendingArchives: inv.pendingArchives.length,
      profiles,
      activeProfile: activeProfileName(profiles, inv, bundled),
      bundled: bundled.map(b => ({ folder: b.folder, uid: b.decl.uid, name: b.decl.name, tier: b.tier, version: b.decl.version, description: b.decl.description })),
    }
  })

  ipcMain.handle('mods:setEnabled', async (_e, changes: unknown) => {
    const d = await deps()
    if (!d) return NO_GAME
    if (!Array.isArray(changes) || changes.length > 200) return { success: false, message: 'Bad request' }
    const clean = changes.filter(c => c && typeof c.uid === 'string' && typeof c.enabled === 'boolean').map(c => ({ uid: c.uid as string, enabled: c.enabled as boolean }))
    return exclusive('Saving...', () => setEnabled(d, clean))
  })

  ipcMain.handle('mods:setup', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    const skipFolders = (await bundledMods(d.resourcesDir)).filter(b => (loadSettings().uninstalledSuite ?? []).includes(b.decl.uid)).map(b => b.folder)
    const res = await exclusive('Setting up...', () => runSetup({ ...d, fetchJson: httpsGetJson, fetchBytes, skipFolders }, label => send('mods:progress', label)))
    releaseCache = null
    return res
  })

  ipcMain.handle('mods:installNml', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    return exclusive('Installing NeoModLoader...', async () => {
      const rel = await latestNml(true)
      if (!rel.release) return { success: false, message: `Couldn't reach GitHub: ${rel.error}` }
      try {
        const res = await installNml({ install: d.install, release: rel.release, fetchBytes, isGameRunning })
        return { success: res.installed, message: res.message }
      } catch (e) { return { success: false, message: friendlyError(e) } }
    })
  })

  ipcMain.handle('mods:restoreNml', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    return exclusive('Restoring NeoModLoader...', async () => {
      const ok = await restoreNmlBackup(d.install, isGameRunning)
      return ok ? { success: true } : { success: false, message: (await isGameRunning()) ? 'Close WorldBox first.' : 'There is no earlier copy to go back to.' }
    })
  })

  ipcMain.handle('mods:migrateLegacy', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    return exclusive('Moving old mods...', async () => {
      try {
        const res = await migrateLegacyDisabled(d.install, isGameRunning)
        return { success: true, moved: res.moved, conflicts: res.conflicts }
      } catch (e) { return { success: false, message: friendlyError(e) } }
    })
  })

  // install (or update) suite mods; folders = null means "update everything that's outdated"
  ipcMain.handle('mods:installSuite', async (_e, folders: unknown, enable?: unknown) => {
    const d = await deps()
    if (!d) return NO_GAME
    return exclusive('Installing...', async () => {
      const list = Array.isArray(folders) ? folders.filter((f): f is string => typeof f === 'string').slice(0, 50) : await outdatedSuiteFolders(d)
      const out = await installFromBundle(d, list, { enableFresh: enable !== false })
      const bundled = await bundledMods(d.resourcesDir)
      const uids = bundled.filter(b => list.includes(b.folder)).map(b => b.decl.uid)
      const s = loadSettings()
      if (s.uninstalledSuite?.some(u => uids.includes(u))) saveSettings({ uninstalledSuite: s.uninstalledSuite.filter(u => !uids.includes(u)) })
      const bad = out.filter(o => !o.ok)
      return { success: bad.length === 0, results: out, message: bad.length ? bad.map(b => `${b.folder}: ${b.message}`).join('; ') : undefined }
    })
  })

  ipcMain.handle('mods:uninstallSuite', async (_e, uid: unknown) => {
    const d = await deps()
    const u = str(uid)
    if (!d) return NO_GAME
    if (!u) return { success: false, message: 'Bad request' }
    return exclusive('Removing...', async () => {
      const res = await uninstallSuiteMod(d, u)
      if (res.success) {
        const s = loadSettings()
        saveSettings({ uninstalledSuite: [...new Set([...(s.uninstalledSuite ?? []), u])] })
      }
      return res
    })
  })

  // ----- profiles -----

  ipcMain.handle('mods:profiles:apply', async (_e, name: unknown) => {
    const d = await deps()
    const n = str(name, 100)
    if (!d) return NO_GAME
    const profile = (await loadProfiles()).profiles.find(p => p.name === n)
    if (!profile) return { success: false, message: 'No such profile.' }
    return exclusive(`Switching to ${profile.name}...`, () => applyProfile(d, profile))
  })

  ipcMain.handle('mods:profiles:save', async (_e, name: unknown) => {
    const d = await deps()
    const n = str(name, 60)
    if (!d) return NO_GAME
    if (!n) return { success: false, message: 'Give the profile a name.' }
    try {
      const inv = await discoverMods(d.install)
      const next = saveProfileFromCurrent(await loadProfiles(), n, inv.mods)
      await writeProfilesFile(profilesFile(), next)
      return { success: true }
    } catch (e) { return { success: false, message: friendlyError(e) } }
  })

  ipcMain.handle('mods:profiles:delete', async (_e, name: unknown) => {
    const n = str(name, 100)
    if (!n) return { success: false }
    await writeProfilesFile(profilesFile(), deleteProfile(await loadProfiles(), n))
    return { success: true }
  })

  // which profile a world (save slot or .wbox file) should start with; null clears it
  ipcMain.handle('mods:profiles:bindWorld', async (_e, worldKey: unknown, name: unknown) => {
    const k = str(worldKey, 1100)
    if (!k || !/^(slot:save\d{1,2}|file:.+)$/.test(k)) return { success: false, message: 'Bad world' }
    try {
      await writeProfilesFile(profilesFile(), bindWorld(await loadProfiles(), k, name === null ? null : str(name, 100)))
      return { success: true }
    } catch (e) { return { success: false, message: friendlyError(e) } }
  })

  // profiles from the old WorldBox Studio (its studio_config.json, read only), or the copy
  // kept in settings when the old install was cleaned up
  ipcMain.handle('mods:profiles:importLegacy', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    let raw: unknown = null
    if (process.platform === 'win32' && process.env.LOCALAPPDATA) {
      raw = await readLegacyStudioConfig(join(process.env.LOCALAPPDATA, 'WorldBoxSuite', 'local', 'studio_config.json'))
    }
    const s = loadSettings()
    if (!raw && s.importedProfiles) raw = { profiles: s.importedProfiles, world_profiles: s.importedWorldProfiles ?? {} }
    if (!raw) return { success: false, message: 'No profiles from the old WorldBox Studio were found.' }
    const bundled = await bundledMods(d.resourcesDir)
    const inv = await discoverMods(d.install)
    const before = await loadProfiles()
    const res = importLegacyStudioConfig(raw, before, inv.mods, bundled)
    await writeProfilesFile(profilesFile(), res.state)
    const added = res.state.profiles.filter(p => !p.builtIn).map(p => p.name)
    return { success: true, profiles: added, worlds: Object.keys(res.state.worldProfiles).length - Object.keys(before.worldProfiles).length, unresolved: res.unresolved }
  })

  // ----- mod settings -----

  ipcMain.handle('mods:settings:get', async (_e, uid: unknown) => {
    const d = await deps()
    const u = str(uid)
    if (!d || !u) return null
    const files = await readModSettings(d, u)
    if (!files) return null
    // hotkey fields are Unity KeyCode numbers; the window shows them by name
    const keyCodes = files.some(f => f.fields.some(x => x.type === 'keycode'))
      ? Object.entries(UNITY_KEYCODES).map(([name, value]) => ({ name, value })).sort((a, b) => a.value - b.value)
      : []
    return { files, keyCodes }
  })

  ipcMain.handle('mods:settings:save', async (_e, uid: unknown, fileName: unknown, values: unknown, reset?: unknown) => {
    const d = await deps()
    const u = str(uid)
    const f = str(fileName, 120)
    if (!d) return NO_GAME
    if (!u || !f || !/^[\w.-]+\.json$/.test(f) || !values || typeof values !== 'object' || Array.isArray(values)) return { success: false, message: 'Bad request' }
    return exclusive('Saving settings...', () => saveModSettings(d, u, f, values as Record<string, unknown>, { reset: bool(reset) }))
  })

  // ----- difficulty & pace presets -----

  ipcMain.handle('mods:presets:list', async () => {
    const last = (await listPresetBackups(presetBackupsDir()))[0] ?? null
    return { presets: listPresets(), lastApplied: last }
  })

  ipcMain.handle('mods:presets:preview', async (_e, id: unknown) => {
    const d = await deps()
    const i = str(id, 40)
    if (!d || !i) return null
    return previewPreset(d, i)
  })

  ipcMain.handle('mods:presets:apply', async (_e, id: unknown) => {
    const d = await deps()
    const i = str(id, 40)
    if (!d) return NO_GAME
    if (!i) return { success: false, message: 'Bad request' }
    return exclusive('Applying preset...', () => applyPreset(d, i, presetBackupsDir()))
  })

  ipcMain.handle('mods:presets:undo', async () => {
    const d = await deps()
    if (!d) return NO_GAME
    return exclusive('Undoing preset...', () => undoLastPreset(d, presetBackupsDir()))
  })

  // ----- diagnostics -----

  ipcMain.handle('mods:diagnostics', async () => {
    const { diag, report, userData, session } = await diagnostics()
    return { diag, report, logExists: existsSync(userData.playerLog), session }
  })

  ipcMain.handle('mods:diagnostics:copy', async () => {
    const { report } = await diagnostics()
    clipboard.writeText(report)
    return true
  })

  ipcMain.handle('mods:diagnostics:watch', async (_e, on: unknown) => {
    const ud = await userDataPaths()
    watchLog(bool(on), ud.playerLog)
    return true
  })

  ipcMain.handle('mods:experimentalSeen', () => {
    saveSettings({ experimentalNoticeDone: true })
    return true
  })
}

// ---------- world sharing (share.ts) ----------

export interface SharedModInfo {
  uid: string
  name: string
  version: string
  suite: boolean
}

export interface ShareModsSnapshot {
  /** the profile bound to the world, if any */
  profile: { name: string; mods: string[]; builtIn: boolean } | null
  /** mods switched on right now */
  enabled: SharedModInfo[]
}

/** What a shared world should say about mods: its bound profile and what's switched on now */
export async function shareModsSnapshot(worldKey: string): Promise<ShareModsSnapshot | null> {
  const d = await deps()
  if (!d) return null
  const inv = await discoverMods(d.install)
  const state = await loadProfiles()
  const pname = state.worldProfiles[worldKey]
  const p = pname ? state.profiles.find(x => x.name === pname) : undefined
  return {
    profile: p ? { name: p.name, mods: [...p.mods], builtIn: !!p.builtIn } : null,
    enabled: inv.mods
      .filter(m => m.enabled && !m.shadowedBy && !m.error)
      .map(m => ({ uid: m.uid, name: m.decl?.name ?? m.folder, version: m.decl?.version ?? '', suite: m.isSuite })),
  }
}

/** The mods switched on right now (uids), or null without a game */
export async function enabledModUids(): Promise<string[] | null> {
  const s = await shareModsSnapshot('')
  return s ? s.enabled.map(m => m.uid) : null
}

/**
 * A profile for a world someone shared: the mods they played it with (only those are decided;
 * the player's other mods stay as they are). A built-in name is used as-is when it exists here.
 */
export async function profileFromShare(name: string, mods: string[], worldKey: string | null): Promise<{ success: boolean; profile?: string; message?: string }> {
  try {
    const state = await loadProfiles()
    const builtIn = state.profiles.find(p => p.builtIn && p.name === name)
    let profileName = builtIn?.name
    let next = state
    if (!profileName) {
      const base = `Shared: ${name}`.slice(0, 60)
      profileName = base
      const clean = [...new Set(mods.filter(m => typeof m === 'string' && /^[A-Za-z0-9_.-]{1,120}$/.test(m)))].slice(0, 300)
      next = { ...state, profiles: [...state.profiles.filter(p => p.name !== base), { name: base, mods: clean, exclusive: false, description: 'From a shared world' }] }
    }
    if (worldKey) next = bindWorld(next, worldKey, profileName)
    await writeProfilesFile(profilesFile(), next)
    return { success: true, profile: profileName }
  } catch (e) {
    return { success: false, message: friendlyError(e) }
  }
}

// ---------- what assets this setup has (for "Check & repair" in Save Slots) ----------

let gameIdsMemo: { key: string; ids: string[] } | null = null

/**
 * The game's own asset ids (string constants in the installed Assembly-CSharp.dll, cached by the
 * file's size and date) plus every installed mod's ids and whether NeoModLoader will load it.
 * Null when there's no game or its assembly can't be read: then worlds can't be checked.
 */
export async function assetCatalogInput(): Promise<CatalogInput | null> {
  const d = await deps()
  if (!d) return null
  const dll = join(d.install.managedDir, 'Assembly-CSharp.dll')
  let key: string
  try {
    const st = await fs.stat(dll)
    key = `${dll}|${st.size}|${st.mtimeMs}`
  } catch {
    return null
  }
  if (gameIdsMemo?.key !== key) {
    const ids = await gameAssetIds(d.install)
    if (!ids) return null
    gameIdsMemo = { key, ids: [...ids] }
  }
  const inv = await discoverMods(d.install)
  const mods = await installedModAssets(inv.mods)
  return { gameIds: gameIdsMemo.ids, mods: mods.map(m => ({ name: m.name, uid: m.uid, enabled: m.enabled, ids: [...m.ids] })) }
}
