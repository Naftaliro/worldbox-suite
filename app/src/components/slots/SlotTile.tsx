import { useEffect, useRef, useState } from 'react'
import { MoreHorizontal, Pencil, Play, Copy, MoveRight, Download, Upload, History, Trash2, Map as MapIcon, Gamepad2, ImageOff, Share2, Trophy, Stethoscope } from 'lucide-react'
import type { SlotCard } from '../../../electron/ipc/slotsCore'
import { ageLabel, ago } from './format'
import { CROWDED_UNITS } from '../../../shared/wbox/constants'

/** Slot or autosave preview, loaded when shown and reloaded when the file changes */
export function usePreview(kind: 'slot' | 'autosave', key: number | string, version: unknown, enabled = true): string | null {
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    if (!enabled) { setUrl(null); return }
    let live = true
    window.electronAPI.slots.preview(kind, key).then(r => { if (live) setUrl(typeof r === 'string' ? r : null) }).catch(() => undefined)
    return () => { live = false }
  }, [kind, key, version, enabled])
  return url
}

export type SlotAction = 'open' | 'play' | 'copy' | 'move' | 'export' | 'import' | 'rollback' | 'clear' | 'map' | 'autosave' | 'share' | 'history' | 'check'

export default function SlotTile({ card, inGame, onAction }: { card: SlotCard; inGame: boolean; onAction: (a: SlotAction) => void }) {
  const preview = usePreview('slot', card.slot, card.modifiedMs, card.occupied && card.hasPreview)
  const [menu, setMenu] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!menu) return
    const close = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setMenu(false) }
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setMenu(false) }
    window.addEventListener('mousedown', close)
    window.addEventListener('keydown', esc)
    return () => { window.removeEventListener('mousedown', close); window.removeEventListener('keydown', esc) }
  }, [menu])

  const item = (a: SlotAction, label: string, icon: React.ReactNode, danger = false) => (
    <button role="menuitem" onClick={() => { setMenu(false); onAction(a) }} className={`w-full flex items-center gap-2 px-3 py-1.5 text-sm text-left hover:bg-wb-surface0 ${danger ? 'text-wb-red' : 'text-wb-text'}`}>{icon}{label}</button>
  )

  if (!card.occupied) {
    return (
      <div className="card p-3 flex flex-col border-dashed">
        <div className="text-xs text-wb-overlay1 mb-2">Slot {card.slot}</div>
        <div className="aspect-square rounded-md bg-wb-crust/60 flex items-center justify-center text-wb-overlay0 text-sm mb-3">Empty</div>
        <div className="flex gap-2 mt-auto">
          <button className="btn-outline flex-1 px-2 py-1.5 text-xs" onClick={() => onAction('import')}><Upload size={13} /> Import</button>
          <button className="btn-outline flex-1 px-2 py-1.5 text-xs" onClick={() => onAction('autosave')} title="Put one of WorldBox's autosaves here">Autosave</button>
        </div>
        <button className="btn-ghost px-2 py-1 text-xs mt-1" onClick={() => onAction('rollback')}><History size={13} /> Snapshots</button>
      </div>
    )
  }

  return (
    <div className={`card p-3 flex flex-col ${inGame ? 'border-wb-yellow/60' : ''}`}>
      <div className="flex items-center gap-2 mb-2">
        <span className="text-xs text-wb-overlay1">Slot {card.slot}</span>
        {inGame && <span className="text-[10px] px-1.5 rounded bg-wb-yellow/15 text-wb-yellow">open in game?</span>}
        {card.modded && <span className="text-[10px] px-1.5 rounded bg-wb-blue/15 text-wb-blue" title={card.modsActive?.join(', ') || 'Saved with mods'}>modded</span>}
        {card.units !== undefined && card.units >= CROWDED_UNITS && <span className="text-[10px] px-1.5 rounded bg-wb-red/15 text-wb-red" title={`${card.units.toLocaleString()} units: WorldBox may slow down or freeze. Edit it and use Creatures to thin out wild monsters.`}>{Math.round(card.units / 1000)}k units</span>}
        <div className="flex-1" />
        <div className="relative" ref={ref}>
          <button className="btn-ghost p-1" aria-label={`More for slot ${card.slot}`} aria-haspopup="menu" aria-expanded={menu} onClick={() => setMenu(v => !v)}><MoreHorizontal size={16} /></button>
          {menu && (
            <div role="menu" className="absolute right-0 top-full mt-1 w-52 bg-wb-mantle border border-wb-surface1 rounded-lg shadow-xl py-1 z-20">
              {item('copy', 'Copy to another slot', <Copy size={14} />)}
              {item('move', 'Move to another slot', <MoveRight size={14} />)}
              {item('map', 'Open in Map Editor', <MapIcon size={14} />)}
              {item('share', 'Share with a friend…', <Share2 size={14} />)}
              {item('history', 'History and legends', <Trophy size={14} />)}
              {item('check', 'Check & repair…', <Stethoscope size={14} />)}
              {item('export', 'Export as .wbox file', <Download size={14} />)}
              {item('import', 'Replace with a .wbox file', <Upload size={14} />)}
              {item('autosave', 'Replace with an autosave', <History size={14} />)}
              {item('rollback', 'Snapshots and rollback', <History size={14} />)}
              <div className="my-1 border-t border-wb-surface0" />
              {item('clear', 'Clear this slot', <Trash2 size={14} />, true)}
            </div>
          )}
        </div>
      </div>
      <button onClick={() => onAction('open')} className="aspect-square rounded-md bg-wb-crust overflow-hidden mb-3 group relative" aria-label={`Open ${card.name}`}>
        {preview ? <img src={preview} alt="" className="w-full h-full object-cover pixelated" draggable={false} /> : <div className="w-full h-full flex items-center justify-center text-wb-overlay0"><ImageOff size={22} /></div>}
        <span className="absolute inset-0 bg-wb-crust/0 group-hover:bg-wb-crust/40 transition-colors flex items-center justify-center opacity-0 group-hover:opacity-100 text-wb-text text-sm gap-1.5"><Pencil size={14} /> Edit</span>
      </button>
      <div className="font-medium text-wb-text truncate" title={card.name}>{card.name}</div>
      <div className="text-xs text-wb-subtext0 truncate">
        {[card.year !== undefined ? `Year ${card.year}` : '', ageLabel(card.age)].filter(Boolean).join(' · ') || card.metaProblem || ' '}
      </div>
      <div className="text-xs text-wb-overlay1 truncate">
        {[card.size && `${card.size.replace('x', '×')} chunks`, card.kingdoms !== undefined && `${card.kingdoms} kingdom${card.kingdoms === 1 ? '' : 's'}`, card.population !== undefined && `${card.population.toLocaleString()} people`].filter(Boolean).join(' · ')}
      </div>
      <div className="flex items-center gap-1.5 mt-1 text-xs text-wb-overlay1">
        <Gamepad2 size={12} /> <span className="truncate">{card.profile ?? 'No mod profile'}</span>
        <span className="flex-1" />
        {card.modifiedMs && <span title={new Date(card.modifiedMs).toLocaleString()}>{ago(card.modifiedMs)}</span>}
      </div>
      <div className="flex gap-2 mt-3">
        <button className="btn-outline flex-1 px-2 py-1.5 text-xs" onClick={() => onAction('open')}><Pencil size={13} /> Edit</button>
        <button className="btn flex-1 px-2 py-1.5 text-xs bg-wb-green text-wb-crust hover:brightness-110 active:scale-95" onClick={() => onAction('play')}><Play size={13} fill="currentColor" /> Play</button>
      </div>
    </div>
  )
}
