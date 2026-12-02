import { useEffect, useRef, useState, useSyncExternalStore } from 'react'
import { coopWorld, subscribeCoop } from './coopStore'
import type { CoopWho } from '../../../electron/ipc/coop'
import type { PowerInfo } from '../../../electron/ipc/coopCore'

export interface Tool { power: PowerInfo; size: number }
export interface OtherCursor { id: string; name: string; color: string; x: number; y: number }

interface Props {
  who: CoopWho
  tool?: Tool | null
  /** a power used on a tile; `first` is the start of a stroke */
  onAct?: (x: number, y: number, first: boolean) => void
  onCursor?: (x: number, y: number) => void
  cursors?: OtherCursor[]
  hostName?: string
  borders?: boolean
  className?: string
}

const WILD = '#9399b2'

/**
 * The world as the guests see it: the game's own map picture with kingdom borders over it, the
 * units, city names, where the host is looking and the other players' cursors. Scroll to zoom,
 * drag with the right mouse button (or the left one without a power) to pan.
 */
export default function WorldView({ who, tool, onAct, onCursor, cursors = [], hostName = 'Host', borders: bordersDefault = true, className = '' }: Props) {
  const [borders, setBorders] = useState(bordersDefault)
  const wrap = useRef<HTMLDivElement>(null)
  const canvas = useRef<HTMLCanvasElement>(null)
  const version = useSyncExternalStore(subscribeCoop, () => coopWorld(who).version)
  const view = useRef({ scale: 0, ox: 0, oy: 0 })
  const [hover, setHover] = useState<{ x: number; y: number } | null>(null)
  const drag = useRef<{ mode: 'pan' | 'paint'; sx: number; sy: number; ox: number; oy: number; last: string; at: number } | null>(null)
  const [, redraw] = useState(0)

  const world = coopWorld(who)
  const map = world.layers[0]
  const W = map?.width ?? 0, H = map?.height ?? 0

  // fit the world into the view the first time it arrives (and when its size changes)
  const fitted = useRef('')
  useEffect(() => {
    const el = wrap.current
    if (!el || !W || fitted.current === `${W}x${H}`) return
    fitted.current = `${W}x${H}`
    const s = Math.max(0.25, Math.min(el.clientWidth / W, el.clientHeight / H))
    view.current = { scale: s, ox: (el.clientWidth - W * s) / 2, oy: (el.clientHeight - H * s) / 2 }
  }, [W, H])

  // keep the canvas the size of its box
  useEffect(() => {
    const el = wrap.current
    if (!el) return
    const ro = new ResizeObserver(() => redraw(n => n + 1))
    ro.observe(el)
    return () => ro.disconnect()
  }, [])

  // draw
  useEffect(() => {
    const c = canvas.current, el = wrap.current
    if (!c || !el) return
    const dpr = window.devicePixelRatio || 1
    const cw = el.clientWidth, ch = el.clientHeight
    if (c.width !== Math.round(cw * dpr) || c.height !== Math.round(ch * dpr)) { c.width = Math.round(cw * dpr); c.height = Math.round(ch * dpr) }
    const ctx = c.getContext('2d')!
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
    ctx.fillStyle = '#11111b'
    ctx.fillRect(0, 0, cw, ch)
    if (!map) return
    const { scale: s, ox, oy } = view.current
    ctx.imageSmoothingEnabled = false
    ctx.drawImage(map, ox, oy, W * s, H * s)
    const zones = world.layers[1]
    if (borders && zones && zones.width === W) { ctx.globalAlpha = 0.4; ctx.drawImage(zones, ox, oy, W * s, H * s); ctx.globalAlpha = 1 }

    const st = world.state as { units?: number[]; kingdoms?: { color: string; name: string }[]; cities?: [string, number, number, number, number][]; cam?: { x?: number; y?: number; size?: number } } | null
    const kc = st?.kingdoms ?? []
    const px = (tx: number) => ox + tx * s
    const py = (ty: number) => oy + (H - ty) * s

    // units
    const u = st?.units ?? []
    const d = Math.max(1, Math.min(6, s * 0.9))
    for (let i = 0; i + 4 < u.length; i += 5) {
      const x = u[i], y = u[i + 1], k = u[i + 2], flags = u[i + 4]
      ctx.fillStyle = k >= 0 ? kc[k]?.color ?? WILD : WILD
      const big = flags & 1 ? 1.8 : 1
      ctx.fillRect(px(x + 0.5) - (d * big) / 2, py(y + 0.5) - (d * big) / 2, d * big, d * big)
      if (flags & 1 && s >= 2) { ctx.strokeStyle = '#f9e2af'; ctx.lineWidth = 1; ctx.strokeRect(px(x + 0.5) - d, py(y + 0.5) - d, d * 2, d * 2) }
    }

    // city names, once there's room for them
    if (s >= 1.2) {
      ctx.font = `600 ${Math.round(Math.min(14, 9 + s))}px Inter, system-ui, sans-serif`
      ctx.textAlign = 'center'
      for (const [name, x, y, k] of st?.cities ?? []) {
        const tx = px(x + 0.5), ty = py(y + 0.5) - 6
        ctx.fillStyle = 'rgba(17,17,27,0.75)'
        ctx.fillText(name, tx + 1, ty + 1)
        ctx.fillStyle = k >= 0 ? kc[k]?.color ?? '#cdd6f4' : '#cdd6f4'
        ctx.fillText(name, tx, ty)
      }
    }

    // where the host is looking
    const cam = st?.cam
    if (cam?.x != null && cam.y != null && cam.size) {
      const hh = cam.size, hw = cam.size * (16 / 9)
      ctx.setLineDash([5, 4])
      ctx.strokeStyle = '#cba6f7'
      ctx.lineWidth = 1.5
      ctx.strokeRect(px(cam.x - hw), py(cam.y + hh), hw * 2 * s, hh * 2 * s)
      ctx.setLineDash([])
      ctx.font = '600 11px Inter, system-ui, sans-serif'
      ctx.textAlign = 'left'
      ctx.fillStyle = '#cba6f7'
      ctx.fillText(`${hostName}'s view`, px(cam.x - hw) + 4, py(cam.y - hh) - 5)
    }

    // the other players
    ctx.textAlign = 'center'
    for (const o of cursors) {
      ctx.strokeStyle = o.color
      ctx.lineWidth = 2
      ctx.beginPath()
      ctx.arc(px(o.x), py(o.y), 7, 0, Math.PI * 2)
      ctx.stroke()
      ctx.font = '600 11px Inter, system-ui, sans-serif'
      ctx.fillStyle = o.color
      ctx.fillText(o.name, px(o.x), py(o.y) - 11)
    }

    // my brush
    if (hover && tool) {
      const r = (tool.power.sizes ? Math.max(1, tool.size) : 1) * s
      ctx.strokeStyle = tool.power.harm ? '#f38ba8' : '#cdd6f4'
      ctx.lineWidth = 1.5
      ctx.beginPath()
      ctx.arc(px(hover.x + 0.5), py(hover.y + 0.5), Math.max(4, r), 0, Math.PI * 2)
      ctx.stroke()
    }
  })

  const tileAt = (e: { clientX: number; clientY: number }) => {
    const r = canvas.current!.getBoundingClientRect()
    const { scale: s, ox, oy } = view.current
    const x = Math.floor((e.clientX - r.left - ox) / s)
    const y = H - 1 - Math.floor((e.clientY - r.top - oy) / s)
    return x >= 0 && y >= 0 && x < W && y < H ? { x, y } : null
  }

  const paint = (e: React.MouseEvent, first: boolean) => {
    if (!tool || !onAct) return
    const t = tileAt(e)
    if (!t) return
    const key = `${t.x},${t.y}`
    const now = performance.now()
    const g = drag.current
    if (!first && g) {
      if (!tool.power.hold) return
      const wait = Math.max(80, tool.power.interval * 1000)
      if (g.last === key && now - g.at < wait) return
      if (now - g.at < 50) return
      g.last = key
      g.at = now
    }
    onAct(t.x, t.y, first)
  }

  const onDown = (e: React.MouseEvent) => {
    const panning = e.button === 2 || e.button === 1 || !tool
    drag.current = { mode: panning ? 'pan' : 'paint', sx: e.clientX, sy: e.clientY, ox: view.current.ox, oy: view.current.oy, last: '', at: performance.now() }
    if (!panning) {
      const t = tileAt(e)
      if (t) drag.current.last = `${t.x},${t.y}`
      paint(e, true)
    }
  }

  const lastCursor = useRef(0)
  const onMove = (e: React.MouseEvent) => {
    const t = tileAt(e)
    setHover(t)
    if (t && onCursor && performance.now() - lastCursor.current > 100) {
      lastCursor.current = performance.now()
      onCursor(t.x + 0.5, t.y + 0.5)
    }
    const g = drag.current
    if (!g) return
    if (g.mode === 'pan') {
      view.current.ox = g.ox + e.clientX - g.sx
      view.current.oy = g.oy + e.clientY - g.sy
      redraw(n => n + 1)
    } else paint(e, false)
  }

  const onWheel = (e: React.WheelEvent) => {
    const r = canvas.current!.getBoundingClientRect()
    const mx = e.clientX - r.left, my = e.clientY - r.top
    const v = view.current
    const next = Math.max(0.25, Math.min(40, v.scale * (e.deltaY < 0 ? 1.2 : 1 / 1.2)))
    v.ox = mx - ((mx - v.ox) * next) / v.scale
    v.oy = my - ((my - v.oy) * next) / v.scale
    v.scale = next
    redraw(n => n + 1)
  }

  /** Center the view on where the host is looking. */
  const followHost = () => {
    const cam = (world.state as { cam?: { x?: number; y?: number; size?: number } } | null)?.cam
    const el = wrap.current
    if (!cam?.x || !el) return
    const v = view.current
    if (cam.size) v.scale = Math.max(0.25, Math.min(40, el.clientHeight / (cam.size * 2)))
    v.ox = el.clientWidth / 2 - cam.x * v.scale
    v.oy = el.clientHeight / 2 - (H - cam.y!) * v.scale
    redraw(n => n + 1)
  }

  return (
    <div ref={wrap} className={`relative overflow-hidden rounded-lg bg-wb-crust select-none ${className}`} data-version={version}>
      <canvas
        ref={canvas}
        className={`absolute inset-0 w-full h-full ${tool ? 'cursor-crosshair' : 'cursor-grab'}`}
        onMouseDown={onDown}
        onMouseMove={onMove}
        onMouseUp={() => { drag.current = null }}
        onMouseLeave={() => { drag.current = null; setHover(null) }}
        onWheel={onWheel}
        onContextMenu={e => e.preventDefault()}
      />
      {!map && <div className="absolute inset-0 flex items-center justify-center text-sm text-wb-overlay1">Waiting for the world…</div>}
      {map && (
        <div className="absolute bottom-2 left-2 flex items-center gap-2 text-[11px] text-wb-subtext0 bg-wb-crust/80 rounded px-2 py-1 pointer-events-auto">
          <button className="hover:text-wb-text" onClick={followHost}>Go to {hostName}'s view</button>
          <span className="text-wb-surface2">·</span>
          <button className={borders ? 'text-wb-mauve hover:text-wb-text' : 'hover:text-wb-text'} aria-pressed={borders} onClick={() => setBorders(b => !b)}>Borders</button>
          {hover && <span className="tabular-nums text-wb-overlay1">{hover.x}, {hover.y}</span>}
        </div>
      )}
    </div>
  )
}
