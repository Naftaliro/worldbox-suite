// Kingdom colors for the Map Editor's border overlay: the game's own color library, read from
// the player's install by the Save Slots side (slots:colors). Until (or unless) that works,
// the overlay keeps the editor's stand-in palette.

import type { KingdomInfo } from '../../../electron/ipc/mapEditorTypes'

type GameColorLite = { index: number; main: string }

let memo: Promise<GameColorLite[] | null> | null = null

export function loadGameColors(): Promise<GameColorLite[] | null> {
  memo ??= window.electronAPI.slots.colors()
    .then(r => (r.success ? r.colors : null))
    .catch(() => null)
    .then(c => {
      if (!c) memo = null // try again next time (the game folder may be found later)
      return c
    })
  return memo
}

/** Kingdoms with the game's color for their color_id, or null when nothing changes */
export function recolorKingdoms(kingdoms: KingdomInfo[], colors: GameColorLite[]): KingdomInfo[] | null {
  const byIndex = new Map(colors.map(c => [c.index, parseInt(c.main.slice(1), 16)]))
  let changed = false
  const out = kingdoms.map(k => {
    const c = byIndex.get(k.colorId)
    if (c === undefined || Number.isNaN(c) || c === k.color) return k
    changed = true
    return { ...k, color: c }
  })
  return changed ? out : null
}
