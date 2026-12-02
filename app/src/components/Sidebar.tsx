import { Home, Puzzle, Map, Save, Users, Activity, Settings, Play, Loader2 } from 'lucide-react'
import { useState } from 'react'
import { useAppStore, type View } from '../store/useAppStore'

const NAV: { view: View; label: string; icon: React.ReactNode }[] = [
  { view: 'home', label: 'Home', icon: <Home size={16} /> },
  { view: 'mods', label: 'Mods', icon: <Puzzle size={16} /> },
  { view: 'map', label: 'Map Editor', icon: <Map size={16} /> },
  { view: 'slots', label: 'Save Slots', icon: <Save size={16} /> },
  { view: 'coop', label: 'Co-op', icon: <Users size={16} /> },
  { view: 'diagnostics', label: 'Diagnostics', icon: <Activity size={16} /> },
]

export default function Sidebar() {
  const view = useAppStore(s => s.view)
  const navigate = useAppStore(s => s.navigate)

  return (
    <nav className="w-56 bg-wb-mantle border-r border-wb-surface0 flex flex-col flex-shrink-0" aria-label="Pages">
      <div className="p-3 space-y-0.5">
        {NAV.map(item => (
          <NavItem key={item.view} {...item} active={view === item.view} onClick={() => navigate(item.view)} />
        ))}
      </div>
      <div className="flex-1" />
      <div className="p-3 border-t border-wb-surface0 space-y-2">
        <PlayButton />
        <NavItem view="settings" label="Settings" icon={<Settings size={16} />} active={view === 'settings'} onClick={() => navigate('settings')} />
      </div>
    </nav>
  )
}

function NavItem({ label, icon, active, onClick }: { view: View; label: string; icon: React.ReactNode; active: boolean; onClick: () => void }) {
  return (
    <button
      onClick={onClick}
      aria-current={active ? 'page' : undefined}
      className={`w-full flex items-center gap-2.5 px-2.5 py-2 rounded-md text-sm transition-colors ${
        active ? 'bg-wb-mauve/15 text-wb-mauve' : 'text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0'
      }`}
    >
      {icon}
      <span className="flex-1 text-left">{label}</span>
    </button>
  )
}

// Always there at the bottom of the sidebar: start WorldBox, or see that it's running
export function PlayButton({ large = false }: { large?: boolean }) {
  const running = useAppStore(s => s.game?.running ?? false)
  const [starting, setStarting] = useState(false)
  const [error, setError] = useState('')

  const play = async () => {
    setError('')
    setStarting(true)
    try {
      const res = await window.electronAPI.game.launch()
      if (!res.success) setError(res.message || "WorldBox didn't start.")
    } finally {
      // Steam takes a few seconds to bring the game up; the running check catches up
      setTimeout(() => setStarting(false), 4000)
    }
  }

  return (
    <div>
      <button
        onClick={play}
        disabled={running || starting}
        className={`${large ? 'btn-play' : 'btn bg-wb-green text-wb-crust hover:brightness-110 active:scale-95'} w-full`}
      >
        {starting ? <Loader2 size={large ? 18 : 15} className="animate-spin" /> : <Play size={large ? 18 : 15} fill="currentColor" />}
        {running ? 'WorldBox is running' : starting ? 'Starting...' : 'Play WorldBox'}
      </button>
      {error && <p className="text-xs text-wb-red mt-1.5" role="alert">{error}</p>}
    </div>
  )
}
