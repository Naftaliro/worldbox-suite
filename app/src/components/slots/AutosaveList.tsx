import { ImageOff, Upload } from 'lucide-react'
import type { AutosaveInfo } from '../../../electron/ipc/slotsCore'
import { ageLabel, ago, formatBytes, whenLabel } from './format'
import { usePreview } from './SlotTile'
import { CROWDED_UNITS } from '../../../shared/wbox/constants'

function Thumb({ id }: { id: string }) {
  const url = usePreview('autosave', id, id)
  return (
    <div className="w-14 h-14 rounded bg-wb-crust overflow-hidden flex-shrink-0 flex items-center justify-center text-wb-overlay0">
      {url ? <img src={url} alt="" className="w-full h-full object-cover pixelated" draggable={false} /> : <ImageOff size={16} />}
    </div>
  )
}

// WorldBox's own autosaves (it keeps a few, newest replacing oldest). Any of them can be put
// into a save slot to carry on from there.
export default function AutosaveList({ autosaves, onRestore, highlight }: { autosaves: AutosaveInfo[]; onRestore: (a: AutosaveInfo) => void; highlight?: string | null }) {
  if (!autosaves.length) return <p className="text-sm text-wb-subtext0">WorldBox hasn't made any autosaves yet.</p>
  return (
    <ul className="space-y-2 max-w-3xl">
      {autosaves.map(a => (
        <li key={a.id} className={`card p-3 flex items-center gap-3 ${highlight === a.id ? 'border-wb-mauve' : ''}`}>
          <Thumb id={a.id} />
          <div className="flex-1 min-w-0">
            <div className="text-sm font-medium text-wb-text truncate flex items-center gap-2">{a.name}{a.units !== undefined && a.units >= CROWDED_UNITS && <span className="text-[10px] px-1.5 rounded bg-wb-red/15 text-wb-red flex-shrink-0" title="So many units that WorldBox may slow down or freeze. Restore it into a slot, then use Creatures to thin out wild monsters.">{a.units.toLocaleString()} units</span>}</div>
            <div className="text-xs text-wb-subtext0">{whenLabel(a.timestamp * 1000)} · {ago(a.timestamp * 1000)}</div>
            <div className="text-xs text-wb-overlay1 truncate">
              {[a.year !== undefined && `Year ${a.year}`, ageLabel(a.age), a.size && `${a.size.replace('x', '×')} chunks`, a.population !== undefined && `${a.population.toLocaleString()} people`, formatBytes(a.bytes)].filter(Boolean).join(' · ')}
            </div>
          </div>
          <button className="btn-outline" onClick={() => onRestore(a)}><Upload size={14} /> Restore into a slot</button>
        </li>
      ))}
    </ul>
  )
}
