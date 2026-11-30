import { useEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, Play, Pause, Loader2, Crown, Swords, Skull, Trophy, Landmark, ScrollText, Info, ChevronLeft, ChevronRight } from 'lucide-react'
import type { GameColor } from '../../../electron/ipc/gameColors'
import type { WorldHistory, HistoryFrame, LogEvent } from '../../../electron/ipc/historyCore'

// Catppuccin Mocha accents, for kingdoms when the game's own colors couldn't be read
const ACCENTS = ['#f38ba8', '#fab387', '#f9e2af', '#a6e3a1', '#94e2d5', '#89dceb', '#74c7ec', '#89b4fa', '#b4befe', '#cba6f7', '#f5c2e7', '#eba0ac', '#f2cdcd', '#f5e0dc']

export function kingdomHex(colors: GameColor[] | null, colorId: number, fallbackKey = 0): string {
  const c = colors?.find(x => x.index === colorId)?.main
  if (c) return c
  const k = colorId >= 0 ? colorId : fallbackKey
  return ACCENTS[((k % ACCENTS.length) + ACCENTS.length) % ACCENTS.length]
}

type EventFilter = 'all' | 'legends' | 'kingdoms' | 'rulers' | 'wars' | 'disasters'

const FILTERS: { id: EventFilter; label: string; test: (k: string) => boolean }[] = [
  { id: 'all', label: 'Everything', test: () => true },
  { id: 'legends', label: 'Legends', test: k => k.startsWith('legend_') },
  { id: 'kingdoms', label: 'Kingdoms', test: k => k.startsWith('kingdom_') || k.startsWith('city_') || k.startsWith('alliance_') || k.startsWith('legend_kingdom_') },
  { id: 'rulers', label: 'Rulers', test: k => k.startsWith('king_') || k.includes('royal_clan') },
  { id: 'wars', label: 'Wars', test: k => k.startsWith('diplomacy_war') || k === 'legend_great_war' },
  { id: 'disasters', label: 'Disasters', test: k => k.startsWith('disaster_') },
]

export default function HistoryView({ slot, colors, onBack }: { slot: number; colors: GameColor[] | null; onBack: () => void }) {
  const [h, setH] = useState<WorldHistory | null>(null)
  const [error, setError] = useState('')
  const [i, setI] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [filter, setFilter] = useState<EventFilter>('all')

  useEffect(() => {
    let live = true
    window.electronAPI.slots.history(slot).then(r => {
      if (!live) return
      if (r.success) { setH(r.history); setI(r.history.frames.length - 1) } else setError(r.message)
    }).catch(e => live && setError(String(e)))
    return () => { live = false }
  }, [slot])

  // play: a frame every ~0.9 s, looping back to the start
  useEffect(() => {
    if (!playing || !h || h.frames.length < 2) return
    const t = setInterval(() => setI(x => (x + 1) % h.frames.length), 900)
    return () => clearInterval(t)
  }, [playing, h])

  if (error) return <Shell onBack={onBack} title="History and legends"><p className="text-sm text-wb-red" role="alert">{error}</p></Shell>
  if (!h) return <Shell onBack={onBack} title="History and legends"><div className="flex items-center gap-2 text-sm text-wb-subtext0 py-16 justify-center"><Loader2 size={16} className="animate-spin" /> Reading this world's history (its snapshots and autosaves too)...</div></Shell>

  const frame = h.frames[Math.min(i, h.frames.length - 1)]
  const L = h.legends
  const events = L.timeline.filter(e => FILTERS.find(f => f.id === filter)!.test(e.kind))

  return (
    <Shell onBack={onBack} title={`${h.worldName}: history and legends`} subtitle={`Year ${h.year} · slot ${slot}`}>
      {h.notes.length > 0 && (
        <div className="card p-3 mb-4 text-xs text-wb-subtext0 space-y-1">
          {h.notes.map((n, k) => <p key={k} className="flex gap-1.5"><Info size={13} className="flex-shrink-0 mt-px text-wb-blue" />{n}</p>)}
        </div>
      )}

      <div className="grid grid-cols-[minmax(0,1fr)_280px] gap-4 mb-6">
        <section className="card p-3">
          <ReplayCanvas h={h} frame={frame} colors={colors} />
          <div className="flex items-center gap-2 mt-3">
            <button className="btn-ghost !p-1.5" onClick={() => setI(x => Math.max(0, x - 1))} disabled={i === 0} aria-label="Earlier"><ChevronLeft size={16} /></button>
            <button className="btn-primary !px-3 !py-1.5" onClick={() => setPlaying(p => !p)} disabled={h.frames.length < 2}>{playing ? <Pause size={14} /> : <Play size={14} fill="currentColor" />}{playing ? 'Pause' : 'Play'}</button>
            <button className="btn-ghost !p-1.5" onClick={() => setI(x => Math.min(h.frames.length - 1, x + 1))} disabled={i >= h.frames.length - 1} aria-label="Later"><ChevronRight size={16} /></button>
            <input type="range" min={0} max={Math.max(0, h.frames.length - 1)} value={i} onChange={e => { setPlaying(false); setI(Number(e.target.value)) }} className="flex-1 accent-[#cba6f7]" aria-label="Moment in history" />
          </div>
          <div className="flex items-center gap-3 text-xs text-wb-subtext0 mt-1">
            <span className="text-wb-text font-medium">Year {frame.year}</span>
            <span>{frame.source}</span>
            <span>{frame.kingdoms.length} kingdoms · {frame.cities} cities · {frame.units.toLocaleString()} units</span>
            <span className="flex-1 text-right text-wb-overlay1">{i + 1} of {h.frames.length}</span>
          </div>
        </section>

        <section className="card p-3 overflow-y-auto max-h-[520px]">
          <h3 className="label">Kingdoms in year {frame.year}</h3>
          <ul className="space-y-1 text-sm">
            {[...frame.kingdoms].map((k, idx) => ({ k, idx, zones: countZones(frame, idx) })).sort((a, b) => b.zones - a.zones).map(({ k, idx, zones }) => (
              <li key={k.id} className="flex items-center gap-2">
                <span className="w-3 h-3 rounded-sm flex-shrink-0" style={{ background: kingdomHex(colors, k.colorId, idx) }} />
                <span className="flex-1 truncate">{k.name}</span>
                <span className="text-xs text-wb-overlay1">{zones ? `${zones} zones` : 'no land'}</span>
              </li>
            ))}
            {!frame.kingdoms.length && <li className="text-wb-overlay1 text-xs">No kingdoms at this moment.</li>}
          </ul>
        </section>
      </div>

      {L.population && <PopulationChart pop={L.population} colors={colors} />}

      <h2 className="text-lg font-semibold mt-6 mb-3 flex items-center gap-2"><Trophy size={18} className="text-wb-yellow" /> Hall of Legends</h2>
      <div className="grid grid-cols-2 xl:grid-cols-3 gap-4">
        <LegendCard icon={<Crown size={15} className="text-wb-yellow" />} title="Longest reigns" empty="No rulers recorded yet.">
          {L.rulers.map((r, k) => (
            <Row key={k} color={kingdomHex(colors, r.colorId, k)} main={r.name} sub={`${r.kingdom} · year ${r.from}${r.to === null ? ' to now' : `-${r.to}`}`} value={`${r.years} yr`} />
          ))}
        </LegendCard>
        <LegendCard icon={<Swords size={15} className="text-wb-red" />} title="Heroes" empty="No one has made a name for themselves yet.">
          {L.heroes.map((x, k) => <Row key={k} main={x.died !== null ? `${x.name} †` : x.name} sub={`${pretty(x.species)}${x.kingdom ? ` of ${x.kingdom}` : ''} · level ${x.level}${x.died !== null ? ` · fell in year ${x.died}` : ''}`} value={`${x.kills} kills`} />)}
        </LegendCard>
        <LegendCard icon={<Skull size={15} className="text-wb-overlay2" />} title="Fallen kingdoms" empty={L.historyDb || L.chronicle ? 'No kingdom has fallen yet.' : 'Needs the history database (see above).'}>
          {L.fallen.map((f, k) => <Row key={k} color={kingdomHex(colors, f.colorId, k)} main={f.name} sub={`year ${f.founded}-${f.fell} · ${f.kills} kills, ${f.deaths} deaths`} value={`${f.years} yr`} />)}
        </LegendCard>
        <LegendCard icon={<Swords size={15} className="text-wb-peach" />} title="Deadliest wars" empty="No wars yet. Peaceful world.">
          {L.wars.map((w, k) => <Row key={k} main={w.name} sub={`${w.attacker} vs ${w.defender} · year ${w.from}${w.to === null ? '' : `-${w.to}`} · ${w.outcome}`} value={`${w.deaths.toLocaleString()} dead`} />)}
        </LegendCard>
        <LegendCard icon={<Landmark size={15} className="text-wb-blue" />} title="Oldest kingdoms" empty="No kingdoms.">
          {L.oldest.map((o, k) => <Row key={k} color={kingdomHex(colors, o.colorId, k)} main={o.name} sub={`${pretty(o.species)} · founded year ${o.founded}`} value={`${o.years} yr`} />)}
        </LegendCard>
      </div>

      <h2 className="text-lg font-semibold mt-6 mb-3 flex items-center gap-2"><ScrollText size={18} className="text-wb-mauve" /> Chronicle of events</h2>
      {L.timeline.length ? (
        <section className="card p-3">
          <div className="flex gap-1 mb-3 flex-wrap">
            {FILTERS.map(f => (
              <button key={f.id} onClick={() => setFilter(f.id)} aria-pressed={filter === f.id} className={`px-2.5 py-1 rounded-full text-xs border ${filter === f.id ? 'border-wb-mauve bg-wb-mauve/15 text-wb-text' : 'border-wb-surface1 text-wb-subtext0 hover:text-wb-text'}`}>{f.label}</button>
            ))}
          </div>
          <ol className="max-h-[420px] overflow-y-auto space-y-0.5 text-sm pr-1">
            {[...events].reverse().map((e, k) => <EventRow key={k} e={e} past={e.year <= frame.year} />)}
          </ol>
        </section>
      ) : <p className="text-sm text-wb-subtext0">{L.historyDb || L.chronicle ? 'Nothing recorded yet.' : "The world's event log lives in its history database, which this slot doesn't have yet. With the EraChronicle mod on, heroes, founded and fallen kingdoms and great wars are recorded here too."}</p>}
    </Shell>
  )
}

function Shell({ onBack, title, subtitle, children }: { onBack: () => void; title: string; subtitle?: string; children: React.ReactNode }) {
  return (
    <div className="page">
      <div className="flex items-center gap-3 mb-5">
        <button className="btn-ghost !p-1.5" onClick={onBack} aria-label="Back to the slots"><ArrowLeft size={18} /></button>
        <div>
          <h1 className="text-xl font-semibold">{title}</h1>
          {subtitle && <p className="text-sm text-wb-subtext0">{subtitle}</p>}
        </div>
      </div>
      {children}
    </div>
  )
}

function countZones(f: HistoryFrame, idx: number): number {
  let n = 0
  for (let j = 0; j < f.zones.length; j++) if (f.zones[j] === idx) n++
  return n
}

/** The world's terrain (its preview) with each kingdom's land tinted, zone by zone */
function ReplayCanvas({ h, frame, colors }: { h: WorldHistory; frame: HistoryFrame; colors: GameColor[] | null }) {
  const ref = useRef<HTMLCanvasElement>(null)
  const [img, setImg] = useState<HTMLImageElement | null>(null)
  useEffect(() => {
    if (!h.base) return
    const im = new Image()
    im.onload = () => setImg(im)
    im.src = h.base
  }, [h.base])
  useEffect(() => {
    const c = ref.current
    if (!c) return
    c.width = h.widthTiles
    c.height = h.heightTiles
    const ctx = c.getContext('2d')!
    ctx.imageSmoothingEnabled = false
    ctx.fillStyle = '#11111b'
    ctx.fillRect(0, 0, c.width, c.height)
    if (img) ctx.drawImage(img, 0, 0, c.width, c.height)
    else { ctx.fillStyle = '#313244'; ctx.fillRect(0, 0, c.width, c.height) }
    const rgb = frame.kingdoms.map((k, idx) => hexRgb(kingdomHex(colors, k.colorId, idx)))
    const data = ctx.getImageData(0, 0, c.width, c.height)
    const px = data.data
    const zw = h.zonesW
    for (let zy = 0; zy < h.zonesH; zy++) {
      for (let zx = 0; zx < zw; zx++) {
        const owner = frame.zones[zy * zw + zx]
        if (owner < 0) continue
        const [r, g, b] = rgb[owner] ?? [127, 132, 156]
        // borders: zones whose neighbour belongs to someone else are drawn solid
        const edge = (dx: number, dy: number) => {
          const x = zx + dx, y = zy + dy
          return x < 0 || y < 0 || x >= zw || y >= h.zonesH || frame.zones[y * zw + x] !== owner
        }
        const border = edge(1, 0) || edge(-1, 0) || edge(0, 1) || edge(0, -1)
        const a = border ? 0.75 : 0.42
        for (let ty = 0; ty < 8; ty++) {
          // zones count from the bottom, the canvas from the top
          const py = c.height - 1 - (zy * 8 + ty)
          if (py < 0) continue
          for (let tx = 0; tx < 8; tx++) {
            const p = (py * c.width + zx * 8 + tx) * 4
            px[p] = px[p] * (1 - a) + r * a
            px[p + 1] = px[p + 1] * (1 - a) + g * a
            px[p + 2] = px[p + 2] * (1 - a) + b * a
          }
        }
      }
    }
    ctx.putImageData(data, 0, 0)
  }, [h, frame, img, colors])
  return <canvas ref={ref} className="w-full h-auto rounded-md pixelated" style={{ imageRendering: 'pixelated', aspectRatio: `${h.widthTiles} / ${h.heightTiles}`, maxHeight: 520, objectFit: 'contain' }} />
}

function hexRgb(hex: string): [number, number, number] {
  const n = parseInt(hex.slice(1), 16)
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255]
}

function PopulationChart({ pop, colors }: { pop: NonNullable<WorldHistory['legends']['population']>; colors: GameColor[] | null }) {
  const W = 900, H = 220, P = 32
  const max = Math.max(1, ...pop.world.map(v => v ?? 0), ...pop.kingdoms.flatMap(k => k.values.map(v => v ?? 0)))
  const y0 = pop.years[0], y1 = pop.years[pop.years.length - 1]
  const x = (y: number) => P + ((y - y0) / Math.max(1, y1 - y0)) * (W - P * 2)
  const y = (v: number) => H - P / 2 - (v / max) * (H - P * 1.5)
  const path = (vals: (number | null)[]) => vals.map((v, k) => (v === null ? '' : `${k && vals[k - 1] !== null ? 'L' : 'M'}${x(pop.years[k]).toFixed(1)},${y(v).toFixed(1)}`)).join('')
  const [hover, setHover] = useState<number | null>(null)
  const hv = hover === null ? null : pop.years[hover]
  const lines = useMemo(() => pop.kingdoms.map((k, idx) => ({ ...k, color: kingdomHex(colors, k.colorId, idx) })), [pop, colors])
  return (
    <section className="card p-3">
      <h3 className="label">Population over time</h3>
      <svg viewBox={`0 0 ${W} ${H}`} className="w-full h-auto" role="img" aria-label="Population of the world and its biggest kingdoms over the years"
        onMouseMove={e => {
          const r = (e.currentTarget as SVGSVGElement).getBoundingClientRect()
          const fx = ((e.clientX - r.left) / r.width) * W
          let best = 0
          pop.years.forEach((yy, k) => { if (Math.abs(x(yy) - fx) < Math.abs(x(pop.years[best]) - fx)) best = k })
          setHover(best)
        }}
        onMouseLeave={() => setHover(null)}>
        <line x1={P} x2={W - P} y1={H - P / 2} y2={H - P / 2} stroke="#45475a" />
        <text x={P} y={H - 4} fill="#7f849c" fontSize="11">Year {y0}</text>
        <text x={W - P} y={H - 4} fill="#7f849c" fontSize="11" textAnchor="end">Year {y1}</text>
        <text x={P} y={12} fill="#7f849c" fontSize="11">{max.toLocaleString()}</text>
        <path d={path(pop.world)} fill="none" stroke="#cdd6f4" strokeWidth={2} strokeDasharray="5 4" />
        {lines.map(k => <path key={k.id} d={path(k.values)} fill="none" stroke={k.color} strokeWidth={1.75} />)}
        {hv !== null && <line x1={x(hv)} x2={x(hv)} y1={8} y2={H - P / 2} stroke="#6c7086" />}
      </svg>
      <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs mt-1">
        <span className="flex items-center gap-1.5 text-wb-subtext1"><span className="w-4 border-t-2 border-dashed border-wb-text" /> Whole world{hover !== null && pop.world[hover] !== null ? `: ${pop.world[hover]!.toLocaleString()}` : ''}</span>
        {lines.map(k => (
          <span key={k.id} className="flex items-center gap-1.5 text-wb-subtext1"><span className="w-3 h-3 rounded-sm" style={{ background: k.color }} />{k.name}{hover !== null && k.values[hover] !== null ? `: ${k.values[hover]!.toLocaleString()}` : ''}</span>
        ))}
        {hv !== null && <span className="text-wb-overlay1">· year {hv}</span>}
      </div>
    </section>
  )
}

function LegendCard({ icon, title, empty, children }: { icon: React.ReactNode; title: string; empty: string; children: React.ReactNode[] }) {
  return (
    <section className="card p-3">
      <h3 className="text-sm font-semibold mb-2 flex items-center gap-2">{icon}{title}</h3>
      {children.length ? <ol className="space-y-1">{children}</ol> : <p className="text-xs text-wb-overlay1">{empty}</p>}
    </section>
  )
}

function Row({ main, sub, value, color }: { main: string; sub: string; value: string; color?: string }) {
  return (
    <li className="flex items-center gap-2 text-sm">
      {color && <span className="w-2.5 h-2.5 rounded-sm flex-shrink-0" style={{ background: color }} />}
      <span className="flex-1 min-w-0">
        <span className="block truncate">{main}</span>
        <span className="block text-[11px] text-wb-overlay1 truncate">{sub}</span>
      </span>
      <span className="text-xs text-wb-subtext0 whitespace-nowrap">{value}</span>
    </li>
  )
}

function EventRow({ e, past }: { e: LogEvent; past: boolean }) {
  return (
    <li className={`flex items-center gap-3 px-2 py-1 rounded ${past ? '' : 'opacity-50'}`}>
      <span className="w-16 text-xs text-wb-overlay1 font-mono">yr {e.year}</span>
      <span className="w-2 h-2 rounded-full flex-shrink-0" style={{ background: e.color ?? (e.kind.startsWith('disaster_') ? '#f38ba8' : e.kind.startsWith('diplomacy_war') ? '#fab387' : '#6c7086') }} />
      <span className="flex-1">{e.text}</span>
    </li>
  )
}

const pretty = (id: string) => id.replace(/_/g, ' ').replace(/^\w/, c => c.toUpperCase())
