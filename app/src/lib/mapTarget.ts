import { create } from 'zustand'

// "Open in Map Editor" from another page: which save slot the Map Editor should load next.
// The Map Editor reads it (and clears it with take()) when it opens.
interface MapTargetState {
  slot: number | null
  open: (slot: number) => void
  take: () => number | null
}

export const useMapTarget = create<MapTargetState>((set, get) => ({
  slot: null,
  open: slot => set({ slot }),
  take: () => {
    const slot = get().slot
    set({ slot: null })
    return slot
  },
}))
