import { useEffect, useState } from 'react'
import { FileUp, Loader2 } from 'lucide-react'
import Modal, { SlotGrid } from '../../components/map/Modal'
import type { MapSource, OpenChoices } from '../../../electron/ipc/mapEditorTypes'
import { BLANK_FILLS, MAX_BLANK_CHUNKS } from '../../../electron/ipc/mapEditorTypes'
import { prettyTile } from './useMapStore'
import PictureWorld from './PictureWorld'

type Tab = 'slots' | 'autosaves' | 'templates' | 'new' | 'picture'

const SIZES: { label: string; w: number; h: number }[] = [
  { label: 'Small', w: 3, h: 3 },
  { label: 'Standard', w: 4, h: 4 },
  { label: 'Wide', w: 8, h: 4 },
  { label: 'Large', w: 8, h: 8 },
  { label: 'Colossal', w: 12, h: 12 },
  { label: 'Continental', w: 16, h: 16 },
  { label: 'Planetary', w: 20, h: 20 },
  { label: 'Leviathan', w: 24, h: 24 },
]

export function errorText(err: unknown): string {
  const m = (err as Error)?.message ?? String(err)
  // ipcRenderer.invoke wraps main-process errors: "Error invoking remote method 'x': Error: why"
  return m.replace(/^Error invoking remote method '[^']+': (Error: )?/, '')
}

export default function OpenDialog({ onOpen, onClose }: { onOpen: (src: MapSource, label: string) => Promise<void>; onClose: () => void }) {
  const [tab, setTab] = useState<Tab>('slots')
  const [choices, setChoices] = useState<OpenChoices | null>(null)
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [slot, setSlot] = useState<number | null>(null)
  const [size, setSize] = useState({ w: 4, h: 4 })
  const [fillTile, setFillTile] = useState<string>('deep_ocean')

  useEffect(() => {
    window.electronAPI.map.choices().then(setChoices).catch(e => setError(errorText(e)))
  }, [])

  const go = async (src: MapSource, label: string) => {
    setBusy(true)
    setError('')
    try {
      await onOpen(src, label)
    } catch (e) {
      setError(errorText(e))
      setBusy(false)
    }
  }

  const openFile = async () => {
    const f = await window.electronAPI.map.pickFile()
    if (f) await go({ kind: 'file', token: f.token }, f.name)
  }

  const TabBtn = ({ id, children }: { id: Tab; children: React.ReactNode }) => (
    <button onClick={() => setTab(id)} aria-pressed={tab === id} className={`px-3 py-1.5 rounded-md text-sm ${tab === id ? 'bg-wb-surface0 text-wb-text' : 'text-wb-subtext0 hover:text-wb-text'}`}>{children}</button>
  )

  const occupied = choices?.slots.filter(s => s.occupied) ?? []

  return (
    <Modal title="Open a world" onClose={onClose} wide busy={busy}>
      <div className="flex items-center gap-1 mb-4 flex-wrap">
        <TabBtn id="slots">Save slots</TabBtn>
        <TabBtn id="autosaves">Autosaves</TabBtn>
        <TabBtn id="templates">Templates</TabBtn>
        <TabBtn id="new">New world</TabBtn>
        <TabBtn id="picture">From a picture</TabBtn>
        <div className="flex-1" />
        <button className="btn-outline !py-1.5" onClick={openFile} disabled={busy}><FileUp size={14} /> Open a .wbox file…</button>
      </div>

      {!choices && !error && <p className="text-sm text-wb-subtext0 flex items-center gap-2"><Loader2 size={14} className="animate-spin" /> Looking for worlds…</p>}
      {choices?.problem && tab !== 'templates' && tab !== 'new' && tab !== 'picture' && <p className="text-sm text-wb-yellow mb-3">{choices.problem}</p>}

      {choices && tab === 'slots' && (
        occupied.length ? (
          <>
            <SlotGrid slots={occupied} selected={slot} onSelect={setSlot} />
            <div className="flex justify-end mt-4">
              <button className="btn-primary" disabled={slot === null || busy} onClick={() => slot !== null && go({ kind: 'slot', slot }, `Slot ${slot}`)}>
                {busy && <Loader2 size={14} className="animate-spin" />} Open slot {slot ?? ''}
              </button>
            </div>
          </>
        ) : <p className="text-sm text-wb-subtext0">No saved worlds yet.</p>
      )}

      {choices && tab === 'autosaves' && (
        choices.autosaves.length ? (
          <div className="space-y-1.5">
            {choices.autosaves.map(a => (
              <button key={a.id} disabled={busy} onClick={() => go({ kind: 'autosave', id: a.id }, `Autosave: ${a.name}`)} className="w-full flex items-center gap-3 p-2 rounded-lg bg-wb-mantle border border-wb-surface0 hover:border-wb-surface2 text-left">
                <div className="w-10 h-10 rounded bg-wb-crust overflow-hidden flex-shrink-0">{a.thumb && <img src={a.thumb} alt="" className="w-full h-full pixelated" />}</div>
                <div className="flex-1 min-w-0">
                  <div className="text-sm truncate">{a.name}</div>
                  <div className="text-xs text-wb-overlay1">{a.size && `${a.size} chunks · `}{new Date(a.modifiedMs).toLocaleString()}</div>
                </div>
              </button>
            ))}
          </div>
        ) : <p className="text-sm text-wb-subtext0">No autosaves yet.</p>
      )}

      {choices && tab === 'templates' && (
        <div className="grid grid-cols-2 gap-2">
          {choices.templates.map(t => (
            <button key={t.id} disabled={busy} onClick={() => go({ kind: 'template', id: t.id }, t.name)} className="text-left p-3 rounded-lg bg-wb-mantle border border-wb-surface0 hover:border-wb-surface2 flex gap-3">
              {t.thumb && <img src={t.thumb} alt="" className="w-16 h-16 rounded pixelated flex-shrink-0" />}
              <div className="min-w-0">
              <div className="text-sm font-medium">{t.name}</div>
              <div className="text-xs text-wb-subtext0 mt-0.5">{t.description}</div>
              <div className="text-[11px] text-wb-overlay1 mt-1">4x4 chunks</div>
              </div>
            </button>
          ))}
        </div>
      )}

      {tab === 'new' && (
        <div className="space-y-4">
          <div>
            <span className="label">Size</span>
            <div className="grid grid-cols-4 gap-2">
              {SIZES.map(s => (
                <button key={s.label} onClick={() => setSize({ w: s.w, h: s.h })} aria-pressed={size.w === s.w && size.h === s.h}
                  className={`p-2 rounded-lg border text-left ${size.w === s.w && size.h === s.h ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface0 bg-wb-mantle hover:border-wb-surface2'}`}>
                  <div className="text-sm">{s.label}</div>
                  <div className="text-[11px] text-wb-overlay1">{s.w}x{s.h} chunks{s.w >= 12 ? ' · CoreScale' : ''}</div>
                </button>
              ))}
            </div>
            <div className="flex items-center gap-2 mt-2 text-sm">
              <span className="text-wb-subtext0">Custom:</span>
              <input type="number" min={1} max={MAX_BLANK_CHUNKS} value={size.w} onChange={e => setSize(s => ({ ...s, w: clamp(e.target.value) }))} className="input !w-20 !py-1" aria-label="Width in chunks" />
              <span>x</span>
              <input type="number" min={1} max={MAX_BLANK_CHUNKS} value={size.h} onChange={e => setSize(s => ({ ...s, h: clamp(e.target.value) }))} className="input !w-20 !py-1" aria-label="Height in chunks" />
              <span className="text-wb-overlay1">chunks ({size.w * 64}x{size.h * 64} tiles)</span>
            </div>
            {(size.w > 8 || size.h > 8) && <p className="text-xs text-wb-yellow mt-2">Worlds bigger than the game's own sizes need the CoreScale mod to load well.</p>}
          </div>
          <div>
            <span className="label">Start with</span>
            <div className="flex gap-2 flex-wrap">
              {BLANK_FILLS.map(f => (
                <button key={f} onClick={() => setFillTile(f)} aria-pressed={fillTile === f} className={`px-3 py-1.5 rounded-md border text-sm ${fillTile === f ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface0 bg-wb-mantle'}`}>{prettyTile(f)}</button>
              ))}
            </div>
          </div>
          <div className="flex justify-end">
            <button className="btn-primary" disabled={busy} onClick={() => go({ kind: 'blank', widthChunks: size.w, heightChunks: size.h, fill: fillTile }, 'New world')}>
              {busy && <Loader2 size={14} className="animate-spin" />} Create world
            </button>
          </div>
        </div>
      )}

      {tab === 'picture' && <PictureWorld onOpen={go} busy={busy} />}

      {error && <p className="text-sm text-wb-red mt-3" role="alert">{error}</p>}
    </Modal>
  )
}

function clamp(v: string): number {
  const n = Math.trunc(Number(v))
  return Number.isFinite(n) ? Math.max(1, Math.min(MAX_BLANK_CHUNKS, n)) : 4
}
