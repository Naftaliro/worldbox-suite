import { useEffect, useState } from 'react'
import { RefreshCw, FolderOpen, FolderSearch, RotateCcw } from 'lucide-react'
import { useAppStore } from '../store/useAppStore'
import type { AppSettings } from '../../electron/ipc/appSettings'
import PageHeader from '../components/PageHeader'
import LegacyCard from '../components/LegacyCard'
import CopyDiagnosticsButton from '../components/CopyDiagnosticsButton'
import { useModsStore } from '../store/useModsStore'

type Info = Awaited<ReturnType<typeof window.electronAPI.app.info>>
type Trust = Awaited<ReturnType<typeof window.electronAPI.updater.trust>>['trust']

// Said plainly: what an update has to pass before it's put in
const TRUST_HINT: Record<Trust, string> = {
  signature: "Updates are downloaded in the background, checked against the developer's signature, and put in when you close the app.",
  checksum: "Updates are downloaded in the background, checked against the checksum published with the release on GitHub, and put in when you close the app. This build isn't code-signed yet, so Windows may ask before the first install.",
  none: "This copy doesn't update itself (development copy, portable zip, macOS or the .deb): you get a link to the new version instead.",
}

export default function Settings() {
  const settings = useAppStore(s => s.settings)
  const setSettings = useAppStore(s => s.setSettings)
  const game = useAppStore(s => s.game)
  const setGame = useAppStore(s => s.setGame)
  const updater = useAppStore(s => s.updater)
  const [info, setInfo] = useState<Info | null>(null)
  const [trust, setTrust] = useState<Trust | null>(null)
  const [message, setMessage] = useState('')
  const modsReply = useModsStore(s => s.status)
  const refreshMods = useModsStore(s => s.refreshStatus)

  useEffect(() => { window.electronAPI.app.info().then(setInfo).catch(() => undefined) }, [])
  useEffect(() => { window.electronAPI.updater.trust().then(r => setTrust(r.trust)).catch(() => undefined) }, [])

  const save = async (patch: Partial<AppSettings>) => setSettings(await window.electronAPI.settings.set(patch))
  const refreshGame = async () => {
    setGame(await window.electronAPI.game.status())
    await refreshMods({ refresh: true, checkOnline: false })
  }

  const pickGame = async () => {
    setMessage('')
    const res = await window.electronAPI.game.pickFolder()
    if (res.success) {
      setSettings(await window.electronAPI.settings.get())
      await refreshGame()
    } else if (res.message) setMessage(res.message)
  }
  const resetGame = async () => {
    await save({ gameDir: undefined })
    await refreshGame()
  }
  const open = async (p?: string) => {
    if (!p) return
    const err = await window.electronAPI.shell.openPath(p)
    setMessage(err || '')
  }

  if (!settings) return null

  return (
    <div className="page">
      <PageHeader title="Settings" />
      <div className="max-w-3xl space-y-6">
        <Section title="Updates">
          <Row
            label="Install updates automatically"
            hint={trust ? TRUST_HINT[trust] : 'Updates are downloaded in the background and put in when you close the app.'}
          >
            <Toggle checked={settings.autoUpdate} onChange={v => void save({ autoUpdate: v })} label="Install updates automatically" />
          </Row>
          <Row
            label="Keep the WorldBox Suite mods up to date"
            hint="After the app updates, its newer suite mods are put into the game the next time WorldBox isn't running. Your mod settings and switched-off mods stay as they are."
          >
            <Toggle checked={settings.autoUpdateMods !== false} onChange={v => void save({ autoUpdateMods: v })} label="Keep the WorldBox Suite mods up to date" />
          </Row>
          <Row label={`Version ${info?.version ?? ''}`} hint={updater.phase === 'ready' ? `Version ${updater.plan?.latestVersion} is ready to go in.` : undefined}>
            <button onClick={() => void window.electronAPI.updater.check()} disabled={updater.phase === 'checking' || updater.phase === 'downloading'} className="btn-outline">
              <RefreshCw size={14} className={updater.phase === 'checking' ? 'animate-spin' : ''} /> Check now
            </button>
          </Row>
        </Section>

        <Section title="Game">
          <Row label="Start WorldBox with" hint="Steam keeps achievements, the overlay and cloud saves working.">
            <div className="flex rounded-md border border-wb-surface1 overflow-hidden text-sm" role="radiogroup">
              {(['steam', 'exe'] as const).map(v => (
                <button
                  key={v}
                  role="radio"
                  aria-checked={settings.launchVia === v}
                  onClick={() => void save({ launchVia: v })}
                  className={`px-3 py-1.5 transition-colors ${settings.launchVia === v ? 'bg-wb-mauve text-wb-crust' : 'text-wb-subtext0 hover:bg-wb-surface0'}`}
                >
                  {v === 'steam' ? 'Steam' : "The game's program"}
                </button>
              ))}
            </div>
          </Row>
          <Row
            label={`WorldBox folder${game?.gameDir ? (game.source === 'settings' ? ' (picked)' : ' (found through Steam)') : ''}`}
            hint={game?.gameDir ? `${game.gameDir}${modsReply?.game?.others.length ? `  ·  also found: ${modsReply.game.others.join(', ')}` : ''}` : "Not found. Pick it if WorldBox is somewhere unusual."}
            mono={!!game?.gameDir}
          >
            <div className="flex gap-2">
              <button onClick={pickGame} className="btn-outline"><FolderSearch size={14} /> Pick</button>
              {settings.gameDir && <button onClick={resetGame} className="btn-ghost" title="Forget the picked folder and find it through Steam again"><RotateCcw size={14} /></button>}
            </div>
          </Row>
          {message && <p className="text-xs text-wb-red px-4 pb-3" role="alert">{message}</p>}
        </Section>

        <Section title="Folders">
          <Row label="WorldBox saves and logs" hint={info?.worldboxData} mono>
            <button onClick={() => void open(info?.worldboxData)} className="btn-outline"><FolderOpen size={14} /> Open</button>
          </Row>
          <Row label="This app's settings" hint={info?.userData} mono>
            <button onClick={() => void open(info?.userData)} className="btn-outline"><FolderOpen size={14} /> Open</button>
          </Row>
        </Section>

        {info?.platform === 'win32' && (
          <Section title="Old WorldBox Suite">
            <div className="p-4"><LegacyCard always /></div>
          </Section>
        )}

        <Section title="Help">
          <Row label="Diagnostics" hint="Copies the app version, your system and recent errors, for a bug report. Nothing is sent anywhere.">
            <CopyDiagnosticsButton />
          </Row>
          <Row label="Source code and releases" hint="github.com/Naftaliro/worldbox-suite">
            <button onClick={() => window.electronAPI.shell.openExternal('https://github.com/Naftaliro/worldbox-suite')} className="btn-outline">Open</button>
          </Row>
        </Section>
      </div>
    </div>
  )
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section>
      <h2 className="label px-1 mb-2">{title}</h2>
      <div className="card divide-y divide-wb-surface0">{children}</div>
    </section>
  )
}

function Row({ label, hint, mono, children }: { label: string; hint?: string; mono?: boolean; children: React.ReactNode }) {
  return (
    <div className="flex items-center gap-4 px-4 py-3">
      <div className="flex-1 min-w-0">
        <div className="text-sm text-wb-text">{label}</div>
        {hint && <div className={`text-xs text-wb-overlay1 mt-0.5 break-all ${mono ? 'font-mono selectable' : ''}`}>{hint}</div>}
      </div>
      <div className="flex-shrink-0">{children}</div>
    </div>
  )
}

function Toggle({ checked, onChange, label }: { checked: boolean; onChange: (v: boolean) => void; label: string }) {
  return (
    <button role="switch" aria-checked={checked} aria-label={label} onClick={() => onChange(!checked)} className={`toggle-track ${checked ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
      <span className={`toggle-thumb ${checked ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
    </button>
  )
}
