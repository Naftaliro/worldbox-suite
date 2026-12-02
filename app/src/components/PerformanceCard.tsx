import { useEffect, useState } from 'react'
import { Zap, Loader2 } from 'lucide-react'
import type { ModRow } from '../../electron/ipc/modsCore'

type Act = (key: string, fn: () => Promise<{ success: boolean; message?: string }>, ok?: string) => Promise<void>

const FILE = 'corescale_config.json'

/**
 * Performance mode on the Mods page: CoreScale's Turbo Mode as one switch, so it's easy to find
 * without opening the game. It only writes TurboMode; every other CoreScale setting stays as it is.
 */
export default function PerformanceCard({ core, disabled, pending, act }: { core: ModRow; disabled: boolean; pending: string | null; act: Act }) {
  const [on, setOn] = useState<boolean | null>(null)

  const load = async () => {
    const r = await window.electronAPI.mods.getSettings(core.uid)
    const f = r?.files.find(x => x.fileName === FILE)
    if (!f || !f.fields.some(x => x.name === 'TurboMode')) { setOn(null); return }
    setOn(Boolean(f.values.TurboMode ?? f.defaults.TurboMode ?? false))
  }
  useEffect(() => { void load() }, [core.uid, core.version])

  if (on === null) return null

  const toggle = async () => {
    const next = !on
    await act('performance', () => window.electronAPI.mods.saveSettings(core.uid, FILE, { TurboMode: next }),
      next ? 'Performance mode on. It takes effect the next time WorldBox starts.' : 'Performance mode off. It takes effect the next time WorldBox starts.')
    await load()
  }

  return (
    <section className="card p-4 flex items-start gap-3">
      <Zap size={16} className="text-wb-mauve mt-0.5 flex-shrink-0" />
      <div className="flex-1 min-w-0">
        <div className="text-sm font-semibold text-wb-text">Performance mode</div>
        <p className="text-xs text-wb-overlay1 mt-0.5">
          CoreScale's Turbo Mode: its most-trimmed detail tier (shadows, sparkles and walk animations off, enemy searches and AI decisions spread out) and one simulation step fewer while frames are slow at 40x and 60x.
          On a busy 3,500-unit world at 40x that's more than twice vanilla's frame rate, for a little less game speed than the suite's defaults.
          You can also switch it in the game (<span className="text-wb-subtext0">F8</span> or the bottom power bar).
        </p>
      </div>
      {pending === 'performance' ? <Loader2 size={18} className="animate-spin text-wb-mauve mx-2" /> : (
        <button role="switch" aria-checked={on} aria-label="Performance mode on or off" onClick={() => void toggle()} disabled={disabled} className={`toggle-track ml-1 flex-shrink-0 disabled:opacity-40 ${on ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
          <span className={`toggle-thumb ${on ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
        </button>
      )}
    </section>
  )
}
