import { create } from 'zustand'
import type { EditorTab } from '../components/slots/WorldEditor'

// Another page sending the player to Save Slots: open a slot's world editor on a tab, or show one
// autosave (Diagnostics does this after a freeze, so the crowded world can be thinned out).
// The Save Slots page reads it (and clears it with take()) when it opens.
// Diagnostics also sends the player here to check every world after one failed to load.
export type SlotsTarget = { slot: number; tab?: EditorTab } | { autosaveId: string } | { checkAll: true }

interface SlotsTargetState {
  target: SlotsTarget | null
  open: (t: SlotsTarget) => void
  take: () => SlotsTarget | null
}

export const useSlotsTarget = create<SlotsTargetState>((set, get) => ({
  target: null,
  open: target => set({ target }),
  take: () => {
    const t = get().target
    set({ target: null })
    return t
  },
}))
