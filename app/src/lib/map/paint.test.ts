import { describe, it, expect } from 'vitest'
import { TileGrid } from '../../../shared/wbox/tiles'
import { Stroke, dab, line, rect, fill, replaceAll, undo, redo, changeBounds, drownedBy } from './paint'
import { History } from './history'
import { resolveMaterial } from '../../../electron/ipc/mapMaterial'
import { fit, screenToTile, zoomAt, imageToScreen, screenToImage } from './viewport'
import { drawAll, drawCells, PaletteColors, rgbToAbgr, drawOverlays, entityMask } from './raster'
import type { MapOverlays } from '../../../electron/ipc/mapEditorTypes'
import { recolorKingdoms } from './gameColors'

const tile = (t: string) => ({ kind: 'tile' as const, tile: t })

function grid(w = 16, h = 16, t = 'deep_ocean') {
  return TileGrid.filled(w, h, t)
}

describe('materials', () => {
  it('keeps soil height for biomes and only puts tops on land', () => {
    expect(resolveMaterial({ kind: 'biome', biome: 'grass' }, 'soil_high:jungle_high')).toBe('soil_high:grass_high')
    expect(resolveMaterial({ kind: 'biome', biome: 'grass' }, 'soil_low')).toBe('soil_low:grass_low')
    expect(resolveMaterial({ kind: 'biome', biome: 'grass' }, 'deep_ocean')).toBe('soil_low:grass_low')
    expect(resolveMaterial({ kind: 'top', top: 'road' }, 'hills')).toBe('hills:road')
    expect(resolveMaterial({ kind: 'top', top: 'road' }, 'soil_high:grass_high')).toBe('soil_high:road')
    expect(resolveMaterial({ kind: 'top', top: 'road' }, 'deep_ocean')).toBeNull()
    expect(resolveMaterial({ kind: 'top', top: 'field' }, 'hills')).toBeNull()
    expect(resolveMaterial({ kind: 'bare' }, 'sand:road')).toBe('sand')
    expect(resolveMaterial({ kind: 'bare' }, 'mountains')).toBe('mountains')
  })
})

describe('painting', () => {
  it('dabs a circle and undoes/redoes it exactly', () => {
    const g = grid()
    const s = new Stroke(g, tile('sand'))
    dab(s, 8, 8, 2, 'circle')
    const c = s.done()
    expect(c.indices.length).toBe(21) // radius 2 disc (r + 0.5 rule)
    expect(g.get(8, 8)).toBe('sand')
    expect(g.get(6, 6)).toBe('deep_ocean')
    undo(g, c)
    expect(g.toRows().flat().every(t => t === 'deep_ocean')).toBe(true)
    redo(g, c)
    expect(g.get(8, 10)).toBe('sand')
  })

  it('records a cell once per stroke, with the tile from before the stroke', () => {
    const g = grid()
    const s = new Stroke(g, tile('sand'))
    line(s, 0, 0, 15, 0, 1, 'square')
    line(s, 15, 0, 0, 0, 1, 'square')
    const c = s.done()
    const uniq = new Set(c.indices)
    expect(uniq.size).toBe(c.indices.length)
    expect([...c.before].every(b => g.palette[b] === 'deep_ocean')).toBe(true)
  })

  it('leaves cells painted back to their old tile out of the change', () => {
    const g = grid()
    const s = new Stroke(g, tile('deep_ocean'))
    dab(s, 3, 3, 1, 'square')
    expect(s.done().indices.length).toBe(0)
  })

  it('a line with no gaps on a fast drag', () => {
    const g = grid(64, 8)
    const s = new Stroke(g, tile('sand'))
    line(s, 0, 4, 63, 4, 0, 'square')
    for (let x = 0; x < 64; x++) expect(g.get(x, 4)).toBe('sand')
  })

  it('fills rectangles clamped to the map', () => {
    const g = grid()
    const s = new Stroke(g, tile('sand'))
    rect(s, -5, 2, 3, 4)
    expect(s.done().indices.length).toBe(4 * 3)
  })

  it('flood fills only the connected area, 4- or 8-way, with a cap', () => {
    const g = grid(8, 8, 'soil_low')
    // a diagonal wall of sand splits the map
    for (let i = 0; i < 8; i++) g.set(i, i, 'sand')
    const four = new Stroke(g.clone(), tile('lava0'))
    const r4 = fill(four, 7, 0, {})
    expect(r4.tiles).toBe(28)
    const eight = new Stroke(g.clone(), tile('lava0'))
    // diagonal spread jumps through the sand line's corners
    expect(fill(eight, 7, 0, { diagonal: true }).tiles).toBe(56)
    const capped = new Stroke(g.clone(), tile('lava0'))
    expect(fill(capped, 7, 0, { maxTiles: 5 })).toEqual({ tiles: 5, capped: true })
  })

  it('flood fills a giant map quickly', () => {
    const g = grid(1536, 1536)
    const s = new Stroke(g, tile('sand'))
    const t0 = performance.now()
    const r = fill(s, 0, 0)
    const ms = performance.now() - t0
    expect(r.tiles).toBe(1536 * 1536)
    expect(ms).toBeLessThan(3000)
  })

  it('replaces every tile of one type', () => {
    const g = grid(4, 4)
    g.set(1, 1, 'sand')
    g.set(2, 2, 'sand')
    const s = new Stroke(g, tile('soil_low'))
    expect(replaceAll(s, g.palette.indexOf('sand'))).toBe(2)
    expect(g.get(1, 1)).toBe('soil_low')
    expect(g.get(0, 0)).toBe('deep_ocean')
  })

  it('tops skip water', () => {
    const g = grid(4, 1)
    g.set(0, 0, 'sand')
    const s = new Stroke(g, { kind: 'top', top: 'road' })
    rect(s, 0, 0, 3, 0)
    expect(g.toRows()[0]).toEqual(['sand:road', 'deep_ocean', 'deep_ocean', 'deep_ocean'])
  })

  it('finds buildings and units put under water', () => {
    const g = grid(4, 1, 'sand')
    const o: MapOverlays = { zoneOwner: new Int16Array(1).fill(-1), zonesW: 1, zonesH: 1, kingdoms: [], buildings: Uint32Array.from([1]), units: Uint32Array.from([1, 2, 2]) }
    const m = entityMask(o, 4)
    const s = new Stroke(g, tile('deep_ocean'))
    rect(s, 0, 0, 3, 0)
    const c = s.done()
    expect(drownedBy(c, g.palette, m.mask, n => n.includes('ocean'), m.buildings, m.units)).toEqual({ buildings: 1, units: 3 })
    expect(changeBounds(c, 4)).toEqual({ x0: 0, y0: 0, x1: 3, y1: 0 })
  })
})

describe('history', () => {
  const ch = (i: number) => ({ indices: Uint32Array.from([i]), before: Uint16Array.from([0]), after: Uint16Array.from([1]) })

  it('tracks whether the grid matches the last save', () => {
    const h = new History()
    expect(h.clean).toBe(true)
    h.push(ch(1))
    expect(h.clean).toBe(false)
    h.undo()
    expect(h.clean).toBe(true)
    h.redo()
    h.markSaved()
    expect(h.clean).toBe(true)
    h.undo()
    expect(h.clean).toBe(false)
    // a new edit after undoing past the save: the saved state is gone for good
    h.push(ch(2))
    h.undo()
    expect(h.clean).toBe(false)
  })

  it('drops the oldest steps over the cap', () => {
    const h = new History(3)
    for (let i = 0; i < 5; i++) h.push(ch(i))
    expect(h.steps).toBe(3)
    let n = 0
    while (h.undo()) n++
    expect(n).toBe(3)
    // undo can't reach the opened state any more
    expect(h.clean).toBe(false)
  })

  it('ignores empty changes', () => {
    const h = new History()
    h.push({ indices: new Uint32Array(0), before: new Uint16Array(0), after: new Uint16Array(0) })
    expect(h.canUndo).toBe(false)
  })
})

describe('viewport', () => {
  it('maps screen points to game tiles (y up) and zooms around the cursor', () => {
    const v = fit(256, 256, 600, 600)
    expect(screenToTile(v, 600, 600, 256, 300, 300)).toEqual({ x: 128, y: 127 })
    const before = screenToImage(v, 600, 600, 100, 150)
    const z = zoomAt(v, 600, 600, 100, 150, 4, 0.1)
    const after = screenToImage(z, 600, 600, 100, 150)
    expect(after.ix).toBeCloseTo(before.ix, 6)
    expect(after.iy).toBeCloseTo(before.iy, 6)
    const p = imageToScreen(z, 600, 600, before.ix, before.iy)
    expect(p.sx).toBeCloseTo(100, 6)
  })
})

describe('raster', () => {
  it('draws flipped rows and redraws only changed cells', () => {
    const g = TileGrid.fromRows([['sand', 'deep_ocean'], ['deep_ocean', 'deep_ocean']])
    const colors = new PaletteColors(g.palette, [0xff0000, 0x0000ff], () => 0x00ff00)
    const px = new Uint32Array(4)
    drawAll(px, g.cells, 2, 2, colors)
    // game row 0 (sand first) is the image's bottom row
    expect(px[2]).toBe(rgbToAbgr(0xff0000))
    expect(px[0]).toBe(rgbToAbgr(0x0000ff))
    g.set(1, 1, 'lava0')
    const box = drawCells(px, g.cells, 2, 2, colors, [3])
    expect(px[1]).toBe(rgbToAbgr(0x00ff00))
    expect(box).toEqual({ x: 1, y: 0, w: 1, h: 1 })
  })

  it('draws territory edges stronger than the inside', () => {
    const o: MapOverlays = {
      zoneOwner: Int16Array.from([0, 0, -1, -1]), zonesW: 2, zonesH: 2,
      kingdoms: [{ id: 1, name: 'A', colorId: 0, color: 0xff0000 }], buildings: new Uint32Array(0), units: new Uint32Array(0),
    }
    const px = new Uint32Array(16 * 16)
    drawOverlays(px, 16, 16, o, { territory: true, buildings: false, units: false })
    const alpha = (v: number) => v >>> 24
    const bottomRow = 15
    expect(alpha(px[bottomRow * 16 + 0])).toBe(Math.round(0.85 * 255)) // edge
    expect(alpha(px[(bottomRow - 3) * 16 + 4])).toBe(Math.round(0.28 * 255)) // inside
    expect(px[0]).toBe(0) // zone row 1 is empty
  })
})

describe('game colors', () => {
  it('takes each kingdom color from the game library by color_id', () => {
    const ks = [{ id: 1, name: 'A', colorId: 3, color: 0x111111 }, { id: 2, name: 'B', colorId: 99, color: 0x222222 }]
    const out = recolorKingdoms(ks, [{ index: 3, main: '#AB12CD' }])
    expect(out?.[0].color).toBe(0xab12cd)
    expect(out?.[1].color).toBe(0x222222)
    expect(recolorKingdoms(ks, [{ index: 7, main: '#000000' }])).toBeNull()
  })
})
