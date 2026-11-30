import { useEffect, useMemo, useState } from 'react'
import { Loader2, ScrollText } from 'lucide-react'
import type { Chronicle } from '../../../electron/ipc/slotsCore'
import { ageLabel } from './format'

const W = 640
const H = 200
const PAD = { l: 44, r: 12, t: 10, b: 24 }

// EraChronicle's history of this world: population over the years, and where each kingdom
// stood at the last snapshot. EraChronicle records one every few years while the world runs.
export default function ChronicleView({ worldName }: { worldName: string }) {
  const [chron, setChron] = useState<Chronicle | null | undefined>(undefined)
  const [hover, setHover] = useState<number | null>(null)
  useEffect(() => {
    window.electronAPI.slots.chronicle(worldName).then(r => setChron(r.success ? r.chronicle : null)).catch(() => setChron(null))
  }, [worldName])

  const entries = chron?.entries ?? []
  const chart = useMemo(() => {
    if (entries.length < 2) return null
    const years = entries.map(e => e.year)
    const minY = Math.min(...years)
    const maxY = Math.max(...years)
    const maxP = Math.max(1, ...entries.map(e => e.population))
    const x = (y: number) => PAD.l + ((y - minY) / Math.max(1, maxY - minY)) * (W - PAD.l - PAD.r)
    const y = (p: number) => H - PAD.b - (p / maxP) * (H - PAD.t - PAD.b)
    const line = entries.map((e, i) => `${i ? 'L' : 'M'}${x(e.year).toFixed(1)},${y(e.population).toFixed(1)}`).join(' ')
    const area = `${line} L${x(maxY).toFixed(1)},${H - PAD.b} L${x(minY).toFixed(1)},${H - PAD.b} Z`
    return { x, y, line, area, minY, maxY, maxP }
  }, [entries])

  if (chron === undefined) return <div className="flex justify-center py-10"><Loader2 className="animate-spin text-wb-overlay1" /></div>
  if (!chron || !entries.length) {
    return (
      <div className="card p-6 flex items-start gap-3 max-w-2xl">
        <ScrollText className="text-wb-overlay1 flex-shrink-0" size={20} />
        <p className="text-sm text-wb-subtext0">No chronicle for this world yet. With the EraChronicle mod on, WorldBox records the world's history every few years while you play, and it shows up here.</p>
      </div>
    )
  }
  const last = entries[entries.length - 1]
  const shown = hover !== null ? entries[hover] : last

  return (
    <div className="space-y-4 max-w-3xl">
      <div className="card p-4">
        <div className="flex items-baseline justify-between mb-2">
          <h3 className="text-sm font-semibold text-wb-text">Population</h3>
          <span className="text-xs text-wb-subtext0">Year {shown.year} · {shown.population.toLocaleString()} people · {ageLabel(shown.age)}</span>
        </div>
        {chart ? (
          <svg viewBox={`0 0 ${W} ${H}`} className="w-full h-auto" role="img" aria-label={`Population from year ${chart.minY} to ${chart.maxY}, up to ${chart.maxP} people`}
            onMouseLeave={() => setHover(null)}
            onMouseMove={e => {
              const r = (e.currentTarget as SVGSVGElement).getBoundingClientRect()
              const px = ((e.clientX - r.left) / r.width) * W
              let best = 0
              for (let i = 1; i < entries.length; i++) if (Math.abs(chart.x(entries[i].year) - px) < Math.abs(chart.x(entries[best].year) - px)) best = i
              setHover(best)
            }}>
            {[0, 0.5, 1].map(f => (
              <g key={f}>
                <line x1={PAD.l} x2={W - PAD.r} y1={chart.y(chart.maxP * f)} y2={chart.y(chart.maxP * f)} stroke="#313244" />
                <text x={PAD.l - 6} y={chart.y(chart.maxP * f) + 4} textAnchor="end" fontSize="10" fill="#7f849c">{Math.round(chart.maxP * f).toLocaleString()}</text>
              </g>
            ))}
            <text x={PAD.l} y={H - 6} fontSize="10" fill="#7f849c">Year {chart.minY}</text>
            <text x={W - PAD.r} y={H - 6} fontSize="10" fill="#7f849c" textAnchor="end">Year {chart.maxY}</text>
            <path d={chart.area} fill="#cba6f7" opacity="0.15" />
            <path d={chart.line} fill="none" stroke="#cba6f7" strokeWidth="2" />
            {hover !== null && <circle cx={chart.x(entries[hover].year)} cy={chart.y(entries[hover].population)} r="4" fill="#cba6f7" stroke="#1e1e2e" strokeWidth="2" />}
          </svg>
        ) : <p className="text-sm text-wb-subtext0">Only one snapshot so far (year {last.year}); the chart appears after the next one.</p>}
      </div>

      <div className="card p-4">
        <h3 className="text-sm font-semibold text-wb-text mb-2">Kingdoms in year {shown.year}</h3>
        {shown.kingdoms.length ? (
          <table className="w-full text-sm">
            <thead><tr className="text-left text-xs text-wb-overlay1"><th className="font-medium py-1">Kingdom</th><th className="font-medium">Era</th><th className="font-medium">Ruler</th><th className="font-medium text-right">Cities</th><th className="font-medium text-right">People</th></tr></thead>
            <tbody>
              {[...shown.kingdoms].sort((a, b) => b.population - a.population).map(k => (
                <tr key={k.id} className="border-t border-wb-surface0"><td className="py-1 text-wb-text">{k.name}</td><td className="text-wb-subtext0">{k.era}</td><td className="text-wb-subtext0">{k.king}</td><td className="text-right">{k.cities}</td><td className="text-right">{k.population.toLocaleString()}</td></tr>
              ))}
            </tbody>
          </table>
        ) : <p className="text-sm text-wb-subtext0">No kingdoms recorded.</p>}
        {!!shown.wars.length && <p className="text-xs text-wb-subtext0 mt-3">At war: {shown.wars.map(w => `${w.name} (${w.deaths.toLocaleString()} dead)`).join(', ')}</p>}
        {!!shown.events.length && <ul className="text-xs text-wb-subtext0 mt-3 list-disc pl-5">{shown.events.slice(0, 10).map((e, i) => <li key={i}>{e}</li>)}</ul>}
      </div>
    </div>
  )
}
