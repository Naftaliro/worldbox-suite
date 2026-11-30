import { useEffect } from 'react'
import { X } from 'lucide-react'

export default function Modal({ title, onClose, children, wide = false, busy = false }: { title: string; onClose: () => void; children: React.ReactNode; wide?: boolean; busy?: boolean }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape' && !busy) onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [busy, onClose])
  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-40" role="dialog" aria-modal="true" aria-label={title}>
      <div className={`bg-wb-base border border-wb-surface1 rounded-xl shadow-2xl mx-4 w-full ${wide ? 'max-w-4xl' : 'max-w-lg'} max-h-[85vh] flex flex-col`}>
        <div className="flex items-center justify-between px-5 py-3 border-b border-wb-surface0">
          <h3 className="font-semibold">{title}</h3>
          <button onClick={onClose} disabled={busy} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={16} /></button>
        </div>
        <div className="p-5 overflow-y-auto">{children}</div>
      </div>
    </div>
  )
}

/** Grid of save slots to pick one from */
export function SlotGrid({ slots, selected, onSelect, highlight }: {
  slots: { slot: number; occupied: boolean; name: string; size: string; thumb: string }[]
  selected: number | null
  onSelect: (slot: number) => void
  highlight?: number
}) {
  return (
    <div className="grid grid-cols-3 sm:grid-cols-5 gap-2">
      {slots.map(s => (
        <button
          key={s.slot}
          onClick={() => onSelect(s.slot)}
          aria-pressed={selected === s.slot}
          className={`text-left rounded-lg border p-2 transition-colors ${selected === s.slot ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface0 hover:border-wb-surface2 bg-wb-mantle'}`}
        >
          <div className="aspect-square rounded bg-wb-crust mb-1.5 overflow-hidden flex items-center justify-center">
            {s.thumb ? <img src={s.thumb} alt="" className="w-full h-full pixelated" /> : <span className="text-[10px] text-wb-overlay0">{s.occupied ? 'No preview' : 'Empty'}</span>}
          </div>
          <div className="text-[11px] text-wb-subtext0">Slot {s.slot}{highlight === s.slot ? ' · this world' : ''}</div>
          <div className="text-xs truncate" title={s.name}>{s.occupied ? s.name : '—'}</div>
          {s.occupied && s.size && <div className="text-[10px] text-wb-overlay1">{s.size} chunks</div>}
        </button>
      ))}
    </div>
  )
}
