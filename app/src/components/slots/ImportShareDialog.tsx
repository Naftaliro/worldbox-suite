import { useEffect, useState } from 'react'
import { X, Loader2, AlertTriangle, Package, CheckCircle2 } from 'lucide-react'
import type { SlotCard } from '../../../electron/ipc/slotsCore'
import type { SharePreview } from '../../../electron/ipc/share'

// What's in a shared world, where to put it, and whether to use the mods it was played with
export default function ImportShareDialog({ share, slots, busy, onImport, onCancel }: {
  share: SharePreview
  slots: SlotCard[]
  busy: boolean
  onImport: (slot: number, useMods: boolean) => void
  onCancel: () => void
}) {
  const firstEmpty = slots.find(s => !s.occupied)?.slot ?? 1
  const [slot, setSlot] = useState(firstEmpty)
  const { info, diff } = share
  const missing = diff?.missing ?? []
  const [useMods, setUseMods] = useState(info.mods.length > 0)
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape' && !busy) onCancel() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [busy])
  const target = slots.find(s => s.slot === slot)
  const w = info.world

  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-50" role="dialog" aria-modal="true" aria-labelledby="share-title">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl p-6 max-w-2xl w-full mx-4 shadow-2xl max-h-[90vh] overflow-y-auto">
        <div className="flex items-start justify-between mb-4">
          <h3 id="share-title" className="font-semibold text-wb-text flex items-center gap-2"><Package size={16} className="text-wb-mauve" /> Import a shared world</h3>
          <button onClick={onCancel} disabled={busy} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={16} /></button>
        </div>

        <div className="flex gap-4 mb-4">
          <div className="w-28 h-28 rounded-lg bg-wb-crust overflow-hidden flex-shrink-0">{share.image && <img src={share.image} alt="" className="w-full h-full object-cover pixelated" />}</div>
          <div className="min-w-0 text-sm space-y-0.5">
            <div className="text-base font-medium truncate">{w.name}</div>
            <div className="text-wb-subtext0">
              {[w.year !== undefined && `Year ${w.year}`, w.width && w.height && `${w.width}x${w.height} chunks`, w.kingdoms !== undefined && `${w.kingdoms} kingdoms`, w.units !== undefined && `${w.units.toLocaleString()} units`].filter(Boolean).join(' · ')}
            </div>
            <div className="text-xs text-wb-overlay1">{share.file}{info.sharedAt && ` · shared ${new Date(info.sharedAt).toLocaleDateString()}`}{info.app && ` · ${info.app}`}</div>
          </div>
        </div>

        <div className="mb-4">
          <span className="label">Played with {info.profile ? <>the profile <span className="normal-case text-wb-text">{info.profile.name}</span></> : 'these mods'}</span>
          {info.mods.length ? (
            <ul className="text-sm grid grid-cols-2 gap-x-4 gap-y-0.5">
              {info.mods.map(m => {
                const miss = missing.some(x => x.uid === m.uid)
                return (
                  <li key={m.uid} className={`flex items-center gap-1.5 truncate ${miss ? 'text-wb-peach' : 'text-wb-subtext1'}`} title={miss ? 'Not switched on here' : 'Switched on here too'}>
                    {miss ? <AlertTriangle size={12} /> : <CheckCircle2 size={12} className="text-wb-green" />}{m.name || m.uid}{m.version && <span className="text-wb-overlay1 text-xs">{m.version}</span>}
                  </li>
                )
              })}
            </ul>
          ) : <p className="text-sm text-wb-subtext0">No mods listed: it was shared without mods, or by hand.</p>}
          {diff && diff.extra.length > 0 && <p className="text-xs text-wb-overlay1 mt-2">You also have {diff.extra.length} other mod{diff.extra.length === 1 ? '' : 's'} switched on that it wasn't played with.</p>}
          {!diff && <p className="text-xs text-wb-yellow mt-2">WorldBox wasn't found, so your mods couldn't be compared.</p>}
        </div>

        <div className="grid grid-cols-2 gap-4 mb-4">
          <label className="block">
            <span className="label">Put it in</span>
            <select className="input !py-1.5" value={slot} onChange={e => setSlot(Number(e.target.value))}>
              {slots.map(s => <option key={s.slot} value={s.slot}>Slot {s.slot}{s.occupied ? ` (replace ${s.name})` : ' (empty)'}</option>)}
            </select>
            {target?.occupied && <span className="text-xs text-wb-subtext0 block mt-1">{target.name} is kept as a snapshot, so you can roll back.</span>}
          </label>
          {info.mods.length > 0 && (
            <label className="flex items-start gap-2 text-sm mt-5">
              <input type="checkbox" className="mt-0.5" checked={useMods} onChange={e => setUseMods(e.target.checked)} />
              <span>Play it with its mods<span className="block text-xs text-wb-overlay1">Saved as a mod profile for this slot. "Play" switches them on; nothing changes until then.</span></span>
            </label>
          )}
        </div>

        {missing.some(m => !m.suite) && (
          <p className="text-xs text-wb-yellow mb-3 flex gap-1.5"><AlertTriangle size={13} className="flex-shrink-0 mt-0.5" /> Some of its mods aren't WorldBox Suite mods. If you don't have them installed, get them from the Steam Workshop or their author first.</p>
        )}

        <div className="flex justify-end gap-2">
          <button className="btn-ghost" onClick={onCancel} disabled={busy}>Cancel</button>
          <button className="btn-primary" onClick={() => onImport(slot, useMods)} disabled={busy}>{busy && <Loader2 size={14} className="animate-spin" />} Import into slot {slot}</button>
        </div>
      </div>
    </div>
  )
}
