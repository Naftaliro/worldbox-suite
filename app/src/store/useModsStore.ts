import { create } from 'zustand'
import type { ModsStatusReply, ModListReply } from '../../electron/preload'
import type { AutoUpdateResult } from '../../electron/ipc/modsCore'

// What the Home, Mods and Diagnostics pages share about the game's mods. The main process
// pushes "busy" and "changed"; the pages call refresh() after they change something.
interface ModsState {
  status: ModsStatusReply | null
  list: ModListReply
  busy: string | null
  autoUpdated: AutoUpdateResult | null
  loadingStatus: boolean
  refreshStatus: (opts?: { refresh?: boolean; checkOnline?: boolean }) => Promise<void>
  refreshList: () => Promise<void>
  setBusy: (label: string | null) => void
  setAutoUpdated: (res: AutoUpdateResult | null) => void
}

export const useModsStore = create<ModsState>((set) => ({
  status: null,
  list: null,
  busy: null,
  autoUpdated: null,
  loadingStatus: false,
  refreshStatus: async (opts) => {
    set({ loadingStatus: true })
    try {
      const status = await window.electronAPI.mods.status(opts)
      set({ status, busy: status.busy })
    } finally {
      set({ loadingStatus: false })
    }
  },
  refreshList: async () => {
    set({ list: await window.electronAPI.mods.list() })
  },
  setBusy: (busy) => set({ busy }),
  setAutoUpdated: (autoUpdated) => set({ autoUpdated }),
}))

// "EnableCustomMapSizes" -> "Enable custom map sizes", "HDZoomLevel" -> "HD zoom level"
export function humanize(name: string): string {
  const words = name
    .replace(/_/g, ' ')
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2')
    .trim()
    .split(/\s+/)
  return words.map((w, i) => (i === 0 ? w[0].toUpperCase() + w.slice(1) : /^[A-Z0-9]{2,}$/.test(w) ? w : w.toLowerCase())).join(' ')
}
