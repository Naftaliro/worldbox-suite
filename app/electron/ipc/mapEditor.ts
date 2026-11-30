// Map Editor IPC. The page paints; opening, saving and stitching happen in a worker thread
// (mapEditorWorker.ts) so a giant world never stalls the main process. Everything the page sends
// is checked here first: slots are whole numbers, files are only ones picked in a dialog this
// session (the page gets a token, never a path), and saving to a file always asks where.

import { dialog, ipcMain, type BrowserWindow } from 'electron'
import { Worker } from 'worker_threads'
import { existsSync, statSync } from 'fs'
import { join, basename } from 'path'
import { randomUUID } from 'crypto'
import { dirs as slotDirs, loadSlotsSettings, noteAppWrite, snapshotsRoot as slotSnapshotsRoot, writeGuard } from './slots'
import { pruneSnapshots } from './slotsCore'
import { withSlotWrite } from './slotLock'
import { MapEditorSession, buildCatalog, AUTOSAVE_ID, type CorePaths, type CoreSource, type CoreTarget } from './mapEditorCore'
import { workerCall, type WorkerMethod, type WorkerReply } from './mapEditorProtocol'
import { BLANK_FILLS, MAX_BLANK_CHUNKS, type MapSource, type PickedFile, type SaveRequest, type SaveResult, type StitchRequest, type StitchSource } from './mapEditorTypes'
import { MAX_SLOT_NUMBER } from '../../shared/wbox/slots'

/** Biggest world file the editor will read (the largest real 24x24 save is ~3 MB compressed) */
const MAX_FILE_BYTES = 512 * 1024 * 1024

// The same folders the Save Slots page uses (its settings can point somewhere else), and its
// snapshot folder, so Map Editor saves show up there and can be put back from there
export async function mapPaths(): Promise<CorePaths> {
  const d = await slotDirs()
  return { savesDir: d.savesDir, autosavesDir: d.autosavesDir, snapshotsRoot: slotSnapshotsRoot() }
}

// ── Worker plumbing ─────────────────────────────────────────────────────────────────────────

type Pending = { resolve: (v: unknown) => void; reject: (e: Error) => void }

class MapBackend {
  private worker: Worker | null = null
  private failed = false
  private fallback: MapEditorSession | null = null
  private pending = new Map<number, Pending>()
  private nextId = 1

  private paths: CorePaths | null = null

  /** Point the worker at the current folders (cheap; only sent when they changed) */
  async usePaths(p: CorePaths): Promise<void> {
    if (this.paths && JSON.stringify(this.paths) === JSON.stringify(p)) return
    this.paths = p
    await this.call('setPaths', p)
  }

  private workerFile(): string | null {
    // a packaged app can't start a worker from inside app.asar on every Electron, so the
    // worker file is also unpacked next to it (asarUnpack in package.json)
    const inAsar = join(__dirname, 'mapEditorWorker.js')
    const unpacked = inAsar.replace(/app\.asar([\\/])/, 'app.asar.unpacked$1')
    if (unpacked !== inAsar && existsSync(unpacked)) return unpacked
    return existsSync(inAsar) ? inAsar : null
  }

  private start(): Worker | null {
    if (this.worker || this.failed) return this.worker
    const file = this.workerFile()
    if (!file) {
      this.failed = true
      console.warn('[map editor] worker file missing; opening and saving worlds in the main process')
      return null
    }
    try {
      const w = new Worker(file, { workerData: this.paths })
      // a restarted worker starts empty; it gets the folders again with the next call
      w.on('exit', () => { this.paths = null })
      w.on('message', (reply: WorkerReply) => {
        const p = this.pending.get(reply.id)
        if (!p) return
        this.pending.delete(reply.id)
        if (reply.ok) p.resolve(reply.value)
        else p.reject(new Error(reply.error))
      })
      const lost = (why: string) => {
        for (const p of this.pending.values()) p.reject(new Error(why))
        this.pending.clear()
        this.worker = null
      }
      w.on('error', err => lost(`The map worker stopped: ${err.message}`))
      w.on('exit', code => lost(`The map worker stopped (code ${code}). The open world was closed; open it again.`))
      this.worker = w
      return w
    } catch (err) {
      this.failed = true
      console.warn(`[map editor] worker didn't start (${(err as Error).message}); opening and saving worlds in the main process`)
      return null
    }
  }

  call<T>(method: WorkerMethod, ...args: unknown[]): Promise<T> {
    const w = this.start()
    if (!w) {
      // no worker: same calls, in this process
      this.fallback ??= new MapEditorSession(this.paths ?? { savesDir: '', autosavesDir: '', snapshotsRoot: '' })
      try {
        return Promise.resolve(workerCall(this.fallback, buildCatalog, method, args) as T)
      } catch (err) {
        return Promise.reject(err)
      }
    }
    const id = this.nextId++
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, { resolve: resolve as (v: unknown) => void, reject })
      w.postMessage({ id, method, args })
    })
  }
}

// ── Checking what the page sends ────────────────────────────────────────────────────────────

const pickedFiles = new Map<string, string>()

function isObj(v: unknown): v is Record<string, unknown> {
  return !!v && typeof v === 'object' && !Array.isArray(v)
}

function slotNumber(v: unknown): number {
  if (typeof v !== 'number' || !Number.isInteger(v) || v < 1 || v > MAX_SLOT_NUMBER) throw new Error('Not a save slot')
  return v
}

function pickedPath(token: unknown): string {
  const path = typeof token === 'string' ? pickedFiles.get(token) : undefined
  if (!path) throw new Error('Pick the file again.')
  if (!existsSync(path)) throw new Error(`${basename(path)} isn't there any more.`)
  if (statSync(path).size > MAX_FILE_BYTES) throw new Error(`${basename(path)} is too big to be a WorldBox world.`)
  return path
}

export function checkSource(v: unknown): CoreSource {
  if (!isObj(v)) throw new Error('Nothing to open')
  const src = v as Partial<MapSource> & Record<string, unknown>
  switch (src.kind) {
    case 'slot': return { kind: 'slot', slot: slotNumber(src.slot) }
    case 'autosave':
      if (typeof src.id !== 'string' || !AUTOSAVE_ID.test(src.id)) throw new Error('Not an autosave')
      return { kind: 'autosave', id: src.id }
    case 'template':
      if (typeof src.id !== 'string' || src.id.length > 64) throw new Error('Unknown template')
      return { kind: 'template', id: src.id }
    case 'file': return { kind: 'file', path: pickedPath(src.token) }
    case 'blank': {
      const w = Number(src.widthChunks)
      const h = Number(src.heightChunks)
      if (!Number.isInteger(w) || !Number.isInteger(h) || w < 1 || h < 1 || w > MAX_BLANK_CHUNKS || h > MAX_BLANK_CHUNKS) throw new Error('Bad world size')
      if (typeof src.fill !== 'string' || !(BLANK_FILLS as readonly string[]).includes(src.fill)) throw new Error('Unknown starting tile')
      return { kind: 'blank', widthChunks: w, heightChunks: h, fill: src.fill }
    }
    case 'cells': {
      // a world made on the page from a picture: the worker checks the tiles like any painted grid
      const w = Number(src.width)
      const h = Number(src.height)
      if (!Number.isInteger(w) || !Number.isInteger(h) || w < 64 || h < 64 || w > MAX_BLANK_CHUNKS * 64 || h > MAX_BLANK_CHUNKS * 64) throw new Error('Bad world size')
      if (!(src.cells instanceof Uint16Array) || !Array.isArray(src.palette)) throw new Error('Bad tile data')
      return { kind: 'cells', name: typeof src.name === 'string' ? src.name.slice(0, 80) : '', width: w, height: h, palette: src.palette as string[], cells: src.cells }
    }
    default: throw new Error('Nothing to open')
  }
}

function checkStitchSource(v: unknown): CoreSource {
  if (isObj(v) && (v.kind === 'blank' || v.kind === 'cells')) throw new Error('Not a world to stitch')
  return checkSource(v as StitchSource)
}

const LAYOUTS = new Set(['row', 'column', 'grid'])
const MODES = new Set(['full', 'terrain_only'])
const DIPLOMACY = new Set(['keep', 'continent_war', 'peace'])

export function checkStitch(v: unknown): StitchRequest {
  if (!isObj(v) || !Array.isArray(v.sources)) throw new Error('Nothing to stitch')
  const r = v as unknown as StitchRequest
  if (!LAYOUTS.has(r.layout) || !MODES.has(r.mode) || !DIPLOMACY.has(r.diplomacy)) throw new Error('Bad stitch options')
  return {
    sources: r.sources,
    name: typeof r.name === 'string' ? r.name.slice(0, 80) : '',
    layout: r.layout,
    gapChunks: Number(r.gapChunks),
    borderChunks: Number(r.borderChunks),
    mode: r.mode,
    coastBlend: !!r.coastBlend,
    archipelago: !!r.archipelago,
    diplomacy: r.diplomacy,
    seed: Number(r.seed),
  }
}

function worldFileName(name: string): string {
  const clean = name.replace(/[^A-Za-z0-9 ._-]+/g, '').trim().replace(/\s+/g, '_') || 'world'
  return `${clean.slice(0, 60)}.wbox`
}

async function askSavePath(win: BrowserWindow | null, name: string): Promise<string | null> {
  if (!win) return null
  const res = await dialog.showSaveDialog(win, {
    title: 'Save world as',
    defaultPath: worldFileName(name),
    filters: [{ name: 'WorldBox world', extensions: ['wbox'] }],
  })
  if (res.canceled || !res.filePath) return null
  return res.filePath
}

async function target(win: BrowserWindow | null, t: unknown, name: string): Promise<CoreTarget | null> {
  if (!isObj(t)) throw new Error('Nowhere to save')
  if (t.kind === 'slot') return { kind: 'slot', slot: slotNumber(t.slot) }
  if (t.kind === 'file') {
    const path = await askSavePath(win, name)
    return path ? { kind: 'file', path } : null
  }
  throw new Error('Nowhere to save')
}

const failure = (err: unknown): SaveResult => ({ success: false, message: (err as Error)?.message ?? String(err) })

// ── Handlers ────────────────────────────────────────────────────────────────────────────────

export function setupMapEditorHandlers(getWindow: () => BrowserWindow | null) {
  const backend = new MapBackend()
  const be = async () => {
    await backend.usePaths(await mapPaths())
    return backend
  }
  /** Slot writes: refused while the game has that world open, and one writer at a time with Save Slots */
  const slotWrite = async (t: CoreTarget, confirmRunning: unknown, fn: () => Promise<SaveResult>): Promise<SaveResult> => {
    if (t.kind !== 'slot') return fn()
    const block = await writeGuard([t.slot], confirmRunning)
    if (block) return { success: false, message: block.message, code: block.code }
    return withSlotWrite(async () => {
      const res = await fn()
      // the same snapshot limit Save Slots keeps, or every Map Editor save would add a full
      // copy of the world that's never cleaned up
      if (res.success) {
        try { pruneSnapshots(slotSnapshotsRoot(), t.slot, loadSlotsSettings().snapshotKeep) } catch { /* next write tries again */ }
        noteAppWrite((await slotDirs()).savesDir, t.slot)
      }
      return res
    })
  }

  ipcMain.handle('map:catalog', async () => (await be()).call('catalog'))
  ipcMain.handle('map:choices', async () => (await be()).call('choices'))
  ipcMain.handle('map:open', async (_e, src: unknown) => {
    const s = checkSource(src)
    return (await be()).call('open', s)
  })
  ipcMain.handle('map:close', async () => (await be()).call('close'))

  ipcMain.handle('map:pickFile', async (): Promise<PickedFile | null> => {
    const win = getWindow()
    if (!win) return null
    const res = await dialog.showOpenDialog(win, {
      title: 'Open a WorldBox world',
      properties: ['openFile'],
      filters: [{ name: 'WorldBox world', extensions: ['wbox', 'wbax'] }, { name: 'All files', extensions: ['*'] }],
    })
    const path = res.canceled ? null : res.filePaths[0]
    if (!path) return null
    const token = randomUUID()
    pickedFiles.set(token, path)
    return { token, name: basename(path) }
  })

  ipcMain.handle('map:save', async (_e, req: unknown): Promise<SaveResult> => {
    try {
      if (!isObj(req)) throw new Error('Nothing to save')
      const r = req as unknown as SaveRequest
      const name = typeof r.name === 'string' ? r.name.slice(0, 80) : ''
      const t = await target(getWindow(), r.target, name)
      if (!t) return { success: false, canceled: true }
      const b = await be()
      return await slotWrite(t, r.confirmRunning, () => b.call<SaveResult>('save', { docId: Number(r.docId), target: t, name, palette: r.palette, cells: r.cells, life: r.life }))
    } catch (err) {
      return failure(err)
    }
  })

  ipcMain.handle('map:stitch', async (_e, req: unknown) => {
    try {
      const r = checkStitch(req)
      const sources = r.sources.map(checkStitchSource)
      return await (await be()).call('stitch', r, sources)
    } catch (err) {
      return { success: false, message: (err as Error).message }
    }
  })
  ipcMain.handle('map:openStitched', async () => (await be()).call('openStitched'))
  ipcMain.handle('map:saveStitched', async (_e, t: unknown, name: unknown, confirmRunning: unknown): Promise<SaveResult> => {
    try {
      const tt = await target(getWindow(), t, typeof name === 'string' ? name : 'Stitched World')
      if (!tt) return { success: false, canceled: true }
      const b = await be()
      return await slotWrite(tt, confirmRunning, () => b.call<SaveResult>('saveStitched', tt))
    } catch (err) {
      return failure(err)
    }
  })
}
