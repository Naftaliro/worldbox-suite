import { useEffect, useState } from 'react'
import { Wand2, Loader2, CheckCircle2, MinusCircle, XCircle, FlaskConical, Settings2, RotateCw } from 'lucide-react'
import { useModsStore } from '../store/useModsStore'
import { useAppStore } from '../store/useAppStore'
import { useNavHold } from '../lib/leaveGuard'
import type { SetupResult } from '../../electron/ipc/modsCore'

// One button that gets everything ready: NeoModLoader, the suite mods, old Mods_Disabled
// folders moved back, the in-game updater handed over to the app. Then the one thing the app
// can't do itself: Experimental Mode in WorldBox's own settings.
export default function SetupCard({ force = false }: { force?: boolean }) {
  const reply = useModsStore(s => s.status)
  const refreshStatus = useModsStore(s => s.refreshStatus)
  const running = useAppStore(s => s.game?.running ?? false)
  const [busy, setBusy] = useState(false)
  const [progress, setProgress] = useState('')
  const [result, setResult] = useState<SetupResult | null>(null)
  useNavHold(busy)

  useEffect(() => window.electronAPI.mods.onProgress(setProgress), [])

  const status = reply?.status
  if (!reply?.game || !status) return null
  if (!force && !status.needsSetup && !result) return null

  const run = async () => {
    setBusy(true)
    setResult(null)
    setProgress('Starting...')
    try {
      const res = await window.electronAPI.mods.setup()
      setResult(res)
      await refreshStatus({ refresh: true })
    } finally {
      setBusy(false)
    }
  }

  const install: string[] = []
  if (!status.nml.installed) install.push('NeoModLoader (the mod loader)')
  if (status.missingCore) install.push(status.missingCore === status.coreTotal ? 'the WorldBox Suite mods' : `${status.missingCore} WorldBox Suite mod${status.missingCore > 1 ? 's' : ''}`)
  const missing: string[] = install.length ? [`installs ${joinNice(install)}`] : []
  if (status.legacyDisabled.length) missing.push(`tidies up mods the old Studio switched off (${status.legacyDisabled.join(', ')}), keeping them off`)

  return (
    <section className="card p-6 border-wb-mauve/40 bg-gradient-to-br from-wb-mantle to-wb-base">
      <div className="flex items-start gap-4">
        <div className="w-11 h-11 rounded-xl bg-wb-mauve/15 text-wb-mauve flex items-center justify-center flex-shrink-0"><Wand2 size={20} /></div>
        <div className="flex-1 min-w-0">
          {!result ? (
            <>
              <h2 className="text-base font-semibold text-wb-text">{status.needsSetup ? 'Get WorldBox ready for mods' : 'Check the mod setup'}</h2>
              <p className="text-sm text-wb-subtext0 mt-1">
                {missing.length
                  ? <>One click {joinNice(missing)}. Your saves and mod settings stay as they are.</>
                  : 'Everything looks installed. Running setup again re-checks NeoModLoader and repairs the suite mods.'}
              </p>
              {running && <p className="text-sm text-wb-yellow mt-2">Close WorldBox first: mods can't be changed while it's running.</p>}
              <div className="mt-4 flex items-center gap-3">
                <button onClick={run} disabled={busy || running} className="btn-primary px-5 py-2.5">
                  {busy ? <Loader2 size={16} className="animate-spin" /> : <Wand2 size={16} />}
                  {busy ? 'Setting up...' : 'Set up everything'}
                </button>
                {busy && <span className="text-sm text-wb-subtext0" aria-live="polite">{progress}</span>}
              </div>
            </>
          ) : (
            <>
              <h2 className="text-base font-semibold text-wb-text">{result.success ? 'All set' : 'Almost there'}</h2>
              {result.message && <p className="text-sm text-wb-yellow mt-1">{result.message}</p>}
              <ul className="mt-3 space-y-2">
                {result.steps.map(s => (
                  <li key={s.id} className="flex items-start gap-2 text-sm">
                    {s.status === 'done' ? <CheckCircle2 size={16} className="text-wb-green mt-0.5 flex-shrink-0" />
                      : s.status === 'skipped' ? <MinusCircle size={16} className="text-wb-overlay1 mt-0.5 flex-shrink-0" />
                        : <XCircle size={16} className="text-wb-red mt-0.5 flex-shrink-0" />}
                    <span><span className="text-wb-text">{s.label}</span>{s.detail && <span className="text-wb-subtext0"> · {s.detail}</span>}</span>
                  </li>
                ))}
              </ul>
              {!result.success && (
                <button onClick={run} disabled={busy || running} className="btn-outline mt-4"><RotateCw size={14} /> Try again</button>
              )}
              {result.success && status.experimental !== 'on' && <ExperimentalSteps />}
            </>
          )}
        </div>
      </div>
    </section>
  )
}

function joinNice(items: string[]): string {
  if (items.length <= 1) return items.join('')
  return `${items.slice(0, -1).join(', ')} and ${items[items.length - 1]}`
}

// The one-time "turn on Experimental Mode" instructions
export function ExperimentalSteps({ compact = false }: { compact?: boolean }) {
  return (
    <div className={`${compact ? '' : 'mt-5'} rounded-lg border border-wb-peach/30 bg-wb-peach/10 p-4`}>
      <div className="flex items-center gap-2 text-wb-peach font-semibold text-sm"><FlaskConical size={16} /> Last step, inside WorldBox (only once)</div>
      <ol className="mt-2 space-y-1.5 text-sm text-wb-subtext1 list-decimal list-inside">
        <li>Press <span className="font-semibold text-wb-text">Play WorldBox</span>.</li>
        <li>Open the game's <span className="inline-flex items-center gap-1 font-semibold text-wb-text"><Settings2 size={13} /> Settings</span> and switch on <span className="font-semibold text-wb-text">Experimental Mode</span>.</li>
        <li>Quit WorldBox and start it again. The mods load from then on.</li>
      </ol>
      <p className="text-xs text-wb-overlay1 mt-2">The app can't flip this switch for you: WorldBox keeps it in its own locked settings file. Once it's on, it stays on.</p>
    </div>
  )
}

// Home: Experimental Mode looks off, or setup just finished and the note wasn't read yet
export function ExperimentalNotice() {
  const reply = useModsStore(s => s.status)
  const settings = useAppStore(s => s.settings)
  const setSettings = useAppStore(s => s.setSettings)
  const status = reply?.status
  if (!status || !status.nml.installed || status.needsSetup) return null
  const off = status.experimental === 'off'
  if (!off && (status.experimental === 'on' || settings?.experimentalNoticeDone)) return null

  const done = async () => {
    await window.electronAPI.mods.experimentalSeen()
    setSettings(await window.electronAPI.settings.get())
  }
  return (
    <section className="card p-5 border-wb-peach/30">
      <ExperimentalSteps compact />
      {!off && <button onClick={done} className="btn-ghost text-xs mt-3">I've done this</button>}
    </section>
  )
}
