import { useCallback, useEffect, useState } from 'react'
import { RefreshCw, FolderOpen, AlertTriangle, Loader2, X, CheckCircle, XCircle, PackageOpen, Stethoscope } from 'lucide-react'
import CheckWorldDialog from '../components/slots/CheckWorldDialog'
import type { SlotCheck } from '../../electron/ipc/slotsWorker'
import ImportShareDialog from '../components/slots/ImportShareDialog'
import HistoryView from '../components/slots/HistoryView'
import type { SharePreview } from '../../electron/ipc/share'
import PageHeader from '../components/PageHeader'
import ConfirmDialog from '../components/ConfirmDialog'
import SlotTile, { type SlotAction } from '../components/slots/SlotTile'
import AutosaveList from '../components/slots/AutosaveList'
import SlotPickerDialog from '../components/slots/SlotPickerDialog'
import RollbackDialog from '../components/slots/RollbackDialog'
import WorldEditor, { type EditorTab } from '../components/slots/WorldEditor'
import { useSlotsTarget } from '../lib/slotsTarget'
import { useWriteAction } from '../components/slots/useWriteAction'
import { formatBytes } from '../components/slots/format'
import { useAppStore } from '../store/useAppStore'
import { useMapTarget } from '../lib/mapTarget'
import { useModsStore } from '../store/useModsStore'
import type { SlotsListing } from '../../electron/preload'
import type { AutosaveInfo, SlotCard, WorldModel } from '../../electron/ipc/slotsCore'
import type { GameColor } from '../../electron/ipc/gameColors'

type Picker = { mode: 'copy' | 'move'; from: number } | { mode: 'autosave'; autosave: AutosaveInfo } | { mode: 'autosave-into'; slot: number }
type Notice = { ok: boolean; text: string } | null
type Profile = { name: string; description: string; builtIn: boolean }

export default function SaveSlots() {
  const [listing, setListing] = useState<SlotsListing | null>(null)
  const [loadError, setLoadError] = useState('')
  const [tab, setTab] = useState<'slots' | 'autosaves'>('slots')
  const [editor, setEditor] = useState<WorldModel | null>(null)
  const [editorTab, setEditorTab] = useState<EditorTab | undefined>(undefined)
  // an autosave Diagnostics sent us to: restoring it opens the slot on Creatures
  const [rescue, setRescue] = useState<string | null>(null)
  const [opening, setOpening] = useState<number | null>(null)
  const [picker, setPicker] = useState<Picker | null>(null)
  const [rollback, setRollback] = useState<{ slot: number; name: string } | null>(null)
  const [clearing, setClearing] = useState<SlotCard | null>(null)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<Notice>(null)
  const [shareImport, setShareImport] = useState<SharePreview | null>(null)
  const [historyOf, setHistoryOf] = useState<number | null>(null)
  // Check & repair: which worlds were checked ('all' or one slot) and what was found
  const [check, setCheck] = useState<{ which: number | 'all'; results: SlotCheck[] | null; checking: boolean } | null>(null)
  // profiles and which world uses which live in the Mods page's store (mods:list)
  const modsList = useModsStore(s => s.list)
  const refreshModsList = useModsStore(s => s.refreshList)
  const profiles: Profile[] = (modsList?.profiles.profiles ?? []).map(p => ({ name: p.name, description: p.description ?? '', builtIn: !!p.builtIn }))
  const bindings: Record<string, string> = modsList?.profiles.worldProfiles ?? {}
  const [colors, setColors] = useState<GameColor[] | null>(null)
  const gameRunning = useAppStore(s => s.game?.running ?? false)
  const navigate = useAppStore(s => s.navigate)
  const openInMap = useMapTarget(s => s.open)
  const write = useWriteAction()

  const load = useCallback(async () => {
    const res = await window.electronAPI.slots.list().catch(e => ({ success: false as const, message: String(e) }))
    if (res.success) { setListing(res); setLoadError('') } else setLoadError(res.message)
  }, [])
  const loadProfiles = useCallback(async () => { await refreshModsList().catch(() => undefined) }, [])

  useEffect(() => {
    const t = useSlotsTarget.getState().take()
    if (t && 'slot' in t) void openSlot(t.slot, t.tab)
    else if (t && 'checkAll' in t) void runCheck('all')
    else if (t) { setTab('autosaves'); setRescue(t.autosaveId) }
    void load()
    void loadProfiles()
    window.electronAPI.slots.colors().then(r => { if (r.success) setColors(r.colors) }).catch(() => undefined)
    const onFocus = () => void load()
    window.addEventListener('focus', onFocus)
    return () => window.removeEventListener('focus', onFocus)
  }, [])
  // the game starting or stopping changes what's safe to write
  useEffect(() => { void load() }, [gameRunning])

  const say = (ok: boolean, text: string) => setNotice(text ? { ok, text } : null)
  const slots = (listing?.slots ?? []).map(c => ({ ...c, profile: bindings[`slot:save${c.slot}`] }))
  const card = (n: number) => slots.find(s => s.slot === n)

  // runs a write; reports, reloads. Returns whether it worked
  const doWrite = async (label: string, fn: (confirm: boolean) => Promise<{ success: true } | { success: false; message: string; code?: string }>, done: string) => {
    setBusy(true)
    setNotice(null)
    try {
      const res = await write.run(fn)
      if (res.success) say(true, done)
      else if (res.code !== 'canceled') say(false, res.message || `${label} didn't work.`)
      return res.success
    } finally {
      setBusy(false)
      void load()
    }
  }

  const openSlot = async (slot: number, initialTab?: EditorTab) => {
    setOpening(slot)
    setNotice(null)
    const res = await window.electronAPI.slots.open(slot)
    setOpening(null)
    if (res.success) { setEditorTab(initialTab); setEditor(res.model) }
    else say(false, res.message)
  }

  const play = async (slot: number) => {
    setNotice(null)
    if (gameRunning) { say(false, 'WorldBox is already running.'); return }
    setBusy(true)
    try {
      // the world's mod profile first (the Mods page's own switcher), then the game
      const profile = bindings[`slot:save${slot}`]
      let mods = ''
      if (profile) {
        const prof = await window.electronAPI.mods.applyProfile(profile)
        if (!prof.success) { say(false, prof.message || `Mods couldn't be switched to "${profile}".`); return }
        const n = (prof.enabled?.length ?? 0) + (prof.disabled?.length ?? 0) + (prof.installed?.length ?? 0)
        mods = ` Mods were set to "${profile}"${n ? ` (${n} changed)` : ''}.${prof.missing?.length ? ` Not installed: ${prof.missing.join(', ')}.` : ''}`
        void refreshModsList()
      }
      const launched = await window.electronAPI.game.launch()
      if (!launched.success) { say(false, launched.message || "WorldBox didn't start."); return }
      const name = card(slot)?.name ?? `slot ${slot}`
      say(true, `WorldBox is starting. Open "${name}" from slot ${slot} in the game's Load World menu.${mods}`)
    } finally {
      setBusy(false)
    }
  }

  const runCheck = async (which: number | 'all') => {
    setCheck({ which, results: null, checking: true })
    const res = await window.electronAPI.slots.check(which).catch(e => ({ success: false as const, message: String(e) }))
    if (res.success) setCheck({ which, results: res.results, checking: false })
    else { setCheck(null); say(false, res.message) }
  }

  // the friendly fix: switch the mod the world was made with back on
  const enableMod = async (uid: string, name: string) => {
    setBusy(true)
    try {
      const res = await window.electronAPI.mods.setEnabled([{ uid, enabled: true }])
      if (res.success) { say(true, `${name} is switched on. It loads the next time WorldBox starts.`); void refreshModsList() }
      else say(false, res.message || `${name} couldn't be switched on.`)
    } finally {
      setBusy(false)
    }
    if (check) void runCheck(check.which)
  }

  const repair = async (r: SlotCheck, target: number) => {
    const where = target === r.slot ? `slot ${r.slot}` : `a copy in slot ${target}`
    const ok = await doWrite('Repairing', confirm => window.electronAPI.slots.repair(r.slot, target, r.modifiedMs, confirm),
      `Repaired ${r.name || `slot ${r.slot}`} into ${where}. The version before is kept as a snapshot.`)
    if (ok && check) void runCheck(check.which === 'all' ? 'all' : target)
  }

  const bind = async (slot: number, name: string | null) => {
    const res = await window.electronAPI.mods.bindWorld(`slot:save${slot}`, name)
    if (res.success) await refreshModsList()
    else say(false, res.message || "The profile couldn't be set.")
  }

  const onAction = (c: SlotCard, a: SlotAction) => {
    switch (a) {
      case 'open': void openSlot(c.slot); break
      case 'play': void play(c.slot); break
      case 'copy': case 'move': setPicker({ mode: a, from: c.slot }); break
      case 'autosave': setPicker({ mode: 'autosave-into', slot: c.slot }); break
      case 'rollback': setRollback({ slot: c.slot, name: c.name }); break
      case 'clear': setClearing(c); break
      case 'map': openInMap(c.slot); navigate('map'); break
      case 'export':
        void window.electronAPI.slots.exportWorld(c.slot).then(r => { if (r.success) say(true, `Saved a copy of ${c.name} to ${r.path}.`); else if (r.code !== 'canceled') say(false, r.message) })
        break
      case 'history': setHistoryOf(c.slot); break
      case 'check': void runCheck(c.slot); break
      case 'share':
        void window.electronAPI.share.exportWorld(c.slot).then(r => {
          if (r.success) say(true, `Shared ${r.name}: send ${r.path} to a friend. In WorldBox Studio they use "Import shared world"; without it, the readme inside says what to do.`)
          else if (r.code !== 'canceled') say(false, r.message)
        })
        break
      case 'import':
        void doWrite('Importing', confirm => window.electronAPI.slots.importWorld(c.slot, confirm).then(r => (r.success ? { success: true as const } : r)), `Imported into slot ${c.slot}.${c.occupied ? ' What was there before is kept as a snapshot.' : ''}`)
        break
    }
  }

  const pickShare = async () => {
    setNotice(null)
    const r = await window.electronAPI.share.pick()
    if (r.success) setShareImport(r)
    else if (r.code !== 'canceled') say(false, r.message)
  }

  const importShare = async (slot: number, useMods: boolean) => {
    const sh = shareImport
    if (!sh) return
    let profile: string | undefined
    const ok = await doWrite('Importing the shared world', async confirm => {
      const r = await window.electronAPI.share.importWorld(sh.token, slot, confirm, useMods)
      if (r.success) profile = r.profile
      return r.success ? { success: true as const } : r
    }, `Put ${sh.info.world.name} into slot ${slot}.`)
    if (ok) {
      setShareImport(null)
      if (profile) {
        await refreshModsList()
        say(true, `Put ${sh.info.world.name} into slot ${slot}. Its mods are saved as the profile "${profile}" for that slot: Play switches them on.`)
      }
    }
  }

  const pick = async (target: number) => {
    const p = picker
    setPicker(null)
    if (!p) return
    if (p.mode === 'copy' || p.mode === 'move') {
      const from = card(p.from)
      const ok = await doWrite(p.mode === 'copy' ? 'Copying' : 'Moving', confirm => window.electronAPI.slots.copy(p.from, target, p.mode === 'move', confirm),
        `${p.mode === 'copy' ? 'Copied' : 'Moved'} ${from?.name ?? `slot ${p.from}`} to slot ${target}.`)
      // the world's mod profile goes with it
      const prof = bindings[`slot:save${p.from}`] ?? null
      if (ok && (prof || bindings[`slot:save${target}`])) {
        await window.electronAPI.mods.bindWorld(`slot:save${target}`, prof)
        if (p.mode === 'move') await window.electronAPI.mods.bindWorld(`slot:save${p.from}`, null)
        await refreshModsList()
      }
    } else {
      const a = p.mode === 'autosave' ? p.autosave : null
      const id = a?.id
      if (!id) return
      const ok = await doWrite('Restoring the autosave', confirm => window.electronAPI.slots.restoreAutosave(id, target, confirm), `Put the autosave of ${a.name} into slot ${target}.`)
      if (ok && rescue === id) { setRescue(null); void openSlot(target, 'creatures') }
    }
  }

  // "Replace with an autosave" on a slot: pick which autosave, then go
  const [autosaveFor, setAutosaveFor] = useState<number | null>(null)
  useEffect(() => {
    if (picker?.mode === 'autosave-into') { setAutosaveFor(picker.slot); setPicker(null); setTab('autosaves') }
  }, [picker])

  if (historyOf !== null) return <HistoryView slot={historyOf} colors={colors} onBack={() => setHistoryOf(null)} />

  if (editor) {
    const prof = bindings[`slot:save${editor.slot}`] ?? null
    return (
      <>
        <WorldEditor
          // by slot only: a save hands the editor a new model, and remounting would drop its "Saved." message
          key={editor.slot}
          base={editor}
          initialTab={editorTab}
          colors={colors}
          profiles={profiles}
          profile={prof}
          onSaved={m => { setEditor(m); void load() }}
          onBack={() => { setEditor(null); void load() }}
          onPlay={() => void play(editor.slot)}
          onOpenMap={() => { openInMap(editor.slot); navigate('map') }}
          onRollback={() => setRollback({ slot: editor.slot, name: editor.name })}
          onBind={n => void bind(editor.slot, n)}
        />
        {notice && <Toast notice={notice} onClose={() => setNotice(null)} />}
        {rollback && <RollbackDialog slot={rollback.slot} worldName={rollback.name} onClose={() => setRollback(null)} onChanged={() => { setEditor(null); void openSlot(rollback.slot) }} />}
      </>
    )
  }

  return (
    <div className="page">
      <PageHeader
        title="Save Slots"
        subtitle="WorldBox's 30 save slots. Every change here takes a snapshot first, so anything can be rolled back."
        actions={<>
          <button className="btn-ghost" onClick={() => void load()} aria-label="Refresh"><RefreshCw size={15} /></button>
          <button className="btn-outline" onClick={() => void runCheck('all')} title="Find worlds that won't load (usually made with a mod that's switched off)"><Stethoscope size={14} /> Check all worlds</button>
          <button className="btn-outline" onClick={() => void pickShare()} title="Open a .wbshare file a friend sent you"><PackageOpen size={14} /> Import shared world</button>
          {listing?.savesDir && <button className="btn-outline" onClick={() => void window.electronAPI.shell.openPath(listing.savesDir).then(e => e && say(false, e))}><FolderOpen size={14} /> Open saves folder</button>}
        </>}
      />

      {listing?.gameRunning && (
        <div className="card border-wb-yellow/50 bg-wb-yellow/5 p-3 mb-4 flex items-start gap-2 text-sm" role="status">
          <AlertTriangle size={16} className="text-wb-yellow mt-0.5 flex-shrink-0" />
          <span className="text-wb-text">
            WorldBox is running. The game saves over whichever world it has open, so changes to that slot would be lost.
            {listing.likelyOpen ? <> Slot {listing.likelyOpen} looks like the one open right now, so it can't be changed until you close the game.</> : ' Close the game first to be safe.'}
          </span>
        </div>
      )}

      {notice && <Toast notice={notice} onClose={() => setNotice(null)} />}
      {loadError && <p className="text-sm text-wb-red mb-4" role="alert">{loadError}</p>}

      <div className="flex gap-1 border-b border-wb-surface0 mb-5" role="tablist">
        {(['slots', 'autosaves'] as const).map(t => (
          <button key={t} role="tab" aria-selected={tab === t} onClick={() => { setTab(t); if (t === 'slots') setAutosaveFor(null) }}
            className={`px-3 py-2 text-sm border-b-2 -mb-px ${tab === t ? 'border-wb-mauve text-wb-mauve' : 'border-transparent text-wb-subtext0 hover:text-wb-text'}`}>
            {t === 'slots' ? `Slots (${slots.filter(s => s.occupied).length} of 30 used)` : `Autosaves (${listing?.autosaves.length ?? 0})`}
          </button>
        ))}
      </div>

      {!listing && !loadError && <div className="flex justify-center py-16"><Loader2 className="animate-spin text-wb-overlay1" /></div>}

      {listing && !listing.exists && (
        <div className="card p-4 mb-4 text-sm text-wb-subtext0">
          No WorldBox saves folder at <span className="font-mono text-wb-text selectable">{listing.savesDir}</span>. Play WorldBox and save a world once, or pick where WorldBox keeps its saves below.
        </div>
      )}

      {listing && tab === 'slots' && (
        <div className="grid gap-4" style={{ gridTemplateColumns: 'repeat(auto-fill, minmax(190px, 1fr))' }}>
          {slots.map(c => (
            <div key={c.slot} className="relative">
              <SlotTile card={c} inGame={listing.likelyOpen === c.slot} onAction={a => onAction(c, a)} />
              {opening === c.slot && <div className="absolute inset-0 rounded-xl bg-wb-crust/60 flex items-center justify-center"><Loader2 className="animate-spin text-wb-mauve" /></div>}
            </div>
          ))}
        </div>
      )}

      {listing && tab === 'autosaves' && (
        <>
          {autosaveFor !== null && <p className="text-sm text-wb-mauve mb-3">Pick the autosave to put into slot {autosaveFor}.</p>}
          {rescue && autosaveFor === null && listing.autosaves.some(a => a.id === rescue) && (
            <p className="text-sm text-wb-mauve mb-3">Restore the highlighted autosave into a free slot. It then opens on Creatures, where you can thin out the wild monsters before playing it again.</p>
          )}
          <AutosaveList
            autosaves={listing.autosaves}
            highlight={rescue}
            onRestore={a => {
              if (autosaveFor !== null) {
                const target = autosaveFor
                setAutosaveFor(null)
                setTab('slots')
                void doWrite('Restoring the autosave', confirm => window.electronAPI.slots.restoreAutosave(a.id, target, confirm), `Put the autosave of ${a.name} into slot ${target}.`)
              } else setPicker({ mode: 'autosave', autosave: a })
            }}
          />
        </>
      )}

      {listing && <SlotsFooter listing={listing} onChanged={() => void load()} say={say} />}

      {busy && <div className="fixed bottom-6 right-6 card px-4 py-2 flex items-center gap-2 text-sm z-40" role="status"><Loader2 size={14} className="animate-spin text-wb-mauve" /> Working...</div>}

      {picker && picker.mode !== 'autosave-into' && (
        <SlotPickerDialog
          title={picker.mode === 'autosave' ? `Put the autosave of ${picker.autosave.name} into...` : `${picker.mode === 'copy' ? 'Copy' : 'Move'} ${card(picker.from)?.name ?? ''} to...`}
          action={picker.mode === 'copy' ? 'Copy to' : picker.mode === 'move' ? 'Move to' : 'Restore into'}
          slots={slots}
          exclude={picker.mode === 'autosave' ? undefined : picker.from}
          likelyOpen={listing?.likelyOpen}
          onPick={n => void pick(n)}
          onCancel={() => setPicker(null)}
        />
      )}
      {rollback && <RollbackDialog slot={rollback.slot} worldName={rollback.name} onClose={() => setRollback(null)} onChanged={() => void load()} />}
      <ConfirmDialog
        isOpen={!!clearing}
        title={`Clear slot ${clearing?.slot ?? ''}?`}
        message={`${clearing?.name ?? 'This world'} is taken out of the slot. It's kept as a snapshot, so you can put it back from "Snapshots and rollback".`}
        confirmLabel="Clear slot"
        danger
        onConfirm={() => { const c = clearing; setClearing(null); if (c) void doWrite('Clearing', confirm => window.electronAPI.slots.clear(c.slot, confirm), `Slot ${c.slot} is empty now. ${c.name} is kept as a snapshot.`) }}
        onCancel={() => setClearing(null)}
      />
      {check && (
        <CheckWorldDialog
          results={check.results}
          checking={check.checking}
          slots={slots}
          likelyOpen={listing?.likelyOpen}
          busy={busy}
          onEnableMod={(uid, name) => void enableMod(uid, name)}
          onRepair={(r, t) => void repair(r, t)}
          onRecheck={() => void runCheck(check.which)}
          onClose={() => setCheck(null)}
        />
      )}
      {shareImport && listing && <ImportShareDialog share={shareImport} slots={slots} busy={busy} onImport={(n, m) => void importShare(n, m)} onCancel={() => setShareImport(null)} />}
      {write.dialog}
    </div>
  )
}

function Toast({ notice, onClose }: { notice: NonNullable<Notice>; onClose: () => void }) {
  return (
    <div className={`card p-3 mb-4 flex items-start gap-2 text-sm ${notice.ok ? 'border-wb-green/40' : 'border-wb-red/50'}`} role={notice.ok ? 'status' : 'alert'}>
      {notice.ok ? <CheckCircle size={16} className="text-wb-green mt-0.5 flex-shrink-0" /> : <XCircle size={16} className="text-wb-red mt-0.5 flex-shrink-0" />}
      <span className="flex-1 text-wb-text selectable">{notice.text}</span>
      <button onClick={onClose} className="text-wb-overlay1 hover:text-wb-text" aria-label="Dismiss"><X size={14} /></button>
    </div>
  )
}

function SlotsFooter({ listing, onChanged, say }: { listing: SlotsListing; onChanged: () => void; say: (ok: boolean, t: string) => void }) {
  const [keep, setKeep] = useState(listing.settings.snapshotKeep)
  useEffect(() => setKeep(listing.settings.snapshotKeep), [listing.settings.snapshotKeep])
  const saveKeep = async () => {
    if (keep === listing.settings.snapshotKeep) return
    await window.electronAPI.slots.setSettings({ snapshotKeep: keep })
    onChanged()
  }
  const pickDir = async () => {
    const r = await window.electronAPI.slots.pickDataDir()
    if (r.success) onChanged()
    else if (r.code !== 'canceled') say(false, r.message)
  }
  const resetDir = async () => {
    await window.electronAPI.slots.setSettings({ worldboxDataDir: undefined })
    onChanged()
  }
  return (
    <div className="mt-8 pt-5 border-t border-wb-surface0 grid grid-cols-2 gap-6 text-sm">
      <div>
        <div className="label">Snapshots</div>
        <p className="text-wb-subtext0">{listing.usage.count} snapshot{listing.usage.count === 1 ? '' : 's'}, {formatBytes(listing.usage.bytes)} in the app's data folder.</p>
        <label className="flex items-center gap-2 mt-2 text-wb-subtext0">
          Keep the last
          <input type="number" min={3} max={200} value={keep} onChange={e => setKeep(Number(e.target.value))} onBlur={() => void saveKeep()} onKeyDown={e => e.key === 'Enter' && (e.target as HTMLInputElement).blur()} className="input w-20 py-1" aria-label="Snapshots kept per slot" />
          per slot
        </label>
      </div>
      <div>
        <div className="label">WorldBox data folder</div>
        <p className="font-mono text-xs text-wb-text break-all selectable">{listing.dataDir}</p>
        <div className="flex gap-2 mt-2">
          <button className="btn-outline py-1" onClick={() => void pickDir()}>Change...</button>
          {!listing.detected && <button className="btn-ghost py-1" onClick={() => void resetDir()}>Use the usual place</button>}
        </div>
      </div>
    </div>
  )
}
