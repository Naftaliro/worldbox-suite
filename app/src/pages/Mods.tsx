import { useEffect, useState } from 'react'
import {
  RefreshCw, Download, Loader2, Settings2, Trash2, AlertTriangle, Rocket, FolderOpen, Layers,
  Save, History, Package, Puzzle, Copy, Cloud,
} from 'lucide-react'
import PageHeader from '../components/PageHeader'
import ConfirmDialog from '../components/ConfirmDialog'
import ModSettingsDialog from '../components/ModSettingsDialog'
import SetupCard from '../components/SetupCard'
import ModsStatusCards from '../components/ModsStatusCards'
import PresetsCard from '../components/PresetsCard'
import PerformanceCard from '../components/PerformanceCard'
import { useModsStore } from '../store/useModsStore'
import { useAppStore } from '../store/useAppStore'
import type { ModRow } from '../../electron/ipc/modsCore'

type Notice = { text: string; bad?: boolean } | null

export default function Mods() {
  const list = useModsStore(s => s.list)
  const reply = useModsStore(s => s.status)
  const busy = useModsStore(s => s.busy)
  const refreshList = useModsStore(s => s.refreshList)
  const refreshStatus = useModsStore(s => s.refreshStatus)
  const running = useAppStore(s => s.game?.running ?? false)
  const navigate = useAppStore(s => s.navigate)
  const [notice, setNotice] = useState<Notice>(null)
  const [pending, setPending] = useState<string | null>(null)
  const [settingsFor, setSettingsFor] = useState<ModRow | null>(null)
  const [confirm, setConfirm] = useState<{ title: string; message: React.ReactNode; label: string; danger?: boolean; run: () => Promise<void> } | null>(null)

  useEffect(() => { void refreshList() }, [])

  const refreshAll = async () => { await Promise.all([refreshList(), refreshStatus({ checkOnline: false })]) }

  // every change: show what happened, then reload the list
  const act = async (key: string, fn: () => Promise<{ success: boolean; message?: string }>, ok?: string) => {
    setPending(key)
    setNotice(null)
    try {
      const res = await fn()
      const text = res.success ? (ok ?? res.message) : res.message || "That didn't work."
      setNotice(text ? { text, bad: !res.success } : null)
      await refreshAll()
    } finally { setPending(null) }
  }

  const toggle = (m: ModRow) => {
    const go = () => act(m.uid, () => window.electronAPI.mods.setEnabled([{ uid: m.uid, enabled: !m.enabled }]), `${m.name} ${m.enabled ? 'off' : 'on'}. It applies the next time WorldBox starts.`)
    if (m.enabled && m.neededBy.length) {
      setConfirm({ title: `Turn off ${m.name}?`, message: <>These mods need it and won't load without it: <b>{m.neededBy.join(', ')}</b>.</>, label: 'Turn off', run: go })
    } else void go()
  }

  const uninstall = (m: ModRow) => setConfirm({
    title: `Remove ${m.name}?`,
    message: <>The mod is deleted from the game. Its settings and saved data (like chronicles) stay in WorldBox's data folder, with a copy in the app's archive, so they're back if you install it again (from here or the Steam Workshop).</>,
    label: 'Remove',
    danger: true,
    run: () => act(m.uid, () => window.electronAPI.mods.uninstallSuite(m.uid), `${m.name} removed.`),
  })

  const updateSuite = () => act('update', () => window.electronAPI.mods.installSuite(null), 'WorldBox Suite mods updated.')

  if (!reply) return <div className="page"><PageHeader title="Mods" /></div>
  if (!reply.game) {
    return (
      <div className="page">
        <PageHeader title="Mods" />
        <div className="card p-6 max-w-xl">
          <h2 className="font-semibold">WorldBox wasn't found</h2>
          <p className="text-sm text-wb-subtext0 mt-1">If it's installed somewhere unusual, pick its folder in Settings.</p>
          <button onClick={() => navigate('settings')} className="btn-primary mt-4">Open Settings</button>
        </div>
      </div>
    )
  }

  const mods = list?.mods ?? []
  const core = mods.filter(m => m.isSuite && m.tier !== 'expansion')
  const expansion = mods.filter(m => m.isSuite && m.tier === 'expansion')
  const others = mods.filter(m => !m.isSuite)
  const outdated = reply.status?.outdated ?? 0
  const missingCore = (list?.bundled ?? []).filter(b => b.tier === 'core' && !mods.some(m => m.uid === b.uid))
  const disabledAll = running || !!busy
  const coreScale = core.find(m => m.uid.toLowerCase() === 'dev.3hz.worldbox.corescale' && m.enabled && m.hasSettings && !m.shadowedBy && !m.error)

  return (
    <div className="page">
      <PageHeader
        title="Mods"
        subtitle="Changes apply the next time WorldBox starts."
        actions={
          <>
            <button onClick={() => void window.electronAPI.shell.openPath(reply.game!.modsDir)} className="btn-ghost" title="Open the Mods folder"><FolderOpen size={15} /></button>
            <button onClick={() => void refreshAll()} className="btn-ghost" title="Refresh"><RefreshCw size={15} className={pending === 'refresh' ? 'animate-spin' : ''} /></button>
            {outdated > 0 && (
              <button onClick={updateSuite} disabled={disabledAll} className="btn-primary">
                {pending === 'update' ? <Loader2 size={15} className="animate-spin" /> : <Download size={15} />} Update {outdated} suite mod{outdated > 1 ? 's' : ''}
              </button>
            )}
          </>
        }
      />

      <div className="max-w-5xl space-y-5">
        <ModsStatusCards />
        <SetupCard />
        <NmlCard onDone={refreshAll} setNotice={setNotice} disabled={disabledAll} />

        {running && (
          <div className="card px-4 py-3 border-wb-yellow/30 text-sm text-wb-yellow flex items-center gap-2"><AlertTriangle size={16} /> WorldBox is running. Close it to change mods.</div>
        )}
        {busy && <div className="text-sm text-wb-subtext0 flex items-center gap-2"><Loader2 size={14} className="animate-spin text-wb-mauve" /> {busy}</div>}
        {notice && <div className={`card px-4 py-3 text-sm ${notice.bad ? 'border-wb-red/30 text-wb-red' : 'border-wb-green/30 text-wb-green'}`} role="status">{notice.text}</div>}

        {list && <ProfilesBar list={list} disabled={disabledAll} act={act} />}
        <PresetsCard disabled={disabledAll} pending={pending} act={act} />
        {coreScale && <PerformanceCard core={coreScale} disabled={disabledAll} pending={pending} act={act} />}

        <Section icon={<Package size={15} />} title="WorldBox Suite" subtitle="The core pack: bigger maps, wars, diplomacy, relics and co-op. No guns.">
          {core.map(m => (
            <ModItem key={m.path} m={m} pending={pending === m.uid} disabled={disabledAll} onToggle={() => toggle(m)} onSettings={() => setSettingsFor(m)} onUninstall={m.source === 'workshop' ? undefined : () => uninstall(m)} />
          ))}
          {missingCore.map(b => (
            <div key={b.uid} className="flex items-center gap-3 px-4 py-3">
              <div className="w-9 h-9 rounded bg-wb-surface0 flex-shrink-0" />
              <div className="flex-1 min-w-0">
                <div className="text-sm text-wb-subtext0">{b.name} <span className="text-xs text-wb-overlay1">· not installed</span></div>
                <div className="text-xs text-wb-overlay1 truncate">{b.description}</div>
              </div>
              <button disabled={disabledAll} onClick={() => act(b.uid, () => window.electronAPI.mods.installSuite([b.folder]), `${b.name} installed.`)} className="btn-outline text-xs py-1.5">
                {pending === b.uid ? <Loader2 size={13} className="animate-spin" /> : <Download size={13} />} Install
              </button>
            </div>
          ))}
        </Section>

        <ModernAgeCard list={list} expansion={expansion} disabled={disabledAll} pending={pending} act={act} onSettings={setSettingsFor} onUninstall={uninstall} onToggle={toggle} />

        <Section icon={<Puzzle size={15} />} title="Other mods" subtitle={others.length ? 'NeoModLoader mods from other creators and the Steam Workshop.' : undefined}>
          {others.length === 0 && <p className="px-4 py-4 text-sm text-wb-overlay1">No other mods yet. Drop a mod folder into the Mods folder, or subscribe to one on the Steam Workshop.</p>}
          {others.map(m => (
            <ModItem key={`${m.uid}:${m.path}`} m={m} pending={pending === m.uid} disabled={disabledAll} onToggle={() => toggle(m)} />
          ))}
          {(list?.pendingArchives ?? 0) > 0 && <p className="px-4 py-3 text-xs text-wb-overlay1">{list!.pendingArchives} mod archive(s) in the Mods folder get unpacked the next time WorldBox starts.</p>}
        </Section>
      </div>

      {settingsFor && <ModSettingsDialog uid={settingsFor.uid} name={settingsFor.name} onClose={() => setSettingsFor(null)} />}
      <ConfirmDialog
        isOpen={!!confirm}
        title={confirm?.title ?? ''}
        message={confirm?.message}
        confirmLabel={confirm?.label}
        danger={confirm?.danger}
        onConfirm={() => { const c = confirm; setConfirm(null); void c?.run() }}
        onCancel={() => setConfirm(null)}
      />
    </div>
  )
}

function Section({ icon, title, subtitle, children }: { icon: React.ReactNode; title: string; subtitle?: string; children: React.ReactNode }) {
  return (
    <section>
      <div className="flex items-baseline gap-2 px-1 mb-2">
        <h2 className="flex items-center gap-1.5 text-sm font-semibold text-wb-text"><span className="text-wb-mauve">{icon}</span>{title}</h2>
        {subtitle && <span className="text-xs text-wb-overlay1">{subtitle}</span>}
      </div>
      <div className="card divide-y divide-wb-surface0">{children}</div>
    </section>
  )
}

function ModItem({ m, pending, disabled, onToggle, onSettings, onUninstall }: { m: ModRow; pending: boolean; disabled: boolean; onToggle: () => void; onSettings?: () => void; onUninstall?: () => void }) {
  const canToggle = !m.error && !m.shadowedBy
  return (
    <div className={`flex items-start gap-3 px-4 py-3 ${m.enabled ? '' : 'opacity-75'}`}>
      {m.icon ? <img src={m.icon} alt="" className="w-9 h-9 pixelated rounded flex-shrink-0" draggable={false} /> : <div className="w-9 h-9 rounded bg-wb-surface0 flex items-center justify-center text-wb-overlay1 flex-shrink-0"><Puzzle size={16} /></div>}
      <div className="flex-1 min-w-0">
        <div className="flex items-center gap-2 flex-wrap">
          <span className="text-sm font-medium text-wb-text">{m.name}</span>
          {m.version && <span className="text-xs text-wb-overlay1">v{m.version}</span>}
          {m.author && !m.isSuite && <span className="text-xs text-wb-overlay1">by {m.author}</span>}
          {m.source === 'workshop' && <Badge tone="blue" icon={<Cloud size={11} />}>Workshop</Badge>}
          {m.source === 'native' && <Badge tone="overlay">StreamingAssets</Badge>}
          {m.outdated && <Badge tone="peach">Update ready</Badge>}
          {m.shadowedBy && <Badge tone="yellow" icon={<Copy size={11} />}>Duplicate</Badge>}
        </div>
        {m.description && <p className="text-xs text-wb-subtext0 mt-0.5 line-clamp-2">{m.description}</p>}
        {(m.source !== 'mods' || m.notes.length > 0) && <p className="text-[11px] text-wb-overlay1 mt-0.5" title={m.path}>From: {m.sourceLabel}</p>}
        {m.notes.map(n => <p key={n} className="text-xs text-wb-blue mt-1 flex items-start gap-1"><Cloud size={12} className="mt-0.5 flex-shrink-0" />{n}</p>)}
        {m.error && <p className="text-xs text-wb-red mt-1">mod.json can't be read: {m.error}</p>}
        {m.problems.map(p => <p key={p} className="text-xs text-wb-yellow mt-1 flex items-start gap-1"><AlertTriangle size={12} className="mt-0.5 flex-shrink-0" />{p}</p>)}
      </div>
      <div className="flex items-center gap-1 flex-shrink-0">
        {onSettings && m.hasSettings && <button onClick={onSettings} className="btn-ghost p-2" title="Settings" aria-label={`${m.name} settings`}><Settings2 size={15} /></button>}
        {onUninstall && <button onClick={onUninstall} disabled={disabled} className="btn-ghost p-2 hover:text-wb-red" title="Remove" aria-label={`Remove ${m.name}`}><Trash2 size={15} /></button>}
        {pending ? <Loader2 size={18} className="animate-spin text-wb-mauve mx-2" /> : canToggle && (
          <button role="switch" aria-checked={m.enabled} aria-label={`${m.name} on or off`} onClick={onToggle} disabled={disabled} className={`toggle-track ml-1 disabled:opacity-40 ${m.enabled ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
            <span className={`toggle-thumb ${m.enabled ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
          </button>
        )}
      </div>
    </div>
  )
}

const BADGE = { blue: 'bg-wb-blue/15 text-wb-blue', peach: 'bg-wb-peach/15 text-wb-peach', yellow: 'bg-wb-yellow/15 text-wb-yellow', overlay: 'bg-wb-surface0 text-wb-subtext0' }
function Badge({ tone, icon, children }: { tone: keyof typeof BADGE; icon?: React.ReactNode; children: React.ReactNode }) {
  return <span className={`inline-flex items-center gap-1 text-[11px] px-1.5 py-0.5 rounded ${BADGE[tone]}`}>{icon}{children}</span>
}

type Act = (key: string, fn: () => Promise<{ success: boolean; message?: string }>, ok?: string) => Promise<void>

function ModernAgeCard({ list, expansion, disabled, pending, act, onSettings, onUninstall, onToggle }: {
  list: ReturnType<typeof useModsStore.getState>['list']; expansion: ModRow[]; disabled: boolean; pending: string | null; act: Act
  onSettings: (m: ModRow) => void; onUninstall: (m: ModRow) => void; onToggle: (m: ModRow) => void
}) {
  const bundled = list?.bundled.find(b => b.tier === 'expansion')
  if (!bundled) return null
  const installed = expansion[0]
  return (
    <Section icon={<Rocket size={15} />} title="ModernAge expansion" subtitle="Optional: firearms, tanks, jets, helicopters, radar and modern governments.">
      {installed ? (
        <ModItem m={installed} pending={pending === installed.uid} disabled={disabled} onToggle={() => onToggle(installed)} onSettings={() => onSettings(installed)} onUninstall={installed.source === 'workshop' ? undefined : () => onUninstall(installed)} />
      ) : (
        <div className="flex items-center gap-4 px-4 py-4">
          <div className="flex-1 text-sm text-wb-subtext0">
            Kept separate so medieval worlds stay medieval. Add it, then switch between <b className="text-wb-text">Classic Medieval</b> and <b className="text-wb-text">Modern Warfare</b> with the profiles above.
          </div>
          <button disabled={disabled} onClick={() => act(bundled.uid, () => window.electronAPI.mods.installSuite([bundled.folder]), 'ModernAge added and switched on.')} className="btn-primary">
            {pending === bundled.uid ? <Loader2 size={15} className="animate-spin" /> : <Download size={15} />} Add ModernAge
          </button>
        </div>
      )}
    </Section>
  )
}

function ProfilesBar({ list, disabled, act }: { list: NonNullable<ReturnType<typeof useModsStore.getState>['list']>; disabled: boolean; act: Act }) {
  const [selected, setSelected] = useState(list.activeProfile ?? list.profiles.profiles[0]?.name ?? '')
  const [naming, setNaming] = useState(false)
  const [name, setName] = useState('')
  const [askDelete, setAskDelete] = useState(false)
  useEffect(() => { if (list.activeProfile) setSelected(list.activeProfile) }, [list.activeProfile])
  const profile = list.profiles.profiles.find(p => p.name === selected)

  const saveAs = async () => {
    const n = name.trim()
    if (!n) return
    await act('profile', () => window.electronAPI.mods.saveProfile(n), `Saved "${n}" from the mods that are on now.`)
    setNaming(false)
    setName('')
    setSelected(n)
  }
  const importOld = () => act('profile', async () => {
    const res = await window.electronAPI.mods.importLegacyProfiles()
    if (!res.success) return res
    const parts = [res.profiles?.length ? `Profiles: ${res.profiles.join(', ')}` : 'No custom profiles', res.worlds ? `${res.worlds} world binding(s)` : '', res.unresolved?.length ? `not found: ${res.unresolved.join(', ')}` : ''].filter(Boolean)
    return { success: true, message: parts.join(' · ') }
  }).then(() => undefined)

  return (
    <section className="card p-4">
      <div className="flex items-center gap-3 flex-wrap">
        <div className="flex items-center gap-2 text-sm font-semibold text-wb-text"><Layers size={15} className="text-wb-mauve" /> Profile</div>
        <select aria-label="Profile" value={selected} onChange={e => setSelected(e.target.value)} className="input py-1.5 w-56">
          {list.profiles.profiles.map(p => <option key={p.name} value={p.name}>{p.name}{p.name === list.activeProfile ? ' (current)' : ''}</option>)}
        </select>
        <button onClick={() => act('profile', () => window.electronAPI.mods.applyProfile(selected), `Switched to ${selected}.`)} disabled={disabled || !profile || selected === list.activeProfile} className="btn-primary py-1.5">Use this profile</button>
        <span className="flex-1" />
        {naming ? (
          <form onSubmit={e => { e.preventDefault(); void saveAs() }} className="flex items-center gap-2">
            <input autoFocus value={name} onChange={e => setName(e.target.value)} placeholder="Profile name" maxLength={60} className="input py-1.5 w-44" />
            <button type="submit" disabled={!name.trim()} className="btn-outline py-1.5"><Save size={14} /> Save</button>
            <button type="button" onClick={() => setNaming(false)} className="btn-ghost py-1.5">Cancel</button>
          </form>
        ) : (
          <>
            <button onClick={() => setNaming(true)} className="btn-ghost py-1.5" title="Save the mods that are on now as a profile"><Save size={14} /> Save current</button>
            {profile && !profile.builtIn && <button onClick={() => setAskDelete(true)} className="btn-ghost py-1.5 hover:text-wb-red" title="Delete this profile"><Trash2 size={14} /></button>}
            <button onClick={importOld} className="btn-ghost py-1.5" title="Bring profiles over from the old WorldBox Studio"><History size={14} /> Import old</button>
          </>
        )}
      </div>
      {profile?.description && <p className="text-xs text-wb-overlay1 mt-2">{profile.description}{profile.builtIn ? ' Only decides the suite mods; your other mods stay as they are.' : ''}</p>}
      {profile && !profile.builtIn && <p className="text-xs text-wb-overlay1 mt-2">{profile.mods.length} mods on, everything else off.</p>}
      <ConfirmDialog
        isOpen={askDelete}
        title={`Delete the "${selected}" profile?`}
        message="Worlds that used it go back to no profile. Your mods aren't changed."
        confirmLabel="Delete"
        danger
        onConfirm={() => { setAskDelete(false); void act('profile', () => window.electronAPI.mods.deleteProfile(selected), 'Profile deleted.'); setSelected(list.profiles.profiles[0]?.name ?? '') }}
        onCancel={() => setAskDelete(false)}
      />
    </section>
  )
}

// NeoModLoader: update or restore, when it's installed (setup covers the not-installed case)
function NmlCard({ onDone, setNotice, disabled }: { onDone: () => Promise<void>; setNotice: (n: Notice) => void; disabled: boolean }) {
  const reply = useModsStore(s => s.status)
  const [working, setWorking] = useState(false)
  const nml = reply?.status?.nml
  if (!nml?.installed || reply?.status?.needsSetup) return null
  if (nml.updateState !== 'update-available' && !nml.ncmsPresent) return null
  const update = async () => {
    setWorking(true)
    try {
      const res = await window.electronAPI.mods.installNml()
      setNotice({ text: res.message || (res.success ? 'NeoModLoader updated.' : "Couldn't update NeoModLoader."), bad: !res.success })
      await onDone()
    } finally { setWorking(false) }
  }
  return (
    <div className="card px-4 py-3 flex items-center gap-3 border-wb-peach/30">
      <AlertTriangle size={16} className="text-wb-peach flex-shrink-0" />
      <div className="flex-1 text-sm text-wb-subtext0">
        {nml.updateState === 'update-available' && <>NeoModLoader <b className="text-wb-text">{nml.latestVersion}</b> is out (you have {nml.version ?? 'an older one'}).</>}
        {nml.ncmsPresent && <> The old NCMS loader is also in the game folder; NeoModLoader's makers say to remove it.</>}
      </div>
      {nml.updateState === 'update-available' && (
        <button onClick={update} disabled={disabled || working} className="btn-primary py-1.5">{working ? <Loader2 size={14} className="animate-spin" /> : <Download size={14} />} Update</button>
      )}
    </div>
  )
}
