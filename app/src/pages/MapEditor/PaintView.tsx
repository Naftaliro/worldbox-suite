import { useCallback, useEffect, useRef, useState } from 'react'
import { Brush, Square, PaintBucket, Replace, Pipette, Hand, Undo2, Redo2, Save, FolderOpen, Maximize, Circle, Loader2, FilePlus, Combine, ChevronDown, ChevronUp, Sprout } from 'lucide-react'
import LifePanel from './LifePanel'
import MapCanvas, { isTyping, type DrownWarning, type HoverInfo } from '../../components/map/MapCanvas'
import Minimap from '../../components/map/Minimap'
import TilePalette, { PickedSwatch } from '../../components/map/TilePalette'
import ConfirmDialog from '../../components/ConfirmDialog'
import OpenDialog, { errorText } from './OpenDialog'
import SaveDialog from './SaveDialog'
import { useMapStore, prettyTile, MAX_BRUSH, entryToPicked, type Tool } from './useMapStore'
import { useAppStore } from '../../store/useAppStore'
import { useLeaveGuard } from '../../lib/leaveGuard'
import type { MapSource, SaveResult, SaveTarget } from '../../../electron/ipc/mapEditorTypes'
import type { Viewport } from '../../lib/map/viewport'
import { useMapTarget } from '../../lib/mapTarget'
import { loadGameColors, recolorKingdoms } from '../../lib/map/gameColors'

const TOOLS: { id: Tool; label: string; key: string; icon: React.ReactNode }[] = [
  { id: 'brush', label: 'Brush', key: 'B', icon: <Brush size={17} /> },
  { id: 'rect', label: 'Rectangle', key: 'R', icon: <Square size={17} /> },
  { id: 'fill', label: 'Fill', key: 'F', icon: <PaintBucket size={17} /> },
  { id: 'replace', label: 'Replace all of a tile', key: 'X', icon: <Replace size={17} /> },
  { id: 'pick', label: 'Pick a tile (or Alt+click)', key: 'I', icon: <Pipette size={17} /> },
  { id: 'pan', label: 'Move the view (or Space+drag, right-drag)', key: 'H', icon: <Hand size={17} /> },
  { id: 'life', label: 'Paint with life: kingdoms, cities, units, lairs', key: 'L', icon: <Sprout size={17} /> },
]

const FILL_CAPS = [
  { v: 0, label: 'No limit' },
  { v: 1_000_000, label: '1,000,000' },
  { v: 100_000, label: '100,000' },
  { v: 10_000, label: '10,000' },
]

export default function PaintView({ active, onStitch }: { active: boolean; onStitch: () => void }) {
  const doc = useMapStore(s => s.doc)
  const catalog = useMapStore(s => s.catalog)
  const dirty = useMapStore(s => s.dirty)
  const tool = useMapStore(s => s.tool)
  const rev = useMapStore(s => s.rev)
  const history = useMapStore(s => s.history)
  const worldName = useMapStore(s => s.worldName)
  const source = useMapStore(s => s.source)
  const picked = useMapStore(s => s.picked)
  const brushSize = useMapStore(s => s.brushSize)
  const brushShape = useMapStore(s => s.brushShape)
  const fillDiagonal = useMapStore(s => s.fillDiagonal)
  const fillCap = useMapStore(s => s.fillCap)
  const overlays = useMapStore(s => s.overlays)
  const running = useAppStore(s => s.game?.running ?? false)
  const st = useMapStore.getState

  const [hover, setHover] = useState<HoverInfo | null>(null)
  const [view, setView] = useState<{ v: Viewport; w: number; h: number } | null>(null)
  const [viewRequest, setViewRequest] = useState<{ v: Viewport | 'fit'; n: number } | null>(null)
  const [showOpen, setShowOpen] = useState(false)
  const [showSave, setShowSave] = useState(false)
  const [drown, setDrown] = useState<DrownWarning | null>(null)
  const [discard, setDiscard] = useState<null | { then: () => void; leaving: boolean }>(null)
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState('')
  const [miniOpen, setMiniOpen] = useState(true)
  const noteTimer = useRef<ReturnType<typeof setTimeout>>()

  const flash = useCallback((msg: string) => {
    setNote(msg)
    clearTimeout(noteTimer.current)
    noteTimer.current = setTimeout(() => setNote(''), 4000)
  }, [])

  // the tile list, once
  useEffect(() => {
    if (catalog) return
    window.electronAPI.map.catalog().then(c => {
      const s = useMapStore.getState()
      s.setCatalog(c)
      if (!s.picked) {
        const grass = c.entries.find(e => e.id === 'biome:grass')
        if (grass) s.pick(entryToPicked(grass))
      }
    }).catch(e => flash(errorText(e)))
  }, [])

  // "Open in Map Editor" from the Save Slots page
  useEffect(() => {
    const slot = useMapTarget.getState().take()
    if (slot === null) return
    unlessDirty(() => { void open({ kind: 'slot', slot }, `slot ${slot}`).catch(e => flash(errorText(e))) })
  }, [])

  // kingdom colors from the player's own game, when Save Slots can read them
  useEffect(() => {
    if (!doc?.overlays.kingdoms.length) return
    let live = true
    loadGameColors().then(colors => {
      if (!live || !colors) return
      const s = useMapStore.getState()
      if (s.doc?.docId !== doc.docId) return
      const kingdoms = recolorKingdoms(s.doc.overlays.kingdoms, colors)
      if (kingdoms) useMapStore.setState({ doc: { ...s.doc, overlays: { ...s.doc.overlays, kingdoms } } })
    })
    return () => { live = false }
  }, [doc?.docId])

  // ── leaving with unsaved changes ──
  const { leave, stay } = useLeaveGuard(dirty, () => setDiscard({ then: () => {}, leaving: true }))
  useEffect(() => {
    // the window's close button too
    const onUnload = (e: BeforeUnloadEvent) => {
      if (!useMapStore.getState().dirty) return
      e.preventDefault()
      e.returnValue = false
      setDiscard({ then: () => window.electronAPI.window.close(), leaving: false })
    }
    window.addEventListener('beforeunload', onUnload)
    return () => window.removeEventListener('beforeunload', onUnload)
  }, [])

  const unlessDirty = (then: () => void) => {
    if (useMapStore.getState().dirty) setDiscard({ then, leaving: false })
    else then()
  }

  // ── open / save ──
  const open = async (src: MapSource, label: string) => {
    setBusy(`Opening ${label}…`)
    try {
      const d = await window.electronAPI.map.open(src)
      useMapStore.getState().load(d)
      setShowOpen(false)
      flash(`Opened ${d.name} (${d.width / 64}x${d.height / 64} chunks)`)
    } finally {
      setBusy('')
    }
  }

  const saveTo = async (target: SaveTarget): Promise<SaveResult> => {
    const s = useMapStore.getState()
    if (!s.doc || !s.grid) return { success: false, message: 'Nothing is open.' }
    setBusy('Saving…')
    try {
      // the save dialog shows the "WorldBox is running" warning, so saving from it means go ahead
      const confirmRunning = useAppStore.getState().game?.running ?? false
      const res = await window.electronAPI.map.save({ docId: s.doc.docId, target, name: s.worldName, palette: s.grid.palette, cells: s.grid.cells, confirmRunning, life: s.life.length ? s.life : undefined })
      if (res.success) {
        if (res.doc) {
          // life edits changed who lives where: show the world as it was saved
          const keepView = useMapStore.getState().tool
          useMapStore.getState().load({ ...res.doc, source: res.source ?? res.doc.source })
          useMapStore.getState().setTool(keepView)
        } else useMapStore.getState().markSaved(res.source)
        setShowSave(false)
        const where = res.slot ? `Saved to slot ${res.slot}.${res.snapshot ? ' The old files were kept as a snapshot.' : ''}` : `Saved ${res.where}.`
        const l = res.life
        const lifeNote = l ? ` ${[l.kingdoms && `${l.kingdoms} kingdom${l.kingdoms === 1 ? '' : 's'} founded`, l.added && `${l.added.toLocaleString()} units added`, l.removed && `${l.removed.toLocaleString()} removed`].filter(Boolean).join(', ')}.${l.skipped.length ? ` ${l.skipped.length} placement${l.skipped.length === 1 ? '' : 's'} didn't fit: ${l.skipped[0]}` : ''}` : ''
        flash(where + lifeNote)
      }
      return res
    } finally {
      setBusy('')
    }
  }

  const quickSave = () => {
    const s = useMapStore.getState()
    if (!s.doc) return
    // straight back to its own slot, unless the game is running (the dialog explains why that's risky)
    if (s.source?.kind === 'slot' && s.source.slot && !running) {
      void saveTo({ kind: 'slot', slot: s.source.slot }).then(r => { if (!r.success && !r.canceled) flash(r.message || "The world wasn't saved.") })
    } else setShowSave(true)
  }

  // ── keyboard ──
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (!active || isTyping(e) || showOpen || showSave || drown || discard) return
      const s = useMapStore.getState()
      const ctrl = e.ctrlKey || e.metaKey
      const k = e.key.toLowerCase()
      if (ctrl && k === 'z' && !e.shiftKey) { e.preventDefault(); if (s.tool === 'life' && s.life.length) s.undoLife(); else s.undo(); return }
      if (ctrl && (k === 'y' || (k === 'z' && e.shiftKey))) { e.preventDefault(); s.redo(); return }
      if (ctrl && k === 's') { e.preventDefault(); if (s.doc) quickSave(); return }
      if (ctrl && k === 'o') { e.preventDefault(); unlessDirty(() => setShowOpen(true)); return }
      if (ctrl || e.altKey) return
      const t = TOOLS.find(t => t.key.toLowerCase() === k)
      if (t) { s.setTool(t.id); return }
      if (e.key === '[') s.setBrushSize(s.brushSize - 1)
      else if (e.key === ']') s.setBrushSize(s.brushSize + 1)
      else if (e.key === '0') setViewRequest(r => ({ v: 'fit', n: (r?.n ?? 0) + 1 }))
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [active, showOpen, showSave, drown, discard, running])

  const onView = useCallback((v: Viewport, w: number, h: number) => setView({ v, w, h }), [])

  if (!doc) {
    return (
      <div className="h-full flex items-center justify-center">
        <div className="card p-8 max-w-lg text-center">
          <h2 className="text-lg font-semibold mb-1">Paint a world</h2>
          <p className="text-sm text-wb-subtext0 mb-5">Open one of your saves, start from a template or a blank world, or stitch several worlds into one.</p>
          <div className="flex gap-2 justify-center flex-wrap">
            <button className="btn-primary" onClick={() => setShowOpen(true)}><FolderOpen size={15} /> Open a world</button>
            <button className="btn-outline" onClick={onStitch}><Combine size={15} /> Stitch worlds</button>
          </div>
          {busy && <p className="text-sm text-wb-subtext0 mt-4 flex items-center justify-center gap-2"><Loader2 size={14} className="animate-spin" /> {busy}</p>}
        </div>
        {showOpen && <OpenDialog onOpen={open} onClose={() => setShowOpen(false)} />}
      </div>
    )
  }

  const zoomPct = view ? Math.round(view.v.zoom * 100) : 100

  return (
    <div className="h-full flex flex-col">
      {/* top bar */}
      <div className="flex items-center gap-2 px-4 py-2 border-b border-wb-surface0 bg-wb-mantle">
        <input
          className="input !w-64 !py-1.5 font-medium"
          value={worldName}
          maxLength={80}
          onChange={e => st().setWorldName(e.target.value)}
          aria-label="World name"
        />
        <span className="text-xs px-2 py-0.5 rounded-full bg-wb-surface0 text-wb-subtext1 whitespace-nowrap">{source?.label}</span>
        <span className="text-xs text-wb-overlay1 whitespace-nowrap hidden xl:inline">
          {doc.width / 64}x{doc.height / 64} chunks · {doc.stats.kingdoms} kingdoms · {doc.stats.units.toLocaleString()} units
        </span>
        {dirty && <span className="text-xs text-wb-peach whitespace-nowrap">Unsaved changes</span>}
        <div className="flex-1" />
        <button className="btn-ghost !px-2.5 !py-1.5" title="Open another world (Ctrl+O)" onClick={() => unlessDirty(() => setShowOpen(true))}><FolderOpen size={15} /> Open</button>
        <button className="btn-ghost !px-2.5 !py-1.5" title="Undo (Ctrl+Z)" disabled={!history.canUndo} onClick={() => st().undo()} aria-label="Undo"><Undo2 size={15} /></button>
        <button className="btn-ghost !px-2.5 !py-1.5" title="Redo (Ctrl+Y)" disabled={!history.canRedo} onClick={() => st().redo()} aria-label="Redo"><Redo2 size={15} /></button>
        <button className="btn-outline !px-3 !py-1.5" onClick={() => setShowSave(true)} disabled={!!busy}><FilePlus size={15} /> Save as…</button>
        <button className="btn-primary !px-3 !py-1.5" onClick={quickSave} disabled={!!busy} title="Ctrl+S">
          {busy === 'Saving…' ? <Loader2 size={15} className="animate-spin" /> : <Save size={15} />}
          {source?.kind === 'slot' ? `Save to slot ${source.slot}` : 'Save…'}
        </button>
      </div>

      <div className="flex flex-1 min-h-0">
        {/* tools */}
        <div className="w-12 flex flex-col items-center gap-1 py-2 border-r border-wb-surface0 bg-wb-mantle" role="toolbar" aria-label="Tools">
          {TOOLS.map(t => (
            <button key={t.id} onClick={() => st().setTool(t.id)} aria-pressed={tool === t.id} title={`${t.label} (${t.key})`}
              className={`w-9 h-9 rounded-md flex items-center justify-center transition-colors ${tool === t.id ? 'bg-wb-mauve/20 text-wb-mauve' : 'text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0'}`}>
              {t.icon}
            </button>
          ))}
          <div className="flex-1" />
          <button onClick={() => setViewRequest(r => ({ v: 'fit', n: (r?.n ?? 0) + 1 }))} title="Fit the world on screen (0)" className="w-9 h-9 rounded-md flex items-center justify-center text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0"><Maximize size={16} /></button>
        </div>

        {/* canvas */}
        <div className="relative flex-1 min-w-0">
          <MapCanvas onHover={setHover} onView={onView} onDrown={setDrown} onNote={flash} viewRequest={viewRequest} />
          <div className="absolute bottom-0 left-0 right-0 flex items-center gap-4 px-3 py-1 text-xs bg-wb-crust/85 text-wb-subtext0 pointer-events-none">
            <span className="font-mono w-28">{hover ? `x ${hover.x}, y ${hover.y}` : '—'}</span>
            <span className="truncate flex-1">{hover ? prettyTile(hover.tile) : ''}{hover?.kingdom ? ` · ${hover.kingdom}` : ''}</span>
            <span>{history.steps} edit{history.steps === 1 ? '' : 's'}</span>
            <span className="font-mono">{zoomPct}%</span>
          </div>
          <div className="absolute right-3 bottom-9 card p-2 shadow-xl w-[226px]">
            <div className="flex items-center gap-1 mb-1">
              <Pill on={overlays.territory} onChange={v => st().setOverlay('territory', v)} label="Borders" title="Kingdom borders" />
              <Pill on={overlays.buildings} onChange={v => st().setOverlay('buildings', v)} label="Towns" title={`${doc.stats.buildings.toLocaleString()} town buildings`} />
              <Pill on={overlays.units} onChange={v => st().setOverlay('units', v)} label="Units" title={`${doc.stats.units.toLocaleString()} units`} />
              <div className="flex-1" />
              <button className="text-wb-overlay1 hover:text-wb-text px-1" onClick={() => setMiniOpen(o => !o)} aria-label={miniOpen ? 'Hide the minimap' : 'Show the minimap'} title={miniOpen ? 'Hide the minimap' : 'Show the minimap'}>
                {miniOpen ? <ChevronDown size={14} /> : <ChevronUp size={14} />}
              </button>
            </div>
            {miniOpen && <Minimap view={view} onMove={(cx, cy) => view && setViewRequest(r => ({ v: { ...view.v, cx, cy }, n: (r?.n ?? 0) + 1 }))} />}
          </div>
          {note && <div className="absolute top-3 left-1/2 -translate-x-1/2 px-3 py-1.5 rounded-md bg-wb-surface0 border border-wb-surface1 text-sm shadow-lg" role="status">{note}</div>}
          {busy && busy !== 'Saving…' && <div className="absolute inset-0 bg-wb-crust/50 flex items-center justify-center text-sm"><Loader2 size={16} className="animate-spin mr-2" />{busy}</div>}
        </div>

        {/* right panel */}
        <aside className="w-64 flex flex-col gap-3 p-3 border-l border-wb-surface0 bg-wb-mantle min-h-0">
          {tool === 'life' ? <LifePanel /> : (<>
          <div>
            <span className="label">Painting with</span>
            <PickedSwatch picked={picked} />
          </div>

          {tool === 'brush' && (
            <div className="space-y-2">
              <label className="block">
                <span className="label">Brush size: {brushSize * 2 + 1} tiles</span>
                <input type="range" min={0} max={MAX_BRUSH} value={brushSize} onChange={e => st().setBrushSize(Number(e.target.value))} className="w-full accent-[#cba6f7]" aria-label="Brush size" />
              </label>
              <div className="flex gap-1">
                <ShapeBtn on={brushShape === 'circle'} onClick={() => st().setBrushShape('circle')} icon={<Circle size={13} />} label="Round" />
                <ShapeBtn on={brushShape === 'square'} onClick={() => st().setBrushShape('square')} icon={<Square size={13} />} label="Square" />
              </div>
              <p className="text-[11px] text-wb-overlay1"><span className="kbd">[</span> <span className="kbd">]</span> change size</p>
            </div>
          )}
          {tool === 'fill' && (
            <div className="space-y-2">
              <label className="flex items-center gap-2 text-sm">
                <input type="checkbox" checked={fillDiagonal} onChange={e => st().setFillDiagonal(e.target.checked)} /> Spread diagonally too
              </label>
              <label className="block">
                <span className="label">Stop after</span>
                <select className="input !py-1" value={fillCap} onChange={e => st().setFillCap(Number(e.target.value))}>
                  {FILL_CAPS.map(c => <option key={c.v} value={c.v}>{c.label}{c.v ? ' tiles' : ''}</option>)}
                </select>
              </label>
            </div>
          )}
          {tool === 'replace' && <p className="text-xs text-wb-subtext0">Click a tile on the map to turn every tile of that kind into what you're painting with.</p>}
          {tool === 'rect' && <p className="text-xs text-wb-subtext0">Drag a rectangle to fill it.</p>}

          <div className="flex-1 min-h-0 flex flex-col">
            <span className="label">Tiles</span>
            <TilePalette />
          </div>
          </>)}

          <span className="sr-only">{rev}</span>
        </aside>
      </div>

      {showOpen && <OpenDialog onOpen={open} onClose={() => setShowOpen(false)} />}
      {showSave && <SaveDialog title="Save world" source={source} name={worldName} onSave={saveTo} onClose={() => setShowSave(false)} />}

      <ConfirmDialog
        isOpen={!!drown}
        title={drown?.hazard === 'lava' ? 'That puts towns in lava' : 'That floods towns'}
        message={drown && (
          <>
            You just covered {drown.buildings ? `${drown.buildings.toLocaleString()} building${drown.buildings === 1 ? '' : 's'}` : ''}
            {drown.buildings && drown.units ? ' and ' : ''}
            {drown.units ? `${drown.units.toLocaleString()} unit${drown.units === 1 ? '' : 's'}` : ''} with {drown.hazard}.
            In the game they may {drown.hazard === 'lava' ? 'burn' : 'drown or be destroyed'} as soon as the world loads.
          </>
        )}
        confirmLabel="Keep it"
        cancelLabel="Undo it"
        onConfirm={() => setDrown(null)}
        onCancel={() => { setDrown(null); st().undo() }}
      />

      <ConfirmDialog
        isOpen={!!discard}
        title="Leave without saving?"
        message={<>Your changes to <span className="text-wb-text">{worldName || 'this world'}</span> haven't been saved and will be lost.</>}
        confirmLabel="Discard changes"
        cancelLabel="Keep editing"
        danger
        onConfirm={() => {
          const d = discard
          setDiscard(null)
          useMapStore.getState().close()
          void window.electronAPI.map.close().catch(() => {})
          if (d?.leaving) leave()
          else d?.then()
        }}
        onCancel={() => { setDiscard(null); stay() }}
      />
    </div>
  )
}

function ShapeBtn({ on, onClick, icon, label }: { on: boolean; onClick: () => void; icon: React.ReactNode; label: string }) {
  return (
    <button onClick={onClick} aria-pressed={on} className={`flex-1 flex items-center justify-center gap-1.5 py-1 rounded-md text-xs border ${on ? 'border-wb-mauve bg-wb-mauve/10 text-wb-text' : 'border-wb-surface0 text-wb-subtext0 hover:text-wb-text'}`}>{icon}{label}</button>
  )
}

function Pill({ on, onChange, label, title }: { on: boolean; onChange: (v: boolean) => void; label: string; title: string }) {
  return (
    <button onClick={() => onChange(!on)} aria-pressed={on} title={title}
      className={`px-2 py-0.5 rounded-full text-[11px] border transition-colors ${on ? 'border-wb-mauve/60 bg-wb-mauve/15 text-wb-text' : 'border-wb-surface1 text-wb-overlay1 hover:text-wb-text'}`}>
      {label}
    </button>
  )
}
