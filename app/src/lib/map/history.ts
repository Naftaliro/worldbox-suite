// Undo/redo for the Map Editor: a list of tile changes, capped so a long session of
// map-wide fills can't eat all the memory.

import type { TileChange } from '../../../shared/wbox/edit'

export const MAX_STEPS = 200
/** Cells kept across all steps (each costs 8 bytes): ~64 MB */
export const MAX_CELLS = 8_000_000

export class History {
  private past: TileChange[] = []
  private future: TileChange[] = []
  private cells = 0
  /** Undo steps since the last save; null when the saved state was dropped from history */
  private sinceSave: number | null = 0

  constructor(private maxSteps = MAX_STEPS, private maxCells = MAX_CELLS) {}

  push(c: TileChange): void {
    if (!c.indices.length) return
    this.past.push(c)
    this.cells += c.indices.length
    // redo is gone after a new edit; if the saved state was in it, it can't be reached any more
    if (this.sinceSave !== null && this.sinceSave < 0) this.sinceSave = null
    else if (this.sinceSave !== null) this.sinceSave++
    for (const f of this.future) this.cells -= f.indices.length
    this.future = []
    while (this.past.length > 1 && (this.past.length > this.maxSteps || this.cells > this.maxCells)) {
      const dropped = this.past.shift()!
      this.cells -= dropped.indices.length
      // the saved state was before the dropped step: undo can't get back to it now
      if (this.sinceSave !== null && this.sinceSave > this.past.length) this.sinceSave = null
    }
  }

  /** The change to revert, or null */
  undo(): TileChange | null {
    const c = this.past.pop()
    if (!c) return null
    this.future.push(c)
    if (this.sinceSave !== null) this.sinceSave--
    return c
  }

  /** The change to apply again, or null */
  redo(): TileChange | null {
    const c = this.future.pop()
    if (!c) return null
    this.past.push(c)
    if (this.sinceSave !== null) this.sinceSave++
    return c
  }

  get canUndo(): boolean { return this.past.length > 0 }
  get canRedo(): boolean { return this.future.length > 0 }
  get steps(): number { return this.past.length }

  /** The grid matches what was last saved (or opened) */
  get clean(): boolean { return this.sinceSave === 0 }

  markSaved(): void { this.sinceSave = 0 }

  clear(): void {
    this.past = []
    this.future = []
    this.cells = 0
    this.sinceSave = 0
  }
}
