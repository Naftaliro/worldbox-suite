import { useState } from 'react'
import { Download, X, ExternalLink, RefreshCw, CheckCircle, AlertCircle, RotateCw } from 'lucide-react'
import { useAppStore } from '../store/useAppStore'

// One strip under the title bar for everything about app updates. The state comes from the
// main process (electron/ipc/updateController.ts); this only shows it and passes on clicks
export default function UpdateBanner() {
  const state = useAppStore(s => s.updater)
  const [dismissedFor, setDismissedFor] = useState<string | null>(null)
  const [showNotes, setShowNotes] = useState(false)
  const [restartError, setRestartError] = useState('')

  const { phase, plan } = state
  const key = `${phase}:${plan?.latestVersion ?? ''}`
  if (phase === 'idle' || phase === 'checking' || dismissedFor === key) return null
  // "up to date" only when the user asked (a check nobody asked for that fails never gets
  // here, the controller goes back to idle; a failed download does, so it can be retried)
  if (phase === 'uptodate' && !state.manual) return null

  const openPage = () => window.electronAPI.updater.openReleasePage(plan?.releaseUrl)
  const dismiss = () => setDismissedFor(key)

  if (phase === 'uptodate') {
    return (
      <Strip tone="green">
        <CheckCircle size={13} />
        <span className="flex-1">WorldBox Studio is up to date (v{plan?.currentVersion})</span>
        <Close onClick={dismiss} />
      </Strip>
    )
  }

  if (phase === 'error') {
    return (
      <Strip tone="red">
        <AlertCircle size={13} className="flex-shrink-0" />
        <span className="flex-1 min-w-0 truncate" title={state.message}>{state.message || 'The update failed.'}</span>
        <button onClick={() => void window.electronAPI.updater.check()} className="btn-ghost text-xs py-1 px-2"><RefreshCw size={12} /> Try again</button>
        <button onClick={openPage} className="btn-outline text-xs py-1 px-2"><ExternalLink size={12} /> Download from GitHub</button>
        <Close onClick={dismiss} />
      </Strip>
    )
  }

  if (phase === 'downloading') {
    return (
      <div className="px-4 py-2 bg-wb-mantle border-b border-wb-surface0 flex-shrink-0">
        <div className="flex items-center gap-3 mb-1.5 text-sm">
          <RefreshCw size={12} className="text-wb-mauve animate-spin flex-shrink-0" />
          <span className="text-wb-text">{state.stage || 'Downloading the update...'} v{plan?.latestVersion}</span>
          <span className="text-xs text-wb-overlay1 ml-auto">{state.pct ?? 0}%</span>
        </div>
        <div className="w-full bg-wb-surface0 rounded-full h-1.5" role="progressbar" aria-valuenow={state.pct ?? 0} aria-valuemin={0} aria-valuemax={100}>
          <div className="bg-wb-mauve h-1.5 rounded-full transition-all duration-300" style={{ width: `${state.pct ?? 0}%` }} />
        </div>
      </div>
    )
  }

  if (phase === 'ready') {
    const restart = async () => {
      setRestartError('')
      const res = await window.electronAPI.updater.restart()
      if (!res.success) setRestartError(res.message || "The update couldn't be put in place.")
    }
    return (
      <Strip tone="mauve">
        <CheckCircle size={13} className="text-wb-green flex-shrink-0" />
        <span className="flex-1 text-wb-text">
          Version {plan?.latestVersion} is ready. It goes in next time you close the app, or now:
          {restartError && <span className="text-wb-red ml-2">{restartError}</span>}
        </span>
        <button onClick={restart} className="btn-primary text-xs py-1 px-3"><RotateCw size={12} /> Restart to update</button>
      </Strip>
    )
  }

  // available: the copies that update by themselves are already downloading; this is the
  // portable zip (manual), auto-update turned off, or a platform that updates from the release page
  const manual = plan?.method === 'manual'
  return (
    <div className="border-b border-wb-surface0 bg-wb-mantle flex-shrink-0">
      <div className="flex items-center gap-3 px-4 py-2">
        <div className="w-2 h-2 rounded-full bg-wb-mauve animate-pulse flex-shrink-0" />
        <div className="flex-1 min-w-0 text-sm">
          <span className="text-wb-text font-medium">Update available: v{plan?.latestVersion}</span>
          <span className="text-xs text-wb-overlay1 ml-2">(you have v{plan?.currentVersion})</span>
          {plan?.releaseNotes && (
            <button onClick={() => setShowNotes(n => !n)} className="text-xs text-wb-mauve ml-2 hover:underline">
              {showNotes ? 'Hide notes' : "What's new?"}
            </button>
          )}
        </div>
        {manual ? (
          <button onClick={openPage} className="btn-primary text-xs py-1 px-3"><Download size={12} /> Download</button>
        ) : (
          <>
            <button onClick={openPage} className="btn-ghost text-xs py-1 px-2"><ExternalLink size={12} /> GitHub</button>
            <button onClick={() => void window.electronAPI.updater.download()} className="btn-primary text-xs py-1 px-3">
              <Download size={12} /> Update{plan?.asset?.size ? ` (${Math.round(plan.asset.size / 1024 / 1024)} MB)` : ''}
            </button>
          </>
        )}
        <Close onClick={dismiss} />
      </div>
      {showNotes && plan?.releaseNotes && (
        <div className="px-4 pb-3 max-h-40 overflow-y-auto">
          <pre className="text-xs text-wb-subtext0 whitespace-pre-wrap font-sans leading-relaxed selectable">
            {plan.releaseNotes.slice(0, 2000)}{plan.releaseNotes.length > 2000 ? '\n...' : ''}
          </pre>
        </div>
      )}
    </div>
  )
}

function Strip({ tone, children }: { tone: 'green' | 'red' | 'mauve'; children: React.ReactNode }) {
  const cls = tone === 'green' ? 'bg-wb-green/10 border-wb-green/20 text-wb-green'
    : tone === 'red' ? 'bg-wb-red/10 border-wb-red/20 text-wb-red'
    : 'bg-wb-mantle border-wb-surface0 text-wb-subtext0'
  return <div className={`flex items-center gap-2 px-4 py-1.5 border-b text-xs flex-shrink-0 ${cls}`} role="status">{children}</div>
}

function Close({ onClick }: { onClick: () => void }) {
  return <button onClick={onClick} className="btn-ghost p-1" title="Dismiss" aria-label="Dismiss"><X size={13} /></button>
}
