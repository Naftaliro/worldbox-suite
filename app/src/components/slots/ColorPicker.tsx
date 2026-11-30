import { useEffect, useRef, useState } from 'react'
import type { GameColor } from '../../../electron/ipc/gameColors'

// Neutral stand-in when the game's color list couldn't be read
const FALLBACK = '#7f849c'

export function colorHex(colors: GameColor[] | null, id: number): string {
  return colors?.find(c => c.index === id)?.main ?? FALLBACK
}

/** A kingdom color swatch that opens the game's color list */
export default function ColorPicker({ value, colors, taken, onChange, label }: {
  value: number
  colors: GameColor[] | null
  /** color ids other kingdoms use */
  taken: Set<number>
  onChange: (id: number) => void
  label: string
}) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const close = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setOpen(false) }
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false) }
    window.addEventListener('mousedown', close)
    window.addEventListener('keydown', esc)
    return () => { window.removeEventListener('mousedown', close); window.removeEventListener('keydown', esc) }
  }, [open])

  return (
    <div className="relative" ref={ref}>
      <button
        onClick={() => setOpen(v => !v)}
        aria-label={`${label}: color ${value}`}
        aria-haspopup="dialog"
        aria-expanded={open}
        className="w-6 h-6 rounded border-2 border-wb-surface1 hover:border-wb-text"
        style={{ backgroundColor: colorHex(colors, value) }}
      />
      {open && (
        <div role="dialog" aria-label={`Pick a color for ${label}`} className="absolute left-0 top-full mt-1 z-30 bg-wb-mantle border border-wb-surface1 rounded-lg shadow-xl p-3 w-72">
          {colors ? (
            <>
              <div className="grid grid-cols-10 gap-1">
                {colors.map(c => (
                  <button
                    key={c.index}
                    onClick={() => { onChange(c.index); setOpen(false) }}
                    title={`${c.id} (${c.index})${taken.has(c.index) ? ' · used by another kingdom' : ''}`}
                    aria-label={`${c.id}${taken.has(c.index) ? ', used by another kingdom' : ''}`}
                    className={`w-6 h-6 rounded relative ${c.index === value ? 'ring-2 ring-wb-text' : ''}`}
                    style={{ backgroundColor: c.main }}
                  >
                    {taken.has(c.index) && c.index !== value && <span className="absolute inset-0 m-auto w-1.5 h-1.5 rounded-full bg-wb-crust/70" />}
                  </button>
                ))}
              </div>
              <p className="text-[11px] text-wb-overlay1 mt-2">Dotted colors are already used by another kingdom. Colors come from your WorldBox install.</p>
            </>
          ) : (
            <div className="space-y-2">
              <p className="text-xs text-wb-subtext0">The game's color list couldn't be read, so colors are shown by number.</p>
              <input type="number" min={0} max={999} defaultValue={value} className="input" onKeyDown={e => { if (e.key === 'Enter') { const n = Number((e.target as HTMLInputElement).value); if (Number.isInteger(n) && n >= 0) { onChange(n); setOpen(false) } } }} aria-label="Color number" />
            </div>
          )}
        </div>
      )}
    </div>
  )
}
