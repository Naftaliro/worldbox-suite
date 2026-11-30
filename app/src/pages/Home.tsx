import { useState } from 'react'
import { Puzzle, Map, Save, FolderSearch, CheckCircle2, AlertTriangle, ChevronRight } from 'lucide-react'
import { useAppStore, type View } from '../store/useAppStore'
import { PlayButton } from '../components/Sidebar'
import LegacyCard from '../components/LegacyCard'
import ModsStatusCards from '../components/ModsStatusCards'
import SetupCard, { ExperimentalNotice } from '../components/SetupCard'
import { useModsStore } from '../store/useModsStore'
import appIcon from '../../build/icon.png'

export default function Home() {
  const game = useAppStore(s => s.game)
  const setGame = useAppStore(s => s.setGame)
  const navigate = useAppStore(s => s.navigate)
  const [pickError, setPickError] = useState('')
  const refreshMods = useModsStore(s => s.refreshStatus)
  const autoUpdated = useModsStore(s => s.autoUpdated)
  const setAutoUpdated = useModsStore(s => s.setAutoUpdated)

  const pick = async () => {
    setPickError('')
    const res = await window.electronAPI.game.pickFolder()
    if (res.success) {
      setGame(await window.electronAPI.game.status())
      await refreshMods({ refresh: true })
    }
    else if (res.message) setPickError(res.message)
  }

  return (
    <div className="page">
      <div className="max-w-4xl space-y-6">
        <section className="card p-6 flex items-center gap-6 bg-gradient-to-br from-wb-mantle to-wb-crust">
          <img src={appIcon} alt="" className="w-20 h-20 pixelated flex-shrink-0" draggable={false} />
          <div className="flex-1 min-w-0">
            <h1 className="text-2xl font-semibold text-wb-text">WorldBox Studio</h1>
            <p className="text-sm text-wb-subtext0 mt-1">Mods, maps and save slots for WorldBox, in one place.</p>
            <div className="mt-3 flex items-center gap-2 text-sm">
              {game?.gameDir ? (
                <>
                  <CheckCircle2 size={15} className="text-wb-green flex-shrink-0" />
                  <span className="text-wb-subtext0 truncate" title={game.gameDir}>WorldBox found: <span className="font-mono text-xs text-wb-subtext1">{game.gameDir}</span></span>
                </>
              ) : (
                <>
                  <AlertTriangle size={15} className="text-wb-yellow flex-shrink-0" />
                  <span className="text-wb-subtext0">WorldBox wasn't found. Play still works through Steam.</span>
                  <button onClick={pick} className="btn-ghost text-xs py-1 px-2"><FolderSearch size={13} /> Pick folder</button>
                </>
              )}
            </div>
            {pickError && <p className="text-xs text-wb-red mt-1" role="alert">{pickError}</p>}
          </div>
          <div className="w-56 flex-shrink-0">
            <PlayButton large />
          </div>
        </section>

        <SetupCard />
        <ExperimentalNotice />
        {autoUpdated && (autoUpdated.updated.length > 0 || autoUpdated.installed.length > 0 || autoUpdated.failed.length > 0) && (
          <div className={`card px-4 py-3 text-sm flex items-center gap-3 ${autoUpdated.failed.length ? 'border-wb-yellow/30' : 'border-wb-green/30'}`} role="status">
            <CheckCircle2 size={16} className={autoUpdated.failed.length ? 'text-wb-yellow' : 'text-wb-green'} />
            <span className="flex-1 text-wb-subtext0">
              {autoUpdated.updated.length + autoUpdated.installed.length > 0 && <>The WorldBox Suite mods were updated to this version of the app ({[...autoUpdated.updated, ...autoUpdated.installed].join(', ')}). </>}
              {autoUpdated.failed.length > 0 && <>Couldn't update {autoUpdated.failed.map(f => f.folder).join(', ')}: {autoUpdated.failed[0].message}</>}
            </span>
            <button onClick={() => setAutoUpdated(null)} className="btn-ghost text-xs py-1">OK</button>
          </div>
        )}
        <ModsStatusCards />

        <LegacyCard />

        <section className="grid grid-cols-3 gap-4">
          <Shortcut view="mods" icon={<Puzzle size={18} />} title="Mods" text="The WorldBox Suite pack, ModernAge and your other NeoModLoader mods." onGo={navigate} />
          <Shortcut view="map" icon={<Map size={18} />} title="Map Editor" text="Paint terrain, stitch continents together and start from templates." onGo={navigate} />
          <Shortcut view="slots" icon={<Save size={18} />} title="Save Slots" text="Your 30 save slots: previews, copies, backups and edits." onGo={navigate} />
        </section>
      </div>
    </div>
  )
}

function Shortcut({ view, icon, title, text, onGo }: { view: View; icon: React.ReactNode; title: string; text: string; onGo: (v: View) => void }) {
  return (
    <button onClick={() => onGo(view)} className="card p-4 text-left hover:border-wb-mauve/50 hover:bg-wb-surface0/40 transition-colors group">
      <div className="flex items-center gap-2 text-wb-mauve mb-2">
        {icon}
        <span className="font-semibold text-wb-text">{title}</span>
        <ChevronRight size={15} className="ml-auto text-wb-overlay0 group-hover:text-wb-mauve transition-colors" />
      </div>
      <p className="text-xs text-wb-subtext0">{text}</p>
    </button>
  )
}
