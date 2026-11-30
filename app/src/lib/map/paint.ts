// Painting on the open world's tiles, in the page. Every tool works through a Stroke, which
// records each cell's tile from before the stroke touched it, so a whole drag or fill is one
// undo step. Pure TypeScript on the shared TileGrid (no Node).

import type { TileGrid } from '../../../shared/wbox/tiles'
import type { TileChange } from '../../../shared/wbox/edit'
import type { Material } from '../../../electron/ipc/mapEditorTypes'
import { resolveMaterial } from '../../../electron/ipc/mapMaterial'

export type BrushShape = 'circle' | 'square'

export class Stroke {
  private idx: number[] = []
  private before: number[] = []
  private touched: Uint8Array
  // material lookups per palette index: what an old tile becomes (-1 = leave it)
  private resolved = new Map<number, number>()
  // cells changed since the last drain(), for redrawing while the stroke is going
  private pending: number[] = []
  minX = Infinity
  minY = Infinity
  maxX = -Infinity
  maxY = -Infinity

  constructor(readonly grid: TileGrid, readonly material: Material) {
    this.touched = new Uint8Array(grid.width * grid.height)
  }

  /** What this stroke's material puts on a cell that currently holds palette index `cur` */
  target(cur: number): number {
    let v = this.resolved.get(cur)
    if (v === undefined) {
      const name = resolveMaterial(this.material, this.grid.palette[cur])
      v = name === null ? -1 : this.grid.indexOf(name)
      this.resolved.set(cur, v)
    }
    return v
  }

  /** Paint one cell (flat index) */
  put(i: number): void {
    const cells = this.grid.cells
    const cur = cells[i]
    const v = this.target(cur)
    if (v < 0 || v === cur) return
    if (!this.touched[i]) {
      this.touched[i] = 1
      this.idx.push(i)
      this.before.push(cur)
      const w = this.grid.width
      const y = (i / w) | 0
      const x = i - y * w
      if (x < this.minX) this.minX = x
      if (x > this.maxX) this.maxX = x
      if (y < this.minY) this.minY = y
      if (y > this.maxY) this.maxY = y
    }
    cells[i] = v
    this.pending.push(i)
  }

  /** Cells changed since the last call */
  drain(): number[] {
    const p = this.pending
    this.pending = []
    return p
  }

  get size(): number {
    return this.idx.length
  }

  /** The finished change (cells painted back to what they were are left out) */
  done(): TileChange {
    const cells = this.grid.cells
    const idx: number[] = []
    const b: number[] = []
    const a: number[] = []
    for (let k = 0; k < this.idx.length; k++) {
      const i = this.idx[k]
      if (cells[i] === this.before[k]) continue
      idx.push(i)
      b.push(this.before[k])
      a.push(cells[i])
    }
    return { indices: Uint32Array.from(idx), before: Uint16Array.from(b), after: Uint16Array.from(a) }
  }
}

/** One brush dab: every tile within `radius` of (cx, cy). Radius 0 is one tile. */
export function dab(s: Stroke, cx: number, cy: number, radius: number, shape: BrushShape): void {
  const g = s.grid
  const r = Math.max(0, Math.floor(radius))
  const r2 = (r + 0.5) * (r + 0.5)
  const y0 = Math.max(0, cy - r)
  const y1 = Math.min(g.height - 1, cy + r)
  const x0 = Math.max(0, cx - r)
  const x1 = Math.min(g.width - 1, cx + r)
  for (let y = y0; y <= y1; y++) {
    const dy = y - cy
    for (let x = x0; x <= x1; x++) {
      const dx = x - cx
      if (shape === 'circle' && dx * dx + dy * dy > r2) continue
      s.put(y * g.width + x)
    }
  }
}

/** Dabs along the line from (x0, y0) to (x1, y1), so a fast drag leaves no gaps */
export function line(s: Stroke, x0: number, y0: number, x1: number, y1: number, radius: number, shape: BrushShape): void {
  const dist = Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0))
  const step = Math.max(1, Math.floor(Math.max(1, radius) / 2))
  const n = Math.max(1, Math.ceil(dist / step))
  for (let k = 0; k <= n; k++) {
    const t = n === 0 ? 0 : k / n
    dab(s, Math.round(x0 + (x1 - x0) * t), Math.round(y0 + (y1 - y0) * t), radius, shape)
  }
}

/** The rectangle between two corners, inclusive, clamped to the map */
export function rect(s: Stroke, x0: number, y0: number, x1: number, y1: number): void {
  const g = s.grid
  const xa = Math.max(0, Math.min(x0, x1))
  const xb = Math.min(g.width - 1, Math.max(x0, x1))
  const ya = Math.max(0, Math.min(y0, y1))
  const yb = Math.min(g.height - 1, Math.max(y0, y1))
  for (let y = ya; y <= yb; y++) for (let x = xa; x <= xb; x++) s.put(y * g.width + x)
}

export interface FillOptions {
  /** Spread diagonally too (8-way). Default 4-way. */
  diagonal?: boolean
  /** Stop after this many tiles. Default: no limit. */
  maxTiles?: number
}

/**
 * Fill the connected area of exactly the clicked tile. Returns how many tiles the area had
 * (up to the cap) and whether the cap cut it short.
 */
export function fill(s: Stroke, x: number, y: number, opts: FillOptions = {}): { tiles: number; capped: boolean } {
  const g = s.grid
  if (!g.inBounds(x, y)) return { tiles: 0, capped: false }
  const { width, height, cells } = g
  const start = y * width + x
  const match = cells[start]
  const v = s.target(match)
  if (v < 0 || v === match) return { tiles: 0, capped: false }
  const max = opts.maxTiles && opts.maxTiles > 0 ? opts.maxTiles : Infinity
  const seen = new Uint8Array(width * height)
  // an Int32Array stack: a plain array of 2M numbers is much slower on a giant ocean
  let stack = new Int32Array(1024)
  let sp = 0
  stack[sp++] = start
  seen[start] = 1
  let count = 0
  const diag = !!opts.diagonal
  while (sp > 0) {
    if (count >= max) return { tiles: count, capped: true }
    const i = stack[--sp]
    s.put(i)
    count++
    const cy = (i / width) | 0
    const cx = i - cy * width
    for (let k = 0; k < (diag ? 8 : 4); k++) {
      const nx = cx + DX[k]
      const ny = cy + DY[k]
      if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue
      const ni = ny * width + nx
      if (seen[ni] || cells[ni] !== match) continue
      seen[ni] = 1
      if (sp === stack.length) {
        const bigger = new Int32Array(stack.length * 2)
        bigger.set(stack)
        stack = bigger
      }
      stack[sp++] = ni
    }
  }
  return { tiles: count, capped: false }
}

const DX = [1, -1, 0, 0, 1, 1, -1, -1]
const DY = [0, 0, 1, -1, 1, -1, 1, -1]

/** Every tile of one exact type, map-wide */
export function replaceAll(s: Stroke, fromIndex: number): number {
  const cells = s.grid.cells
  // the palette can hold the same name twice (from the save); match by name
  const name = s.grid.palette[fromIndex]
  const same = new Uint8Array(s.grid.palette.length)
  s.grid.palette.forEach((n, i) => { if (n === name) same[i] = 1 })
  let n = 0
  for (let i = 0; i < cells.length; i++) {
    if (cells[i] < same.length && same[cells[i]]) {
      s.put(i)
      n++
    }
  }
  return n
}

export function undo(grid: TileGrid, c: TileChange): void {
  for (let k = c.indices.length - 1; k >= 0; k--) grid.cells[c.indices[k]] = c.before[k]
}

export function redo(grid: TileGrid, c: TileChange): void {
  for (let k = 0; k < c.indices.length; k++) grid.cells[c.indices[k]] = c.after[k]
}

/** Bounding box of a change, or null for an empty one */
export function changeBounds(c: TileChange, width: number): { x0: number; y0: number; x1: number; y1: number } | null {
  if (!c.indices.length) return null
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity
  for (const i of c.indices) {
    const y = (i / width) | 0
    const x = i - y * width
    if (x < x0) x0 = x
    if (x > x1) x1 = x
    if (y < y0) y0 = y
    if (y > y1) y1 = y
  }
  return { x0, y0, x1, y1 }
}

/**
 * Units and town buildings a change put under water or lava (where there was none before).
 * `mask` has bit 1 for a building's tile and bit 2 for a unit's.
 */
export function drownedBy(c: TileChange, palette: string[], mask: Uint8Array, isHazard: (name: string) => boolean, buildingCount: Uint16Array, unitCount: Uint16Array): { buildings: number; units: number } {
  let buildings = 0
  let units = 0
  for (let k = 0; k < c.indices.length; k++) {
    const i = c.indices[k]
    const m = mask[i]
    if (!m) continue
    if (!isHazard(palette[c.after[k]]) || isHazard(palette[c.before[k]])) continue
    if (m & 1) buildings += buildingCount[i]
    if (m & 2) units += unitCount[i]
  }
  return { buildings, units }
}
