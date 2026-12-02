import { useEffect, useMemo, useRef, useState, useSyncExternalStore } from 'react'
import {
  Users, Play, Square, Copy, RefreshCw, Eye, EyeOff, Loader2, LogOut, Globe, Wifi, Shield, UserX, Send, Pause, AlertTriangle, Link2,
} from 'lucide-react'
import PageHeader from '../components/PageHeader'
import WorldView, { type OtherCursor } from '../components/coop/WorldView'
import { coopWorld, loadWorld, resetWorld, subscribeCoop, wireCoop } from '../components/coop/coopStore'
import { useAppStore } from '../store/useAppStore'
import type { CoopSnapshot } from '../../electron/ipc/coop'
import type { HostStatus, ChatLine } from '../../electron/ipc/coopHost'
import type { GuestStatus } from '../../electron/ipc/coopGuest'
import type { GuestLevel, PowerInfo } from '../../electron/ipc/coopCore'

const LEVELS: { id: GuestLevel; label: string; about: string }[] = [
  { id: 'watch', label: 'Watch', about: 'Sees the world, can’t change it.' },
  { id: 'build', label: 'Build', about: 'Creatures, terrain, blessings and other powers that don’t hurt.' },
  { id: 'all', label: 'Everything', about: 'Every power, disasters and bombs too, and pausing the world.' },
]

type Line = ChatLine & { activity?: boolean }

export default function Coop() {
  const [snap, setSnap] = useState<CoopSnapshot | null>(null)
  const [tab, setTab] = useState<'host' | 'join'>('host')
  const [lines, setLines] = useState<{ host: Line[]; guest: Line[] }>({ host: [], guest: [] })

  useEffect(() => {
    wireCoop()
    const api = window.electronAPI.coop
    void api.snapshot().then(s => {
      setSnap(s)
      if (s.guest.state === 'joined') setTab('join')
    })
    void loadWorld('host')
    void loadWorld('guest')
    const offs = [
      api.onHost(h => setSnap(s => (s ? { ...s, host: h } : s))),
      api.onGuest(g => {
        setSnap(s => (s ? { ...s, guest: g } : s))
        if (g.state === 'idle') resetWorld('guest')
      }),
      api.onChat(m => setLines(l => ({ ...l, [m.who]: [...l[m.who], m.line].slice(-200) }))),
    ]
    return () => offs.forEach(f => f())
  }, [])

  if (!snap) return <div className="page"><PageHeader title="Co-op" /></div>

  return (
    <div className="page">
      <PageHeader title="Co-op" subtitle="Play one world together: host yours, or join a friend’s. Guests use god powers in the host’s game, live." />
      <div className="flex gap-1 mb-4" role="tablist">
        {(['host', 'join'] as const).map(t => (
          <button key={t} role="tab" aria-selected={tab === t} onClick={() => setTab(t)}
            className={`px-3 py-1.5 rounded-md text-sm ${tab === t ? 'bg-wb-mauve/15 text-wb-mauve' : 'text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0'}`}>
            {t === 'host' ? 'Host my world' : 'Join a friend'}
            {t === 'host' && snap.host.hosting && <span className="ml-2 text-xs text-wb-green">● live</span>}
            {t === 'join' && snap.guest.state === 'joined' && <span className="ml-2 text-xs text-wb-green">● joined</span>}
          </button>
        ))}
      </div>
      {tab === 'host'
        ? <HostTab snap={snap} setSnap={setSnap} lines={lines.host} />
        : <JoinTab snap={snap} setSnap={setSnap} lines={lines.guest} />}
    </div>
  )
}

// ---------------- hosting ----------------

function HostTab({ snap, setSnap, lines }: { snap: CoopSnapshot; setSnap: React.Dispatch<React.SetStateAction<CoopSnapshot | null>>; lines: Line[] }) {
  const h = snap.host
  const running = useAppStore(s => s.game?.running ?? false)
  const [port, setPort] = useState(String(snap.prefs.port))
  const [internet, setInternet] = useState(snap.prefs.internet)
  const [level, setLevel] = useState<GuestLevel>(snap.prefs.level)
  const [name, setName] = useState(snap.name)
  const [busy, setBusy] = useState(false)
  const [show, setShow] = useState(false)
  const [copied, setCopied] = useState(false)
  const api = window.electronAPI.coop

  // the live map while this tab is open
  useEffect(() => { void api.host.preview(true); return () => { void api.host.preview(false) } }, [])

  const start = async () => {
    setBusy(true)
    try {
      if (name.trim() && name.trim() !== snap.name) await api.setName(name)
      const st = await api.host.start({ port: Number(port), internet, level })
      setSnap(s => (s ? { ...s, host: st, name: name.trim() || s.name } : s))
    } finally { setBusy(false) }
  }
  const stop = async () => { setBusy(true); try { await api.host.stop() } finally { setBusy(false) } }
  const copy = async () => { if (await api.host.copyInvite()) { setCopied(true); setTimeout(() => setCopied(false), 2000) } }

  return (
    <div className="max-w-6xl space-y-4">
      {h.game === 'none' && (
        <div className="card px-4 py-3 text-sm text-wb-yellow border-wb-yellow/30 flex items-start gap-2">
          <AlertTriangle size={16} className="mt-0.5 flex-shrink-0" />
          <span>{running
            ? 'WorldBox is running but CoopHost isn’t answering. Check CoopHost is on in Mods (and the game was started after turning it on).'
            : 'Start WorldBox with CoopHost on to host: guests see and change your game’s world.'}</span>
        </div>
      )}
      {h.error && <div className="card px-4 py-3 text-sm text-wb-red border-wb-red/30">{h.error}</div>}

      {!h.hosting ? (
        <section className="card p-4 space-y-4">
          <div className="grid grid-cols-1 md:grid-cols-3 gap-4">
            <div>
              <label className="label" htmlFor="coop-name">Your name</label>
              <input id="coop-name" className="input w-full" value={name} maxLength={24} onChange={e => setName(e.target.value)} />
            </div>
            <div>
              <label className="label" htmlFor="coop-level">New guests may</label>
              <select id="coop-level" className="input w-full" value={level} onChange={e => setLevel(e.target.value as GuestLevel)}>
                {LEVELS.map(l => <option key={l.id} value={l.id}>{l.label}: {l.about}</option>)}
              </select>
            </div>
            <div>
              <label className="label" htmlFor="coop-port">Port</label>
              <input id="coop-port" className="input w-full" value={port} inputMode="numeric" onChange={e => setPort(e.target.value.replace(/\D/g, '').slice(0, 5))} />
            </div>
          </div>
          <label className="flex items-start gap-3 cursor-pointer">
            <button role="switch" aria-checked={internet} aria-label="Let friends join over the internet" onClick={() => setInternet(!internet)} className={`toggle-track mt-0.5 ${internet ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
              <span className={`toggle-thumb ${internet ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
            </button>
            <span className="text-sm">
              <span className="text-wb-text font-medium">Let friends join over the internet</span>
              <span className="block text-xs text-wb-overlay1 mt-0.5">Asks your router to forward the port (UPnP) while you host, and closes it again when you stop. Off: friends on your home network or on Tailscale can still join. Everything is encrypted either way, and only someone with your invite code gets in.</span>
            </span>
          </label>
          <div className="flex items-center gap-3">
            <button className="btn-primary" disabled={busy || h.game === 'none'} onClick={() => void start()}>
              {busy ? <Loader2 size={15} className="animate-spin" /> : <Play size={15} />} Start hosting
            </button>
            <span className="text-xs text-wb-overlay1">Windows may ask to let WorldBox Studio through the firewall: allow it on private networks.</span>
          </div>
        </section>
      ) : (
        <section className="card p-4 space-y-3">
          <div className="flex items-center gap-2 flex-wrap">
            <Link2 size={15} className="text-wb-mauve" />
            <span className="text-sm font-semibold">Invite code</span>
            <span className="text-xs text-wb-overlay1">Send it to your friends; they paste it in Studio’s Co-op page under “Join a friend”.</span>
            <button className="btn-ghost text-xs py-1 ml-auto" onClick={() => void stop()} disabled={busy}><Square size={13} /> Stop hosting</button>
          </div>
          <div className="flex items-center gap-2">
            <code className="flex-1 min-w-0 truncate rounded-md bg-wb-crust border border-wb-surface1 px-3 py-2 text-sm font-mono text-wb-text">
              {show ? h.invite : '••••••••••••••••••••••••••••••••••••'}
            </code>
            <button className="btn-ghost p-2" title={show ? 'Hide' : 'Show'} onClick={() => setShow(!show)}>{show ? <EyeOff size={15} /> : <Eye size={15} />}</button>
            <button className="btn-outline py-1.5" onClick={() => void copy()}><Copy size={14} /> {copied ? 'Copied' : 'Copy'}</button>
            <button className="btn-ghost py-1.5" title="Make a new code: the old one stops working, guests already in stay" onClick={() => void api.host.newInvite()}><RefreshCw size={14} /> New code</button>
          </div>
          <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-wb-overlay1">
            {h.addrs.map(a => (
              <span key={a.addr} className="flex items-center gap-1">
                {a.kind === 'internet' ? <Globe size={12} /> : a.kind === 'tailscale' ? <Shield size={12} /> : <Wifi size={12} />}
                {a.kind === 'internet' ? 'Internet' : a.kind === 'tailscale' ? 'Tailscale' : 'Home network'}
              </span>
            ))}
            {h.internet.wanted && h.internet.state === 'working' && <span className="flex items-center gap-1"><Loader2 size={12} className="animate-spin" /> asking the router…</span>}
            {h.internet.state === 'failed' && <span className="text-wb-yellow">Internet: {h.internet.detail}</span>}
          </div>
        </section>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-[1fr_320px] gap-4">
        <section className="card p-2">
          <WorldView who="host" hostName={snap.name} className="h-[460px]" />
        </section>
        <div className="space-y-4">
          <section className="card p-3">
            <div className="flex items-center gap-2 text-sm font-semibold mb-2"><Users size={15} className="text-wb-mauve" /> Guests <span className="text-wb-overlay1 font-normal">{h.guests.length}</span></div>
            {h.guests.length === 0 && <p className="text-xs text-wb-overlay1">{h.hosting ? 'Nobody yet. Send your invite code.' : 'Start hosting to let friends in.'}</p>}
            <ul className="space-y-2">
              {h.guests.map(g => (
                <li key={g.id} className="flex items-center gap-2 text-sm">
                  <span className="w-2.5 h-2.5 rounded-full flex-shrink-0" style={{ background: g.color }} />
                  <span className="flex-1 min-w-0 truncate" title={g.addr}>{g.name}</span>
                  <select aria-label={`What ${g.name} may do`} className="input w-28 flex-none py-1 px-2 text-xs" value={g.level} onChange={e => void api.host.setLevel(g.id, e.target.value as GuestLevel)}>
                    {LEVELS.map(l => <option key={l.id} value={l.id} title={l.about}>{l.label}</option>)}
                  </select>
                  <button className="btn-ghost p-1.5 hover:text-wb-red" title={`Remove ${g.name}`} onClick={() => void api.host.kick(g.id)}><UserX size={14} /></button>
                </li>
              ))}
            </ul>
          </section>
          <ChatBox lines={lines} onSend={t => void api.host.chat(t)} disabled={!h.hosting} />
        </div>
      </div>
    </div>
  )
}

// ---------------- joining ----------------

function JoinTab({ snap, setSnap, lines }: { snap: CoopSnapshot; setSnap: React.Dispatch<React.SetStateAction<CoopSnapshot | null>>; lines: Line[] }) {
  const g = snap.guest
  const [code, setCode] = useState('')
  const [name, setName] = useState(snap.name)
  const api = window.electronAPI.coop

  const join = async () => {
    const st = await api.guest.join(code, name)
    setSnap(s => (s ? { ...s, guest: st } : s))
  }

  if (g.state !== 'joined') {
    return (
      <section className="card p-4 max-w-2xl space-y-3">
        {g.message && <p className={`text-sm ${g.state === 'left' ? 'text-wb-yellow' : 'text-wb-red'}`}>{g.message}</p>}
        <div>
          <label className="label" htmlFor="join-code">Invite code</label>
          <input id="join-code" className="input w-full font-mono" placeholder="WBX1-…" value={code} onChange={e => setCode(e.target.value)} />
        </div>
        <div>
          <label className="label" htmlFor="join-name">Your name</label>
          <input id="join-name" className="input w-64" value={name} maxLength={24} onChange={e => setName(e.target.value)} />
        </div>
        <button className="btn-primary" disabled={g.state === 'connecting' || !code.trim()} onClick={() => void join()}>
          {g.state === 'connecting' ? <Loader2 size={15} className="animate-spin" /> : <Users size={15} />} Join
        </button>
        <p className="text-xs text-wb-overlay1">You don’t need the host’s mods or world: you see their world here and your powers happen in their game.</p>
      </section>
    )
  }
  return <GuestPlay g={g} lines={lines} />
}

function GuestPlay({ g, lines }: { g: GuestStatus; lines: Line[] }) {
  const api = window.electronAPI.coop
  const version = useSyncExternalStore(subscribeCoop, () => coopWorld('guest').version)
  const catalog = coopWorld('guest').catalog
  const state = coopWorld('guest').state as { year?: number; paused?: boolean; population?: number; name?: string } | null
  const level = g.you?.level ?? 'watch'
  const [tabId, setTabId] = useState<string | null>(null)
  const [power, setPower] = useState<PowerInfo | null>(null)
  const [size, setSize] = useState(3)
  const [cursors, setCursors] = useState<OtherCursor[]>([])
  const [toast, setToast] = useState<string | null>(null)
  const toastTimer = useRef<number>()

  useEffect(() => {
    const offs = [
      api.onCursors(m => setCursors(m.list)),
      api.onAck(a => {
        if (a.ok || !a.error || a.error === 'slow down') return
        setToast(a.error)
        window.clearTimeout(toastTimer.current)
        toastTimer.current = window.setTimeout(() => setToast(null), 3000)
      }),
    ]
    return () => offs.forEach(f => f())
  }, [])

  const tabs = catalog?.tabs ?? []
  const tab = tabs.find(t => t.id === tabId) ?? tabs[0]
  const allowed = (p: PowerInfo) => level === 'all' || (level === 'build' && !p.harm)
  const brushes = useMemo(() => (catalog?.brushes?.length ? catalog.brushes : [1, 2, 3, 5, 8, 12]), [catalog])
  const usable = power && allowed(power) ? power : null

  return (
    <div className="space-y-3" data-version={version}>
      <div className="flex items-center gap-3 flex-wrap text-sm">
        <span className="font-semibold">{g.world?.name || state?.name || 'World'}</span>
        <span className="text-wb-overlay1">hosted by {g.host}</span>
        {state?.year != null && <span className="text-wb-subtext0 tabular-nums">year {state.year}</span>}
        {state?.population != null && <span className="text-wb-subtext0 tabular-nums">{state.population.toLocaleString()} alive</span>}
        {state?.paused && <span className="text-wb-yellow">paused</span>}
        <span className="flex items-center gap-1 text-xs text-wb-overlay1"><span className="w-2 h-2 rounded-full" style={{ background: g.you?.color }} /> you: {g.you?.name} · {LEVELS.find(l => l.id === level)?.label}</span>
        <span className="flex-1" />
        {level === 'all' && <button className="btn-ghost py-1 text-xs" onClick={() => api.guest.pause(!state?.paused)}><Pause size={13} /> {state?.paused ? 'Resume' : 'Pause'}</button>}
        <button className="btn-ghost py-1 text-xs" onClick={() => void api.guest.leave()}><LogOut size={13} /> Leave</button>
      </div>

      <div className="grid grid-cols-1 xl:grid-cols-[1fr_300px] gap-3">
        <div className="space-y-2">
          <div className="relative">
            <WorldView who="guest" hostName={g.host} className="h-[560px]" tool={usable ? { power: usable, size } : null} cursors={cursors}
              onAct={(x, y, first) => usable && api.guest.act(usable.id, x, y, size, first)} onCursor={(x, y) => api.guest.cursor(x, y)} />
            {toast && <div className="absolute top-2 left-1/2 -translate-x-1/2 card px-3 py-1.5 text-xs text-wb-yellow border-wb-yellow/30">{toast}</div>}
          </div>
          <p className="text-xs text-wb-overlay1">Scroll to zoom. Drag with the right mouse button to move{usable ? `; left-click${usable.hold ? ' or drag' : ''} to use ${usable.name}` : '; pick a power below to use it'}.</p>
        </div>

        <div className="space-y-3">
          <section className="card p-3">
            {level === 'watch' && <p className="text-xs text-wb-overlay1 mb-2">The host has you watching. They can let you use powers from their Co-op page.</p>}
            <div className="flex flex-wrap gap-1 mb-2">
              {tabs.map(t => (
                <button key={t.id} onClick={() => setTabId(t.id)} className={`px-2 py-1 rounded text-xs ${t === tab ? 'bg-wb-mauve/15 text-wb-mauve' : 'text-wb-subtext0 hover:bg-wb-surface0'}`}>{t.name}</button>
              ))}
            </div>
            <div className="grid grid-cols-6 gap-1 max-h-64 overflow-y-auto pr-1">
              {tab?.powers.map(p => {
                const ok = allowed(p)
                const on = power?.id === p.id
                return (
                  <button key={p.id} title={`${p.name}${p.harm ? ' (harmful)' : ''}${ok ? '' : ' — not allowed for you'}`} disabled={!ok}
                    onClick={() => setPower(on ? null : p)}
                    className={`relative aspect-square rounded border flex items-center justify-center ${on ? 'border-wb-mauve bg-wb-mauve/15' : 'border-wb-surface1 bg-wb-crust hover:border-wb-overlay0'} disabled:opacity-30`}>
                    {p.icon ? <img src={`data:image/png;base64,${p.icon}`} alt={p.name} className="w-7 h-7 pixelated" /> : <span className="text-[9px] leading-tight text-center px-0.5">{p.name}</span>}
                    {p.harm && <span className="absolute top-0.5 right-0.5 w-1.5 h-1.5 rounded-full bg-wb-red" />}
                  </button>
                )
              })}
            </div>
            {usable && (
              <div className="mt-3 text-xs">
                <div className="text-wb-text font-medium">{usable.name}</div>
                {usable.sizes && (
                  <label className="flex items-center gap-2 mt-1 text-wb-subtext0">Brush
                    <input type="range" min={0} max={brushes.length - 1} value={Math.max(0, brushes.indexOf(size))} onChange={e => setSize(brushes[Number(e.target.value)])} className="flex-1 accent-[#cba6f7]" />
                    <span className="tabular-nums w-5 text-right">{size}</span>
                  </label>
                )}
              </div>
            )}
          </section>
          <ChatBox lines={lines} onSend={t => void api.guest.chat(t)} />
        </div>
      </div>
    </div>
  )
}

// ---------------- chat ----------------

function ChatBox({ lines, onSend, disabled }: { lines: Line[]; onSend: (t: string) => void; disabled?: boolean }) {
  const [text, setText] = useState('')
  const end = useRef<HTMLDivElement>(null)
  useEffect(() => { end.current?.scrollIntoView({ block: 'nearest' }) }, [lines.length])
  const send = () => { const t = text.trim(); if (t) { onSend(t); setText('') } }
  return (
    <section className="card p-3 flex flex-col h-64">
      <div className="text-sm font-semibold mb-2">Chat & activity</div>
      <div className="flex-1 overflow-y-auto space-y-1 text-xs pr-1">
        {lines.length === 0 && <p className="text-wb-overlay1">Nothing yet.</p>}
        {lines.map((l, i) => (
          <div key={i} className={l.system || l.activity ? 'text-wb-overlay1' : 'text-wb-text'}>
            {l.from && <span className="font-semibold" style={{ color: l.color }}>{l.from}{l.activity ? '' : ':'} </span>}
            {l.activity ? <span>used {l.text}</span> : l.text}
          </div>
        ))}
        <div ref={end} />
      </div>
      <div className="flex gap-1 mt-2">
        <input className="input flex-1 py-1.5 text-xs" placeholder={disabled ? 'Start hosting to chat' : 'Say something…'} value={text} disabled={disabled} maxLength={300}
          onChange={e => setText(e.target.value)} onKeyDown={e => { if (e.key === 'Enter') send() }} />
        <button className="btn-ghost p-2" onClick={send} disabled={disabled} aria-label="Send"><Send size={14} /></button>
      </div>
    </section>
  )
}
