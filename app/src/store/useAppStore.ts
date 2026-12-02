import { create } from 'zustand'
import type { AppSettings } from '../../electron/ipc/appSettings'
import type { UpdaterState } from '../../electron/ipc/updateCore'
import type { GameStatus } from '../../electron/ipc/game'

export type View = 'home' | 'mods' | 'map' | 'slots' | 'coop' | 'diagnostics' | 'settings'

// A page with unsaved changes gets asked before the app moves away from it. It calls
// proceed() if the user says leave (see lib/leaveGuard.ts)
export type NavGuard = (proceed: () => void) => void

export const NAV_LIMIT = 50

interface AppState {
  view: View
  navBack: View[]
  navForward: View[]
  // go to a page (sidebar, buttons); the page you were on becomes "back"
  navigate: (view: View) => void
  // the mouse's back/forward buttons and alt+left/right
  goBack: () => void
  goForward: () => void
  resetNav: () => void
  navGuard: NavGuard | null
  setNavGuard: (guard: NavGuard | null) => void
  // something on the page that mustn't be left behind (a save still being written).
  // holdNav() returns the function that lets go
  navHolds: number
  holdNav: () => () => void

  settings: AppSettings | null
  setSettings: (settings: AppSettings) => void
  updater: UpdaterState
  setUpdater: (state: UpdaterState) => void
  game: GameStatus | null
  setGame: (game: GameStatus) => void
  setGameRunning: (running: boolean) => void

  isLoading: boolean
  loadingMessage: string
  setLoading: (message: string | null) => void
}

// Moves are checked with the page's guard first. A move held back by the guard happens
// later, when (if) the page says go
function guarded(move: () => void) {
  const guard = useAppStore.getState().navGuard
  if (guard) guard(move)
  else move()
}

export const useAppStore = create<AppState>((set, get) => ({
  view: 'home',
  navBack: [],
  navForward: [],
  navigate: (view) => {
    if (get().view === view) return
    guarded(() => set(s => ({
      view,
      navBack: [...s.navBack, s.view].slice(-NAV_LIMIT),
      navForward: [],
    })))
  },
  goBack: () => {
    const s = get()
    if (s.navHolds > 0 || s.isLoading || s.navBack.length === 0) return
    guarded(() => set(cur => {
      const back = [...cur.navBack]
      const to = back.pop()
      if (!to) return {}
      return { view: to, navBack: back, navForward: [...cur.navForward, cur.view].slice(-NAV_LIMIT) }
    }))
  },
  goForward: () => {
    const s = get()
    if (s.navHolds > 0 || s.isLoading || s.navForward.length === 0) return
    guarded(() => set(cur => {
      const fwd = [...cur.navForward]
      const to = fwd.pop()
      if (!to) return {}
      return { view: to, navForward: fwd, navBack: [...cur.navBack, cur.view].slice(-NAV_LIMIT) }
    }))
  },
  resetNav: () => set({ navBack: [], navForward: [] }),
  navGuard: null,
  setNavGuard: (guard) => set({ navGuard: guard }),
  navHolds: 0,
  holdNav: () => {
    set(s => ({ navHolds: s.navHolds + 1 }))
    let held = true
    return () => { if (held) { held = false; set(s => ({ navHolds: Math.max(0, s.navHolds - 1) })) } }
  },

  settings: null,
  setSettings: (settings) => set({ settings }),
  updater: { phase: 'idle' },
  setUpdater: (updater) => set({ updater }),
  game: null,
  setGame: (game) => set({ game }),
  setGameRunning: (running) => set(s => (s.game ? { game: { ...s.game, running } } : {})),

  isLoading: false,
  loadingMessage: '',
  setLoading: (message) => set({ isLoading: message !== null, loadingMessage: message ?? '' }),
}))
