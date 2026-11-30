import { useMemo, useState } from 'react'
import { Search } from 'lucide-react'
import { useMapStore, entryToPicked, prettyTile, type Picked } from '../../pages/MapEditor/useMapStore'
import type { CatalogEntry, CatalogGroup } from '../../../electron/ipc/mapEditorTypes'

const GROUPS: CatalogGroup[] = ['Water', 'Ground', 'Biomes', 'Mountains', 'Roads & walls', 'Lava', 'Pits', 'In this world']

const hex = (rgb: number) => `#${rgb.toString(16).padStart(6, '0')}`

const HINTS: Partial<Record<CatalogGroup, string>> = {
  Biomes: 'Keeps high ground high; on water or sand it makes low land.',
  'Roads & walls': 'Goes on top of sand, soil and hills; water and mountains are left alone.',
  'In this world': 'Exact tiles already in this world.',
}

export default function TilePalette() {
  const catalog = useMapStore(s => s.catalog)
  const doc = useMapStore(s => s.doc)
  const picked = useMapStore(s => s.picked)
  const pick = useMapStore(s => s.pick)
  const [q, setQ] = useState('')

  // tiles in the world that the catalog doesn't already offer as a plain tile
  const extra = useMemo<CatalogEntry[]>(() => {
    if (!doc || !catalog) return []
    const plain = new Set(catalog.entries.filter(e => e.material.kind === 'tile').map(e => (e.material as { tile: string }).tile))
    const seen = new Set<string>()
    const out: CatalogEntry[] = []
    doc.palette.forEach((name, i) => {
      if (plain.has(name) || seen.has(name)) return
      seen.add(name)
      out.push({ id: `tile:${name}`, label: prettyTile(name), group: 'In this world', color: doc.colors[i], material: { kind: 'tile', tile: name } })
    })
    return out.sort((a, b) => a.label.localeCompare(b.label))
  }, [doc?.docId, catalog])

  if (!catalog) return null
  const needle = q.trim().toLowerCase()
  const all = [...catalog.entries, ...extra].filter(e => !needle || e.label.toLowerCase().includes(needle) || e.id.toLowerCase().includes(needle))

  return (
    <div className="flex flex-col min-h-0">
      <div className="relative mb-2">
        <Search size={14} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-wb-overlay0" />
        <input className="input !py-1.5 !pl-8 text-xs" placeholder="Search tiles" value={q} onChange={e => setQ(e.target.value)} aria-label="Search tiles" />
      </div>
      <div className="overflow-y-auto pr-1 space-y-3 min-h-0 flex-1">
        {GROUPS.map(g => {
          const items = all.filter(e => e.group === g)
          if (!items.length) return null
          return (
            <section key={g}>
              <h4 className="text-[11px] font-semibold uppercase tracking-wide text-wb-subtext0 mb-1" title={HINTS[g]}>{g}</h4>
              <div className="grid grid-cols-2 gap-1">
                {items.map(e => <Swatch key={e.id} entry={e} active={picked?.id === e.id} onClick={() => pick(entryToPicked(e))} />)}
              </div>
            </section>
          )
        })}
        {!all.length && <p className="text-xs text-wb-overlay1">No tiles match.</p>}
      </div>
    </div>
  )
}

function Swatch({ entry, active, onClick }: { entry: CatalogEntry; active: boolean; onClick: () => void }) {
  return (
    <button
      onClick={onClick}
      title={entry.label}
      aria-pressed={active}
      className={`flex items-center gap-1.5 px-1.5 py-1 rounded text-left text-xs transition-colors min-w-0 ${active ? 'bg-wb-mauve/20 text-wb-text ring-1 ring-wb-mauve' : 'text-wb-subtext1 hover:bg-wb-surface0'}`}
    >
      <span className="w-4 h-4 rounded-sm flex-shrink-0 border border-black/30" style={{ background: hex(entry.color) }} />
      <span className="truncate">{entry.label}</span>
    </button>
  )
}

export function PickedSwatch({ picked }: { picked: Picked | null }) {
  return (
    <div className="flex items-center gap-2 min-w-0">
      <span className="w-6 h-6 rounded border border-wb-surface1 flex-shrink-0" style={{ background: picked ? hex(picked.color) : 'transparent' }} />
      <span className="text-sm truncate">{picked ? picked.label : 'No tile picked'}</span>
    </div>
  )
}
