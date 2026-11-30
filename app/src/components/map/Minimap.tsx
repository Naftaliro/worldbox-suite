import { useEffect, useRef } from 'react'
import { useMapStore } from '../../pages/MapEditor/useMapStore'
import { PaletteColors, drawAll } from '../../lib/map/raster'
import { visibleRect, type Viewport } from '../../lib/map/viewport'

// The whole world small, with a box for what the canvas shows. Click or drag to move there.
export default function Minimap({ view, onMove }: { view: { v: Viewport; w: number; h: number } | null; onMove: (cx: number, cy: number) => void }) {
  const ref = useRef<HTMLCanvasElement>(null)
  const img = useRef<HTMLCanvasElement | null>(null)
  const doc = useMapStore(s => s.doc)
  const rev = useMapStore(s => s.rev)
  const dragging = useRef(false)
  // the latest view and size, for the delayed redraw below (its closure would see old ones)
  const latest = useRef({ view, scale: 1, mw: 0, mh: 0 })

  const W = 208
  const scale = doc ? Math.min(W / doc.width, W / doc.height) : 1
  const mw = doc ? Math.max(1, Math.round(doc.width * scale)) : W
  const mh = doc ? Math.max(1, Math.round(doc.height * scale)) : W
  latest.current = { view, scale, mw, mh }

  // the world picture, rebuilt a moment after edits stop (a full redraw of a giant map is ~20 ms)
  useEffect(() => {
    const st = useMapStore.getState()
    if (!doc || !st.grid) { img.current = null; return }
    const t = setTimeout(() => {
      const grid = useMapStore.getState().grid
      if (!grid) return
      const c = img.current ?? document.createElement('canvas')
      c.width = doc.width
      c.height = doc.height
      const ctx = c.getContext('2d')!
      const data = ctx.createImageData(doc.width, doc.height)
      const lookup = (name: string) => st.catalog?.colors[name] ?? 0x6e6e6e
      drawAll(new Uint32Array(data.data.buffer), grid.cells, doc.width, doc.height, new PaletteColors(grid.palette, doc.colors, lookup))
      ctx.putImageData(data, 0, 0)
      img.current = c
      paint()
    }, 250)
    return () => clearTimeout(t)
  }, [doc?.docId, rev])

  const paint = () => {
    const c = ref.current
    const ctx = c?.getContext('2d')
    if (!c || !ctx) return
    const { view, scale, mw, mh } = latest.current
    const doc = useMapStore.getState().doc
    ctx.fillStyle = '#11111b'
    ctx.fillRect(0, 0, c.width, c.height)
    if (img.current) {
      ctx.imageSmoothingEnabled = true
      ctx.imageSmoothingQuality = 'high'
      ctx.drawImage(img.current, 0, 0, mw, mh)
    }
    if (view && doc) {
      const r = visibleRect(view.v, view.w, view.h)
      ctx.strokeStyle = '#cba6f7'
      ctx.lineWidth = 1.5
      ctx.strokeRect(r.x * scale, r.y * scale, r.w * scale, r.h * scale)
    }
  }

  useEffect(paint, [view, mw, mh])

  const move = (e: React.PointerEvent) => {
    if (!doc) return
    const r = ref.current!.getBoundingClientRect()
    onMove((e.clientX - r.left) / scale, (e.clientY - r.top) / scale)
  }

  if (!doc) return null
  return (
    <canvas
      ref={ref}
      width={mw}
      height={mh}
      className="rounded-md border border-wb-surface0 cursor-pointer block mx-auto"
      onPointerDown={e => { dragging.current = true; ref.current!.setPointerCapture(e.pointerId); move(e) }}
      onPointerMove={e => { if (dragging.current) move(e) }}
      onPointerUp={() => { dragging.current = false }}
      aria-label="Minimap"
    />
  )
}
