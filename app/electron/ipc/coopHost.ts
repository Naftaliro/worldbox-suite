/**
 * Hosting co-op from Studio: the link to the game on this PC (CoopHost's bridge), the server
 * guests connect to, and what each guest may do. Pure Node apart from what's passed in, so the
 * tests run a host and guests against a fake game.
 */
import crypto from 'crypto'
import net from 'net'
import os from 'os'
import { EventEmitter } from 'events'
import { promises as fs } from 'fs'
import zlib from 'zlib'
import {
  acceptSecure, applyDecoded, decodeMapUpdate, cleanName, encodeFullLayer, encodeInvite, FrameReader, GUEST_COLORS, HOST_COLOR, uniqueName, KIND_JSON, KIND_MAP, KIND_ZJSON,
  mayUse, parsePayload, RateLimit, SecureChannel, DEFAULT_HOST_PORT,
  type Catalog, type GuestLevel, type MapLayer, type MapUpdate, type PowerInfo,
} from './coopCore'

// ---------------- the game's side: CoopHost's local link ----------------

export interface BridgeInfo { port: number; token: string; pid?: number; version?: string; listening?: boolean }

/**
 * Studio's end of the link to the game (127.0.0.1 only). Emits 'json' (msg), 'map' (deflated
 * bytes), 'up', 'down'. Frames: u32 little-endian length, kind byte, payload.
 */
export class GameBridge extends EventEmitter {
  private socket: net.Socket | null = null
  private connecting = false
  connected = false

  async connect(info: BridgeInfo): Promise<boolean> {
    if (this.connected || this.connecting) return this.connected
    this.connecting = true
    try {
      const s = await new Promise<net.Socket>((resolve, reject) => {
        const c = net.connect({ host: '127.0.0.1', port: info.port })
        const t = setTimeout(() => { c.destroy(); reject(new Error('timed out')) }, 3000)
        c.once('connect', () => { clearTimeout(t); resolve(c) })
        c.once('error', e => { clearTimeout(t); reject(e) })
      })
      s.setNoDelay(true)
      const reader = new FrameReader(true, 64 * 1024 * 1024)
      s.on('data', d => {
        let frames: Buffer[]
        try { frames = reader.push(d) } catch { s.destroy(); return }
        for (const f of frames) {
          const kind = f[0]
          const body = f.subarray(1)
          if (kind === KIND_JSON) {
            try { this.emit('json', JSON.parse(body.toString('utf8'))) } catch { /* ignore a bad message */ }
          } else if (kind === KIND_MAP) this.emit('map', Buffer.from(body))
        }
      })
      s.on('close', () => {
        if (this.socket === s) { this.socket = null; this.connected = false; this.emit('down') }
      })
      s.on('error', () => { /* 'close' follows */ })
      this.socket = s
      this.connected = true
      this.send({ t: 'auth', token: info.token })
      this.emit('up')
      return true
    } catch {
      return false
    } finally {
      this.connecting = false
    }
  }

  send(msg: unknown) {
    if (!this.socket) return
    const body = Buffer.from(JSON.stringify(msg), 'utf8')
    const head = Buffer.alloc(5)
    head.writeUInt32LE(body.length + 1, 0)
    head[4] = KIND_JSON
    this.socket.write(Buffer.concat([head, body]))
  }

  close() { this.socket?.destroy(); this.socket = null; this.connected = false }
}

export async function readBridgeInfo(file: string): Promise<BridgeInfo | null> {
  try {
    const j = JSON.parse((await fs.readFile(file, 'utf8')).replace(/^﻿/, ''))
    if (typeof j.port !== 'number' || typeof j.token !== 'string' || j.token.length < 32) return null
    return j
  } catch { return null }
}

// ---------------- addresses for the invite ----------------

const VIRTUAL = /vethernet|virtualbox|vmware|wsl|hyper-v|loopback|docker|vpn|zerotier|hamachi/i

/** This PC's addresses a guest might reach: Tailscale first (works from anywhere), then the home network. */
export function localAddresses(ifaces = os.networkInterfaces()): { tailscale: string[]; lan: string[] } {
  const tailscale: string[] = []
  const lan: string[] = []
  for (const [name, list] of Object.entries(ifaces)) {
    for (const a of list ?? []) {
      if (a.internal || a.family !== 'IPv4') continue
      const [p, q] = a.address.split('.').map(Number)
      if (p === 100 && q >= 64 && q <= 127) { tailscale.push(a.address); continue }
      if (p === 169 && q === 254) continue
      const priv = p === 10 || (p === 192 && q === 168) || (p === 172 && q >= 16 && q <= 31)
      if (!priv || VIRTUAL.test(name)) continue
      lan.push(a.address)
    }
  }
  lan.sort((a, b) => rank(a) - rank(b))
  return { tailscale, lan }
}

function rank(a: string) { return a.startsWith('192.168.') ? 0 : a.startsWith('10.') ? 1 : 2 }

// ---------------- the host ----------------

export interface GuestRow { id: string; name: string; color: string; level: GuestLevel; addr: string; joinedAt: number }
export interface HostStatus {
  game: 'none' | 'linked'
  hosting: boolean
  port: number
  invite: string | null
  addrs: { kind: 'internet' | 'tailscale' | 'lan'; addr: string }[]
  internet: { wanted: boolean; state: 'off' | 'working' | 'open' | 'failed'; detail?: string }
  defaultLevel: GuestLevel
  guests: GuestRow[]
  world: { name: string; w: number; h: number } | null
  error: string | null
}

export interface ChatLine { at: number; from: string; color: string; text: string; system?: boolean }

interface Guest extends GuestRow {
  ch: SecureChannel
  acts: RateLimit
  cursors: RateLimit
  chats: RateLimit
  needsFull: boolean
  cursor: { x: number; y: number } | null
}

/** How much a guest may fall behind before world updates wait for it (bytes queued on its connection). */
const BACKLOG_STATE = 512 * 1024
const BACKLOG_MAP = 4 * 1024 * 1024
const MAX_GUESTS = 8

export interface PortOpener {
  open(port: number): Promise<{ externalIp: string | null }>
  close(port: number): Promise<void>
}

export class CoopHost extends EventEmitter {
  readonly bridge = new GameBridge()
  private server: net.Server | null = null
  private secret: Buffer | null = null
  private guests = new Map<string, Guest>()
  private layers: (MapLayer | null)[] = [null, null]
  private hello: { catalog?: Catalog; world?: { name: string; w: number; h: number } | null } = {}
  private powers = new Map<string, PowerInfo>()
  private lastState: unknown = null
  private lastStateZ: Buffer | null = null
  private cursorTimer: NodeJS.Timeout | null = null
  private colorNext = 0
  private status: HostStatus

  constructor(private opts: { port?: number; defaultLevel?: GuestLevel; portOpener?: PortOpener; hostName?: () => string; bindAddress?: string } = {}) {
    super()
    this.status = {
      game: 'none', hosting: false, port: opts.port ?? DEFAULT_HOST_PORT, invite: null, addrs: [],
      internet: { wanted: false, state: 'off' }, defaultLevel: opts.defaultLevel ?? 'build', guests: [], world: null, error: null,
    }
    this.bridge.on('up', () => { this.status.game = 'linked'; this.bridge.send({ t: 'hello' }); this.syncGame(); this.changed() })
    this.bridge.on('down', () => { this.status.game = 'none'; this.changed() })
    this.bridge.on('json', m => this.fromGame(m))
    this.bridge.on('map', d => this.mapFromGame(d))
  }

  getStatus(): HostStatus { return { ...this.status, guests: [...this.guests.values()].map(rowOf), addrs: [...this.status.addrs] } }
  getLayers() { return this.layers }
  getState() { return this.lastState }
  getCatalog() { return this.hello.catalog ?? null }

  private changed() { this.emit('status', this.getStatus()) }

  /** Start hosting: a new invite secret, the server on `port`, and (if wanted) the router port opened. */
  async start(o: { port?: number; internet?: boolean; defaultLevel?: GuestLevel } = {}): Promise<HostStatus> {
    if (this.status.hosting) return this.getStatus()
    if (o.port) this.status.port = o.port
    if (o.defaultLevel) this.status.defaultLevel = o.defaultLevel
    this.status.error = null
    this.secret = crypto.randomBytes(16)
    try {
      this.server = await new Promise<net.Server>((resolve, reject) => {
        const srv = net.createServer(s => void this.accept(s))
        srv.once('error', reject)
        srv.listen(this.status.port, this.opts.bindAddress ?? '0.0.0.0', () => { srv.off('error', reject); resolve(srv) })
      })
      this.server.on('error', () => { /* keep serving the guests already in */ })
    } catch (e) {
      const code = (e as NodeJS.ErrnoException).code
      this.status.error = code === 'EADDRINUSE' ? `Port ${this.status.port} is already in use by another program. Pick another port in the Co-op settings.` : `Couldn't start hosting: ${(e as Error).message}`
      this.changed()
      return this.getStatus()
    }
    this.status.hosting = true
    this.status.internet = { wanted: !!o.internet, state: o.internet ? 'working' : 'off' }
    this.refreshInvite()
    this.bridge.send({ t: 'hosting', on: true })
    this.syncGame()
    this.cursorTimer = setInterval(() => this.broadcastCursors(), 200)
    this.cursorTimer.unref?.()
    this.system('Hosting started.')
    this.changed()
    if (o.internet) void this.openInternet()
    return this.getStatus()
  }

  async stop(): Promise<void> {
    if (!this.status.hosting) return
    for (const g of this.guests.values()) { g.ch.sendJson({ t: 'bye', reason: 'The host stopped hosting.' }); g.ch.close() }
    this.guests.clear()
    this.server?.close()
    this.server = null
    if (this.cursorTimer) clearInterval(this.cursorTimer)
    this.cursorTimer = null
    if (this.status.internet.state === 'open' && this.opts.portOpener) await this.opts.portOpener.close(this.status.port).catch(() => {})
    this.status.hosting = false
    this.status.invite = null
    this.status.addrs = []
    this.status.internet = { wanted: false, state: 'off' }
    this.secret = null
    this.bridge.send({ t: 'hosting', on: false })
    this.syncGame()
    this.changed()
  }

  /** A new invite code: guests already in stay, the old code stops working. */
  newInvite() {
    if (!this.status.hosting) return
    this.secret = crypto.randomBytes(16)
    this.refreshInvite()
    this.changed()
  }

  setDefaultLevel(level: GuestLevel) { this.status.defaultLevel = level; this.changed() }

  setLevel(id: string, level: GuestLevel) {
    const g = this.guests.get(id)
    if (!g) return
    g.level = level
    g.ch.sendJson({ t: 'level', level })
    this.syncGame()
    this.changed()
  }

  kick(id: string) {
    const g = this.guests.get(id)
    if (!g) return
    g.ch.sendJson({ t: 'bye', reason: 'The host removed you from the world.' })
    g.ch.close()
    this.dropGuest(g, `${g.name} was removed by the host.`)
  }

  /** The host's own chat line (from Studio). */
  chat(text: string) {
    const t = String(text ?? '').trim().slice(0, 300)
    if (!t) return
    this.chatLine({ at: Date.now(), from: this.opts.hostName?.() || 'Host', color: HOST_COLOR, text: t })
  }

  private refreshInvite() {
    if (!this.secret) return
    const bound = this.opts.bindAddress && this.opts.bindAddress !== '0.0.0.0' ? this.opts.bindAddress : null
    const { tailscale, lan } = bound ? { tailscale: [], lan: [bound] } : localAddresses()
    const addrs: HostStatus['addrs'] = []
    const ext = this.status.internet.state === 'open' ? this.status.internet.detail : undefined
    if (ext) addrs.push({ kind: 'internet', addr: ext })
    for (const a of tailscale) addrs.push({ kind: 'tailscale', addr: a })
    for (const a of lan) addrs.push({ kind: 'lan', addr: a })
    if (addrs.length === 0) addrs.push({ kind: 'lan', addr: '127.0.0.1' })
    this.status.addrs = addrs
    this.status.invite = encodeInvite({ secret: this.secret, port: this.status.port, addrs: addrs.map(a => a.addr) })
  }

  private async openInternet() {
    if (!this.opts.portOpener) { this.status.internet = { wanted: true, state: 'failed', detail: 'Not available.' }; this.changed(); return }
    try {
      const r = await this.opts.portOpener.open(this.status.port)
      if (!this.status.hosting) return
      this.status.internet = r.externalIp ? { wanted: true, state: 'open', detail: r.externalIp } : { wanted: true, state: 'failed', detail: 'The router opened the port but didn’t say its internet address.' }
    } catch (e) {
      this.status.internet = { wanted: true, state: 'failed', detail: (e as Error).message }
    }
    this.refreshInvite()
    this.changed()
  }

  // ---------- guests ----------

  private async accept(socket: net.Socket) {
    socket.setNoDelay(true)
    const addr = (socket.remoteAddress ?? '').replace(/^::ffff:/, '')
    if (!this.secret || this.guests.size >= MAX_GUESTS) { socket.destroy(); return }
    let ch: SecureChannel
    try { ch = await acceptSecure(socket, this.secret) } catch { socket.destroy(); return }
    // the first message must be a join, soon
    const timer = setTimeout(() => ch.close(), 8000)
    ch.once('message', (kind: number, data: Buffer) => {
      clearTimeout(timer)
      let m: { t?: string; name?: string } | null
      try { m = parsePayload(kind, data) as { t?: string; name?: string } | null } catch { m = null }
      if (!m || m.t !== 'join' || !this.status.hosting) { ch.close(); return }
      this.addGuest(ch, cleanName(m.name), addr)
    })
    ch.on('close', () => clearTimeout(timer))
  }

  private addGuest(ch: SecureChannel, asked: string, addr: string) {
    const id = crypto.randomBytes(6).toString('hex')
    const name = uniqueName(asked, [this.opts.hostName?.() || 'Host', ...[...this.guests.values()].map(x => x.name)])
    const color = GUEST_COLORS[this.colorNext++ % GUEST_COLORS.length]
    const g: Guest = {
      id, name, color, level: this.status.defaultLevel, addr, joinedAt: Date.now(), ch,
      acts: new RateLimit(30, 60), cursors: new RateLimit(15, 30), chats: new RateLimit(1, 5), needsFull: false, cursor: null,
    }
    this.guests.set(id, g)
    ch.sendJson({ t: 'welcome', id, name, color, level: g.level, host: this.opts.hostName?.() || 'Host' })
    this.sendWorld(g)
    ch.on('message', (kind: number, data: Buffer) => {
      let m: Record<string, unknown> | null = null
      try { m = parsePayload(kind, data) as Record<string, unknown> } catch { /* ignore */ }
      if (m) this.fromGuest(g, m)
    })
    ch.on('close', () => this.dropGuest(g, `${g.name} left.`))
    this.syncGame()
    this.system(`${name} joined.`)
    this.changed()
  }

  private dropGuest(g: Guest, why: string) {
    if (this.guests.get(g.id) !== g) return
    this.guests.delete(g.id)
    this.syncGame()
    this.system(why)
    this.changed()
  }

  /** Everything a guest needs to draw the world: powers, the full picture, the latest state. */
  private sendWorld(g: Guest) {
    if (this.hello.catalog || this.hello.world) g.ch.sendJson({ t: 'hello', world: this.hello.world ?? null, catalog: this.hello.catalog ?? null }, true)
    this.layers.forEach((L, i) => { if (L) g.ch.send(KIND_MAP, encodeFullLayer(i, L)) })
    if (this.lastStateZ) g.ch.send(KIND_ZJSON, this.lastStateZ)
    g.needsFull = false
  }

  private fromGuest(g: Guest, m: Record<string, unknown>) {
    switch (m.t) {
      case 'act': {
        const power = this.powers.get(String(m.power))
        const seq = m.seq
        if (!mayUse(g.level, power)) { g.ch.sendJson({ t: 'ack', seq, ok: false, error: g.level === 'watch' ? 'You’re watching: the host hasn’t let you change the world.' : 'The host hasn’t allowed that power for you.' }); return }
        if (!g.acts.take()) { g.ch.sendJson({ t: 'ack', seq, ok: false, error: 'slow down' }); return }
        const x = Math.trunc(Number(m.x)), y = Math.trunc(Number(m.y)), size = Math.max(0, Math.min(50, Math.trunc(Number(m.size) || 1)))
        if (!Number.isFinite(x) || !Number.isFinite(y)) return
        this.bridge.send({ t: 'act', gid: g.id, guest: g.name, seq, power: power!.id, x, y, size, first: m.first !== false })
        if (m.first !== false) this.emit('activity', { at: Date.now(), from: g.name, color: g.color, text: power!.name })
        return
      }
      case 'cursor': {
        if (!g.cursors.take()) return
        const x = Number(m.x), y = Number(m.y)
        g.cursor = Number.isFinite(x) && Number.isFinite(y) ? { x, y } : null
        if (g.cursor) this.bridge.send({ t: 'cursor', id: g.id, name: g.name, color: g.color, x, y })
        return
      }
      case 'pause': {
        if (g.level !== 'all') return
        this.bridge.send({ t: 'pause', on: !!m.on, guest: g.name })
        return
      }
      case 'chat': {
        if (!g.chats.take()) return
        const text = String(m.text ?? '').trim().slice(0, 300)
        if (text) this.chatLine({ at: Date.now(), from: g.name, color: g.color, text })
        return
      }
      case 'resync':
        g.needsFull = true
        return
    }
  }

  private chatLine(line: ChatLine) {
    for (const g of this.guests.values()) g.ch.sendJson({ t: 'chat', ...line })
    this.emit('chat', line)
    if (!line.system) this.bridge.send({ t: 'log', text: `${line.from}: ${line.text}` })
  }

  private system(text: string) {
    this.chatLine({ at: Date.now(), from: '', color: '#a6adc8', text, system: true })
  }

  private broadcastCursors() {
    if (this.guests.size < 2) return
    const list = [...this.guests.values()].filter(g => g.cursor).map(g => ({ id: g.id, name: g.name, color: g.color, ...g.cursor! }))
    for (const g of this.guests.values()) g.ch.sendJson({ t: 'cursors', list: list.filter(c => c.id !== g.id) })
  }

  /** Tell the game who's here (its panel and cursors) and whether to stream the world. */
  private syncGame() {
    this.bridge.send({ t: 'guests', list: [...this.guests.values()].map(g => ({ id: g.id, name: g.name, level: g.level })) })
    this.bridge.send({ t: 'stream', on: this.status.hosting || this.preview })
  }

  private preview = false
  /** Studio's own window shows the live map (the host's view of what guests see), hosting or not. */
  setPreview(on: boolean) { this.preview = on; this.syncGame() }

  // ---------- from the game ----------

  private fromGame(m: Record<string, unknown>) {
    switch (m.t) {
      case 'hello': {
        this.hello = { catalog: (m.catalog as Catalog) ?? undefined, world: (m.world as HostStatus['world']) ?? null }
        this.powers.clear()
        for (const tab of this.hello.catalog?.tabs ?? []) for (const p of tab.powers) this.powers.set(p.id, p)
        this.status.world = this.hello.world ?? null
        this.layers = [null, null]
        for (const g of this.guests.values()) g.ch.sendJson({ t: 'hello', world: this.hello.world ?? null, catalog: this.hello.catalog ?? null }, true)
        if (this.status.hosting) this.bridge.send({ t: 'hosting', on: true })
        this.syncGame()
        this.emit('hello', this.hello)
        this.changed()
        return
      }
      case 'state': {
        this.lastState = m
        const z = zlib.deflateRawSync(Buffer.from(JSON.stringify(m)), { level: 3 })
        this.lastStateZ = z
        for (const g of this.guests.values()) if (g.ch.backlog < BACKLOG_STATE) g.ch.send(KIND_ZJSON, z)
        this.emit('state', m)
        return
      }
      case 'ack': {
        const g = this.guests.get(String(m.gid))
        g?.ch.sendJson({ t: 'ack', seq: m.seq, ok: m.ok, error: m.error })
        return
      }
      case 'startHosting':
        void this.start({ internet: this.status.internet.wanted })
        return
      case 'stopHosting':
        void this.stop()
        return
    }
  }

  private mapFromGame(d: Buffer) {
    let u: MapUpdate
    try { u = applyDecoded(this.layers, decodeMapUpdate(d)) } catch { return }
    for (const g of this.guests.values()) {
      if (g.needsFull || g.ch.backlog > BACKLOG_MAP) {
        // fallen behind: skip updates, then send the whole picture once it has caught up
        g.needsFull = true
        if (g.ch.backlog < BACKLOG_STATE) this.sendWorld(g)
        continue
      }
      g.ch.send(KIND_MAP, d)
    }
    this.emit('map', u)
  }
}

function rowOf(g: Guest): GuestRow {
  return { id: g.id, name: g.name, color: g.color, level: g.level, addr: g.addr, joinedAt: g.joinedAt }
}
