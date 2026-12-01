// Save Slots page: IPC handlers. File-heavy work runs in the slots worker (slotsWorker.ts, an
// Electron utility process); this side finds the folders, checks every argument from the
// window, shows dialogs, and refuses writes the game would overwrite.

import { app, BrowserWindow, dialog, ipcMain, utilityProcess, type UtilityProcess } from 'electron'
import { copyFileSync, existsSync, mkdirSync, readFileSync, renameSync, statSync, writeFileSync } from 'fs'
import { join } from 'path'
import { defaultHost, detectUserData, eraChronicleDirs, type GameInstall } from '../../shared/mods'
import { SLOT_FILES, readMeta, slotDir } from '../../shared/wbox'
import {
  DEFAULT_SLOTS_SETTINGS,
  autosaveDir,
  chronicleFor,
  cleanEdits,
  cleanSlot,
  cleanSlotsSettings,
  deleteSnapshot,
  likelyOpenSlot,
  listAutosaves,
  readChronicles,
  slotCards,
  snapshotEntries,
  snapshotUsage,
  type AutosaveInfo,
  type CreatureRow,
  type SlotCard,
  type SlotsSettings,
} from './slotsCore'
import type { GameColor } from './gameColors'
import type { RepairReply, SlotCheck, WorkerReply, WorkerRequest } from './slotsWorker'
import { isGameRunning } from './game'
import { assetCatalogInput, resolveInstall } from './mods'
import { withSlotWrite } from './slotLock'

// ── folders ──────────────────────────────────────────────────────────────────────────────────

const userData = () => app.getPath('userData')
export const snapshotsRoot = () => join(userData(), 'slot-snapshots')
const settingsFile = () => join(userData(), 'slots.json')

function readJson<T>(path: string): T | null {
  try {
    if (!existsSync(path)) return null
    return JSON.parse(readFileSync(path, 'utf8')) as T
  } catch {
    return null
  }
}

function writeJson(path: string, value: unknown): void {
  mkdirSync(userData(), { recursive: true })
  const tmp = `${path}.tmp`
  writeFileSync(tmp, JSON.stringify(value, null, 2), 'utf8')
  renameSync(tmp, path)
}

export function loadSlotsSettings(): SlotsSettings {
  return { ...DEFAULT_SLOTS_SETTINGS, ...cleanSlotsSettings(readJson(settingsFile())) }
}

interface Dirs { dataDir: string; savesDir: string; autosavesDir: string; detected: boolean }

export async function dirs(): Promise<Dirs> {
  const override = loadSlotsSettings().worldboxDataDir
  if (override) return { dataDir: override, savesDir: join(override, 'saves'), autosavesDir: join(override, 'autosaves'), detected: false }
  const found = await detectUserData(defaultHost())
  return { dataDir: found.dir, savesDir: found.saves, autosavesDir: found.autosaves, detected: true }
}

// the same game folder the Mods page uses (Settings, or found through Steam)
async function gameInstall(): Promise<GameInstall | null> {
  return (await resolveInstall())?.install ?? null
}


// ── the worker ───────────────────────────────────────────────────────────────────────────────

let worker: UtilityProcess | null = null
let nextId = 1
const pending = new Map<number, { resolve: (v: unknown) => void; reject: (e: Error & { code?: string }) => void }>()

function startWorker(): UtilityProcess {
  if (worker) return worker
  const w = utilityProcess.fork(join(__dirname, 'slotsWorker.js'), [], { serviceName: 'WorldBox Studio save slots' })
  w.on('message', (msg: WorkerReply) => {
    const p = pending.get(msg.id)
    if (!p) return
    pending.delete(msg.id)
    if (msg.ok) p.resolve(msg.result)
    else p.reject(Object.assign(new Error(msg.message), { code: msg.code }))
  })
  w.on('exit', () => {
    worker = null
    for (const [, p] of pending) p.reject(new Error('The save worker stopped unexpectedly. Try again.'))
    pending.clear()
  })
  worker = w
  return w
}

// requests that write slot folders wait their turn with the Map Editor's writes (slotLock.ts)
const WRITE_OPS = new Set(['save', 'copy', 'clear', 'import', 'restoreAutosave', 'restoreSnapshot', 'snapshotNow', 'repair'])

function run<T>(req: WorkerRequest): Promise<T> {
  if (!WRITE_OPS.has(req.op)) return send<T>(req)
  return withSlotWrite(async () => {
    const res = await send<T>(req)
    if ('savesDir' in req) for (const slot of writtenSlots(req)) noteAppWrite(req.savesDir, slot)
    return res
  })
}

function writtenSlots(req: WorkerRequest): number[] {
  if (req.op === 'copy') return req.move ? [req.from, req.to] : [req.to]
  if (req.op === 'snapshotNow') return []
  return 'slot' in req ? [req.slot] : []
}

// What the app itself wrote while WorldBox was running, so its own saves don't make a slot look
// like "the world the game has open" (that guess goes by which slot changed most recently)
const appWrites = new Map<string, number | null>()
const writeKey = (savesDir: string, slot: number) => `${savesDir.toLowerCase()}|${slot}`

export function noteAppWrite(savesDir: string, slot: number): void {
  let ms: number | null = null
  try { ms = statSync(join(slotDir(savesDir, slot), SLOT_FILES.map)).mtimeMs } catch { /* cleared */ }
  appWrites.set(writeKey(savesDir, slot), ms)
}

function withoutAppWrites(savesDir: string, cards: SlotCard[]): SlotCard[] {
  return cards.map(c => (c.savedWhileRunning && appWrites.has(writeKey(savesDir, c.slot)) && appWrites.get(writeKey(savesDir, c.slot)) === (c.modifiedMs ?? null)
    ? { ...c, savedWhileRunning: false }
    : c))
}

function send<T>(req: WorkerRequest): Promise<T> {
  const w = startWorker()
  const id = nextId++
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve: v => resolve(v as T), reject })
    w.postMessage({ id, req })
  })
}

// ── for Diagnostics: the newest autosave, and what's in it ──────────────────────────────────

export async function newestAutosave(): Promise<AutosaveInfo | null> {
  const d = await dirs()
  const list = listAutosaves(d.autosavesDir)
  return list.length ? list.reduce((a, b) => (b.timestamp > a.timestamp ? b : a)) : null
}

const censusCache = new Map<string, { units: number; creatures: CreatureRow[] }>()

/** Units per species in an autosave (parsed in the worker; a crowded one can be 100+ MB). Cached. */
export async function autosaveCensus(a: AutosaveInfo): Promise<{ units: number; creatures: CreatureRow[] } | null> {
  const key = `${a.id}|${a.bytes}|${a.timestamp}`
  const hit = censusCache.get(key)
  if (hit) return hit
  try {
    const d = await dirs()
    const res = await send<{ units: number; creatures: CreatureRow[] }>({ op: 'census', autosavesDir: d.autosavesDir, id: a.id })
    censusCache.clear()
    censusCache.set(key, res)
    return res
  } catch {
    return null
  }
}

export function stopSlotsWorker(): void {
  worker?.kill()
  worker = null
}

// ── is the game running, and which world might it have open ─────────────────────────────────

let runningSince: number | null = null

async function gameState(): Promise<{ running: boolean; since: number | null }> {
  const running = await isGameRunning()
  if (!running) runningSince = null
  else if (runningSince === null) runningSince = Date.now()
  return { running, since: runningSince }
}

export type SlotResult<T = Record<string, never>> = ({ success: true } & T) | { success: false; message: string; code?: string }

const fail = (message: string, code?: string): { success: false; message: string; code?: string } => ({ success: false, message, code })

const RUNNING_MESSAGE = 'WorldBox is running. If this world is open in the game, the game will overwrite the change the next time it saves. Close WorldBox first, or go ahead anyway.'

/**
 * Writes into a slot while the game runs need the user's go-ahead, and writes into the slot the
 * game most likely has open are refused (the game would write over them).
 */
export async function writeGuard(targets: number[], confirmRunning: unknown): Promise<{ success: false; message: string; code: string } | null> {
  const g = await gameState()
  if (!g.running) return null
  const { savesDir } = await dirs()
  const open = likelyOpenSlot(withoutAppWrites(savesDir, slotCards(savesDir, {}, g.since)))
  if (open !== null && targets.includes(open)) {
    return { success: false, code: 'open-in-game', message: `Slot ${open} looks like the world open in WorldBox right now (it was saved while the game was running). Close WorldBox first; otherwise the game would save over this.` }
  }
  if (confirmRunning !== true) return { success: false, code: 'game-running', message: RUNNING_MESSAGE }
  return null
}

async function guarded<T>(fn: () => Promise<T>): Promise<T | { success: false; message: string; code?: string }> {
  try {
    return await fn()
  } catch (err) {
    const e = err as Error & { code?: string }
    return fail(e.message || String(e), e.code)
  }
}

// ── previews ─────────────────────────────────────────────────────────────────────────────────

const previewCache = new Map<string, string>()

function previewDataUrl(file: string): string | null {
  if (!existsSync(file)) return null
  const st = statSync(file)
  if (st.size > 16 * 1024 * 1024) return null
  const key = `${file}|${st.mtimeMs}|${st.size}`
  const hit = previewCache.get(key)
  if (hit) return hit
  const url = `data:image/png;base64,${readFileSync(file).toString('base64')}`
  if (previewCache.size > 80) previewCache.delete(previewCache.keys().next().value as string)
  previewCache.set(key, url)
  return url
}

// ── colors (read from the player's own game, cached by the file's size and date) ─────────────

let colorsMemo: { key: string; colors: GameColor[] | null } | null = null

export async function gameColors(): Promise<GameColor[] | null> {
  const install = await gameInstall()
  if (!install) return null
  const file = join(install.dataDir, 'resources.assets')
  if (!existsSync(file)) return null
  const st = statSync(file)
  const key = `${file}|${st.size}|${st.mtimeMs}`
  if (colorsMemo?.key === key) return colorsMemo.colors
  const cachePath = join(userData(), 'game-colors.json')
  const cached = readJson<{ key: string; colors: GameColor[] }>(cachePath)
  if (cached?.key === key && Array.isArray(cached.colors)) {
    colorsMemo = { key, colors: cached.colors }
    return cached.colors
  }
  const colors = await run<GameColor[] | null>({ op: 'colors', resourcesAssets: file })
  colorsMemo = { key, colors }
  if (colors) writeJson(cachePath, { key, colors })
  return colors
}

// ── handlers ─────────────────────────────────────────────────────────────────────────────────

const keep = () => loadSlotsSettings().snapshotKeep

export function setupSlotsHandlers(getWindow: () => BrowserWindow | null) {
  app.on('will-quit', stopSlotsWorker)

  ipcMain.handle('slots:list', () => guarded(async () => {
    const d = await dirs()
    const g = await gameState()
    // which profile each world uses comes from the Mods page's store (window side)
    const slots = withoutAppWrites(d.savesDir, slotCards(d.savesDir, {}, g.since))
    return {
      success: true as const,
      ...d,
      exists: existsSync(d.savesDir),
      slots,
      autosaves: listAutosaves(d.autosavesDir),
      gameRunning: g.running,
      likelyOpen: g.running ? likelyOpenSlot(slots) : null,
      usage: snapshotUsage(snapshotsRoot()),
      settings: loadSlotsSettings(),
    }
  }))

  ipcMain.handle('slots:preview', (_e, kind: unknown, key: unknown) => guarded(async () => {
    const d = await dirs()
    if (kind === 'slot') return previewDataUrl(join(slotDir(d.savesDir, cleanSlot(key)), SLOT_FILES.preview))
    if (kind === 'autosave' && typeof key === 'string') return previewDataUrl(join(autosaveDir(d.autosavesDir, key), SLOT_FILES.preview))
    return null
  }))

  ipcMain.handle('slots:open', (_e, slot: unknown) => guarded(async () => {
    const { savesDir } = await dirs()
    const model = await run({ op: 'open', savesDir, slot: cleanSlot(slot) })
    return { success: true as const, model }
  }))

  ipcMain.handle('slots:save', (_e, slot: unknown, edits: unknown, expectModifiedMs: unknown, confirmRunning: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    const clean = cleanEdits(edits)
    if (typeof expectModifiedMs !== 'number') return fail('Reopen the world and try again.')
    const block = await writeGuard([s], confirmRunning)
    if (block) return block
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'save', savesDir, slot: s, edits: clean, expectModifiedMs, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:copy', (_e, from: unknown, to: unknown, move: unknown, confirmRunning: unknown) => guarded(async () => {
    const f = cleanSlot(from)
    const t = cleanSlot(to)
    if (f === t) return fail('Pick a different slot.')
    const block = await writeGuard(move === true ? [f, t] : [t], confirmRunning)
    if (block) return block
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'copy', savesDir, from: f, to: t, move: move === true, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:clear', (_e, slot: unknown, confirmRunning: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    const block = await writeGuard([s], confirmRunning)
    if (block) return block
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'clear', savesDir, slot: s, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:import', (_e, slot: unknown, confirmRunning: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    const block = await writeGuard([s], confirmRunning)
    if (block) return block
    const win = getWindow()
    const pick = win
      ? await dialog.showOpenDialog(win, { title: `Import a world into slot ${s}`, properties: ['openFile'], filters: [{ name: 'WorldBox worlds', extensions: ['wbox', 'wbax', 'json'] }, { name: 'All files', extensions: ['*'] }] })
      : null
    if (!pick || pick.canceled || !pick.filePaths[0]) return fail('', 'canceled')
    const file = pick.filePaths[0]
    if (statSync(file).size > 512 * 1024 * 1024) return fail('That file is too big to be a WorldBox world.')
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'import', savesDir, slot: s, file, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:export', (_e, slot: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    const { savesDir } = await dirs()
    const src = join(slotDir(savesDir, s), SLOT_FILES.map)
    if (!existsSync(src)) return fail(`Slot ${s} is empty.`)
    const win = getWindow()
    let name = ''
    try { name = String(readMeta(join(slotDir(savesDir, s), SLOT_FILES.meta)).mapStats?.name ?? '') } catch { /* no meta */ }
    const safe = (name || `save${s}`).replace(/[<>:"/\\|?*\u0000-\u001f]+/g, '_').trim() || `save${s}`
    const pick = win ? await dialog.showSaveDialog(win, { title: `Export slot ${s}`, defaultPath: `${safe}.wbox`, filters: [{ name: 'WorldBox world', extensions: ['wbox'] }] }) : null
    if (!pick || pick.canceled || !pick.filePath) return fail('', 'canceled')
    copyFileSync(src, pick.filePath)
    return { success: true as const, path: pick.filePath }
  }))

  ipcMain.handle('slots:restoreAutosave', (_e, id: unknown, slot: unknown, confirmRunning: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    if (typeof id !== 'string') return fail('Pick an autosave.')
    const block = await writeGuard([s], confirmRunning)
    if (block) return block
    const d = await dirs()
    autosaveDir(d.autosavesDir, id)
    const res = await run<Record<string, unknown>>({ op: 'restoreAutosave', autosavesDir: d.autosavesDir, id, savesDir: d.savesDir, slot: s, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:snapshots', (_e, slot: unknown) => guarded(async () => ({
    success: true as const,
    snapshots: snapshotEntries(snapshotsRoot(), slot === undefined || slot === null ? undefined : cleanSlot(slot)),
    usage: snapshotUsage(snapshotsRoot()),
  })))

  ipcMain.handle('slots:snapshotNow', (_e, slot: unknown) => guarded(async () => {
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'snapshotNow', savesDir, slot: cleanSlot(slot), snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:restoreSnapshot', (_e, id: unknown, slot: unknown, confirmRunning: unknown) => guarded(async () => {
    if (typeof id !== 'string') return fail('Pick a snapshot.')
    const s = cleanSlot(slot)
    const block = await writeGuard([s], confirmRunning)
    if (block) return block
    const { savesDir } = await dirs()
    const res = await run<Record<string, unknown>>({ op: 'restoreSnapshot', savesDir, snapshotsRoot: snapshotsRoot(), id, slot: s, keep: keep() })
    return { success: true as const, ...res }
  }))

  ipcMain.handle('slots:verifySnapshot', (_e, id: unknown) => guarded(async () => {
    if (typeof id !== 'string') return fail('Pick a snapshot.')
    const res = await run<{ problems: string[] }>({ op: 'verifySnapshot', snapshotsRoot: snapshotsRoot(), id })
    return { success: true as const, ...res }
  }))

  // in line with the writes, so a snapshot can't be deleted while it's being restored
  ipcMain.handle('slots:deleteSnapshot', (_e, id: unknown) => guarded(() => withSlotWrite(async () => (deleteSnapshot(snapshotsRoot(), id) ? { success: true as const } : fail('That snapshot is gone.')))))

  ipcMain.handle('slots:getSettings', () => loadSlotsSettings())
  ipcMain.handle('slots:setSettings', (_e, patch: unknown) => {
    const clean = cleanSlotsSettings(patch)
    // a data folder only ever comes from the folder picker (slots:pickDataDir), which checks it;
    // from here it can only be cleared, back to detection. Every slot write goes under it
    if (clean.worldboxDataDir !== undefined) delete clean.worldboxDataDir
    const next = { ...loadSlotsSettings(), ...clean }
    writeJson(settingsFile(), next)
    return next
  })
  ipcMain.handle('slots:pickDataDir', async () => {
    const win = getWindow()
    const pick = win ? await dialog.showOpenDialog(win, { title: "Pick WorldBox's data folder (the one with saves in it)", properties: ['openDirectory'] }) : null
    if (!pick || pick.canceled || !pick.filePaths[0]) return fail('', 'canceled')
    let dir = pick.filePaths[0]
    // picking the saves folder itself is fine too
    if (/[\\/]saves$/i.test(dir)) dir = dir.replace(/[\\/]saves$/i, '')
    if (!existsSync(join(dir, 'saves'))) return fail("There's no saves folder in there. Pick the folder that holds saves and autosaves.")
    writeJson(settingsFile(), { ...loadSlotsSettings(), worldboxDataDir: dir })
    return { success: true as const, dir }
  })


  ipcMain.handle('slots:chronicle', (_e, worldName: unknown, worldId: unknown) => guarded(async () => {
    if (typeof worldName !== 'string') return fail('No world name.')
    const id = typeof worldId === 'string' && /^[0-9a-f]{32}$/.test(worldId) ? worldId : ''
    return { success: true as const, chronicle: chronicleFor(readChronicles(await chronicleDirs()), worldName, id) }
  }))

  ipcMain.handle('slots:colors', () => guarded(async () => ({ success: true as const, colors: await gameColors() })))
  ipcMain.handle('slots:history', (_e, slot: unknown) => guarded(async () => ({ success: true as const, history: await worldHistoryOf(cleanSlot(slot)) })))

  // Check & repair: which worlds name creatures, items or buildings this setup doesn't have
  // (usually from a mod that's off), and remove that content when turning the mod on isn't wanted
  const NO_CATALOG = "WorldBox Studio couldn't read the game's own files to check against. Make sure the game folder is found on the Mods page."
  ipcMain.handle('slots:check', (_e, which: unknown) => guarded(async () => {
    const catalog = await assetCatalogInput()
    if (!catalog) return fail(NO_CATALOG, 'no-catalog')
    const { savesDir } = await dirs()
    const slots = which === 'all' ? slotCards(savesDir, {}, null).filter(c => c.occupied).map(c => c.slot) : [cleanSlot(which)]
    const results = await run<SlotCheck[]>({ op: 'check', savesDir, slots, catalog })
    return { success: true as const, results }
  }))

  ipcMain.handle('slots:repair', (_e, slot: unknown, target: unknown, expectModifiedMs: unknown, confirmRunning: unknown) => guarded(async () => {
    const s = cleanSlot(slot)
    const t = cleanSlot(target)
    if (typeof expectModifiedMs !== 'number') return fail('Check the world again first.')
    const block = await writeGuard(t === s ? [s] : [t], confirmRunning)
    if (block) return block
    const catalog = await assetCatalogInput()
    if (!catalog) return fail(NO_CATALOG, 'no-catalog')
    const { savesDir } = await dirs()
    const res = await run<RepairReply>({ op: 'repair', savesDir, slot: s, target: t, catalog, expectModifiedMs, snapshotsRoot: snapshotsRoot(), keep: keep() })
    return { success: true as const, ...res }
  }))
}


/**
 * Put a world file into a slot through the slots worker (snapshot first, history database
 * dropped, one writer at a time). The caller has already run writeGuard. World sharing uses it.
 */
export async function importWorldFile(slot: number, file: string): Promise<{ name: string; warnings: number; snapshot: string | null }> {
  const { savesDir } = await dirs()
  // run() queues it behind other slot writes and notes it as the app's own write
  return run<{ name: string; warnings: number; snapshot: string | null }>({ op: 'import', savesDir, slot, file, snapshotsRoot: snapshotsRoot(), keep: keep() })
}

/** Where EraChronicle writes chronicles (its data folder; before 1.2 its folder in Mods, or the old disabled-mods folder) */
async function chronicleDirs(): Promise<string[]> {
  const install = await gameInstall()
  const d = await dirs().catch(() => null)
  return eraChronicleDirs(d?.dataDir ?? null, install)
}

/** A world's history and legends, read in the slots worker (read only, no slot lock needed) */
export async function worldHistoryOf(slot: number): Promise<import('./historyCore').WorldHistory> {
  const d = await dirs()
  return run({ op: 'history', savesDir: d.savesDir, autosavesDir: d.autosavesDir, snapshotsRoot: snapshotsRoot(), slot, chronicleDirs: await chronicleDirs() })
}
