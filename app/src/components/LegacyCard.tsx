import { useEffect, useState } from 'react'
import { History, Check } from 'lucide-react'
import ConfirmDialog from './ConfirmDialog'
import { useAppStore } from '../store/useAppStore'

type Preview = Awaited<ReturnType<typeof window.electronAPI.legacy.detect>>

// The old WorldBox Suite install (WorldBox Studio.bat and its 4-hourly updater): offer to
// clean it up. Nothing happens until the user presses the button and confirms.
// always: show it even after it was dismissed (the Settings page)
export default function LegacyCard({ always = false }: { always?: boolean }) {
  const [preview, setPreview] = useState<Preview>(null)
  const [removeCode, setRemoveCode] = useState(true)
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<{ done: string[]; failed: string[] } | null>(null)
  const setSettings = useAppStore(s => s.setSettings)

  useEffect(() => {
    window.electronAPI.legacy.detect(removeCode).then(setPreview).catch(() => setPreview(null))
  }, [removeCode])

  if (result) {
    return (
      <div className="card p-5">
        <div className="flex items-center gap-2 mb-2 text-wb-green"><Check size={16} /><h3 className="font-semibold">Old version cleaned up</h3></div>
        <ul className="text-xs text-wb-subtext0 space-y-1">{result.done.map(d => <li key={d}>{d}</li>)}</ul>
        {result.failed.length > 0 && <ul className="text-xs text-wb-red space-y-1 mt-2">{result.failed.map(d => <li key={d}>{d}</li>)}</ul>}
      </div>
    )
  }
  if (!preview || preview.steps.length === 0) {
    return always ? <p className="text-sm text-wb-overlay1">No old WorldBox Suite install found on this PC.</p> : null
  }
  if (!always && preview.handled) return null

  const cleanup = async () => {
    setBusy(true)
    try {
      const res = await window.electronAPI.legacy.cleanup(removeCode)
      setResult({ done: res.done || [], failed: res.failed || (res.message ? [res.message] : []) })
      setSettings(await window.electronAPI.settings.get())
    } finally {
      setBusy(false)
      setConfirming(false)
    }
  }
  const dismiss = async () => {
    await window.electronAPI.legacy.dismiss()
    setSettings(await window.electronAPI.settings.get())
    setPreview(p => (p ? { ...p, handled: 'dismissed' } : p))
  }

  return (
    <div className="card p-5 border-wb-yellow/30">
      <div className="flex items-start gap-3">
        <div className="w-9 h-9 rounded-lg bg-wb-yellow/15 text-wb-yellow flex items-center justify-center flex-shrink-0"><History size={18} /></div>
        <div className="flex-1 min-w-0">
          <h3 className="font-semibold text-wb-text">The old WorldBox Suite is still installed</h3>
          <p className="text-sm text-wb-subtext0 mt-1">
            This app replaces it and updates itself. The old one still has its own background updater and shortcuts.
            {preview.finding.config && Object.keys(preview.finding.config.profiles).length > 0 && ' Your mod profiles from it come along.'}
          </p>
          <ul className="text-xs text-wb-overlay1 mt-3 space-y-1">
            {preview.steps.filter(s => !s.startsWith('Delete the old program files')).map(s => <li key={s}>• {s}</li>)}
          </ul>
          {preview.finding.codeEntries.length > 0 && (
            <label className="flex items-center gap-2 mt-3 text-sm text-wb-subtext0 cursor-pointer">
              <input type="checkbox" checked={removeCode} onChange={e => setRemoveCode(e.target.checked)} className="accent-wb-mauve" />
              Also delete the old program files (worlds you made with it in <span className="font-mono text-xs">local</span> are kept)
            </label>
          )}
          <div className="flex gap-2 mt-4">
            <button onClick={() => setConfirming(true)} className="btn-primary">Clean up old version</button>
            {!preview.handled && <button onClick={dismiss} className="btn-ghost">Not now</button>}
          </div>
        </div>
      </div>
      <ConfirmDialog
        isOpen={confirming}
        title="Clean up the old WorldBox Suite?"
        message={<ul className="space-y-1 mt-1">{preview.steps.map(s => <li key={s}>• {s}</li>)}</ul>}
        confirmLabel={busy ? 'Cleaning up...' : 'Clean up'}
        busy={busy}
        onConfirm={cleanup}
        onCancel={() => setConfirming(false)}
      />
    </div>
  )
}
