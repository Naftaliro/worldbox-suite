import { useEffect, useMemo, useState } from 'react'
import { X, History, Loader2, CheckCircle, XCircle, ChevronDown, ChevronRight, ShieldCheck, Trash2, Camera, RotateCcw } from 'lucide-react'
import type { SnapshotEntry } from '../../../electron/ipc/slotsCore'
import { useNavHold } from '../../lib/leaveGuard'
import { dayLabel, formatBytes, ago, reasonLabel, whenLabel } from './format'
import { useWriteAction } from './useWriteAction'

type Step =
  | { kind: 'pick' }
  | { kind: 'confirm'; snap: SnapshotEntry }
  | { kind: 'working' }
  | { kind: 'done'; ok: boolean; message: string }

const HOUR = 3600_000

// "Roll back" a save slot: quick picks (before the last change, an hour ago, yesterday), or any
// snapshot from the full list. Restoring snapshots the slot first, so a rollback can be undone.
export default function RollbackDialog({ slot, worldName, onClose, onChanged }: {
  slot: number
  worldName: string
  onClose: () => void
  /** the slot's files changed (restore), so the page should reload */
  onChanged: () => void
}) {
  const [snaps, setSnaps] = useState<SnapshotEntry[] | null>(null)
  const [step, setStep] = useState<Step>({ kind: 'pick' })
  const [showAll, setShowAll] = useState(false)
  const [note, setNote] = useState('')
  const [checks, setChecks] = useState<Record<string, string>>({})
  const [now] = useState(Date.now())
  const write = useWriteAction()

  useNavHold(step.kind === 'working')

  const load = () => {
    window.electronAPI.slots.snapshots(slot).then(r => setSnaps(r.success ? r.snapshots : [])).catch(() => setSnaps([]))
  }
  useEffect(load, [slot])
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape' && step.kind !== 'working') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [step.kind])

  const created = (s: SnapshotEntry) => Date.parse(s.created)
  const quick = useMemo(() => {
    if (!snaps?.length) return []
    const atOrBefore = (t: number) => snaps.find(s => created(s) <= t)
    const picks: { label: string; snap?: SnapshotEntry }[] = [
      { label: 'Before the last change', snap: snaps[0] },
      { label: 'About an hour ago', snap: atOrBefore(now - HOUR) },
      { label: 'Yesterday', snap: atOrBefore(now - 24 * HOUR) },
      { label: 'Last week', snap: atOrBefore(now - 7 * 24 * HOUR) },
    ]
    return picks
  }, [snaps, now])

  const days = useMemo(() => {
    const out: { day: string; items: SnapshotEntry[] }[] = []
    for (const s of snaps ?? []) {
      const d = dayLabel(created(s), now)
      if (!out.length || out[out.length - 1].day !== d) out.push({ day: d, items: [] })
      out[out.length - 1].items.push(s)
    }
    return out
  }, [snaps, now])

  const restore = async (snap: SnapshotEntry) => {
    setStep({ kind: 'working' })
    const res = await write.run(confirm => window.electronAPI.slots.restoreSnapshot(snap.id, slot, confirm))
    if (!res.success && res.code === 'canceled') { setStep({ kind: 'pick' }); return }
    if (res.success) onChanged()
    setStep({
      kind: 'done',
      ok: res.success,
      message: res.success
        ? `Slot ${slot} is back to how it was ${whenLabel(created(snap), now).toLowerCase()} (${ago(created(snap), now)}). What was there just before is kept as a snapshot too, so you can undo this.`
        : res.message,
    })
    load()
  }

  const verify = async (snap: SnapshotEntry) => {
    setChecks(c => ({ ...c, [snap.id]: 'checking' }))
    const res = await window.electronAPI.slots.verifySnapshot(snap.id)
    setChecks(c => ({ ...c, [snap.id]: res.success ? (res.problems.length ? `Damaged: ${res.problems.join(', ')}` : 'All files intact') : res.message }))
  }

  const remove = async (snap: SnapshotEntry) => {
    const res = await window.electronAPI.slots.deleteSnapshot(snap.id)
    if (!res.success) setNote(res.message)
    load()
  }

  const takeNow = async () => {
    const res = await window.electronAPI.slots.snapshotNow(slot)
    setNote(res.success ? 'Snapshot taken.' : res.message)
    load()
  }

  const Row = ({ s }: { s: SnapshotEntry }) => (
    <li className="flex items-center gap-3 px-3 py-2 rounded-md hover:bg-wb-surface0/60">
      <div className="flex-1 min-w-0">
        <div className="text-sm text-wb-text">{whenLabel(created(s), now)} <span className="text-wb-overlay1">· {ago(created(s), now)}</span></div>
        <div className="text-xs text-wb-subtext0 truncate">{reasonLabel(s.reason)}{s.name ? ` · ${s.name}` : ''} · {formatBytes(s.bytes)}</div>
        {checks[s.id] && <div className={`text-xs mt-0.5 ${checks[s.id].startsWith('Damaged') ? 'text-wb-red' : 'text-wb-green'}`}>{checks[s.id] === 'checking' ? 'Checking...' : checks[s.id]}</div>}
      </div>
      <button className="btn-ghost px-2 py-1" title="Check the files" aria-label="Check the files" onClick={() => void verify(s)}><ShieldCheck size={14} /></button>
      <button className="btn-ghost px-2 py-1 hover:text-wb-red" title="Delete this snapshot" aria-label="Delete this snapshot" onClick={() => void remove(s)}><Trash2 size={14} /></button>
      <button className="btn-outline px-3 py-1" onClick={() => setStep({ kind: 'confirm', snap: s })}>Restore</button>
    </li>
  )

  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-50" role="dialog" aria-modal="true" aria-labelledby="rollback-title">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl max-w-xl w-full mx-4 shadow-2xl flex flex-col max-h-[85vh]">
        <div className="flex items-start gap-3 p-6 pb-4">
          <div className="w-10 h-10 rounded-full bg-wb-mauve/15 text-wb-mauve flex items-center justify-center flex-shrink-0"><History size={20} /></div>
          <div className="flex-1 min-w-0">
            <h3 id="rollback-title" className="font-semibold text-wb-text">Roll back slot {slot}</h3>
            <p className="text-sm text-wb-subtext0 truncate">{worldName || 'Empty slot'}</p>
          </div>
          <button onClick={onClose} disabled={step.kind === 'working'} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={16} /></button>
        </div>

        <div className="px-6 pb-6 overflow-y-auto">
          {step.kind === 'working' && (
            <div className="flex flex-col items-center gap-3 py-10" role="status"><Loader2 className="animate-spin text-wb-mauve" size={32} /><p className="text-sm text-wb-subtext0">Putting the slot back...</p></div>
          )}

          {step.kind === 'done' && (
            <div className="py-4">
              <div className={`flex items-start gap-3 ${step.ok ? 'text-wb-green' : 'text-wb-red'}`}>
                {step.ok ? <CheckCircle size={20} className="flex-shrink-0" /> : <XCircle size={20} className="flex-shrink-0" />}
                <p className="text-sm text-wb-text">{step.message}</p>
              </div>
              <div className="flex justify-end gap-3 mt-6">
                <button className="btn-outline" onClick={() => setStep({ kind: 'pick' })}>Back to the list</button>
                <button className="btn-primary" onClick={onClose}>Done</button>
              </div>
            </div>
          )}

          {step.kind === 'confirm' && (
            <div className="py-2">
              <p className="text-sm text-wb-text">Put slot {slot} back to <b>{whenLabel(created(step.snap), now)}</b> ({ago(created(step.snap), now)})?</p>
              <p className="text-sm text-wb-subtext0 mt-2">{reasonLabel(step.snap.reason)}{step.snap.name ? `, when the world was called "${step.snap.name}"` : ''}. What's in the slot now is kept as a snapshot first, so you can come back to it.</p>
              <div className="flex justify-end gap-3 mt-6">
                <button className="btn-outline" onClick={() => setStep({ kind: 'pick' })}>Cancel</button>
                <button className="btn-primary" onClick={() => void restore(step.snap)}><RotateCcw size={14} /> Restore</button>
              </div>
            </div>
          )}

          {step.kind === 'pick' && (
            <>
              {snaps === null && <div className="flex justify-center py-8"><Loader2 className="animate-spin text-wb-overlay1" /></div>}
              {snaps?.length === 0 && <p className="text-sm text-wb-subtext0 py-4">No snapshots for this slot yet. One is taken automatically before every change the app makes, or take one now.</p>}
              {!!snaps?.length && (
                <div className="grid grid-cols-2 gap-2 mb-4">
                  {quick.map(q => (
                    <button key={q.label} disabled={!q.snap} onClick={() => q.snap && setStep({ kind: 'confirm', snap: q.snap })} className="card p-3 text-left hover:border-wb-mauve disabled:opacity-40 disabled:hover:border-wb-surface0 transition-colors">
                      <div className="text-sm text-wb-text">{q.label}</div>
                      <div className="text-xs text-wb-overlay1">{q.snap ? `${whenLabel(created(q.snap), now)} · ${reasonLabel(q.snap.reason)}` : 'No snapshot that old'}</div>
                    </button>
                  ))}
                </div>
              )}
              {!!snaps?.length && (
                <button className="flex items-center gap-1 text-sm text-wb-subtext0 hover:text-wb-text mb-2" onClick={() => setShowAll(v => !v)} aria-expanded={showAll}>
                  {showAll ? <ChevronDown size={14} /> : <ChevronRight size={14} />} All {snaps.length} snapshots
                </button>
              )}
              {showAll && days.map(d => (
                <div key={d.day} className="mb-3">
                  <div className="text-xs font-semibold text-wb-overlay1 uppercase tracking-wide px-3 mb-1">{d.day}</div>
                  <ul>{d.items.map(s => <Row key={s.id} s={s} />)}</ul>
                </div>
              ))}
              <div className="flex items-center justify-between mt-4 pt-4 border-t border-wb-surface0">
                <span className="text-xs text-wb-overlay1">{note}</span>
                <button className="btn-outline" onClick={() => void takeNow()}><Camera size={14} /> Take a snapshot now</button>
              </div>
            </>
          )}
        </div>
      </div>
      {write.dialog}
    </div>
  )
}
