// The Map Editor's file side: opening worlds, building what the page paints on, saving back to
// slots or files, and stitching. No Electron in here: it runs in a worker thread (mapEditorWorker.ts)
// and the tests call it directly.

import { existsSync, readdirSync, readFileSync, statSync } from 'fs'
import { join, basename } from 'path'
import {
  CHUNK_SIZE,
  ZONE_SIZE,
  KINGDOM_PALETTE,
  TileGrid,
  assembleBlankSave,
  commitTiles,
  decodeTiles,
  downscaleRgba,
  encodePng,
  renderGamePreview,
  gameTileColor,
  generateTemplateWorld,
  isTemplateId,
  listSaveSlots,
  listTemplates,
  readSlot,
  readMeta,
  readWboxFile,
  renameWorld,
  renderMapPng,
  slotDir,
  stitchWorlds,
  verifySave,
  writeSlot,
  writeWboxFile,
  SLOT_FILES,
  type SaveData,
  type TileChange,
} from '../../shared/wbox'
import { KNOWN_SPECIES, applyLifeEdits, checkLifeEdits, speciesInWorld, standable, type LifeEdit } from '../../shared/wbox/life'
import {
  BLANK_FILLS,
  MAX_BLANK_CHUNKS,
  type AutosaveChoice,
  type CatalogEntry,
  type CatalogGroup,
  type KingdomInfo,
  type MapDocument,
  type MapStatsSummary,
  type OpenChoices,
  type SaveResult,
  type SourceLabel,
  type SpeciesChoice,
  type StitchPreview,
  type StitchRequest,
} from './mapEditorTypes'
import { BIOMES, TOPS, TOP_BASES } from './mapMaterial'

// ── Sources the worker understands (file tokens already turned into paths by the main process) ──

export type CoreSource =
  | { kind: 'slot'; slot: number }
  | { kind: 'autosave'; id: string }
  | { kind: 'template'; id: string }
  | { kind: 'file'; path: string }
  | { kind: 'blank'; widthChunks: number; heightChunks: number; fill: string }
  | { kind: 'cells'; name: string; width: number; height: number; palette: string[]; cells: Uint16Array }

export type CoreTarget = { kind: 'slot'; slot: number } | { kind: 'file'; path: string }

export interface CoreSaveRequest {
  docId: number
  target: CoreTarget
  name: string
  palette: string[]
  cells: Uint16Array
  life?: LifeEdit[]
}

export interface CorePaths {
  savesDir: string
  autosavesDir: string
  snapshotsRoot: string
}

// ── Tile catalog ─────────────────────────────────────────────────────────────────────────────

const WATER = ['deep_ocean', 'close_ocean', 'shallow_waters']
const PITS = ['pit_deep_ocean', 'pit_close_ocean', 'pit_shallow_waters']
const GROUND = ['sand', 'soil_low', 'soil_high']
const MOUNTAINS = ['hills', 'mountains', 'summit']
const LAVA = ['lava0', 'lava1', 'lava2', 'lava3']

const pretty = (id: string) => id.replace(/_/g, ' ').replace(/^\w/, c => c.toUpperCase())

const packRgb = (c: readonly [number, number, number]) => (c[0] << 16) | (c[1] << 8) | c[2]

export function tileColorRgb(name: string): number {
  return packRgb(gameTileColor(name))
}

export interface Catalog {
  entries: CatalogEntry[]
  /** Colors for every tile name a catalog material can produce */
  colors: Record<string, number>
}

export function buildCatalog(): Catalog {
  const entries: CatalogEntry[] = []
  const colors: Record<string, number> = {}
  const plain = (group: CatalogGroup, ids: string[]) => {
    for (const id of ids) {
      colors[id] = tileColorRgb(id)
      entries.push({ id, label: pretty(id), group, color: colors[id], material: { kind: 'tile', tile: id } })
    }
  }
  plain('Water', WATER)
  plain('Ground', GROUND)
  plain('Mountains', MOUNTAINS)
  plain('Lava', LAVA)
  for (const b of BIOMES) {
    const low = `soil_low:${b}_low`
    const high = `soil_high:${b}_high`
    colors[low] = tileColorRgb(low)
    colors[high] = tileColorRgb(high)
    entries.push({ id: `biome:${b}`, label: pretty(b), group: 'Biomes', color: colors[low], material: { kind: 'biome', biome: b } })
  }
  for (const t of TOPS) {
    for (const base of TOP_BASES) {
      const name = `${base}:${t}`
      colors[name] = tileColorRgb(name)
    }
    entries.push({ id: `top:${t}`, label: pretty(t), group: 'Roads & walls', color: colors[`soil_low:${t}`], material: { kind: 'top', top: t } })
  }
  entries.push({ id: 'bare', label: 'Bare ground', group: 'Roads & walls', color: tileColorRgb('soil_low'), material: { kind: 'bare' } })
  plain('Pits', PITS)
  return { entries, colors }
}

// ── Building a document for the page ────────────────────────────────────────────────────────

// Trees, plants, crops and ore are buildings in the save too (200k of them on a giant map).
// The overlay and the "you're drowning a town" warning only care about the rest
const NATURE = /(_tree|tree_|_plant|plant_|flower|fruit_bush|wheat|poop|green_herb|^mushroom_|^mineral_|cacti|palm|bush|herb|^stone|^rock)/

export function isTownBuilding(assetId: string): boolean {
  return !!assetId && !NATURE.test(assetId)
}

function num(v: unknown, d = 0): number {
  const n = typeof v === 'number' ? v : Number(v)
  return Number.isFinite(n) ? Math.trunc(n) : d
}

export function kingdomColor(k: Record<string, unknown>, i: number): number {
  const cid = num('color_id' in k ? k.color_id : i)
  const n = KINGDOM_PALETTE.length
  return packRgb(KINGDOM_PALETTE[((cid % n) + n) % n])
}

export function buildOverlays(data: SaveData, width: number, height: number) {
  const zonesW = Math.ceil(width / ZONE_SIZE)
  const zonesH = Math.ceil(height / ZONE_SIZE)
  const zoneOwner = new Int16Array(zonesW * zonesH).fill(-1)
  const kingdoms: KingdomInfo[] = []
  const kIndex = new Map<number, number>()
  ;(data.kingdoms ?? []).forEach((k, i) => {
    const rec = k as Record<string, unknown>
    const id = num(rec.id, -1)
    if (id <= 0 || kIndex.has(id) || kingdoms.length >= 0x7fff) return
    kIndex.set(id, kingdoms.length)
    kingdoms.push({ id, name: String(rec.name ?? `Kingdom ${id}`), colorId: num('color_id' in rec ? rec.color_id : i), color: kingdomColor(rec, i) })
  })
  for (const city of data.cities ?? []) {
    const rec = city as Record<string, unknown>
    const ki = kIndex.get(num(rec.kingdomID, -1))
    if (ki === undefined) continue
    for (const z of (city.zones ?? []) as Record<string, unknown>[]) {
      const zx = num(z.x)
      const zy = num(z.y)
      if (zx >= 0 && zy >= 0 && zx < zonesW && zy < zonesH) zoneOwner[zy * zonesW + zx] = ki
    }
  }
  const buildings: number[] = []
  for (const b of data.buildings ?? []) {
    const rec = b as Record<string, unknown>
    if (!isTownBuilding(String(rec.asset_id ?? ''))) continue
    const x = num(rec.mainX)
    const y = num(rec.mainY)
    if (x >= 0 && y >= 0 && x < width && y < height) buildings.push(y * width + x)
  }
  const units: number[] = []
  for (const a of data.actors_data ?? []) {
    const rec = a as Record<string, unknown>
    const x = num(rec.x)
    const y = num(rec.y)
    if (x >= 0 && y >= 0 && x < width && y < height) units.push(y * width + x)
  }
  return {
    zoneOwner,
    zonesW,
    zonesH,
    kingdoms,
    buildings: Uint32Array.from(buildings),
    units: Uint32Array.from(units),
  }
}

export function statsOf(data: SaveData, townBuildings: number): MapStatsSummary {
  const ms = (data.mapStats ?? {}) as Record<string, unknown>
  return {
    name: String(ms.name ?? 'Unnamed world'),
    year: num(ms.history_current_year, 0),
    kingdoms: (data.kingdoms ?? []).length,
    cities: (data.cities ?? []).length,
    units: (data.actors_data ?? []).length,
    buildings: townBuildings,
  }
}

/** What the life tools can place: the world's own species first, then the game's others */
export function speciesChoices(data: SaveData): SpeciesChoice[] {
  const own: SpeciesChoice[] = speciesInWorld(data).map(s => ({ id: s.id, units: s.units, civ: s.civ, kingdoms: s.kingdoms }))
  const seen = new Set(own.map(s => s.id))
  for (const id of KNOWN_SPECIES) if (!seen.has(id)) own.push({ id, units: 0, civ: 0, kingdoms: 0 })
  return own
}

export function buildDocument(docId: number, data: SaveData, grid: TileGrid, source: SourceLabel): MapDocument {
  const overlays = buildOverlays(data, grid.width, grid.height)
  const stats = statsOf(data, overlays.buildings.length)
  return {
    docId,
    name: stats.name,
    source,
    width: grid.width,
    height: grid.height,
    palette: [...grid.palette],
    colors: grid.palette.map(tileColorRgb),
    cells: grid.cells.slice(),
    overlays,
    stats,
    fire: (data.fire ?? []).length,
    frozen: (data.frozen_tiles ?? []).length,
    species: speciesChoices(data),
  }
}

// ── Choosing what to open ──────────────────────────────────────────────────────────────────

function thumb(path: string): string {
  try {
    if (!existsSync(path)) return ''
    const bytes = readFileSync(path)
    // the game's own 32x32 icons are tiny; anything big here isn't one
    if (bytes.length > 256 * 1024) return ''
    return `data:image/png;base64,${bytes.toString('base64')}`
  } catch {
    return ''
  }
}

export const AUTOSAVE_ID = /^[A-Za-z0-9_-]{1,64}$/

function autosaveFile(autosavesDir: string, id: string): string | null {
  if (!AUTOSAVE_ID.test(id)) throw new Error('Not an autosave')
  const dir = join(autosavesDir, id)
  for (const name of ['map.wbax', 'map.wbox']) {
    const p = join(dir, name)
    if (existsSync(p)) return p
  }
  return null
}

export function listAutosaves(autosavesDir: string, max = 30): AutosaveChoice[] {
  if (!autosavesDir || !existsSync(autosavesDir)) return []
  const out: AutosaveChoice[] = []
  for (const e of readdirSync(autosavesDir, { withFileTypes: true })) {
    if (!e.isDirectory() || !AUTOSAVE_ID.test(e.name)) continue
    const file = autosaveFile(autosavesDir, e.name)
    if (!file) continue
    const dir = join(autosavesDir, e.name)
    let name = e.name
    let size = ''
    try {
      const m = readMeta(join(dir, SLOT_FILES.meta))
      name = String(m.mapStats?.name ?? e.name)
      size = `${m.width ?? '?'}x${m.height ?? '?'}`
    } catch { /* no meta: folder name it is */ }
    out.push({ id: e.name, name, size, modifiedMs: statSync(file).mtimeMs, thumb: '' })
  }
  out.sort((a, b) => b.modifiedMs - a.modifiedMs)
  const top = out.slice(0, max)
  for (const a of top) a.thumb = thumb(join(autosavesDir, a.id, SLOT_FILES.previewSmall))
  return top
}

const templateThumbs = new Map<string, string>()

/** A 64x64 preview of a built-in template (generated once, then remembered) */
function templateThumb(id: string): string {
  let t = templateThumbs.get(id)
  if (t === undefined) {
    try {
      const small = downscaleRgba(renderGamePreview(generateTemplateWorld(id)), 64)
      t = `data:image/png;base64,${encodePng(small.rgba, small.width, small.height, 4).toString('base64')}`
    } catch {
      t = ''
    }
    templateThumbs.set(id, t)
  }
  return t
}

export function listOpenChoices(paths: CorePaths): OpenChoices {
  const templates = listTemplates().map(t => ({ id: t.id, name: t.name, description: t.description, thumb: templateThumb(t.id) }))
  try {
    const listing = listSaveSlots(paths.savesDir)
    const slots = listing.slots.map(s => ({
      slot: s.slot,
      occupied: s.occupied,
      name: s.name,
      size: s.size,
      modifiedMs: s.modifiedMs,
      thumb: s.occupied ? thumb(join(slotDir(paths.savesDir, s.slot), SLOT_FILES.previewSmall)) : '',
    }))
    return {
      savesDir: paths.savesDir,
      slots,
      autosaves: listAutosaves(paths.autosavesDir),
      templates,
      problem: listing.exists ? undefined : "WorldBox's saves folder doesn't exist yet. Play the game once, or save a world from here to create it.",
    }
  } catch (err) {
    return { savesDir: paths.savesDir, slots: [], autosaves: [], templates, problem: (err as Error).message }
  }
}

// ── Loading ─────────────────────────────────────────────────────────────────────────────────

export interface LoadedWorld {
  data: SaveData
  label: SourceLabel
  /** Mods the game listed in the slot's map.meta, carried over when it's written back */
  modsActive?: string[]
}

export function loadSource(src: CoreSource, paths: CorePaths): LoadedWorld {
  switch (src.kind) {
    case 'slot': {
      const { data, meta } = readSlot(paths.savesDir, src.slot)
      const mods = Array.isArray(meta?.modsActive) ? (meta!.modsActive as unknown[]).filter((m): m is string => typeof m === 'string') : undefined
      return { data, label: { kind: 'slot', slot: src.slot, label: `Slot ${src.slot}` }, modsActive: mods }
    }
    case 'autosave': {
      const file = autosaveFile(paths.autosavesDir, src.id)
      if (!file) throw new Error("That autosave isn't there any more.")
      return { data: readWboxFile(file), label: { kind: 'autosave', label: 'Autosave' } }
    }
    case 'template': {
      if (!isTemplateId(src.id)) throw new Error('Unknown template')
      return { data: generateTemplateWorld(src.id), label: { kind: 'template', label: 'Template' } }
    }
    case 'file':
      return { data: readWboxFile(src.path), label: { kind: 'file', label: basename(src.path) } }
    case 'blank': {
      const w = src.widthChunks
      const h = src.heightChunks
      if (!Number.isInteger(w) || !Number.isInteger(h) || w < 1 || h < 1 || w > MAX_BLANK_CHUNKS || h > MAX_BLANK_CHUNKS) {
        throw new Error(`A new world is 1 to ${MAX_BLANK_CHUNKS} chunks on each side`)
      }
      if (!(BLANK_FILLS as readonly string[]).includes(src.fill)) throw new Error('Unknown starting tile')
      const grid = TileGrid.filled(w * CHUNK_SIZE, h * CHUNK_SIZE, src.fill)
      return { data: assembleBlankSave('New World', grid), label: { kind: 'blank', label: 'New world' } }
    }
    case 'cells': {
      const { width, height } = src
      const ok = (n: number) => Number.isInteger(n) && n >= CHUNK_SIZE && n % CHUNK_SIZE === 0 && n <= MAX_BLANK_CHUNKS * CHUNK_SIZE
      if (!ok(width) || !ok(height)) throw new Error(`A new world is 1 to ${MAX_BLANK_CHUNKS} chunks on each side`)
      const grid = gridFromPage(width, height, src.palette, src.cells)
      const name = String(src.name ?? '').trim().slice(0, 80) || 'New World'
      return { data: assembleBlankSave(name, grid), label: { kind: 'cells', label: 'From a picture' } }
    }
  }
}

// ── Checking what the page sends back ───────────────────────────────────────────────────────

const TILE_NAME = /^[a-z0-9_]{1,48}(:[a-z0-9_]{1,48})?$/

/** The page's edited grid, checked: right size, sane tile names, every cell in the palette */
export function gridFromPage(width: number, height: number, palette: unknown, cells: unknown): TileGrid {
  if (!Array.isArray(palette) || palette.length === 0 || palette.length > 0xffff) throw new Error('Bad tile palette')
  for (const p of palette) if (typeof p !== 'string' || !TILE_NAME.test(p)) throw new Error(`Bad tile name: ${String(p).slice(0, 60)}`)
  if (!(cells instanceof Uint16Array)) throw new Error('Bad tile data')
  if (cells.length !== width * height) throw new Error(`Tile data is ${cells.length} cells, the world has ${width * height}`)
  const n = palette.length
  for (let i = 0; i < cells.length; i++) if (cells[i] >= n) throw new Error('Tile data points past the palette')
  return new TileGrid(width, height, [...(palette as string[])], cells.slice())
}

/** Cells whose tile differs between two grids of the same size, as a change record for commitTiles */
export function repaintedCells(before: TileGrid, after: TileGrid): TileChange {
  const idx: number[] = []
  const bNames = before.palette
  const aNames = after.palette
  const bc = before.cells
  const ac = after.cells
  for (let i = 0; i < ac.length; i++) if (aNames[ac[i]] !== bNames[bc[i]]) idx.push(i)
  return { indices: Uint32Array.from(idx), before: new Uint16Array(0), after: new Uint16Array(0) }
}

/** verifySave problems in `after` that weren't already in the world when it was opened */
export function newProblems(baseline: string[], after: string[]): string[] {
  const seen = new Set(baseline)
  return after.filter(p => !seen.has(p))
}

// ── The session: one open world, plus the last stitch ───────────────────────────────────────

interface OpenWorld {
  docId: number
  data: SaveData
  /** The tiles as last opened/saved, to tell what was repainted */
  grid: TileGrid
  source: CoreSource | { kind: 'stitched' }
  label: SourceLabel
  baseline: string[]
  modsActive?: string[]
  /** map.wbox's modified time when this world was read from (or last written to) its slot */
  slotMtime?: number
}

export class MapEditorSession {
  private current: OpenWorld | null = null
  private stitched: SaveData | null = null
  private nextDocId = 1

  constructor(private paths: CorePaths) {}

  /** The saves folder can change (Save Slots settings); the open world stays open */
  setPaths(paths: CorePaths): void {
    this.paths = { ...paths }
  }

  private slotMtime(slot: number): number | undefined {
    try {
      return statSync(join(slotDir(this.paths.savesDir, slot), SLOT_FILES.map)).mtimeMs
    } catch {
      return undefined
    }
  }

  choices(): OpenChoices {
    return listOpenChoices(this.paths)
  }

  open(src: CoreSource): MapDocument {
    const { data, label, modsActive } = loadSource(src, this.paths)
    return this.adopt(data, src, label, modsActive)
  }

  private adopt(data: SaveData, source: OpenWorld['source'], label: SourceLabel, modsActive?: string[]): MapDocument {
    const grid = decodeTiles(data)
    const docId = this.nextDocId++
    const slotMtime = source.kind === 'slot' ? this.slotMtime(source.slot) : undefined
    this.current = { docId, data, grid, source, label, baseline: verifySave(data), modsActive, slotMtime }
    return buildDocument(docId, data, grid, label)
  }

  close(): void {
    this.current = null
  }

  save(req: CoreSaveRequest): SaveResult {
    const cur = this.current
    if (!cur || cur.docId !== req.docId) return { success: false, message: 'That world was closed. Open it again.' }
    const grid = gridFromPage(cur.grid.width, cur.grid.height, req.palette, req.cells)
    // work on a copy, so a refused save leaves the open world as it was. A shallow one is
    // enough: renaming replaces mapStats.name and commitTiles assigns new tile arrays and
    // fire/frost lists rather than changing the old ones (a deep copy of a giant world is slow)
    let data: SaveData = { ...cur.data, mapStats: { ...(cur.data.mapStats ?? {}) } }
    const name = String(req.name ?? '').trim()
    if (name) renameWorld(data, name.slice(0, 80))
    commitTiles(data, grid, [repaintedCells(cur.grid, grid)])
    let life: SaveResult['life']
    let data2 = data
    const edits = checkLifeEdits(req.life, grid.width, grid.height)
    if (edits.length) {
      // life edits change records all over the world (cities, kings, families...): work on a full
      // copy so a refused save still leaves the open world exactly as it was
      data2 = structuredClone(data)
      life = applyLifeEdits(data2, edits, (x, y) => grid.inBounds(x, y) && standable(grid.get(x, y)))
    }
    const problems = newProblems(cur.baseline, verifySave(data2))
    if (problems.length) return { success: false, message: 'The edited world failed its integrity check, so nothing was written.', problems, life }
    // the reloaded document, when life edits changed what's on the map
    const changedLife = !!life && (life.added > 0 || life.removed > 0 || life.cities > 0)
    data = data2

    if (req.target.kind === 'file') {
      writeWboxFile(data, req.target.path)
      cur.data = data
      cur.grid = grid
      return { success: true, where: basename(req.target.path), source: cur.label, life, doc: changedLife ? buildDocument(cur.docId, data, grid, cur.label) : undefined }
    }
    const slot = req.target.slot
    // the history database belongs to the world that was in the slot: keep it only when this is
    // that same world going back where it came from
    const sameWorld = cur.source.kind === 'slot' && cur.source.slot === slot
    // the game (or the Save Slots page) saved this slot after it was opened here: writing now
    // would throw that away without anyone noticing
    if (sameWorld && cur.slotMtime !== undefined && this.slotMtime(slot) !== cur.slotMtime) {
      return {
        success: false,
        code: 'changed',
        message: `Slot ${slot} was saved by something else (the game, or Save Slots) after you opened it here. Save to another slot, or open slot ${slot} again to see its new version.`,
      }
    }
    const res = writeSlot(this.paths.savesDir, slot, data, {
      snapshotsRoot: this.paths.snapshotsRoot,
      statsDb: sameWorld ? 'keep' : 'remove',
      grid,
      meta: cur.modsActive ? { modsActive: cur.modsActive } : undefined,
      reason: 'before saving from the Map Editor',
    })
    cur.data = data
    cur.grid = grid
    cur.source = { kind: 'slot', slot }
    cur.label = { kind: 'slot', slot, label: `Slot ${slot}` }
    cur.slotMtime = this.slotMtime(slot)
    return {
      success: true,
      where: `slot ${slot}`,
      slot,
      snapshot: res.snapshot?.dir ?? null,
      removedStats: res.removedStats,
      source: cur.label,
      life,
      doc: changedLife ? buildDocument(cur.docId, data, grid, cur.label) : undefined,
    }
  }

  stitch(req: StitchRequest, sources: CoreSource[]): StitchPreview {
    if (sources.length < 2) return { success: false, message: 'Pick at least 2 worlds or templates.' }
    if (sources.length > 9) return { success: false, message: 'Stitch at most 9 worlds at once.' }
    const worlds = sources.map(s => loadSource(s, this.paths).data)
    const merged = stitchWorlds(worlds, {
      name: String(req.name || 'Stitched World').trim().slice(0, 80) || 'Stitched World',
      layout: req.layout,
      gap_chunks: clampInt(req.gapChunks, 0, 8, 2),
      border_chunks: clampInt(req.borderChunks, 0, 4, 0),
      mode: req.mode,
      coast_blend: !!req.coastBlend,
      archipelago: !!req.archipelago,
      diplomacy_preset: req.diplomacy,
      seed: clampInt(req.seed, 0, 2 ** 31 - 1, 42),
    })
    const problems = verifySave(merged)
    this.stitched = problems.length ? null : merged
    const grid = decodeTiles(merged)
    const png = renderMapPng(merged, { grid, showKingdoms: true, showBuildings: true })
    const overlays = buildOverlays(merged, grid.width, grid.height)
    return {
      success: problems.length === 0,
      message: problems.length ? 'The stitched world failed its integrity check.' : undefined,
      image: `data:image/png;base64,${png.toString('base64')}`,
      widthChunks: merged.width,
      heightChunks: merged.height,
      stats: statsOf(merged, overlays.buildings.length),
      problems,
    }
  }

  openStitched(): MapDocument {
    if (!this.stitched) throw new Error('Stitch some worlds first.')
    const data = structuredClone(this.stitched)
    return this.adopt(data, { kind: 'stitched' }, { kind: 'stitched', label: 'Stitched world' })
  }

  saveStitched(target: CoreTarget): SaveResult {
    if (!this.stitched) return { success: false, message: 'Stitch some worlds first.' }
    if (target.kind === 'file') {
      writeWboxFile(this.stitched, target.path)
      return { success: true, where: basename(target.path) }
    }
    const res = writeSlot(this.paths.savesDir, target.slot, this.stitched, {
      snapshotsRoot: this.paths.snapshotsRoot,
      statsDb: 'remove',
      reason: 'before writing a stitched world',
    })
    return { success: true, where: `slot ${target.slot}`, slot: target.slot, snapshot: res.snapshot?.dir ?? null, removedStats: res.removedStats }
  }
}

function clampInt(v: unknown, lo: number, hi: number, d: number): number {
  const n = Number(v)
  if (!Number.isFinite(n)) return d
  return Math.max(lo, Math.min(hi, Math.trunc(n)))
}
