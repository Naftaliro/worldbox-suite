import { useEffect, useState } from 'react'
import { Combine, FileUp, Loader2, Map as MapIcon, Save, X } from 'lucide-react'
import type { OpenChoices, SaveResult, SaveTarget, StitchPreview, StitchRequest, StitchSource } from '../../../electron/ipc/mapEditorTypes'
import SaveDialog from './SaveDialog'
import { errorText } from './OpenDialog'
import { useMapStore } from './useMapStore'
import { useAppStore } from '../../store/useAppStore'

interface Pick {
  key: string
  label: string
  detail: string
  thumb: string
  source: StitchSource
}

const DEFAULTS: Omit<StitchRequest, 'sources'> = {
  name: 'Twin Continents',
  layout: 'row',
  gapChunks: 2,
  borderChunks: 0,
  mode: 'full',
  coastBlend: true,
  archipelago: true,
  diplomacy: 'keep',
  seed: 42,
}

// Stitch 2+ worlds or templates into one bigger world, with ocean between them
export default function StitchView({ active, onOpened }: { active: boolean; onOpened: () => void }) {
  const [choices, setChoices] = useState<OpenChoices | null>(null)
  const [files, setFiles] = useState<Pick[]>([])
  const [chosen, setChosen] = useState<Pick[]>([])
  const [opts, setOpts] = useState(DEFAULTS)
  const [preview, setPreview] = useState<StitchPreview | null>(null)
  const [busy, setBusy] = useState('')
  const [error, setError] = useState('')
  const [note, setNote] = useState('')
  const [showSave, setShowSave] = useState(false)
  const [askReplace, setAskReplace] = useState(false)
  const docOpen = useMapStore(s => !!s.doc)
  const dirty = useMapStore(s => s.dirty)

  // fresh slot list each time the tab is shown (worlds may have been saved since)
  useEffect(() => {
    if (!active) return
    window.electronAPI.map.choices().then(setChoices).catch(e => setError(errorText(e)))
  }, [active])

  const options: Pick[] = [
    ...(choices?.templates ?? []).map(t => ({ key: t.id, label: t.name, detail: 'Template · 4x4', thumb: t.thumb, source: { kind: 'template' as const, id: t.id } })),
    ...(choices?.slots ?? []).filter(s => s.occupied).map(s => ({ key: `slot:${s.slot}`, label: s.name, detail: `Slot ${s.slot}${s.size ? ` · ${s.size}` : ''}`, thumb: s.thumb, source: { kind: 'slot' as const, slot: s.slot } })),
    ...files,
  ]

  const toggle = (p: Pick) => {
    setPreview(null)
    setChosen(c => c.some(x => x.key === p.key) ? c.filter(x => x.key !== p.key) : c.length >= 9 ? c : [...c, p])
  }

  const addFile = async () => {
    const f = await window.electronAPI.map.pickFile()
    if (!f) return
    const p: Pick = { key: `file:${f.token}`, label: f.name, detail: 'File', thumb: '', source: { kind: 'file', token: f.token } }
    setFiles(fs => [...fs, p])
    toggle(p)
  }

  const set = <K extends keyof typeof opts>(k: K, v: (typeof opts)[K]) => { setOpts(o => ({ ...o, [k]: v })); setPreview(null) }

  const stitch = async () => {
    setBusy('Stitching…')
    setError('')
    try {
      const res = await window.electronAPI.map.stitch({ ...opts, sources: chosen.map(c => c.source) })
      setPreview(res)
      if (!res.success) setError(res.message || "Those worlds couldn't be stitched.")
    } catch (e) {
      setError(errorText(e))
    } finally {
      setBusy('')
    }
  }

  const openInEditor = async () => {
    if (dirty && !askReplace) { setAskReplace(true); return }
    setAskReplace(false)
    setBusy('Opening…')
    try {
      const d = await window.electronAPI.map.openStitched()
      const st = useMapStore.getState()
      st.load(d)
      onOpened()
    } catch (e) {
      setError(errorText(e))
    } finally {
      setBusy('')
    }
  }

  const save = async (t: SaveTarget): Promise<SaveResult> => {
    const res = await window.electronAPI.map.saveStitched(t, opts.name, useAppStore.getState().game?.running ?? false)
    if (res.success) {
      setShowSave(false)
      setNote(res.slot ? `Written to slot ${res.slot}.${res.snapshot ? ' The old files were kept as a snapshot.' : ''}` : `Saved ${res.where}.`)
      window.electronAPI.map.choices().then(setChoices).catch(() => {})
    }
    return res
  }

  const ready = chosen.length >= 2

  return (
    <div className="h-full overflow-y-auto px-6 py-5">
      <div className="grid grid-cols-1 lg:grid-cols-[minmax(320px,420px)_1fr] gap-5">
        <div className="card p-4 space-y-4">
          <div>
            <div className="flex items-center justify-between mb-1">
              <span className="label !mb-0">Worlds to stitch ({chosen.length})</span>
              <div className="flex gap-1">
                {chosen.length > 0 && <button className="btn-ghost !px-2 !py-1 text-xs" onClick={() => { setChosen([]); setPreview(null) }}>Clear</button>}
                <button className="btn-ghost !px-2 !py-1 text-xs" onClick={addFile}><FileUp size={13} /> Add a file</button>
              </div>
            </div>
            <p className="text-xs text-wb-overlay1 mb-2">Pick 2 to 9, in the order they go: left to right, top to bottom.</p>
            {!choices && !error && <p className="text-sm text-wb-subtext0 flex items-center gap-2"><Loader2 size={14} className="animate-spin" /> Looking for worlds…</p>}
            <div className="space-y-1 max-h-72 overflow-y-auto pr-1">
              {options.map(p => {
                const n = chosen.findIndex(c => c.key === p.key)
                return (
                  <button key={p.key} onClick={() => toggle(p)} aria-pressed={n >= 0}
                    className={`w-full flex items-center gap-2.5 p-1.5 rounded-lg border text-left ${n >= 0 ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface0 bg-wb-base hover:border-wb-surface2'}`}>
                    <span className={`w-6 h-6 rounded-full flex items-center justify-center text-xs flex-shrink-0 ${n >= 0 ? 'bg-wb-mauve text-wb-crust font-semibold' : 'bg-wb-surface0 text-wb-overlay1'}`}>{n >= 0 ? n + 1 : ''}</span>
                    <span className="w-8 h-8 rounded bg-wb-crust overflow-hidden flex-shrink-0">{p.thumb && <img src={p.thumb} alt="" className="w-full h-full pixelated" />}</span>
                    <span className="flex-1 min-w-0">
                      <span className="block text-sm truncate">{p.label}</span>
                      <span className="block text-[11px] text-wb-overlay1">{p.detail}</span>
                    </span>
                  </button>
                )
              })}
            </div>
          </div>

          <label className="block">
            <span className="label">Name of the new world</span>
            <input className="input" value={opts.name} maxLength={80} onChange={e => set('name', e.target.value)} />
          </label>
          <div className="grid grid-cols-3 gap-2">
            <label className="block col-span-3 sm:col-span-1">
              <span className="label">Layout</span>
              <select className="input" value={opts.layout} onChange={e => set('layout', e.target.value as StitchRequest['layout'])}>
                <option value="row">Side by side</option>
                <option value="column">Top to bottom</option>
                <option value="grid">Grid</option>
              </select>
            </label>
            <label className="block">
              <span className="label">Ocean gap</span>
              <input type="number" min={0} max={8} className="input" value={opts.gapChunks} onChange={e => set('gapChunks', Number(e.target.value))} title="Chunks of sea between worlds" />
            </label>
            <label className="block">
              <span className="label">Border</span>
              <input type="number" min={0} max={4} className="input" value={opts.borderChunks} onChange={e => set('borderChunks', Number(e.target.value))} title="Chunks of sea around the outside" />
            </label>
          </div>
          <label className="block">
            <span className="label">Kingdoms and towns</span>
            <select className="input" value={opts.mode} onChange={e => set('mode', e.target.value as StitchRequest['mode'])}>
              <option value="full">Keep every kingdom, city and unit</option>
              <option value="terrain_only">Land only (empty world)</option>
            </select>
          </label>
          <label className="block">
            <span className="label">Wars</span>
            <select className="input" value={opts.diplomacy} onChange={e => set('diplomacy', e.target.value as StitchRequest['diplomacy'])} disabled={opts.mode === 'terrain_only'}>
              <option value="keep">Keep the wars and peace they have</option>
              <option value="continent_war">The biggest empires go to war across the sea</option>
              <option value="peace">End every war</option>
            </select>
          </label>
          <div className="space-y-1.5 text-sm text-wb-subtext1">
            <label className="flex items-center gap-2"><input type="checkbox" checked={opts.coastBlend} onChange={e => set('coastBlend', e.target.checked)} /> Soften coasts into the sea between them</label>
            <label className="flex items-center gap-2"><input type="checkbox" checked={opts.archipelago} onChange={e => set('archipelago', e.target.checked)} /> Scatter stepping-stone islands in the gap</label>
            {opts.archipelago && (
              <label className="flex items-center gap-2 text-xs ml-6">Island seed <input type="number" className="input !w-24 !py-0.5" value={opts.seed} onChange={e => set('seed', Number(e.target.value))} /></label>
            )}
          </div>
          <button className="btn-primary w-full" disabled={!ready || !!busy} onClick={stitch}>
            {busy === 'Stitching…' ? <Loader2 size={15} className="animate-spin" /> : <Combine size={15} />}
            {ready ? `Stitch ${chosen.length} worlds` : 'Pick at least 2 worlds'}
          </button>
        </div>

        <div className="card p-4 flex flex-col min-h-[420px]">
          <div className="flex items-start justify-between gap-3 mb-3">
            <div>
              <h3 className="font-semibold">{preview?.success ? opts.name : 'Preview'}</h3>
              <p className="text-xs text-wb-subtext0">
                {preview?.stats
                  ? `${preview.widthChunks}x${preview.heightChunks} chunks · ${preview.stats.kingdoms} kingdoms · ${preview.stats.cities} cities · ${preview.stats.units.toLocaleString()} units`
                  : 'Pick worlds and stitch them to see the result here.'}
              </p>
            </div>
            {preview?.success && (
              <div className="flex gap-2 flex-shrink-0">
                <button className="btn-outline !py-1.5" onClick={openInEditor} disabled={!!busy}><MapIcon size={14} /> Open in the editor</button>
                <button className="btn-primary !py-1.5" onClick={() => setShowSave(true)} disabled={!!busy}><Save size={14} /> Save…</button>
              </div>
            )}
          </div>
          <div className="flex-1 rounded-lg bg-wb-crust flex items-center justify-center overflow-hidden">
            {preview?.image
              ? <img src={preview.image} alt="Stitched world" className="max-w-full max-h-[60vh] pixelated" />
              : <span className="text-sm text-wb-overlay0">{busy || 'No preview yet'}</span>}
          </div>
          {preview?.problems && preview.problems.length > 0 && (
            <ul className="mt-3 text-xs text-wb-red list-disc ml-5 max-h-28 overflow-y-auto">{preview.problems.slice(0, 20).map(p => <li key={p}>{p}</li>)}</ul>
          )}
          {askReplace && (
            <div className="mt-3 p-3 rounded-lg bg-wb-yellow/10 border border-wb-yellow/30 text-sm flex items-center gap-3">
              <span className="flex-1 text-wb-yellow">The world open in the editor has unsaved changes. Opening this one throws them away.</span>
              <button className="btn-danger !py-1" onClick={openInEditor}>Open anyway</button>
              <button className="btn-ghost !py-1" onClick={() => setAskReplace(false)} aria-label="Cancel"><X size={14} /></button>
            </div>
          )}
          {docOpen && !askReplace && preview?.success && <p className="text-[11px] text-wb-overlay1 mt-2">Opening it in the editor replaces the world that's open there now.</p>}
          {note && <p className="text-sm text-wb-green mt-3" role="status">{note}</p>}
          {error && <p className="text-sm text-wb-red mt-3" role="alert">{error}</p>}
        </div>
      </div>
      {showSave && <SaveDialog title="Save the stitched world" source={null} name={opts.name} onSave={save} onClose={() => setShowSave(false)} />}
    </div>
  )
}
