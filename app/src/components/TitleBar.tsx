import { useEffect, useState } from 'react'
import { Minus, Square, Copy, X, RefreshCw } from 'lucide-react'
import { useAppStore } from '../store/useAppStore'
import appIcon from '../../build/icon.png'

const isMac = navigator.userAgent.includes('Mac OS X')

export default function TitleBar() {
  const [version, setVersion] = useState('')
  const [maximized, setMaximized] = useState(false)
  const phase = useAppStore(s => s.updater.phase)

  useEffect(() => {
    window.electronAPI.updater.getVersion().then(({ version: v }) => setVersion(v)).catch(() => setVersion(''))
    window.electronAPI.window.isMaximized().then(setMaximized).catch(() => undefined)
    return window.electronAPI.window.onMaximized(setMaximized)
  }, [])

  const checking = phase === 'checking'

  return (
    <div className={`flex items-center justify-between h-10 bg-wb-crust border-b border-wb-surface0 drag-region flex-shrink-0 ${isMac ? 'pl-20 pr-3' : 'pl-3'}`}>
      <div className="flex items-center gap-2">
        <img src={appIcon} alt="" className="w-5 h-5 pixelated" draggable={false} />
        <span className="text-sm font-semibold text-wb-text">WorldBox Studio</span>
        {version && <span className="text-xs text-wb-overlay0">v{version}</span>}
      </div>

      {/* only the button opts out of dragging, the rest of this stretch moves the window */}
      <div className="flex-1 flex justify-center">
        <button
          onClick={() => void window.electronAPI.updater.check()}
          disabled={checking || phase === 'downloading'}
          className="no-drag flex items-center gap-1.5 text-xs text-wb-overlay1 hover:text-wb-text transition-colors px-2 py-1 rounded hover:bg-wb-surface0 disabled:opacity-50"
          title="Check for updates"
        >
          <RefreshCw size={11} className={checking ? 'animate-spin' : ''} />
          Check for updates
        </button>
      </div>

      {!isMac && (
        <div className="flex items-center no-drag">
          <button onClick={() => window.electronAPI.window.minimize()} className="w-11 h-10 flex items-center justify-center text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0 transition-colors" title="Minimize" aria-label="Minimize">
            <Minus size={14} />
          </button>
          <button onClick={() => window.electronAPI.window.maximize()} className="w-11 h-10 flex items-center justify-center text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0 transition-colors" title={maximized ? 'Restore' : 'Maximize'} aria-label={maximized ? 'Restore' : 'Maximize'}>
            {maximized ? <Copy size={12} className="rotate-180" /> : <Square size={12} />}
          </button>
          <button onClick={() => window.electronAPI.window.close()} className="w-11 h-10 flex items-center justify-center text-wb-subtext0 hover:text-wb-crust hover:bg-wb-red transition-colors" title="Close" aria-label="Close">
            <X size={14} />
          </button>
        </div>
      )}
    </div>
  )
}
