import { useEffect, useRef, useState, useCallback } from 'react'
import { useMapStore, prettyTile, type Redraw } from '../../pages/MapEditor/useMapStore'
import { PaletteColors, drawAll, drawCells, drawOverlays, entityMask } from '../../lib/map/raster'
import { Stroke, dab, line, rect, fill, replaceAll, drownedBy } from '../../lib/map/paint'
import { fit, minZoom, MAX_ZOOM, pan, screenToTile, screenToImage, zoomAt, clampView, type Viewport } from '../../lib/map/viewport'
import { isWaterName, isLavaName } from '../../../electron/ipc/mapMaterial'
import type { TileChange } from '../../../shared/wbox/edit'

export interface HoverInfo {
  x: number
  y: number
  tile: string
  kingdom: string
}

export interface DrownWarning {
  change: TileChange
  buildings: number
  units: number
  hazard: 'water' | 'lava'
}

interface Props {
  onHover: (h: HoverInfo | null) => void
  onView: (v: Viewport, viewW: number, viewH: number) => void
  onDrown: (w: DrownWarning) => void
  onNote: (msg: string) => void
  /** set by the page to move the view (minimap clicks, "fit") */
  viewRequest: { v: Viewport | 'fit'; n: number } | null
}

const BG = '#11111b' // Crust

export default function MapCanvas({ onHover, onView, onDrown, onNote, viewRequest }: Props) {
  const wrapRef = useRef<HTMLDivElement>(null)
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const doc = useMapStore(s => s.doc)
  const tool = useMapStore(s => s.tool)
  const overlays = useMapStore(s => s.overlays)
  const life = useMapStore(s => s.life)
  const lifeSettings = useMapStore(s => s.lifeSettings)

  // off-screen images: the tiles, and the overlays on top
  const base = useRef<{ canvas: HTMLCanvasElement; ctx: CanvasRenderingContext2D; img: ImageData; px: Uint32Array; colors: PaletteColors } | null>(null)
  const over = useRef<{ canvas: HTMLCanvasElement; ctx: CanvasRenderingContext2D; img: ImageData; px: Uint32Array } | null>(null)
  const mask = useRef<ReturnType<typeof entityMask> | null>(null)
  const view = useRef<Viewport>({ zoom: 1, cx: 0, cy: 0 })
  const size = useRef({ w: 1, h: 1, dpr: 1 })
  const frame = useRef(0)
  const hover = useRef<{ x: number; y: number } | null>(null)
  const drag = useRef<
    | { kind: 'pan'; sx: number; sy: number }
    | { kind: 'paint'; stroke: Stroke; lx: number; ly: number }
    | { kind: 'rect'; x0: number; y0: number; x1: number; y1: number }
    | null
  >(null)
  const spaceDown = useRef(false)
  const [cursor, setCursor] = useState('crosshair')

  const draw = useCallback(() => {
    frame.current = 0
    const c = canvasRef.current
    const ctx = c?.getContext('2d')
    if (!c || !ctx) return
    const { w, h, dpr } = size.current
    ctx.setTransform(1, 0, 0, 1, 0, 0)
    ctx.fillStyle = BG
    ctx.fillRect(0, 0, c.width, c.height)
    const b = base.current
    const st = useMapStore.getState()
    if (!b || !st.doc) return
    const v = view.current
    const z = v.zoom * dpr
    const tx = (w / 2 - v.cx * v.zoom) * dpr
    const ty = (h / 2 - v.cy * v.zoom) * dpr
    ctx.imageSmoothingEnabled = false
    ctx.setTransform(z, 0, 0, z, tx, ty)
    ctx.drawImage(b.canvas, 0, 0)
    if (over.current) ctx.drawImage(over.current.canvas, 0, 0)

    const mw = st.doc.width
    const mh = st.doc.height
    // chunk lines (64 tiles) when zoomed in enough to care, tile lines when very close
    ctx.setTransform(1, 0, 0, 1, 0, 0)
    const toScreen = (ix: number, iy: number) => [ix * z + tx, iy * z + ty] as const
    if (v.zoom >= 3) {
      ctx.strokeStyle = 'rgba(17,17,27,0.22)'
      ctx.lineWidth = 1
      ctx.beginPath()
      for (let x = 0; x <= mw; x += 64) { const [sx] = toScreen(x, 0); ctx.moveTo(Math.round(sx) + 0.5, ty); ctx.lineTo(Math.round(sx) + 0.5, ty + mh * z) }
      for (let y = 0; y <= mh; y += 64) { const [, sy] = toScreen(0, y); ctx.moveTo(tx, Math.round(sy) + 0.5); ctx.lineTo(tx + mw * z, Math.round(sy) + 0.5) }
      ctx.stroke()
    }
    if (v.zoom >= 18) {
      ctx.strokeStyle = 'rgba(17,17,27,0.18)'
      ctx.beginPath()
      const tl = screenToImage(v, w, h, 0, 0)
      const br = screenToImage(v, w, h, w, h)
      for (let x = Math.max(0, Math.floor(tl.ix)); x <= Math.min(mw, Math.ceil(br.ix)); x++) { const [sx] = toScreen(x, 0); ctx.moveTo(Math.round(sx) + 0.5, Math.max(0, ty)); ctx.lineTo(Math.round(sx) + 0.5, Math.min(c.height, ty + mh * z)) }
      for (let y = Math.max(0, Math.floor(tl.iy)); y <= Math.min(mh, Math.ceil(br.iy)); y++) { const [, sy] = toScreen(0, y); ctx.moveTo(Math.max(0, tx), Math.round(sy) + 0.5); ctx.lineTo(Math.min(c.width, tx + mw * z), Math.round(sy) + 0.5) }
      ctx.stroke()
    }
    // map edge
    ctx.strokeStyle = '#45475a'
    ctx.lineWidth = 1
    ctx.strokeRect(Math.round(tx) - 0.5, Math.round(ty) - 0.5, Math.round(mw * z) + 1, Math.round(mh * z) + 1)

    // what the tool will touch
    const d = drag.current
    ctx.strokeStyle = '#cba6f7' // Mauve
    ctx.lineWidth = Math.max(1, dpr)
    if (d?.kind === 'rect') {
      const x0 = Math.min(d.x0, d.x1), x1 = Math.max(d.x0, d.x1)
      const y0 = Math.min(d.y0, d.y1), y1 = Math.max(d.y0, d.y1)
      const [sx, sy] = toScreen(x0, mh - 1 - y1)
      ctx.strokeRect(sx, sy, (x1 - x0 + 1) * z, (y1 - y0 + 1) * z)
      ctx.fillStyle = 'rgba(203,166,247,0.12)'
      ctx.fillRect(sx, sy, (x1 - x0 + 1) * z, (y1 - y0 + 1) * z)
    } else if (hover.current && st.tool === 'life') {
      // where the next placement lands, and how far it reaches
      const { x, y } = hover.current
      const kind = st.lifeSettings.mode
      const r = lifeReach({ kind, radius: st.lifeSettings.radius, radiusZones: st.lifeSettings.zones, count: st.lifeSettings.count })
      const [sx, sy] = toScreen(x + 0.5, mh - 1 - y + 0.5)
      ctx.setLineDash([4 * dpr, 3 * dpr])
      ctx.strokeStyle = LIFE_COLORS[kind]
      ctx.beginPath()
      ctx.arc(sx, sy, Math.max(3 * dpr, (r + 0.5) * z), 0, Math.PI * 2)
      ctx.stroke()
      ctx.setLineDash([])
    } else if (hover.current && (st.tool === 'brush' || st.tool === 'fill' || st.tool === 'replace' || st.tool === 'pick' || st.tool === 'rect')) {
      const { x, y } = hover.current
      const r = st.tool === 'brush' ? st.brushSize : 0
      const [sx, sy] = toScreen(x - r, mh - 1 - (y + r))
      const side = (2 * r + 1) * z
      if (st.tool === 'brush' && st.brushShape === 'circle' && r > 0) {
        ctx.beginPath()
        ctx.arc(sx + side / 2, sy + side / 2, (r + 0.5) * z, 0, Math.PI * 2)
        ctx.stroke()
      } else {
        ctx.strokeRect(sx, sy, side, side)
      }
    }

    // staged life edits: a ring for each, with its number, so the panel's list matches the map
    st.life.forEach((e, i) => {
      const [sx, sy] = toScreen(e.x + 0.5, mh - 1 - e.y + 0.5)
      if (sx < -200 || sy < -200 || sx > c.width + 200 || sy > c.height + 200) return
      const col = LIFE_COLORS[e.kind]
      const r = Math.max(5 * dpr, (lifeReach(e) + 0.5) * z)
      ctx.lineWidth = Math.max(1.5, 1.5 * dpr)
      ctx.strokeStyle = col
      ctx.fillStyle = col + '22'
      ctx.beginPath()
      ctx.arc(sx, sy, r, 0, Math.PI * 2)
      ctx.fill()
      ctx.stroke()
      const label = String(i + 1)
      ctx.font = `${Math.round(11 * dpr)}px sans-serif`
      const tw = ctx.measureText(label).width + 8 * dpr
      ctx.fillStyle = col
      ctx.beginPath()
      ctx.roundRect(sx - tw / 2, sy - 8 * dpr, tw, 16 * dpr, 8 * dpr)
      ctx.fill()
      ctx.fillStyle = '#11111b'
      ctx.textAlign = 'center'
      ctx.textBaseline = 'middle'
      ctx.fillText(label, sx, sy + 0.5 * dpr)
    })
    ctx.lineWidth = 1
  }, [])

  const schedule = useCallback(() => {
    if (!frame.current) frame.current = requestAnimationFrame(draw)
  }, [draw])

  const setView = useCallback((v: Viewport) => {
    const st = useMapStore.getState()
    if (!st.doc) return
    view.current = clampView(v, st.doc.width, st.doc.height)
    onView(view.current, size.current.w, size.current.h)
    schedule()
  }, [onView, schedule])

  // ── build the images when a world opens ──
  useEffect(() => {
    const st = useMapStore.getState()
    if (!doc || !st.grid) { base.current = null; over.current = null; schedule(); return }
    const grid = st.grid
    const make = () => {
      const canvas = document.createElement('canvas')
      canvas.width = doc.width
      canvas.height = doc.height
      const ctx = canvas.getContext('2d')!
      const img = ctx.createImageData(doc.width, doc.height)
      return { canvas, ctx, img, px: new Uint32Array(img.data.buffer) }
    }
    const lookup = (name: string) => st.catalog?.colors[name] ?? doc.colors[doc.palette.indexOf(name)] ?? 0x6e6e6e
    const b = { ...make(), colors: new PaletteColors(grid.palette, doc.colors, lookup) }
    drawAll(b.px, grid.cells, doc.width, doc.height, b.colors)
    b.ctx.putImageData(b.img, 0, 0)
    base.current = b
    over.current = make()
    mask.current = entityMask(doc.overlays, doc.width * doc.height)
    const { w, h } = size.current
    view.current = fit(doc.width, doc.height, w, h)
    onView(view.current, w, h)
    schedule()
  }, [doc?.docId])

  // overlays on/off
  useEffect(() => {
    const o = over.current
    if (!o || !doc) return
    drawOverlays(o.px, doc.width, doc.height, doc.overlays, overlays)
    o.ctx.putImageData(o.img, 0, 0)
    schedule()
  }, [doc?.docId, doc?.overlays.kingdoms, overlays.territory, overlays.buildings, overlays.units])

  // redraw cells after paint / undo / redo
  useEffect(() => {
    const listener = (r: Redraw) => {
      const b = base.current
      const st = useMapStore.getState()
      if (!b || !st.grid || !st.doc) return
      const { width, height } = st.doc
      if (r === 'all' || r.cells.length > width * height / 4) {
        drawAll(b.px, st.grid.cells, width, height, b.colors)
        b.ctx.putImageData(b.img, 0, 0)
      } else {
        const box = drawCells(b.px, st.grid.cells, width, height, b.colors, r.cells)
        if (box) b.ctx.putImageData(b.img, 0, 0, box.x, box.y, box.w, box.h)
      }
      schedule()
    }
    const set = useMapStore.getState().redrawListeners
    set.add(listener)
    return () => { set.delete(listener) }
  }, [schedule])

  // ── size ──
  useEffect(() => {
    const el = wrapRef.current
    const c = canvasRef.current
    if (!el || !c) return
    const ro = new ResizeObserver(() => {
      const dpr = window.devicePixelRatio || 1
      const w = Math.max(1, el.clientWidth)
      const h = Math.max(1, el.clientHeight)
      const first = size.current.w <= 1
      size.current = { w, h, dpr }
      c.width = Math.round(w * dpr)
      c.height = Math.round(h * dpr)
      const st = useMapStore.getState()
      if (first && st.doc) view.current = fit(st.doc.width, st.doc.height, w, h)
      onView(view.current, w, h)
      draw()
    })
    ro.observe(el)
    return () => ro.disconnect()
  }, [draw, onView])

  // the page asks to move the view
  useEffect(() => {
    if (!viewRequest || !doc) return
    if (viewRequest.v === 'fit') setView(fit(doc.width, doc.height, size.current.w, size.current.h))
    else setView(viewRequest.v)
  }, [viewRequest?.n])

  // ── input ──
  const tileAt = (e: { clientX: number; clientY: number }) => {
    const c = canvasRef.current!
    const r = c.getBoundingClientRect()
    const st = useMapStore.getState()
    return screenToTile(view.current, size.current.w, size.current.h, st.doc!.height, e.clientX - r.left, e.clientY - r.top)
  }

  const describe = (x: number, y: number): HoverInfo | null => {
    const st = useMapStore.getState()
    const d = st.doc
    if (!d || !st.grid || !st.grid.inBounds(x, y)) return null
    const zi = Math.floor(y / 8) * d.overlays.zonesW + Math.floor(x / 8)
    const k = d.overlays.zoneOwner[zi]
    return { x, y, tile: st.grid.get(x, y), kingdom: k >= 0 ? d.overlays.kingdoms[k]?.name ?? '' : '' }
  }

  const finishChange = (c: TileChange) => {
    const st = useMapStore.getState()
    st.commit(c)
    const m = mask.current
    if (!m || !st.grid || !c.indices.length) return
    const water = drownedBy(c, st.grid.palette, m.mask, isWaterName, m.buildings, m.units)
    const lava = drownedBy(c, st.grid.palette, m.mask, isLavaName, m.buildings, m.units)
    const worst = water.buildings + water.units >= lava.buildings + lava.units ? { ...water, hazard: 'water' as const } : { ...lava, hazard: 'lava' as const }
    if (worst.buildings + worst.units > 0) onDrown({ change: c, ...worst })
  }

  const flush = (s: Stroke) => {
    const cells = s.drain()
    if (cells.length) useMapStore.getState().redraw({ cells })
  }

  const onPointerDown = (e: React.PointerEvent) => {
    const st = useMapStore.getState()
    if (!st.doc || !st.grid) return
    const c = canvasRef.current!
    c.setPointerCapture(e.pointerId)
    if (e.button === 1 || e.button === 2 || st.tool === 'pan' || spaceDown.current) {
      drag.current = { kind: 'pan', sx: e.clientX, sy: e.clientY }
      setCursor('grabbing')
      return
    }
    if (e.button !== 0) return
    const { x, y } = tileAt(e)
    if (!st.grid.inBounds(x, y)) return
    if (st.tool === 'life') {
      const placed = st.placeLife(x, y)
      if (!placed) onNote('Pick which kingdom the new city joins first.')
      else onNote(LIFE_NOTES[placed.kind])
      schedule()
      return
    }
    // alt-click picks the tile with any tool
    if (st.tool === 'pick' || e.altKey) {
      const name = st.grid.get(x, y)
      const color = base.current?.colors.at(st.grid.cells[y * st.grid.width + x]) ?? 0
      const rgb = ((color & 0xff) << 16) | (color & 0xff00) | ((color >> 16) & 0xff)
      st.pick({ id: `tile:${name}`, label: prettyTile(name), color: rgb, material: { kind: 'tile', tile: name } })
      onNote(`Picked ${prettyTile(name)}`)
      return
    }
    if (!st.picked) { onNote('Pick a tile from the palette first.'); return }
    const mat = st.picked.material
    if (st.tool === 'brush') {
      const s = new Stroke(st.grid, mat)
      dab(s, x, y, st.brushSize, st.brushShape)
      drag.current = { kind: 'paint', stroke: s, lx: x, ly: y }
      flush(s)
    } else if (st.tool === 'rect') {
      drag.current = { kind: 'rect', x0: x, y0: y, x1: x, y1: y }
      schedule()
    } else if (st.tool === 'fill') {
      const s = new Stroke(st.grid, mat)
      const r = fill(s, x, y, { diagonal: st.fillDiagonal, maxTiles: st.fillCap })
      useMapStore.getState().redraw(s.size > 50000 ? 'all' : { cells: s.drain() })
      finishChange(s.done())
      if (r.capped) onNote(`Filled ${r.tiles.toLocaleString()} tiles and stopped at the fill limit.`)
      else if (r.tiles === 0) onNote('Nothing to fill there with that tile.')
    } else if (st.tool === 'replace') {
      const s = new Stroke(st.grid, mat)
      const from = st.grid.get(x, y)
      replaceAll(s, st.grid.cells[y * st.grid.width + x])
      useMapStore.getState().redraw('all')
      const c = s.done()
      finishChange(c)
      onNote(c.indices.length ? `Replaced ${c.indices.length.toLocaleString()} ${prettyTile(from)} tiles.` : 'Nothing to replace with that tile.')
    }
  }

  const onPointerMove = (e: React.PointerEvent) => {
    const st = useMapStore.getState()
    if (!st.doc) return
    const d = drag.current
    if (d?.kind === 'pan') {
      setView(pan(view.current, e.clientX - d.sx, e.clientY - d.sy))
      d.sx = e.clientX
      d.sy = e.clientY
      return
    }
    const { x, y } = tileAt(e)
    const prev = hover.current
    if (!prev || prev.x !== x || prev.y !== y) {
      hover.current = { x, y }
      onHover(describe(x, y))
      schedule()
    }
    if (d?.kind === 'paint') {
      if (x === d.lx && y === d.ly) return
      line(d.stroke, d.lx, d.ly, x, y, st.brushSize, st.brushShape)
      d.lx = x
      d.ly = y
      flush(d.stroke)
    } else if (d?.kind === 'rect') {
      d.x1 = x
      d.y1 = y
      schedule()
    }
  }

  const onPointerUp = () => {
    const st = useMapStore.getState()
    const d = drag.current
    drag.current = null
    setCursor(cursorFor(st.tool))
    if (!d || !st.grid) return
    if (d.kind === 'paint') {
      flush(d.stroke)
      finishChange(d.stroke.done())
    } else if (d.kind === 'rect' && st.picked) {
      const s = new Stroke(st.grid, st.picked.material)
      rect(s, d.x0, d.y0, d.x1, d.y1)
      useMapStore.getState().redraw({ cells: s.drain() })
      finishChange(s.done())
    }
    schedule()
  }

  const onWheel = (e: React.WheelEvent) => {
    const st = useMapStore.getState()
    if (!st.doc) return
    const r = canvasRef.current!.getBoundingClientRect()
    const { w, h } = size.current
    const factor = Math.exp(-e.deltaY * 0.0015)
    setView(zoomAt(view.current, w, h, e.clientX - r.left, e.clientY - r.top, factor, minZoom(st.doc.width, st.doc.height, w, h), MAX_ZOOM))
  }

  // space held = drag to pan, like most paint programs
  useEffect(() => {
    const down = (e: KeyboardEvent) => {
      // only while the canvas is on screen (not on the Stitch tab)
      if (e.code !== 'Space' || isTyping(e) || !canvasRef.current?.offsetParent) return
      e.preventDefault()
      if (!spaceDown.current) { spaceDown.current = true; setCursor('grab') }
    }
    const up = (e: KeyboardEvent) => {
      if (e.code !== 'Space') return
      spaceDown.current = false
      setCursor(cursorFor(useMapStore.getState().tool))
    }
    window.addEventListener('keydown', down)
    window.addEventListener('keyup', up)
    return () => { window.removeEventListener('keydown', down); window.removeEventListener('keyup', up) }
  }, [])

  useEffect(() => { setCursor(cursorFor(tool)); schedule() }, [tool])
  useEffect(() => { schedule() }, [life, lifeSettings])

  return (
    <div ref={wrapRef} className="absolute inset-0 overflow-hidden" onContextMenu={e => e.preventDefault()}>
      <canvas
        ref={canvasRef}
        className="block w-full h-full touch-none"
        style={{ cursor }}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
        onPointerLeave={() => { if (!drag.current) { hover.current = null; onHover(null); schedule() } }}
        onWheel={onWheel}
        aria-label="Map canvas"
        data-testid="map-canvas"
      />
    </div>
  )
}

// Catppuccin Mocha accents per kind of life edit
export const LIFE_COLORS = { kingdom: '#cba6f7', city: '#89b4fa', units: '#a6e3a1', lair: '#fab387', erase: '#f38ba8' } as const

const LIFE_NOTES = {
  kingdom: 'Kingdom placed. It is founded when you save.',
  city: 'City placed. It is founded when you save.',
  units: 'Units placed. They arrive when you save.',
  lair: 'Lair placed. It is added when you save.',
  erase: 'Units in that circle will be removed when you save.',
} as const

/** How far a life edit reaches, in tiles (for its ring on the map) */
export function lifeReach(e: { kind: string; radius?: number; radiusZones?: number; count?: number }): number {
  switch (e.kind) {
    case 'kingdom':
    case 'city': return (e.radiusZones ?? 1) * 8 + 4
    case 'lair': return Math.max(2, Math.ceil(Math.sqrt(e.count ?? 8)))
    default: return e.radius ?? 0
  }
}

function cursorFor(tool: string): string {
  return tool === 'pan' ? 'grab' : tool === 'pick' ? 'copy' : 'crosshair'
}

export function isTyping(e: KeyboardEvent): boolean {
  const t = e.target as HTMLElement | null
  return !!t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA' || t.tagName === 'SELECT' || t.isContentEditable)
}
