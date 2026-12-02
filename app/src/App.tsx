import { useEffect, useState } from 'react'
import { useAppStore } from './store/useAppStore'
import { useModsStore } from './store/useModsStore'
import TitleBar from './components/TitleBar'
import Sidebar from './components/Sidebar'
import UpdateBanner from './components/UpdateBanner'
import LoadingOverlay from './components/LoadingOverlay'
import ErrorBoundary from './components/ErrorBoundary'
import Home from './pages/Home'
import Mods from './pages/Mods'
import MapEditor from './pages/MapEditor'
import SaveSlots from './pages/SaveSlots'
import Coop from './pages/Coop'
import Diagnostics from './pages/Diagnostics'
import Settings from './pages/Settings'

export default function App() {
  const view = useAppStore(s => s.view)
  const [ready, setReady] = useState(false)

  useEffect(() => {
    const api = window.electronAPI
    const st = useAppStore.getState()
    Promise.all([api.settings.get(), api.game.status(), api.updater.state()]).then(([settings, game, updater]) => {
      st.setSettings(settings)
      st.setGame(game)
      st.setUpdater(updater)
      setReady(true)
    }).catch(() => setReady(true))
    // mods status asks GitHub about NeoModLoader, so it isn't waited for
    // and it's what finds the game through Steam, so the game status is read again after it
    void useModsStore.getState().refreshStatus()
      .then(() => api.game.status()).then(g => useAppStore.getState().setGame(g))
      .catch(() => undefined)
    const mods = useModsStore.getState
    const unsubs = [
      api.updater.onState(s => useAppStore.getState().setUpdater(s)),
      api.game.onRunning(r => {
        useAppStore.getState().setGameRunning(r)
        // a game session writes a new Player.log (Experimental Mode, mod health)
        if (!r) setTimeout(() => void mods().refreshStatus({ checkOnline: false }), 2000)
      }),
      api.mods.onBusy(label => mods().setBusy(label)),
      api.mods.onAutoUpdated(res => {
        mods().setAutoUpdated(res)
        void mods().refreshStatus({ checkOnline: false })
        void mods().refreshList()
      }),
    ]
    return () => unsubs.forEach(fn => fn())
  }, [])

  // the back/forward buttons on the side of a mouse, and alt+left/right, move through the
  // pages you've been on
  useEffect(() => {
    const onMouse = (e: MouseEvent) => {
      if (e.button !== 3 && e.button !== 4) return
      // stop Chromium doing its own back/forward on top of ours
      e.preventDefault()
      if (e.type !== 'mouseup') return
      const { goBack, goForward } = useAppStore.getState()
      if (e.button === 3) goBack()
      else goForward()
    }
    const onKey = (e: KeyboardEvent) => {
      if (!e.altKey || e.ctrlKey || e.shiftKey || e.metaKey || e.defaultPrevented) return
      if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return
      e.preventDefault()
      const { goBack, goForward } = useAppStore.getState()
      if (e.key === 'ArrowLeft') goBack()
      else goForward()
    }
    window.addEventListener('mousedown', onMouse)
    window.addEventListener('mouseup', onMouse)
    window.addEventListener('keydown', onKey)
    return () => {
      window.removeEventListener('mousedown', onMouse)
      window.removeEventListener('mouseup', onMouse)
      window.removeEventListener('keydown', onKey)
    }
  }, [])

  const page = () => {
    switch (view) {
      case 'mods': return <Mods />
      case 'map': return <MapEditor />
      case 'slots': return <SaveSlots />
      case 'coop': return <Coop />
      case 'diagnostics': return <Diagnostics />
      case 'settings': return <Settings />
      default: return <Home />
    }
  }

  return (
    <div className="flex flex-col h-full bg-wb-base text-wb-text">
      <TitleBar />
      <UpdateBanner />
      <div className="flex flex-1 overflow-hidden">
        <Sidebar />
        <main className="flex-1 overflow-hidden">
          <ErrorBoundary key={view}>{ready ? page() : null}</ErrorBoundary>
        </main>
      </div>
      <LoadingOverlay />
    </div>
  )
}
