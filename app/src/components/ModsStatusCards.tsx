import { CheckCircle2, AlertTriangle, XCircle, HelpCircle, Gamepad2, Cpu, Package, FlaskConical } from 'lucide-react'
import { useModsStore } from '../store/useModsStore'

type Tone = 'ok' | 'warn' | 'bad' | 'unknown'

const TONE: Record<Tone, { icon: React.ReactNode; text: string; ring: string }> = {
  ok: { icon: <CheckCircle2 size={15} />, text: 'text-wb-green', ring: 'border-wb-surface0' },
  warn: { icon: <AlertTriangle size={15} />, text: 'text-wb-yellow', ring: 'border-wb-yellow/30' },
  bad: { icon: <XCircle size={15} />, text: 'text-wb-red', ring: 'border-wb-red/30' },
  unknown: { icon: <HelpCircle size={15} />, text: 'text-wb-overlay1', ring: 'border-wb-surface0' },
}

function Card({ icon, title, tone, value, hint }: { icon: React.ReactNode; title: string; tone: Tone; value: string; hint?: string }) {
  const t = TONE[tone]
  return (
    <div className={`card p-4 ${t.ring}`}>
      <div className="flex items-center gap-2 text-xs text-wb-subtext0 uppercase tracking-wide font-semibold">
        <span className="text-wb-mauve">{icon}</span>{title}
      </div>
      <div className={`flex items-center gap-1.5 mt-2 text-sm font-medium ${t.text}`}>{t.icon}<span className="truncate">{value}</span></div>
      {hint && <p className="text-xs text-wb-overlay1 mt-1 leading-snug">{hint}</p>}
    </div>
  )
}

// Game, loader, suite and Experimental Mode at a glance (Home and Mods)
export default function ModsStatusCards() {
  const reply = useModsStore(s => s.status)
  if (!reply) return null
  const { game, status } = reply

  if (!game || !status) {
    return (
      <div className="grid grid-cols-4 gap-3">
        <Card icon={<Gamepad2 size={14} />} title="Game" tone="bad" value="Not found" hint="Pick the WorldBox folder in Settings." />
      </div>
    )
  }

  const nml = status.nml
  const nmlTone: Tone = !nml.installed ? 'bad' : nml.updateState === 'update-available' ? 'warn' : 'ok'
  const nmlValue = !nml.installed ? 'Not installed' : nml.updateState === 'update-available' ? `Update: ${nml.latestVersion}` : `v${nml.version ?? '?'}`
  const nmlHint = !nml.installed ? 'Needed for any mod to load.'
    : nml.updateState === 'update-available' ? `Installed: ${nml.version ?? '?'}`
      : nml.updateState === 'unknown' ? (nml.checkError ? "Couldn't check for updates" : undefined) : 'Up to date'

  const suiteTone: Tone = status.missingCore === status.coreTotal ? 'bad' : status.missingCore || status.outdated ? 'warn' : 'ok'
  const suiteValue = status.missingCore === status.coreTotal ? 'Not installed'
    : status.outdated ? `${status.outdated} to update`
      : status.missingCore ? `${status.coreInstalled} of ${status.coreTotal} installed` : 'Installed'
  const modern = status.suite.find(r => r.tier === 'expansion')

  const exp = status.experimental
  const expTone: Tone = exp === 'on' ? 'ok' : exp === 'off' ? 'bad' : 'unknown'
  const expValue = exp === 'on' ? 'On' : exp === 'off' ? 'Looks off' : 'Not known yet'
  const expHint = exp === 'on' ? 'NeoModLoader ran last time.' : exp === 'off' ? 'WorldBox ran without loading mods. Turn it on in the game settings.' : 'Shows after you play once with the loader installed.'

  return (
    <div className="grid grid-cols-4 gap-3">
      <Card
        icon={<Gamepad2 size={14} />}
        title="Game"
        tone="ok"
        value={game.buildId ? `Found (build ${game.buildId})` : 'Found'}
        hint={game.source === 'settings' ? 'Folder picked in Settings' : 'Found through Steam'}
      />
      <Card icon={<Cpu size={14} />} title="NeoModLoader" tone={nmlTone} value={nmlValue} hint={nmlHint} />
      <Card
        icon={<Package size={14} />}
        title="WorldBox Suite"
        tone={suiteTone}
        value={suiteValue}
        hint={modern?.installed ? `ModernAge ${modern.enabled ? 'on' : 'off'}` : 'Classic pack (ModernAge not added)'}
      />
      <Card icon={<FlaskConical size={14} />} title="Experimental Mode" tone={expTone} value={expValue} hint={expHint} />
    </div>
  )
}
