import { Crown, Building2, Users, PawPrint, Eraser, X, Trash2, Undo2 } from 'lucide-react'
import { useMapStore, type LifeMode } from './useMapStore'
import { LIFE_COLORS } from '../../components/map/MapCanvas'
import type { LifeEdit } from '../../../electron/ipc/mapEditorTypes'

const MODES: { id: LifeMode; label: string; icon: React.ReactNode; help: string }[] = [
  { id: 'kingdom', label: 'Kingdom', icon: <Crown size={14} />, help: 'Click free land to found a new kingdom: a capital city, a king, a city leader and its first people.' },
  { id: 'city', label: 'City', icon: <Building2 size={14} />, help: 'Click free land to found a new city for a kingdom that already exists.' },
  { id: 'units', label: 'Units', icon: <Users size={14} />, help: 'Click to scatter units or creatures around a spot. They belong to no kingdom.' },
  { id: 'lair', label: 'Lair', icon: <PawPrint size={14} />, help: 'Click to place a pack of one creature that lives and breeds together as a family.' },
  { id: 'erase', label: 'Clear', icon: <Eraser size={14} />, help: 'Click to remove every unit inside the circle (buildings and land stay).' },
]

const pretty = (id: string) => id.replace(/_/g, ' ').replace(/^\w/, c => c.toUpperCase())

export default function LifePanel() {
  const doc = useMapStore(s => s.doc)
  const life = useMapStore(s => s.life)
  const l = useMapStore(s => s.lifeSettings)
  const st = useMapStore.getState
  if (!doc) return null
  const mode = MODES.find(m => m.id === l.mode)!
  const species = doc.species
  const own = species.filter(s => s.units > 0)
  const other = species.filter(s => s.units === 0)
  const picked = species.find(s => s.id === l.species)
  const needsSpecies = l.mode === 'kingdom' || l.mode === 'units' || l.mode === 'lair'
  const kingdoms = doc.overlays.kingdoms

  return (
    <div className="flex flex-col gap-3 min-h-0 flex-1">
      <div className="grid grid-cols-5 gap-1" role="radiogroup" aria-label="What to place">
        {MODES.map(m => (
          <button key={m.id} onClick={() => st().setLife({ mode: m.id })} aria-pressed={l.mode === m.id} title={m.label}
            className={`flex flex-col items-center gap-0.5 py-1.5 rounded-md border text-[10px] ${l.mode === m.id ? 'bg-wb-surface0 text-wb-text' : 'border-wb-surface0 text-wb-subtext0 hover:text-wb-text'}`}
            style={l.mode === m.id ? { borderColor: LIFE_COLORS[m.id] } : undefined}>
            <span style={{ color: LIFE_COLORS[m.id] }}>{m.icon}</span>{m.label}
          </button>
        ))}
      </div>
      <p className="text-xs text-wb-subtext0">{mode.help}</p>

      {needsSpecies && (
        <label className="block">
          <span className="label">Species</span>
          <select className="input !py-1" value={l.species} onChange={e => st().setLife({ species: e.target.value })}>
            <optgroup label="In this world">
              {own.map(s => <option key={s.id} value={s.id}>{pretty(s.id)} ({s.units.toLocaleString()}{s.kingdoms ? `, ${s.kingdoms} kingdom${s.kingdoms === 1 ? '' : 's'}` : ''})</option>)}
            </optgroup>
            {other.length > 0 && (
              <optgroup label="New to this world">
                {other.map(s => <option key={s.id} value={s.id}>{pretty(s.id)}</option>)}
              </optgroup>
            )}
          </select>
          {picked && picked.units === 0 && <span className="text-[11px] text-wb-yellow block mt-1">This world has no {pretty(picked.id).toLowerCase()} yet, so they're made from scratch. The game fills in the rest when it loads.</span>}
          {l.mode === 'kingdom' && picked && picked.units > 0 && picked.civ === 0 && picked.kingdoms === 0 && <span className="text-[11px] text-wb-subtext0 block mt-1">No {pretty(picked.id).toLowerCase()} kingdom exists yet: with ApexFactions on, any living species can rule.</span>}
        </label>
      )}

      {l.mode === 'city' && (
        <label className="block">
          <span className="label">Joins kingdom</span>
          {kingdoms.length ? (
            <select className="input !py-1" value={l.kingdomId} onChange={e => st().setLife({ kingdomId: Number(e.target.value) })}>
              {kingdoms.map(k => <option key={k.id} value={k.id}>{k.name}</option>)}
            </select>
          ) : <span className="text-xs text-wb-subtext0 block">This world has no kingdoms yet. Place one first (it can get more cities after you save).</span>}
        </label>
      )}

      {(l.mode === 'kingdom' || l.mode === 'city' || l.mode === 'lair') && (
        <label className="block">
          <span className="label">Name <span className="normal-case text-wb-overlay1">(blank = make one up)</span></span>
          <input className="input !py-1" value={l.name} maxLength={40} onChange={e => st().setLife({ name: e.target.value })} />
        </label>
      )}

      {l.mode !== 'erase' && (
        <Range
          label={l.mode === 'kingdom' ? `Founders: ${Math.max(2, l.count)}` : l.mode === 'city' ? `Settlers: ${l.count}` : l.mode === 'lair' ? `Pack size: ${Math.max(2, Math.min(60, l.count))}` : `How many: ${Math.max(1, l.count)}`}
          min={l.mode === 'city' ? 0 : l.mode === 'units' ? 1 : 2} max={l.mode === 'lair' ? 60 : l.mode === 'units' ? 300 : 100}
          value={l.count} onChange={v => st().setLife({ count: v })}
        />
      )}
      {(l.mode === 'kingdom' || l.mode === 'city') && (
        <Range label={`Land claimed: ${l.zones * 2 + 1}x${l.zones * 2 + 1} zones`} min={0} max={4} value={l.zones} onChange={v => st().setLife({ zones: v })} />
      )}
      {(l.mode === 'units' || l.mode === 'erase') && (
        <Range label={`Radius: ${l.radius} tiles`} min={0} max={40} value={l.radius} onChange={v => st().setLife({ radius: v })} />
      )}

      <div className="flex-1 min-h-0 flex flex-col">
        <div className="flex items-center gap-1">
          <span className="label !mb-0 flex-1">Placed ({life.length})</span>
          <button className="text-wb-overlay1 hover:text-wb-text p-1 disabled:opacity-40" title="Undo the last one (Ctrl+Z)" disabled={!life.length} onClick={() => st().undoLife()} aria-label="Undo the last placement"><Undo2 size={13} /></button>
          <button className="text-wb-overlay1 hover:text-wb-red p-1 disabled:opacity-40" title="Remove them all" disabled={!life.length} onClick={() => st().clearLife()} aria-label="Remove all placements"><Trash2 size={13} /></button>
        </div>
        <div className="overflow-y-auto min-h-0 flex-1 mt-1 space-y-1 pr-1">
          {!life.length && <p className="text-xs text-wb-overlay1">Nothing placed yet. Everything here is added to the world when you save, and the numbers match the rings on the map.</p>}
          {life.map((e, i) => (
            <div key={i} className="flex items-center gap-2 text-xs bg-wb-crust/60 rounded px-2 py-1">
              <span className="w-5 h-5 rounded-full text-[10px] font-semibold flex items-center justify-center text-wb-crust flex-shrink-0" style={{ background: LIFE_COLORS[e.kind] }}>{i + 1}</span>
              <span className="flex-1 truncate" title={describe(e, kingdoms)}>{describe(e, kingdoms)}</span>
              <button className="text-wb-overlay1 hover:text-wb-red" onClick={() => st().removeLife(i)} aria-label={`Remove placement ${i + 1}`}><X size={12} /></button>
            </div>
          ))}
        </div>
      </div>
    </div>
  )
}

function describe(e: LifeEdit, kingdoms: { id: number; name: string }[]): string {
  switch (e.kind) {
    case 'kingdom': return `${e.name || 'New'} kingdom of ${pretty(e.species).toLowerCase()} (${e.settlers})`
    case 'city': return `${e.name || 'New city'} for ${kingdoms.find(k => k.id === e.kingdomId)?.name ?? 'a kingdom'}${e.settlers ? ` (${e.settlers})` : ''}`
    case 'units': return `${e.count} ${pretty(e.species).toLowerCase()}`
    case 'lair': return `${e.name || 'Lair'}: ${e.count} ${pretty(e.species).toLowerCase()}`
    case 'erase': return `Clear units within ${e.radius} tiles`
  }
}

function Range({ label, min, max, value, onChange }: { label: string; min: number; max: number; value: number; onChange: (v: number) => void }) {
  return (
    <label className="block">
      <span className="label">{label}</span>
      <input type="range" min={min} max={max} value={Math.max(min, Math.min(max, value))} onChange={e => onChange(Number(e.target.value))} className="w-full accent-[#cba6f7]" aria-label={label} />
    </label>
  )
}
