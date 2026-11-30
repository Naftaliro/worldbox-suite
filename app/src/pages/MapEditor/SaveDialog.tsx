import { useEffect, useState } from 'react'
import { AlertTriangle, FileDown, Loader2, Save } from 'lucide-react'
import Modal, { SlotGrid } from '../../components/map/Modal'
import type { OpenChoices, SaveResult, SaveTarget, SourceLabel } from '../../../electron/ipc/mapEditorTypes'
import { useAppStore } from '../../store/useAppStore'
import { errorText } from './OpenDialog'

/**
 * Where to put a world: a save slot (the old files are snapshotted first) or a .wbox file.
 * `save` does the writing and returns what happened.
 */
export default function SaveDialog({ title, source, name, onSave, onClose }: {
  title: string
  source: SourceLabel | null
  name: string
  onSave: (target: SaveTarget) => Promise<SaveResult>
  onClose: () => void
}) {
  const [choices, setChoices] = useState<OpenChoices | null>(null)
  const [slot, setSlot] = useState<number | null>(source?.kind === 'slot' && source.slot ? source.slot : null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [problems, setProblems] = useState<string[]>([])
  const running = useAppStore(s => s.game?.running ?? false)

  useEffect(() => {
    window.electronAPI.map.choices().then(setChoices).catch(e => setError(errorText(e)))
  }, [])

  const target = choices?.slots.find(s => s.slot === slot)
  const sameSlot = source?.kind === 'slot' && source.slot === slot
  const overwrite = !!target?.occupied && !sameSlot

  const go = async (t: SaveTarget) => {
    setBusy(true)
    setError('')
    setProblems([])
    try {
      const res = await onSave(t)
      if (!res.success && !res.canceled) {
        setError(res.message || "The world wasn't saved.")
        setProblems(res.problems ?? [])
      }
    } catch (e) {
      setError(errorText(e))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal title={title} onClose={onClose} wide busy={busy}>
      <p className="text-sm text-wb-subtext0 mb-3">
        Saving <span className="text-wb-text">{name || 'this world'}</span>. Pick a save slot, or save it as a file.
        Whatever was in the slot is kept as a snapshot first, so you can put it back from Save Slots.
      </p>

      {running && (
        <div className="flex items-start gap-2 p-3 mb-3 rounded-lg bg-wb-yellow/10 border border-wb-yellow/30 text-sm text-wb-yellow" role="alert">
          <AlertTriangle size={16} className="flex-shrink-0 mt-0.5" />
          <span>WorldBox is running. If this slot's world is open in the game, the game will write over it the next time it saves. Go back to the game's main menu first.</span>
        </div>
      )}

      {choices?.problem && <p className="text-sm text-wb-yellow mb-3">{choices.problem}</p>}
      {!choices && !error && <p className="text-sm text-wb-subtext0 flex items-center gap-2"><Loader2 size={14} className="animate-spin" /> Reading save slots…</p>}
      {choices && <SlotGrid slots={choices.slots} selected={slot} onSelect={setSlot} highlight={source?.kind === 'slot' ? source.slot : undefined} />}

      {overwrite && (
        <p className="text-sm text-wb-peach mt-3">Slot {slot} has <span className="font-medium">{target!.name}</span> in it. It will be replaced (and kept as a snapshot), and its history graphs start over.</p>
      )}

      {error && (
        <div className="mt-3 text-sm text-wb-red" role="alert">
          <p>{error}</p>
          {problems.length > 0 && <ul className="list-disc ml-5 mt-1 text-xs max-h-32 overflow-y-auto">{problems.slice(0, 20).map(p => <li key={p}>{p}</li>)}</ul>}
        </div>
      )}

      <div className="flex items-center justify-between gap-2 mt-5">
        <button className="btn-outline" disabled={busy} onClick={() => go({ kind: 'file' })}><FileDown size={14} /> Save as a .wbox file…</button>
        <div className="flex gap-2">
          <button className="btn-ghost" onClick={onClose} disabled={busy}>Cancel</button>
          <button className={overwrite ? 'btn-danger' : 'btn-primary'} disabled={slot === null || busy} onClick={() => slot !== null && go({ kind: 'slot', slot })}>
            {busy ? <Loader2 size={14} className="animate-spin" /> : <Save size={14} />}
            {slot === null ? 'Pick a slot' : overwrite ? `Replace slot ${slot}` : `Save to slot ${slot}`}
          </button>
        </div>
      </div>
    </Modal>
  )
}
