import { create } from 'zustand'
import { TileGrid } from '../../../shared/wbox/tiles'
import type { TileChange } from '../../../shared/wbox/edit'
import type { CatalogEntry, LifeEdit, MapDocument, Material, SourceLabel } from '../../../electron/ipc/mapEditorTypes'
import type { Catalog } from '../../../electron/ipc/mapEditorCore'
import { History } from '../../lib/map/history'
import { undo as undoChange, redo as redoChange } from '../../lib/map/paint'
import type { BrushShape } from '../../lib/map/paint'
import type { OverlayToggles } from '../../lib/map/raster'

export type Tool = 'brush' | 'rect' | 'fill' | 'replace' | 'pick' | 'pan' | 'life'

/** What the life tool places */
export type LifeMode = 'kingdom' | 'city' | 'units' | 'lair' | 'erase'

export interface LifeSettings {
  mode: LifeMode
  species: string
  /** units / lair size / kingdom & city settlers */
  count: number
  /** scatter or erase radius in tiles */
  radius: number
  /** kingdom & city reach, in 8x8-tile zones */
  zones: number
  /** the kingdom a new city joins */
  kingdomId: number
  name: string
}

/** What the canvas has to redraw: some cells, or everything */
export type Redraw = { cells: ArrayLike<number> } | 'all'

export interface Picked {
  /** catalog entry id, or "tile:<name>" for a tile picked off the map */
  id: string
  label: string
  color: number
  material: Material
}

interface MapState {
  catalog: Catalog | null
  setCatalog: (c: Catalog) => void

  doc: MapDocument | null
  /** The live tiles being painted (doc.cells is what was opened) */
  grid: TileGrid | null
  history: History
  /** Bumped on every edit, undo and redo, so buttons and counters re-render */
  rev: number
  dirty: boolean
  worldName: string
  source: SourceLabel | null
  setWorldName: (n: string) => void
  /** Open a document from the main process (replaces whatever was open) */
  load: (doc: MapDocument) => void
  close: () => void

  tool: Tool
  setTool: (t: Tool) => void
  picked: Picked | null
  pick: (p: Picked) => void
  brushSize: number
  setBrushSize: (n: number) => void
  brushShape: BrushShape
  setBrushShape: (s: BrushShape) => void
  fillDiagonal: boolean
  setFillDiagonal: (b: boolean) => void
  /** 0 = no limit */
  fillCap: number
  setFillCap: (n: number) => void
  overlays: OverlayToggles
  setOverlay: (k: keyof OverlayToggles, on: boolean) => void

  /** Kingdoms, cities, units and lairs placed (and areas cleared), applied when the world is saved */
  life: LifeEdit[]
  lifeSettings: LifeSettings
  setLife: (p: Partial<LifeSettings>) => void
  placeLife: (x: number, y: number) => LifeEdit | null
  undoLife: () => void
  removeLife: (i: number) => void
  clearLife: () => void

  commit: (c: TileChange) => void
  undo: () => void
  redo: () => void
  markSaved: (source?: SourceLabel) => void

  /** The canvas listens for this to redraw */
  redrawListeners: Set<(r: Redraw) => void>
  redraw: (r: Redraw) => void
}

export const MAX_BRUSH = 40

export const useMapStore = create<MapState>((set, get) => ({
  catalog: null,
  setCatalog: (catalog) => set({ catalog }),

  doc: null,
  grid: null,
  history: new History(),
  rev: 0,
  dirty: false,
  worldName: '',
  source: null,
  setWorldName: (worldName) => set({ worldName, dirty: true }),
  load: (doc) => {
    const grid = new TileGrid(doc.width, doc.height, [...doc.palette], doc.cells.slice())
    const history = new History()
    const ls = get().lifeSettings
    // keep the picked species if this world can have it, otherwise its most common one
    const species = doc.species.some(s => s.id === ls.species) ? ls.species : (doc.species[0]?.id ?? 'human')
    set({ doc, grid, history, rev: get().rev + 1, dirty: false, worldName: doc.name, source: doc.source, life: [], lifeSettings: { ...ls, species, kingdomId: doc.overlays.kingdoms[0]?.id ?? 0 } })
    get().redraw('all')
  },
  close: () => set({ doc: null, grid: null, history: new History(), dirty: false, worldName: '', source: null, life: [], rev: get().rev + 1 }),

  life: [],
  lifeSettings: { mode: 'kingdom', species: 'human', count: 12, radius: 6, zones: 1, kingdomId: 0, name: '' },
  setLife: (p) => set(s => ({ lifeSettings: { ...s.lifeSettings, ...p } })),
  placeLife: (x, y) => {
    const { lifeSettings: l, doc } = get()
    if (!doc) return null
    const seed = 1 + Math.floor(Math.random() * 2 ** 30)
    const name = l.name.trim().slice(0, 40)
    let e: LifeEdit
    switch (l.mode) {
      case 'kingdom': e = { kind: 'kingdom', x, y, species: l.species, name, radiusZones: l.zones, settlers: Math.max(2, l.count), seed }; break
      case 'city':
        if (!l.kingdomId) return null
        e = { kind: 'city', x, y, kingdomId: l.kingdomId, name, radiusZones: l.zones, settlers: l.count, seed }
        break
      case 'units': e = { kind: 'units', x, y, species: l.species, radius: l.radius, count: Math.max(1, l.count), seed }; break
      case 'lair': e = { kind: 'lair', x, y, species: l.species, count: Math.max(2, Math.min(60, l.count)), name, seed }; break
      case 'erase': e = { kind: 'erase', x, y, radius: l.radius }; break
    }
    set(s => ({ life: [...s.life, e], dirty: true, rev: s.rev + 1 }))
    return e
  },
  undoLife: () => set(s => {
    const life = s.life.slice(0, -1)
    return { life, rev: s.rev + 1, dirty: life.length > 0 || !s.history.clean || s.worldName !== s.doc?.name }
  }),
  removeLife: (i) => set(s => {
    const life = s.life.filter((_, j) => j !== i)
    return { life, rev: s.rev + 1, dirty: life.length > 0 || !s.history.clean || s.worldName !== s.doc?.name }
  }),
  clearLife: () => set(s => ({ life: [], rev: s.rev + 1, dirty: !s.history.clean || s.worldName !== s.doc?.name })),

  tool: 'brush',
  setTool: (tool) => set({ tool }),
  picked: null,
  pick: (picked) => set(s => ({ picked, tool: s.tool === 'pick' ? 'brush' : s.tool })),
  brushSize: 2,
  setBrushSize: (n) => set({ brushSize: Math.max(0, Math.min(MAX_BRUSH, Math.round(n))) }),
  brushShape: 'circle',
  setBrushShape: (brushShape) => set({ brushShape }),
  fillDiagonal: false,
  setFillDiagonal: (fillDiagonal) => set({ fillDiagonal }),
  fillCap: 0,
  setFillCap: (fillCap) => set({ fillCap }),
  overlays: { territory: true, buildings: true, units: false },
  setOverlay: (k, on) => set(s => ({ overlays: { ...s.overlays, [k]: on } })),

  commit: (c) => {
    if (!c.indices.length) return
    const { history } = get()
    history.push(c)
    set(s => ({ rev: s.rev + 1, dirty: true }))
  },
  undo: () => {
    const { history, grid } = get()
    if (!grid) return
    const c = history.undo()
    if (!c) return
    undoChange(grid, c)
    set(s => ({ rev: s.rev + 1, dirty: !history.clean || s.worldName !== s.doc?.name || s.life.length > 0 }))
    get().redraw({ cells: c.indices })
  },
  redo: () => {
    const { history, grid } = get()
    if (!grid) return
    const c = history.redo()
    if (!c) return
    redoChange(grid, c)
    set(s => ({ rev: s.rev + 1, dirty: !history.clean || s.worldName !== s.doc?.name || s.life.length > 0 }))
    get().redraw({ cells: c.indices })
  },
  markSaved: (source) => {
    const { history, doc, worldName } = get()
    history.markSaved()
    set(s => ({
      dirty: false,
      life: [],
      rev: s.rev + 1,
      source: source ?? s.source,
      doc: doc ? { ...doc, name: worldName.trim() || doc.name } : doc,
    }))
  },

  redrawListeners: new Set(),
  redraw: (r) => { for (const l of get().redrawListeners) l(r) },
}))

export function entryToPicked(e: CatalogEntry): Picked {
  return { id: e.id, label: e.label, color: e.color, material: e.material }
}

export const prettyTile = (name: string) =>
  name.split(':').map(p => p.replace(/_/g, ' ')).reverse().join(' on ').replace(/^\w/, c => c.toUpperCase())
