import { useEffect, useRef, useState } from 'react'
import { Bug, RefreshCw, ClipboardCopy, Check, ChevronRight, CheckCircle2, XCircle, AlertTriangle, HelpCircle, MinusCircle, Radio, FileText, Snowflake, Scissors, Stethoscope } from 'lucide-react'
import PageHeader from '../components/PageHeader'
import CopyDiagnosticsButton from '../components/CopyDiagnosticsButton'
import type { Diagnostics as Diag, ModHealth, LogIssue } from '../../shared/mods'
import type { LastSession } from '../../electron/ipc/mods'
import { useAppStore } from '../store/useAppStore'
import { useSlotsTarget } from '../lib/slotsTarget'
import { issueLink, reportVersion } from '../lib/reportIssue'

const HEALTH: Record<ModHealth, { label: string; icon: React.ReactNode; cls: string }> = {
  ok: { label: 'Loaded', icon: <CheckCircle2 size={14} />, cls: 'text-wb-green' },
  failed: { label: "Didn't load", icon: <XCircle size={14} />, cls: 'text-wb-red' },
  'runtime-errors': { label: 'Errors while playing', icon: <AlertTriangle size={14} />, cls: 'text-wb-peach' },
  warning: { label: 'Loaded, with warnings', icon: <AlertTriangle size={14} />, cls: 'text-wb-yellow' },
  'not-loaded': { label: 'Not loaded (off?)', icon: <MinusCircle size={14} />, cls: 'text-wb-overlay1' },
  unknown: { label: 'No log yet', icon: <HelpCircle size={14} />, cls: 'text-wb-overlay1' },
}

const KIND: Record<LogIssue['kind'], string> = {
  'compile-error': "Code didn't compile",
  'load-error': "Couldn't load",
  'missing-dependency': 'Missing a required mod',
  incompatible: 'Clashes with another mod',
  'disabled-by-error': 'Switched off after an error',
  duplicate: 'Installed twice',
  'no-mod-json': 'Folder without mod.json',
  exception: 'Error while playing',
  'nml-error': 'NeoModLoader problem',
  'world-load-failed': "A world didn't load",
}

// What WorldBox's Player.log says about each mod, refreshed as the game writes it
export default function Diagnostics() {
  const [data, setData] = useState<{ diag: Diag; report: string; logExists: boolean; session: LastSession | null } | null>(null)
  const [loading, setLoading] = useState(false)
  const [live, setLive] = useState(true)
  const [copied, setCopied] = useState(false)
  const [showLog, setShowLog] = useState(false)
  const [reportNote, setReportNote] = useState('')
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null)

  const load = async () => {
    setLoading(true)
    try { setData(await window.electronAPI.mods.diagnostics()) } finally { setLoading(false) }
  }

  useEffect(() => { void load() }, [])
  useEffect(() => {
    void window.electronAPI.mods.watchLog(live)
    if (!live) return
    // the log can change many times a second while the game loads; reload at most every 2s
    const off = window.electronAPI.mods.onLogChanged(() => {
      if (timer.current) return
      timer.current = setTimeout(() => { timer.current = null; void load() }, 1500)
    })
    return () => { off(); void window.electronAPI.mods.watchLog(false) }
  }, [live])

  const copy = async () => {
    await window.electronAPI.mods.copyDiagnostics()
    setCopied(true)
    setTimeout(() => setCopied(false), 2500)
  }

  // a prefilled GitHub issue; a report too long for a link is copied whole for pasting
  const reportProblem = async () => {
    if (!data) return
    const link = issueLink(data.report, { version: reportVersion(data.report) })
    if (link.trimmed) {
      await window.electronAPI.mods.copyDiagnostics()
      setReportNote('Your report was too long for the link, so the whole report is on your clipboard: paste it into the "Diagnostic report" box on GitHub.')
    } else setReportNote('Opened a new problem report on GitHub with your diagnostic report filled in. Add what happened, then submit it.')
    window.electronAPI.shell.openExternal(link.url)
    setTimeout(() => setReportNote(''), 15000)
  }

  const d = data?.diag
  const failed = d?.mods.filter(m => m.health === 'failed').length ?? 0
  const errs = d?.mods.filter(m => m.health === 'runtime-errors').length ?? 0

  return (
    <div className="page">
      <PageHeader
        title="Diagnostics"
        subtitle="What WorldBox's log says about your mods, in plain words."
        actions={
          <>
            <button onClick={() => setLive(v => !v)} className={`btn-ghost ${live ? 'text-wb-green' : ''}`} aria-pressed={live} title="Follow the log while WorldBox runs">
              <Radio size={15} className={live ? 'animate-pulse' : ''} /> {live ? 'Live' : 'Paused'}
            </button>
            <button onClick={() => void load()} className="btn-ghost" title="Read the log again"><RefreshCw size={15} className={loading ? 'animate-spin' : ''} /></button>
            <button onClick={copy} disabled={!d} className="btn-outline">{copied ? <Check size={15} /> : <ClipboardCopy size={15} />}{copied ? 'Copied' : 'Copy report'}</button>
            <button onClick={() => void reportProblem()} disabled={!data} className="btn-primary" title="Open a problem report on GitHub with this report filled in"><Bug size={15} /> Report a problem</button>
          </>
        }
      />

      <div className="max-w-5xl space-y-5">
        {reportNote && <div className="card p-3 text-sm border-wb-blue/40 text-wb-subtext1" role="status">{reportNote}</div>}
        {data?.session && <SessionCard s={data.session} />}
        {d?.issues.some(i => i.kind === 'world-load-failed') && <WorldLoadCard />}

        {d && !d.found && (
          <div className="card p-5 text-sm text-wb-subtext0">
            No Player.log yet. It appears after WorldBox has been started once.
          </div>
        )}

        {d?.found && (
          <section className="grid grid-cols-4 gap-3">
            <Stat label="Game" value={d.gameVersion ? `v${d.gameVersion}` : 'Unknown'} />
            <Stat label="NeoModLoader" value={d.nml.running ? `Running${d.nml.version ? ` v${d.nml.version}` : ''}` : 'Not in this log'} tone={d.nml.running ? 'ok' : 'warn'} hint={d.nml.running ? undefined : 'Experimental Mode off, or the loader is missing'} />
            <Stat label="Mods with problems" value={failed + errs ? `${failed + errs}` : 'None'} tone={failed ? 'bad' : errs ? 'warn' : 'ok'} />
            <Stat label="Log" value={d.modifiedAt ? timeAgo(d.modifiedAt) : '-'} hint={`${d.totalLines.toLocaleString()} lines`} />
          </section>
        )}

        {d?.found && d.mods.length > 0 && (
          <section>
            <h2 className="label px-1 mb-2">Mods</h2>
            <div className="card divide-y divide-wb-surface0">
              {d.mods.map(m => {
                const h = HEALTH[m.health]
                return (
                  <div key={m.uid} className="flex items-center gap-3 px-4 py-2.5 text-sm">
                    <span className={`flex items-center gap-1.5 w-48 flex-shrink-0 ${h.cls}`}>{h.icon}{h.label}</span>
                    <span className="flex-1 text-wb-text truncate">{m.name}{m.loadedVersion && <span className="text-xs text-wb-overlay1"> v{m.loadedVersion}</span>}</span>
                    {m.issues > 0 && <span className="text-xs text-wb-subtext0">{m.issues} issue{m.issues > 1 ? 's' : ''}</span>}
                  </div>
                )
              })}
            </div>
          </section>
        )}

        {d?.found && (
          <section>
            <h2 className="label px-1 mb-2">Problems {d.issues.length > 0 && `(${d.issues.length})`}</h2>
            {d.issues.length === 0
              ? <div className="card p-4 text-sm text-wb-green flex items-center gap-2"><CheckCircle2 size={15} /> {data?.session ? 'No mod errors in the log.' : 'Nothing went wrong in the last session.'}</div>
              : <div className="space-y-2">{[...d.issues].reverse().map((i, n) => <IssueItem key={`${i.source}:${i.line}:${n}`} issue={i} modName={d.mods.find(m => m.uid === i.modUid)?.name} />)}</div>}
          </section>
        )}

        {d?.found && (
          <section>
            <button onClick={() => setShowLog(v => !v)} className="label px-1 mb-2 flex items-center gap-1 hover:text-wb-text"><FileText size={13} /> End of Player.log <ChevronRight size={13} className={`transition-transform ${showLog ? 'rotate-90' : ''}`} /></button>
            {showLog && <pre className="card p-3 text-[11px] font-mono text-wb-subtext0 overflow-x-auto max-h-96 overflow-y-auto selectable whitespace-pre">{d.tail.join('\n')}</pre>}
          </section>
        )}

        <section className="card px-4 py-3 flex items-center gap-4">
          <div className="flex-1 text-xs text-wb-overlay1">The report leaves out your user name and home folder. Nothing is sent anywhere: it goes to the clipboard for you to paste in a bug report. App errors (not the game's) are in the other report.</div>
          <CopyDiagnosticsButton className="btn-ghost text-xs" />
        </section>
      </div>
    </div>
  )
}

// The last session didn't end normally: say how, and when the newest autosave is crowded enough to
// explain it, what's in it and where to thin it out
function SessionCard({ s }: { s: LastSession }) {
  const navigate = useAppStore(st => st.navigate)
  const openSlots = useSlotsTarget(st => st.open)
  const c = s.crowded
  const wild = c ? c.creatures.filter(x => x.wild > 0).slice(0, 5) : []
  return (
    <section className={`card p-4 flex items-start gap-3 ${s.end.kind === 'closed' ? 'border-wb-yellow/40' : 'border-wb-red/50'}`} role="status">
      {s.end.kind === 'froze' ? <Snowflake size={18} className="text-wb-red flex-shrink-0 mt-0.5" /> : <AlertTriangle size={18} className={`${s.end.kind === 'closed' ? 'text-wb-yellow' : 'text-wb-red'} flex-shrink-0 mt-0.5`} />}
      <div className="flex-1 min-w-0 text-sm">
        <div className="text-wb-text font-medium">{s.text}</div>
        {c ? (
          <div className="text-xs text-wb-subtext0 mt-1 space-y-1">
            <p>
              The newest autosave, <span className="text-wb-text">{c.name}</span>{c.year !== undefined && <> (year {c.year})</>}, has <span className="text-wb-red font-medium">{c.units.toLocaleString()} units</span>. That's far more than WorldBox can keep up with, which is the most likely reason it stopped.
            </p>
            {wild.length > 0 && <p>Most of them are wild: {wild.map(x => `${x.species.replace(/_/g, ' ')} ${x.wild.toLocaleString()}`).join(', ')}. Demons and fire elementals breed every time they attack, and nothing caps them when they're wild.</p>}
            <p>CoreScale's Population Guard keeps this from happening again. To rescue this world, put the autosave into a free slot and thin out its wild creatures.</p>
          </div>
        ) : (
          <p className="text-xs text-wb-subtext0 mt-1">Nothing in the log explains it. If it keeps happening, copy the report below and include it when you ask for help.</p>
        )}
      </div>
      {c && (
        <button className="btn-primary flex-shrink-0" onClick={() => { openSlots({ autosaveId: c.id }); navigate('slots') }}>
          <Scissors size={14} /> Thin out its creatures
        </button>
      )}
    </section>
  )
}

// The game gave up on a save and started a fresh world: almost always a world made with a mod that's
// switched off now (its creatures or items no longer exist). Save Slots can find which one and fix it.
function WorldLoadCard() {
  const navigate = useAppStore(st => st.navigate)
  const openSlots = useSlotsTarget(st => st.open)
  return (
    <section className="card p-4 flex items-start gap-3 border-wb-red/50" role="status">
      <AlertTriangle size={18} className="text-wb-red flex-shrink-0 mt-0.5" />
      <div className="flex-1 min-w-0 text-sm">
        <div className="text-wb-text font-medium">WorldBox couldn't load a world and started a fresh one instead</div>
        <p className="text-xs text-wb-subtext0 mt-1">
          That usually means the world was made with a mod that's switched off or gone now, so some of its creatures or items don't exist any more.
          Checking your worlds shows which one, and lets you switch that mod back on or take those things out of the world.
        </p>
      </div>
      <button className="btn-primary flex-shrink-0" onClick={() => { openSlots({ checkAll: true }); navigate('slots') }}>
        <Stethoscope size={14} /> Check my worlds
      </button>
    </section>
  )
}

function IssueItem({ issue: i, modName }: { issue: LogIssue; modName?: string }) {
  const [open, setOpen] = useState(false)
  const bad = ['compile-error', 'load-error', 'missing-dependency', 'incompatible', 'disabled-by-error'].includes(i.kind)
  return (
    <div className={`card ${bad ? 'border-wb-red/30' : 'border-wb-surface0'}`}>
      <button onClick={() => setOpen(o => !o)} className="w-full flex items-start gap-3 px-4 py-3 text-left" aria-expanded={open}>
        <ChevronRight size={15} className={`mt-0.5 text-wb-overlay1 transition-transform flex-shrink-0 ${open ? 'rotate-90' : ''}`} />
        <div className="flex-1 min-w-0">
          <div className="flex items-center gap-2 flex-wrap">
            <span className={`text-xs font-semibold ${bad ? 'text-wb-red' : 'text-wb-peach'}`}>{KIND[i.kind]}</span>
            {modName && <span className="text-xs text-wb-subtext1">· {modName}</span>}
            {i.count > 1 && <span className="text-xs text-wb-overlay1">· {i.count} times</span>}
          </div>
          <div className="text-sm text-wb-text mt-0.5 break-words">{i.title}</div>
        </div>
        <span className="text-[11px] text-wb-overlay0 font-mono flex-shrink-0">{i.source}{i.line ? `:${i.line}` : ''}</span>
      </button>
      {open && i.detail && <pre className="px-4 pb-3 pl-11 text-[11px] font-mono text-wb-subtext0 whitespace-pre-wrap break-all selectable max-h-80 overflow-y-auto">{i.detail}</pre>}
    </div>
  )
}

function Stat({ label, value, hint, tone }: { label: string; value: string; hint?: string; tone?: 'ok' | 'warn' | 'bad' }) {
  const cls = tone === 'ok' ? 'text-wb-green' : tone === 'warn' ? 'text-wb-yellow' : tone === 'bad' ? 'text-wb-red' : 'text-wb-text'
  return (
    <div className="card p-4">
      <div className="text-xs text-wb-subtext0 uppercase tracking-wide font-semibold">{label}</div>
      <div className={`text-sm font-medium mt-1.5 ${cls}`}>{value}</div>
      {hint && <div className="text-xs text-wb-overlay1 mt-0.5">{hint}</div>}
    </div>
  )
}

function timeAgo(ms: number): string {
  const s = Math.round((Date.now() - ms) / 1000)
  if (s < 60) return 'Just now'
  if (s < 3600) return `${Math.round(s / 60)} min ago`
  if (s < 86400) return `${Math.round(s / 3600)} h ago`
  return new Date(ms).toLocaleDateString()
}
