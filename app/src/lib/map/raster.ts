// Turning tiles into pixels for the canvas: an RGBA buffer, one pixel per tile, top row first
// (image row = height - 1 - game y). Painting only redraws the cells that changed.

import type { MapOverlays } from '../../../electron/ipc/mapEditorTypes'

/** 0xRRGGBB to the canvas's little-endian RGBA as one Uint32 (alpha 255) */
export function rgbToAbgr(rgb: number): number {
  const r = (rgb >> 16) & 255
  const g = (rgb >> 8) & 255
  const b = rgb & 255
  return ((255 << 24) | (b << 16) | (g << 8) | r) >>> 0
}

export class PaletteColors {
  private abgr: number[]
  constructor(private palette: string[], colors: number[], private lookup: (name: string) => number) {
    this.abgr = colors.map(rgbToAbgr)
  }
  /** Colour of palette entry i (new entries added while painting are looked up by name) */
  at(i: number): number {
    while (this.abgr.length < this.palette.length) this.abgr.push(rgbToAbgr(this.lookup(this.palette[this.abgr.length])))
    return this.abgr[i]
  }
}

/** Fill the whole image */
export function drawAll(px: Uint32Array, cells: Uint16Array, width: number, height: number, colors: PaletteColors): void {
  for (let y = 0; y < height; y++) {
    const src = y * width
    const dst = (height - 1 - y) * width
    for (let x = 0; x < width; x++) px[dst + x] = colors.at(cells[src + x])
  }
}

/** Redraw some cells; returns the image-space box that changed (for putImageData) */
export function drawCells(px: Uint32Array, cells: Uint16Array, width: number, height: number, colors: PaletteColors, indices: ArrayLike<number>): { x: number; y: number; w: number; h: number } | null {
  if (!indices.length) return null
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity
  for (let k = 0; k < indices.length; k++) {
    const i = indices[k]
    const gy = (i / width) | 0
    const x = i - gy * width
    const iy = height - 1 - gy
    px[iy * width + x] = colors.at(cells[i])
    if (x < x0) x0 = x
    if (x > x1) x1 = x
    if (iy < y0) y0 = iy
    if (iy > y1) y1 = iy
  }
  return { x: x0, y: y0, w: x1 - x0 + 1, h: y1 - y0 + 1 }
}

export interface OverlayToggles {
  territory: boolean
  buildings: boolean
  units: boolean
}

const BUILDING = rgbToAbgr(0xf5e0dc) // Rosewater
const UNIT = rgbToAbgr(0xf38ba8) // Red

function withAlpha(abgr: number, a: number): number {
  return ((abgr & 0x00ffffff) | (Math.round(a * 255) << 24)) >>> 0
}

/** Kingdom territory (tinted zones with a stronger edge), town buildings and units, on a transparent image */
export function drawOverlays(px: Uint32Array, width: number, height: number, o: MapOverlays, show: OverlayToggles): void {
  px.fill(0)
  if (show.territory && o.kingdoms.length) {
    const fillC = o.kingdoms.map(k => withAlpha(rgbToAbgr(k.color), 0.28))
    const edgeC = o.kingdoms.map(k => withAlpha(rgbToAbgr(k.color), 0.85))
    const { zonesW, zonesH, zoneOwner } = o
    const owner = (zx: number, zy: number) => (zx < 0 || zy < 0 || zx >= zonesW || zy >= zonesH ? -1 : zoneOwner[zy * zonesW + zx])
    for (let zy = 0; zy < zonesH; zy++) {
      for (let zx = 0; zx < zonesW; zx++) {
        const k = zoneOwner[zy * zonesW + zx]
        if (k < 0) continue
        const top = owner(zx, zy + 1) !== k
        const bot = owner(zx, zy - 1) !== k
        const left = owner(zx - 1, zy) !== k
        const right = owner(zx + 1, zy) !== k
        for (let dy = 0; dy < 8; dy++) {
          const gy = zy * 8 + dy
          if (gy >= height) break
          const row = (height - 1 - gy) * width
          const yEdge = (dy === 0 && bot) || (dy === 7 && top)
          for (let dx = 0; dx < 8; dx++) {
            const gx = zx * 8 + dx
            if (gx >= width) break
            const edge = yEdge || (dx === 0 && left) || (dx === 7 && right)
            px[row + gx] = edge ? edgeC[k] : fillC[k]
          }
        }
      }
    }
  }
  const dot = (list: Uint32Array, c: number) => {
    for (const i of list) {
      const gy = (i / width) | 0
      const x = i - gy * width
      if (gy < height) px[(height - 1 - gy) * width + x] = c
    }
  }
  if (show.buildings) dot(o.buildings, BUILDING)
  if (show.units) dot(o.units, UNIT)
}

/** Per-cell counts and a bit mask (1 = town building, 2 = unit) for the drowning warning */
export function entityMask(o: MapOverlays, cells: number): { mask: Uint8Array; buildings: Uint16Array; units: Uint16Array } {
  const mask = new Uint8Array(cells)
  const buildings = new Uint16Array(cells)
  const units = new Uint16Array(cells)
  for (const i of o.buildings) if (i < cells) { mask[i] |= 1; if (buildings[i] < 65535) buildings[i]++ }
  for (const i of o.units) if (i < cells) { mask[i] |= 2; if (units[i] < 65535) units[i]++ }
  return { mask, buildings, units }
}
