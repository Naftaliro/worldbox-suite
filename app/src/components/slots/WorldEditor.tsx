import { useMemo, useState } from 'react'
import { ArrowLeft, Save, Undo2, Swords, Bird, Trash2, Play, Map as MapIcon, History, Search, Loader2, CheckCircle, AlertTriangle, Scissors } from 'lucide-react'
import { CROWDED_UNITS } from '../../../shared/wbox/constants'
import type { WorldEdit, WorldModel } from '../../../electron/ipc/slotsCore'
import type { GameColor } from '../../../electron/ipc/gameColors'
import ConfirmDialog from '../ConfirmDialog'
import { useLeaveGuard, useNavHold } from '../../lib/leaveGuard'
import { applyToModel, atWar, describeEdit, speciesLabel, stage } from './draft'
import ColorPicker from './ColorPicker'
import ChronicleView from './ChronicleView'
import { ageLabel } from './format'
import { useWriteAction } from './useWriteAction'

export type EditorTab = 'world' | 'kingdoms' | 'cities' | 'wars' | 'creatures' | 'chronicle'
type Tab = EditorTab
type Profile = { name: string; description: string; builtIn: boolean }

// Edit one save slot's world. Changes are staged and saved together (one snapshot, one write);
// leaving with unsaved changes asks first.
export default function WorldEditor({ base, colors, profiles, profile, onSaved, onBack, onPlay, onOpenMap, onRollback, onBind, initialTab }: {
  base: WorldModel
  initialTab?: EditorTab
  colors: GameColor[] | null
  profiles: Profile[]
  profile: string | null
  onSaved: (m: WorldModel) => void
  onBack: () => void
  onPlay: () => void
  onOpenMap: () => void
  onRollback: () => void
  onBind: (name: string | null) => void
}) {
  const [tab, setTab] = useState<Tab>(initialTab ?? (base.units >= CROWDED_UNITS ? 'creatures' : 'world'))
  const [edits, setEdits] = useState<WorldEdit[]>([])
  const [saving, setSaving] = useState(false)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [leaveAsk, setLeaveAsk] = useState(false)
  const [removing, setRemoving] = useState<{ id: number; name: string } | null>(null)
  const [removeUnits, setRemoveUnits] = useState<'release' | 'delete'>('release')
  const write = useWriteAction()
  const m = useMemo(() => applyToModel(base, edits), [base, edits])
  const dirty = edits.length > 0
  const guard = useLeaveGuard(dirty, () => setLeaveAsk(true))
  useNavHold(saving)

  const add = (e: WorldEdit) => { setMessage(null); setEdits(prev => stage(prev, e)) }

  const save = async () => {
    setSaving(true)
    setMessage(null)
    const res = await write.run(confirm => window.electronAPI.slots.save(base.slot, edits, base.modifiedMs, confirm))
    setSaving(false)
    if (res.success) {
      setEdits([])
      onSaved(res.model)
      setMessage({ ok: true, text: `Saved. ${res.snapshot ? 'The world as it was before is kept as a snapshot.' : ''}` })
    } else if (res.code !== 'canceled') setMessage({ ok: false, text: res.message })
  }

  const back = () => (dirty ? setLeaveAsk(true) : onBack())

  const tabs: { id: Tab; label: string }[] = [
    { id: 'world', label: 'World' },
    { id: 'kingdoms', label: `Kingdoms (${m.kingdoms.length})` },
    { id: 'cities', label: `Cities (${m.cities.length})` },
    { id: 'wars', label: `Wars (${m.wars.filter(w => w.active).length} active)` },
    { id: 'creatures', label: `Creatures (${m.units.toLocaleString()})` },
    { id: 'chronicle', label: 'Chronicle' },
  ]

  return (
    <div className="flex flex-col h-full">
      <div className="px-8 pt-6 pb-3 flex items-start gap-3">
        <button className="btn-ghost px-2" onClick={back} aria-label="Back to all slots"><ArrowLeft size={18} /></button>
        <div className="flex-1 min-w-0">
          <div className="text-xs text-wb-overlay1">Slot {base.slot}</div>
          <h1 className="text-xl font-semibold text-wb-text truncate">{m.name}</h1>
          <p className="text-sm text-wb-subtext0">Year {m.year} · {ageLabel(m.age)} · {m.widthChunks}×{m.heightChunks} chunks · {m.landPercent}% land · {m.counts.actors?.toLocaleString() ?? 0} units</p>
        </div>
        <button className="btn-outline" onClick={onRollback}><History size={14} /> Roll back</button>
        <button className="btn-outline" onClick={onOpenMap}><MapIcon size={14} /> Map Editor</button>
        <button className="btn bg-wb-green text-wb-crust hover:brightness-110 active:scale-95" onClick={onPlay} disabled={dirty} title={dirty ? 'Save or discard your changes first' : undefined}><Play size={14} fill="currentColor" /> Play this world</button>
      </div>
      <div className="px-8 border-b border-wb-surface0 flex gap-1" role="tablist">
        {tabs.map(t => (
          <button key={t.id} role="tab" aria-selected={tab === t.id} onClick={() => setTab(t.id)}
            className={`px-3 py-2 text-sm border-b-2 -mb-px ${tab === t.id ? 'border-wb-mauve text-wb-mauve' : 'border-transparent text-wb-subtext0 hover:text-wb-text'}`}>{t.label}</button>
        ))}
      </div>

      <div className="flex-1 overflow-y-auto px-8 py-5">
        {tab === 'world' && <WorldTab m={m} base={base} add={add} profiles={profiles} profile={profile} onBind={onBind} />}
        {tab === 'kingdoms' && <KingdomsTab m={m} colors={colors} add={add} onRemove={(id, name) => { setRemoveUnits('release'); setRemoving({ id, name }) }} />}
        {tab === 'cities' && <CitiesTab m={m} add={add} />}
        {tab === 'wars' && <WarsTab m={m} add={add} />}
        {tab === 'creatures' && <CreaturesTab m={m} base={base} add={add} />}
        {tab === 'chronicle' && <ChronicleView worldName={base.name} worldId={base.worldId} />}
      </div>

      {(dirty || message) && (
        <div className="border-t border-wb-surface0 bg-wb-mantle px-8 py-3 flex items-center gap-3">
          {dirty ? (
            <>
              <div className="flex-1 min-w-0">
                <div className="text-sm text-wb-text">{edits.length} unsaved change{edits.length === 1 ? '' : 's'}</div>
                <div className="text-xs text-wb-subtext0 truncate" title={edits.map(e => describeEdit(e, base)).join('\n')}>{edits.map(e => describeEdit(e, base)).join(' · ')}</div>
                {message && !message.ok && <div className="text-xs text-wb-red mt-0.5" role="alert">{message.text}</div>}
              </div>
              <button className="btn-ghost" onClick={() => setEdits(e => e.slice(0, -1))} disabled={saving}><Undo2 size={14} /> Undo last</button>
              <button className="btn-outline" onClick={() => { setEdits([]); setMessage(null) }} disabled={saving}>Discard</button>
              <button className="btn-primary" onClick={() => void save()} disabled={saving}>{saving ? <Loader2 size={14} className="animate-spin" /> : <Save size={14} />} Save to slot {base.slot}</button>
            </>
          ) : message && (
            <p className={`text-sm flex items-center gap-2 ${message.ok ? 'text-wb-green' : 'text-wb-red'}`} role="status">{message.ok && <CheckCircle size={14} />}{message.text}</p>
          )}
        </div>
      )}

      <ConfirmDialog
        isOpen={leaveAsk}
        title="Leave without saving?"
        message={`You have ${edits.length} unsaved change${edits.length === 1 ? '' : 's'} to ${base.name}. Leaving throws them away.`}
        confirmLabel="Leave without saving"
        cancelLabel="Keep editing"
        danger
        onConfirm={() => { setLeaveAsk(false); setEdits([]); if (!guard.leave()) onBack() }}
        onCancel={() => { setLeaveAsk(false); guard.stay() }}
      />
      <ConfirmDialog
        isOpen={!!removing}
        title={`Remove ${removing?.name ?? ''}?`}
        message={
          <div className="space-y-2">
            <p>Its cities and armies go too. Buildings stay as abandoned ruins, its wars end, and it leaves any alliance.</p>
            <fieldset className="space-y-1">
              <legend className="text-wb-text">Its people:</legend>
              <label className="flex items-center gap-2"><input type="radio" name="units" checked={removeUnits === 'release'} onChange={() => setRemoveUnits('release')} /> Stay on the map without a kingdom</label>
              <label className="flex items-center gap-2"><input type="radio" name="units" checked={removeUnits === 'delete'} onChange={() => setRemoveUnits('delete')} /> Are removed too</label>
            </fieldset>
          </div>
        }
        confirmLabel="Remove kingdom"
        danger
        onConfirm={() => { if (removing) add({ op: 'removeKingdom', id: removing.id, units: removeUnits }); setRemoving(null) }}
        onCancel={() => setRemoving(null)}
      />
      {write.dialog}
    </div>
  )
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return <label className="block"><span className="label">{label}</span>{children}</label>
}

/** A text box that stages its edit when it loses focus or Enter is pressed */
function EditText({ value, onCommit, label, className = 'input', placeholder }: { value: string; onCommit: (v: string) => void; label: string; className?: string; placeholder?: string }) {
  const [v, setV] = useState(value)
  const [last, setLast] = useState(value)
  if (value !== last) { setLast(value); setV(value) }
  const commit = () => { if (v !== value && (v.trim() || placeholder !== undefined)) onCommit(v); else if (!v.trim() && placeholder === undefined) setV(value) }
  return <input aria-label={label} className={className} value={v} maxLength={200} placeholder={placeholder} onChange={e => setV(e.target.value)} onBlur={commit} onKeyDown={e => { if (e.key === 'Enter') (e.target as HTMLInputElement).blur(); if (e.key === 'Escape') setV(value) }} />
}

function WorldTab({ m, base, add, profiles, profile, onBind }: { m: WorldModel; base: WorldModel; add: (e: WorldEdit) => void; profiles: Profile[]; profile: string | null; onBind: (n: string | null) => void }) {
  const [lawFilter, setLawFilter] = useState('')
  const biggest = [...m.kingdoms].sort((a, b) => b.population - a.population)
  const canTotalWar = biggest.length >= 2 && !atWar(m, biggest[0].id, biggest[1].id)
  const activeWars = m.wars.filter(w => w.active).length
  const laws = m.laws.filter(l => !lawFilter || l.label.toLowerCase().includes(lawFilter.toLowerCase()))
  return (
    <div className="max-w-3xl space-y-6">
      <div className="grid grid-cols-2 gap-4">
        <Field label="World name"><EditText label="World name" value={m.name} onCommit={v => add({ op: 'renameWorld', name: v })} /></Field>
        <Field label="World age">
          <select className="input" value={m.age} onChange={e => add({ op: 'setAge', age: e.target.value })}>
            {m.ages.map(a => <option key={a.id} value={a.id}>{ageLabel(a.id)}</option>)}
          </select>
        </Field>
      </div>

      <div className="card p-4">
        <h3 className="text-sm font-semibold text-wb-text mb-1">Mods for this world</h3>
        <p className="text-xs text-wb-subtext0 mb-3">"Play this world" switches mods to this profile first, then starts WorldBox.</p>
        <select className="input max-w-sm" value={profile ?? ''} onChange={e => onBind(e.target.value || null)} aria-label="Mod profile for this world">
          <option value="">No profile (leave mods as they are)</option>
          {profiles.map(p => <option key={p.name} value={p.name}>{p.name}{p.description ? ` — ${p.description}` : ''}</option>)}
        </select>
      </div>

      <div className="card p-4">
        <h3 className="text-sm font-semibold text-wb-text mb-3">Quick actions</h3>
        <div className="flex flex-wrap gap-2">
          <button className="btn-outline" disabled={!activeWars} onClick={() => add({ op: 'endAllWars' })}><Bird size={14} /> World peace{activeWars ? ` (end ${activeWars} war${activeWars === 1 ? '' : 's'})` : ''}</button>
          <button className="btn-outline" disabled={!canTotalWar} onClick={() => add({ op: 'startWar', attacker: biggest[0].id, defender: biggest[1].id, name: `Great War of ${biggest[0].name} & ${biggest[1].name}` })} title={biggest.length >= 2 ? `${biggest[0].name} declares war on ${biggest[1].name}` : 'Needs two kingdoms'}>
            <Swords size={14} /> Total war between the two biggest kingdoms
          </button>
        </div>
      </div>

      <div>
        <div className="flex items-center justify-between mb-2">
          <h3 className="text-sm font-semibold text-wb-text">World laws</h3>
          <div className="relative w-56"><Search size={13} className="absolute left-2.5 top-2.5 text-wb-overlay1" /><input className="input pl-8 py-1.5" placeholder="Find a law" value={lawFilter} onChange={e => setLawFilter(e.target.value)} aria-label="Find a law" /></div>
        </div>
        <div className="grid grid-cols-2 gap-x-6 gap-y-1">
          {laws.map(l => {
            const on = l.enabled !== false
            const changed = base.laws.find(b => b.id === l.id)?.enabled !== l.enabled
            return (
              <div key={l.id} className="flex items-center justify-between py-1.5 border-b border-wb-surface0/60">
                <span className={`text-sm ${changed ? 'text-wb-mauve' : 'text-wb-text'}`}>{l.label}{l.enabled === null && <span className="text-xs text-wb-overlay1"> (game default)</span>}</span>
                <button role="switch" aria-checked={on} aria-label={l.label} onClick={() => add({ op: 'setLaw', law: l.id, enabled: !on })} className={`toggle-track ${on ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
                  <span className={`toggle-thumb ${on ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
                </button>
              </div>
            )
          })}
        </div>
      </div>
    </div>
  )
}

function KingdomsTab({ m, colors, add, onRemove }: { m: WorldModel; colors: GameColor[] | null; add: (e: WorldEdit) => void; onRemove: (id: number, name: string) => void }) {
  if (!m.kingdoms.length) return <p className="text-sm text-wb-subtext0">No kingdoms in this world.</p>
  return (
    <table className="w-full text-sm">
      <thead>
        <tr className="text-left text-xs text-wb-overlay1 uppercase tracking-wide">
          <th className="font-medium py-2 w-10">Color</th><th className="font-medium">Name</th><th className="font-medium">Motto</th><th className="font-medium">Species</th><th className="font-medium">Ruler</th>
          <th className="font-medium text-right">Cities</th><th className="font-medium text-right">People</th><th className="w-10" />
        </tr>
      </thead>
      <tbody>
        {m.kingdoms.map(k => {
          const taken = new Set(m.kingdoms.filter(o => o.id !== k.id).map(o => o.colorId))
          return (
            <tr key={k.id} className="border-t border-wb-surface0">
              <td className="py-1.5"><ColorPicker value={k.colorId} colors={colors} taken={taken} label={k.name} onChange={c => add({ op: 'setColor', id: k.id, colorId: c })} /></td>
              <td className="pr-2"><EditText label={`Name of ${k.name}`} className="input py-1" value={k.name} onCommit={v => add({ op: 'renameKingdom', id: k.id, name: v })} /></td>
              <td className="pr-2"><EditText label={`Motto of ${k.name}`} className="input py-1" value={k.motto} placeholder="No motto" onCommit={v => add({ op: 'setMotto', id: k.id, motto: v })} /></td>
              <td className="text-wb-subtext0">{k.species}</td>
              <td className="text-wb-subtext0 truncate max-w-[10rem]">{k.king || '—'}</td>
              <td className="text-right">{k.cities}</td>
              <td className="text-right">{k.population.toLocaleString()}</td>
              <td className="text-right"><button className="btn-ghost p-1.5 hover:text-wb-red" aria-label={`Remove ${k.name}`} title="Remove this kingdom" onClick={() => onRemove(k.id, k.name)}><Trash2 size={14} /></button></td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function CitiesTab({ m, add }: { m: WorldModel; add: (e: WorldEdit) => void }) {
  const [q, setQ] = useState('')
  const rows = m.cities.filter(c => !q || c.name.toLowerCase().includes(q.toLowerCase()) || c.kingdom.toLowerCase().includes(q.toLowerCase()))
  if (!m.cities.length) return <p className="text-sm text-wb-subtext0">No cities in this world.</p>
  return (
    <div className="max-w-3xl">
      <div className="relative w-64 mb-3"><Search size={13} className="absolute left-2.5 top-2.5 text-wb-overlay1" /><input className="input pl-8 py-1.5" placeholder="Find a city or kingdom" value={q} onChange={e => setQ(e.target.value)} aria-label="Find a city" /></div>
      <table className="w-full text-sm">
        <thead><tr className="text-left text-xs text-wb-overlay1 uppercase tracking-wide"><th className="font-medium py-2">Name</th><th className="font-medium">Kingdom</th><th className="font-medium text-right">People</th></tr></thead>
        <tbody>
          {rows.slice(0, 500).map(c => (
            <tr key={c.id} className="border-t border-wb-surface0">
              <td className="py-1.5 pr-3"><EditText label={`Name of ${c.name}`} className="input py-1" value={c.name} onCommit={v => add({ op: 'renameCity', id: c.id, name: v })} /></td>
              <td className="text-wb-subtext0">{c.kingdom || '—'}</td>
              <td className="text-right">{c.population.toLocaleString()}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {rows.length > 500 && <p className="text-xs text-wb-overlay1 mt-2">Showing 500 of {rows.length}; search to narrow it down.</p>}
    </div>
  )
}

function WarsTab({ m, add }: { m: WorldModel; add: (e: WorldEdit) => void }) {
  const [a, setA] = useState<number | ''>('')
  const [d, setD] = useState<number | ''>('')
  const [name, setName] = useState('')
  const active = m.wars.filter(w => w.active)
  const ended = m.wars.filter(w => !w.active)
  const already = a !== '' && d !== '' && atWar(m, a, d)
  const WINNER = ['No winner', 'Attackers won', 'Defenders won', 'Peace', 'Merged']
  return (
    <div className="max-w-3xl space-y-6">
      <div className="card p-4">
        <h3 className="text-sm font-semibold text-wb-text mb-3">Start a war</h3>
        <div className="grid grid-cols-[1fr_auto_1fr] gap-3 items-end">
          <Field label="Attacker"><select className="input" value={a} onChange={e => setA(e.target.value ? Number(e.target.value) : '')}><option value="">Pick a kingdom</option>{m.kingdoms.map(k => <option key={k.id} value={k.id}>{k.name}</option>)}</select></Field>
          <Swords size={18} className="text-wb-overlay1 mb-2.5" />
          <Field label="Defender"><select className="input" value={d} onChange={e => setD(e.target.value ? Number(e.target.value) : '')}><option value="">Pick a kingdom</option>{m.kingdoms.filter(k => k.id !== a).map(k => <option key={k.id} value={k.id}>{k.name}</option>)}</select></Field>
        </div>
        <div className="flex gap-3 items-end mt-3">
          <div className="flex-1"><Field label="Name (optional)"><input className="input" value={name} maxLength={200} onChange={e => setName(e.target.value)} placeholder="War of ... and ..." /></Field></div>
          <button className="btn-primary" disabled={a === '' || d === '' || a === d || already} onClick={() => { if (a !== '' && d !== '') { add({ op: 'startWar', attacker: a, defender: d, ...(name.trim() ? { name: name.trim() } : {}) }); setName('') } }}>Declare war</button>
        </div>
        {already && <p className="text-xs text-wb-yellow mt-2">They're already at war.</p>}
      </div>

      <div>
        <div className="flex items-center justify-between mb-2">
          <h3 className="text-sm font-semibold text-wb-text">Active wars</h3>
          {active.length > 1 && <button className="btn-outline py-1" onClick={() => add({ op: 'endAllWars' })}><Bird size={14} /> End all (world peace)</button>}
        </div>
        {!active.length && <p className="text-sm text-wb-subtext0">The world is at peace.</p>}
        <ul className="space-y-2">
          {active.map(w => (
            <li key={w.id} className="card p-3 flex items-center gap-3">
              <div className="flex-1 min-w-0">
                <div className="text-sm text-wb-text truncate">{w.name}{w.id < 0 && <span className="text-xs text-wb-mauve"> (new)</span>}</div>
                <div className="text-xs text-wb-subtext0 truncate">{w.attackers.join(', ') || '—'} vs {w.defenders.join(', ') || '—'} · {w.deaths.toLocaleString()} dead</div>
              </div>
              {w.id > 0 && <button className="btn-outline py-1" onClick={() => add({ op: 'endWar', id: w.id })}><Bird size={14} /> Make peace</button>}
            </li>
          ))}
        </ul>
      </div>

      {!!ended.length && (
        <details>
          <summary className="text-sm text-wb-subtext0 cursor-pointer">Past wars ({ended.length})</summary>
          <ul className="mt-2 space-y-1">
            {ended.slice(0, 200).map(w => (
              <li key={w.id} className="text-xs text-wb-subtext0 flex gap-2"><span className="text-wb-text truncate">{w.name}</span><span>· {WINNER[w.winner] ?? 'Ended'} · {w.deaths.toLocaleString()} dead</span></li>
            ))}
          </ul>
        </details>
      )}
    </div>
  )
}

const DEFAULT_KEEP = 100

// Units per species, wild ones apart. WorldBox's soulborne monsters (demons, fire elementals) breed
// every time they attack, with no cap when they're wild, and can bury a world in hundreds of
// thousands of units. Thinning keeps the oldest few of a species and removes the rest.
function CreaturesTab({ m, base, add }: { m: WorldModel; base: WorldModel; add: (e: WorldEdit) => void }) {
  const [keep, setKeep] = useState<Record<string, number>>({})
  const [q, setQ] = useState('')
  const wildTotal = m.creatures.reduce((a, c) => a + c.wild, 0)
  const crowded = m.units >= CROWDED_UNITS
  const runaway = m.creatures.filter(c => c.wild > DEFAULT_KEEP * 10)
  const rows = m.creatures.filter(c => !q || speciesLabel(c.species).includes(q.toLowerCase()))
  const keepFor = (s: string) => keep[s] ?? DEFAULT_KEEP
  return (
    <div className="max-w-3xl space-y-5">
      <div className={`card p-4 flex items-start gap-3 ${crowded ? 'border-wb-red/40' : ''}`}>
        {crowded && <AlertTriangle size={18} className="text-wb-red flex-shrink-0 mt-0.5" />}
        <div className="flex-1 text-sm">
          <div className="text-wb-text font-medium">{m.units.toLocaleString()} units · {wildTotal.toLocaleString()} of them wild</div>
          <p className="text-xs text-wb-subtext0 mt-1">
            {crowded
              ? 'This many units can slow WorldBox to a crawl or freeze it. Wild monsters like demons and fire elementals breed every time they attack and nothing caps them, so they are usually the cause.'
              : 'Wild means in no kingdom, city or army. Thinning keeps the oldest of a species and removes the rest; kingdoms, cities, armies and boats are never touched.'}
          </p>
        </div>
        {runaway.length > 0 && (
          <button className="btn-primary flex-shrink-0" onClick={() => { for (const c of runaway) add({ op: 'thinCreatures', species: c.species, keep: DEFAULT_KEEP }) }}
            title={runaway.map(c => `${speciesLabel(c.species)}: ${c.wild.toLocaleString()} -> ${DEFAULT_KEEP}`).join(', ')}>
            <Scissors size={14} /> Thin {runaway.length === 1 ? speciesLabel(runaway[0].species) : `${runaway.length} runaway species`} to {DEFAULT_KEEP}
          </button>
        )}
      </div>

      <div className="relative w-64"><Search size={13} className="absolute left-2.5 top-2.5 text-wb-overlay1" /><input className="input pl-8 py-1.5" placeholder="Find a species" value={q} onChange={e => setQ(e.target.value)} aria-label="Find a species" /></div>
      <table className="w-full text-sm">
        <thead>
          <tr className="text-left text-xs text-wb-overlay1 uppercase tracking-wide">
            <th className="font-medium py-2">Species</th><th className="font-medium text-right">Wild</th><th className="font-medium text-right">In kingdoms</th><th className="font-medium text-right pr-4">Total</th><th className="font-medium">Thin out wild ones</th>
          </tr>
        </thead>
        <tbody>
          {rows.slice(0, 300).map(c => {
            const was = base.creatures.find(b => b.species === c.species)?.wild ?? c.wild
            return (
              <tr key={c.species} className="border-t border-wb-surface0">
                <td className="py-1.5 text-wb-text">{speciesLabel(c.species)}</td>
                <td className={`text-right ${c.wild !== was ? 'text-wb-mauve' : c.wild > DEFAULT_KEEP * 10 ? 'text-wb-red' : ''}`}>{c.wild.toLocaleString()}</td>
                <td className="text-right text-wb-subtext0">{c.inKingdoms.toLocaleString()}</td>
                <td className="text-right text-wb-subtext0 pr-4">{c.total.toLocaleString()}</td>
                <td>
                  {c.wild > 0 ? (
                    <div className="flex items-center gap-2">
                      <span className="text-xs text-wb-overlay1">keep</span>
                      <input type="number" min={0} max={1000000} className="input py-1 w-24" aria-label={`Wild ${speciesLabel(c.species)} to keep`} value={keepFor(c.species)}
                        onChange={e => setKeep(k => ({ ...k, [c.species]: Math.max(0, Math.min(1000000, Math.floor(Number(e.target.value) || 0))) }))} />
                      <button className="btn-outline py-1" disabled={c.wild <= keepFor(c.species)} onClick={() => add({ op: 'thinCreatures', species: c.species, keep: keepFor(c.species) })}><Scissors size={13} /> Thin</button>
                      <button className="btn-ghost p-1.5 hover:text-wb-red" title={`Remove all wild ${speciesLabel(c.species)}`} aria-label={`Remove all wild ${speciesLabel(c.species)}`} onClick={() => add({ op: 'thinCreatures', species: c.species, keep: 0 })}><Trash2 size={14} /></button>
                    </div>
                  ) : <span className="text-xs text-wb-overlay1">none wild</span>}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
      {rows.length > 300 && <p className="text-xs text-wb-overlay1">Showing 300 of {rows.length}; search to narrow it down.</p>}
    </div>
  )
}
