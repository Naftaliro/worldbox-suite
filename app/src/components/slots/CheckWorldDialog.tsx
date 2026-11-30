import { useEffect, useState } from 'react'
import { X, CheckCircle, AlertTriangle, XCircle, Loader2, Power, Wrench } from 'lucide-react'
import type { SlotCard } from '../../../electron/ipc/slotsCore'
import type { SlotCheck } from '../../../electron/ipc/slotsWorker'
import type { WorldCheck } from '../../../shared/wbox/repair'

// "Check & repair": does each world name creatures, items or buildings this setup doesn't have?
// That's what makes WorldBox give up on a save and start a fresh world. The friendly fix is turning
// the mod back on; removing the content (from the slot itself or from a copy) is the fallback.

const plural = (n: number, one: string, many = `${one}s`) => `${n.toLocaleString()} ${n === 1 ? one : many}`

function what(t: { units: number; subspecies: number; items: number; buildings: number }): string {
  const parts: string[] = []
  if (t.units) parts.push(plural(t.units, 'unit'))
  if (t.subspecies) parts.push(plural(t.subspecies, 'species', 'species'))
  if (t.items) parts.push(plural(t.items, 'item'))
  if (t.buildings) parts.push(plural(t.buildings, 'building'))
  return parts.join(', ')
}

export default function CheckWorldDialog({ results, checking, slots, likelyOpen, busy, onEnableMod, onRepair, onRecheck, onClose }: {
  results: SlotCheck[] | null
  checking: boolean
  slots: SlotCard[]
  likelyOpen?: number | null
  busy: boolean
  onEnableMod: (uid: string, name: string) => void
  onRepair: (r: SlotCheck, target: number) => void
  onRecheck: () => void
  onClose: () => void
}) {
  const [repairing, setRepairing] = useState<SlotCheck | null>(null)
  const [target, setTarget] = useState<number | null>(null)
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') { if (repairing) setRepairing(null); else onClose() } }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [repairing])

  const bad = (results ?? []).filter(r => !r.check || !r.check.ok)
  const empties = slots.filter(s => !s.occupied)

  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-50" role="dialog" aria-modal="true" aria-labelledby="check-title">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl p-6 max-w-2xl w-full mx-4 shadow-2xl max-h-[85vh] flex flex-col">
        <div className="flex items-start justify-between mb-1">
          <h3 id="check-title" className="font-semibold text-wb-text">Check &amp; repair</h3>
          <button onClick={onClose} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={16} /></button>
        </div>
        <p className="text-sm text-wb-subtext0 mb-4">
          Checks that everything a world names (creatures, items, buildings) exists in your game and the mods that are switched on.
          A world that names something missing won't load: WorldBox starts a fresh world instead.
        </p>

        <div className="overflow-y-auto pr-1 space-y-2 flex-1">
          {checking && <div className="flex items-center gap-2 text-sm text-wb-subtext0 py-6 justify-center"><Loader2 size={16} className="animate-spin text-wb-mauve" /> Checking...</div>}
          {!checking && results && results.length === 0 && <p className="text-sm text-wb-subtext0">No worlds to check.</p>}
          {!checking && results && results.length > 0 && bad.length === 0 && (
            <p className="flex items-center gap-2 text-sm text-wb-green"><CheckCircle size={16} /> {results.length === 1 ? 'This world' : `All ${results.length} worlds`} should load fine.</p>
          )}
          {!checking && bad.map(r => <Row key={r.slot} r={r} busy={busy} onEnableMod={onEnableMod} onRemove={() => { setRepairing(r); setTarget(r.slot) }} />)}
          {!checking && results && bad.length > 0 && results.length > bad.length && (
            <p className="text-xs text-wb-overlay1 pt-1">The other {plural(results.length - bad.length, 'world')} should load fine.</p>
          )}
        </div>

        <div className="flex gap-3 justify-end mt-4">
          <button onClick={onRecheck} className="btn-outline" disabled={checking || busy}>Check again</button>
          <button onClick={onClose} className="btn-primary">Done</button>
        </div>
      </div>

      {repairing?.check && (
        <div className="fixed inset-0 bg-wb-crust/70 flex items-center justify-center z-50" role="dialog" aria-modal="true" aria-labelledby="repair-title">
          <div className="bg-wb-base border border-wb-surface1 rounded-xl p-6 max-w-lg w-full mx-4 shadow-2xl">
            <h3 id="repair-title" className="font-semibold text-wb-text mb-2">Remove what's missing from {repairing.name || `slot ${repairing.slot}`}?</h3>
            <p className="text-sm text-wb-subtext0 mb-3">
              Takes out {what(repairing.check.totals)}{repairing.check.totals.families ? ` and ${plural(repairing.check.totals.families, 'family', 'families')}` : ''} so the world loads without {repairing.check.modsOff.map(m => m.mod).join(', ') || 'them'}.
              Everything else stays: kingdoms, cities, land and history.
            </p>
            <label className="block text-sm text-wb-text mb-1" htmlFor="repair-target">Save the repaired world to</label>
            <select id="repair-target" className="input w-full mb-3" value={target ?? ''} onChange={e => setTarget(Number(e.target.value))}>
              <option value={repairing.slot}>Slot {repairing.slot} itself (the original is kept as a snapshot)</option>
              {empties.map(s => <option key={s.slot} value={s.slot}>A copy in empty slot {s.slot}</option>)}
            </select>
            {target !== null && likelyOpen === target && <p className="text-sm text-wb-yellow mb-3">That slot looks open in WorldBox right now. Close the game first.</p>}
            <div className="flex gap-3 justify-end">
              <button className="btn-outline" onClick={() => setRepairing(null)}>Cancel</button>
              <button className="btn-danger" disabled={busy || target === null} onClick={() => { const r = repairing; setRepairing(null); if (r && target !== null) onRepair(r, target) }}>
                <Wrench size={14} /> Remove and save
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

function Row({ r, busy, onEnableMod, onRemove }: { r: SlotCheck; busy: boolean; onEnableMod: (uid: string, name: string) => void; onRemove: () => void }) {
  const title = <span className="font-medium text-wb-text">{r.name || 'Unnamed world'} <span className="text-wb-overlay1 font-normal">· slot {r.slot}</span></span>
  if (!r.check) {
    return (
      <div className="card p-3 text-sm flex items-start gap-2">
        <XCircle size={16} className="text-wb-red mt-0.5 flex-shrink-0" />
        <div>{title}<div className="text-wb-subtext0">The save file couldn't be read: {r.error}</div></div>
      </div>
    )
  }
  const c: WorldCheck = r.check
  const unknown = c.missing.filter(m => !m.mod)
  return (
    <div className="card p-3 text-sm flex items-start gap-2">
      <AlertTriangle size={16} className="text-wb-yellow mt-0.5 flex-shrink-0" />
      <div className="flex-1 min-w-0">
        {title}
        {c.modsOff.map(m => (
          <div key={m.mod} className="mt-1 text-wb-subtext0">
            Made with <b className="text-wb-text">{m.mod}</b>, which is switched off: {what(m)}.
            {m.uid && (
              <button className="btn-primary ml-2 py-0.5 px-2 text-xs" disabled={busy} onClick={() => onEnableMod(m.uid!, m.mod)}>
                <Power size={12} /> Turn {m.mod} on
              </button>
            )}
          </div>
        ))}
        {unknown.length > 0 && (
          <div className="mt-1 text-wb-subtext0">
            Names things no installed mod provides: <span className="font-mono text-xs text-wb-text">{unknown.slice(0, 6).map(m => m.id).join(', ')}{unknown.length > 6 ? `, +${unknown.length - 6} more` : ''}</span>.
            If you know which mod that was, install it again; otherwise remove them.
          </div>
        )}
        <button className="btn-ghost mt-1 px-0 text-xs text-wb-red hover:underline" disabled={busy} onClick={onRemove}>
          Remove them from the world instead…
        </button>
      </div>
    </div>
  )
}
