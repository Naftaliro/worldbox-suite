import { useEffect, useState } from 'react'
import { X, AlertTriangle } from 'lucide-react'
import type { SlotCard } from '../../../electron/ipc/slotsCore'

// Pick a slot to copy, move or restore into. Taken slots say what's in them; replacing one is
// fine because it's snapshotted first, but the dialog says so.
export default function SlotPickerDialog({ title, action, slots, exclude, likelyOpen, onPick, onCancel }: {
  title: string
  action: string
  slots: SlotCard[]
  exclude?: number
  likelyOpen?: number | null
  onPick: (slot: number) => void
  onCancel: () => void
}) {
  const [picked, setPicked] = useState<number | null>(() => slots.find(s => !s.occupied && s.slot !== exclude)?.slot ?? null)
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onCancel() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  const target = slots.find(s => s.slot === picked)

  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-50" role="dialog" aria-modal="true" aria-labelledby="slotpick-title">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl p-6 max-w-2xl w-full mx-4 shadow-2xl">
        <div className="flex items-start justify-between mb-4">
          <h3 id="slotpick-title" className="font-semibold text-wb-text">{title}</h3>
          <button onClick={onCancel} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={16} /></button>
        </div>
        <div className="grid grid-cols-6 gap-2" role="listbox" aria-label="Save slots">
          {slots.map(s => {
            const off = s.slot === exclude
            const on = picked === s.slot
            return (
              <button
                key={s.slot}
                role="option"
                aria-selected={on}
                disabled={off}
                onClick={() => setPicked(s.slot)}
                title={s.occupied ? s.name : 'Empty'}
                className={`rounded-md border px-2 py-1.5 text-left transition-colors disabled:opacity-30 ${on ? 'border-wb-mauve bg-wb-mauve/15' : 'border-wb-surface0 hover:border-wb-surface2 bg-wb-mantle'}`}
              >
                <div className="text-[11px] text-wb-overlay1">Slot {s.slot}{likelyOpen === s.slot ? ' · in game' : ''}</div>
                <div className={`text-xs truncate ${s.occupied ? 'text-wb-text' : 'text-wb-overlay0 italic'}`}>{s.occupied ? s.name : 'Empty'}</div>
              </button>
            )
          })}
        </div>
        <div className="mt-4 min-h-[2.5rem] text-sm">
          {target?.occupied && (
            <p className="flex items-start gap-2 text-wb-yellow">
              <AlertTriangle size={16} className="mt-0.5 flex-shrink-0" />
              <span>Slot {target.slot} has <b>{target.name}</b> in it. It will be replaced, and kept as a snapshot you can roll back to.</span>
            </p>
          )}
        </div>
        <div className="flex gap-3 justify-end mt-2">
          <button onClick={onCancel} className="btn-outline">Cancel</button>
          <button onClick={() => picked !== null && onPick(picked)} disabled={picked === null} className="btn-primary">{action}{picked !== null ? ` slot ${picked}` : ''}</button>
        </div>
      </div>
    </div>
  )
}
