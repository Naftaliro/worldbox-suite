/**
 * Co-op between two copies of WorldBox Studio: invite codes, the encrypted connection and the
 * rules for what a guest may do. Pure Node (no Electron), so the tests run it directly.
 *
 * The connection: plain TCP. The guest opens with a short clear-text hello (a version, a random
 * nonce); the host answers with its own nonce. Both derive two AES-256-GCM keys (one per
 * direction) from the invite's 128-bit secret and both nonces with HKDF-SHA256, and from then on
 * every frame is encrypted and authenticated with a per-direction counter as its IV. Someone
 * without the invite can't read the traffic, can't forge or replay a frame, and can't guess their
 * way in (the guest's first encrypted frame fails to open and the host drops the connection).
 */
import crypto from 'crypto'
import net from 'net'
import { EventEmitter } from 'events'
import zlib from 'zlib'

export const PROTOCOL = 1
export const DEFAULT_HOST_PORT = 27780
export const MAX_FRAME = 32 * 1024 * 1024
const HELLO_MAGIC = 'WBXCOOP'

// ---------------- invite codes ----------------

export interface Invite {
  secret: Buffer // 16 bytes
  port: number
  addrs: string[] // IPv4 or IPv6, most likely to work first
}

const INVITE_PREFIX = 'WBX1-'

/** A short code to paste: WBX1- then base64url of version, secret, port and addresses. */
export function encodeInvite(inv: Invite): string {
  if (inv.secret.length !== 16) throw new Error('secret must be 16 bytes')
  const parts: Buffer[] = [Buffer.from([1]), inv.secret, u16(inv.port), Buffer.from([Math.min(inv.addrs.length, 8)])]
  for (const a of inv.addrs.slice(0, 8)) {
    if (net.isIPv4(a)) parts.push(Buffer.from([4]), Buffer.from(a.split('.').map(Number)))
    else if (net.isIPv6(a)) parts.push(Buffer.from([6]), ipv6Bytes(a))
  }
  return INVITE_PREFIX + Buffer.concat(parts).toString('base64url')
}

export function decodeInvite(code: string): Invite | null {
  const s = code.trim().replace(/\s+/g, '')
  if (!s.toUpperCase().startsWith(INVITE_PREFIX)) return null
  let b: Buffer
  try { b = Buffer.from(s.slice(INVITE_PREFIX.length), 'base64url') } catch { return null }
  if (b.length < 20 || b[0] !== 1) return null
  const secret = b.subarray(1, 17)
  const port = b.readUInt16BE(17)
  const n = b[19]
  const addrs: string[] = []
  let o = 20
  for (let i = 0; i < n && o < b.length; i++) {
    const kind = b[o++]
    if (kind === 4 && o + 4 <= b.length) { addrs.push([...b.subarray(o, o + 4)].join('.')); o += 4 }
    else if (kind === 6 && o + 16 <= b.length) { addrs.push(ipv6String(b.subarray(o, o + 16))); o += 16 }
    else return null
  }
  if (port < 1 || addrs.length === 0) return null
  return { secret: Buffer.from(secret), port, addrs }
}

function u16(n: number) { const b = Buffer.alloc(2); b.writeUInt16BE(n); return b }

function ipv6Bytes(a: string): Buffer {
  const [head, tail] = a.split('::')
  const h = head ? head.split(':') : []
  const t = tail !== undefined ? (tail ? tail.split(':') : []) : []
  const groups = tail !== undefined ? [...h, ...Array(8 - h.length - t.length).fill('0'), ...t] : h
  const b = Buffer.alloc(16)
  groups.forEach((g, i) => b.writeUInt16BE(parseInt(g || '0', 16), i * 2))
  return b
}

function ipv6String(b: Buffer): string {
  const g: string[] = []
  for (let i = 0; i < 16; i += 2) g.push(b.readUInt16BE(i).toString(16))
  return g.join(':')
}

// ---------------- what a guest may do ----------------

export type GuestLevel = 'watch' | 'build' | 'all'

export const LEVELS: { id: GuestLevel; label: string; about: string }[] = [
  { id: 'watch', label: 'Watch', about: 'Sees the world, can’t change it.' },
  { id: 'build', label: 'Build', about: 'Creatures, terrain, blessings and other powers that don’t hurt.' },
  { id: 'all', label: 'Everything', about: 'Every power, disasters and bombs too, and pausing the world.' },
]

export interface PowerInfo { id: string; name: string; icon: string; hold: boolean; interval: number; sizes: boolean; harm: boolean; kind: string }
export interface Catalog { tabs: { id: string; name: string; powers: PowerInfo[] }[]; brushes: number[] }

export function mayUse(level: GuestLevel, power: PowerInfo | undefined): boolean {
  if (!power || level === 'watch') return false
  return level === 'all' || !power.harm
}

/** Simple token bucket: `rate` per second, bursts up to `burst`. */
export class RateLimit {
  private tokens: number
  private last = Date.now()
  constructor(private rate: number, private burst: number) { this.tokens = burst }
  take(now = Date.now()): boolean {
    this.tokens = Math.min(this.burst, this.tokens + ((now - this.last) / 1000) * this.rate)
    this.last = now
    if (this.tokens < 1) return false
    this.tokens -= 1
    return true
  }
}

export function cleanName(s: unknown, max = 24): string {
  const t = typeof s === 'string' ? s : ''
  const out = [...t].filter(c => c >= ' ' && c !== '<' && c !== '>' && c !== '\u007f').join('').trim().slice(0, max)
  return out || 'Guest'
}

// The host's chat colour is the host's alone, so no guest's lines can look like the host's
export const HOST_COLOR = '#cba6f7'
export const GUEST_COLORS = ['#f5c2e7', '#89dceb', '#a6e3a1', '#fab387', '#f9e2af', '#eba0ac', '#94e2d5', '#f38ba8']

// A guest's name as shown to everyone: the name they asked for, numbered when the host or
// another guest already has it ("Alex (2)"), compared without case or surrounding spaces.
// Looks only: what a guest may do comes from its connection and level, never its name
export function uniqueName(wanted: string, taken: readonly string[], max = 24): string {
  const key = (s: string) => s.trim().toLowerCase()
  const used = new Set(taken.map(key))
  if (!used.has(key(wanted))) return wanted
  for (let n = 2; ; n++) {
    const tail = ` (${n})`
    const name = [...wanted].slice(0, Math.max(1, max - tail.length)).join('').trim() + tail
    if (!used.has(key(name))) return name
  }
}

// ---------------- frames ----------------

export const KIND_JSON = 1
export const KIND_MAP = 2 // deflated map blocks, as the game sends them
export const KIND_ZJSON = 3 // deflated JSON (big messages: the power list, world state)

export function jsonPayload(msg: unknown, compress = false): { kind: number; data: Buffer } {
  const raw = Buffer.from(JSON.stringify(msg), 'utf8')
  return compress ? { kind: KIND_ZJSON, data: zlib.deflateRawSync(raw, { level: 3 }) } : { kind: KIND_JSON, data: raw }
}

export function parsePayload(kind: number, data: Buffer): unknown {
  if (kind === KIND_JSON) return JSON.parse(data.toString('utf8'))
  if (kind === KIND_ZJSON) return JSON.parse(zlib.inflateRawSync(data, { maxOutputLength: MAX_FRAME }).toString('utf8'))
  return null
}

/** Splits a byte stream into frames of [u32 length][body]. */
export class FrameReader {
  private buf: Buffer = Buffer.alloc(0)
  constructor(private littleEndian: boolean, private max = MAX_FRAME) {}
  push(chunk: Buffer): Buffer[] {
    this.buf = this.buf.length ? Buffer.concat([this.buf, chunk]) : chunk
    const out: Buffer[] = []
    while (this.buf.length >= 4) {
      const len = this.littleEndian ? this.buf.readUInt32LE(0) : this.buf.readUInt32BE(0)
      if (len < 1 || len > this.max) throw new Error('bad frame length')
      if (this.buf.length < 4 + len) break
      out.push(this.buf.subarray(4, 4 + len))
      this.buf = this.buf.subarray(4 + len)
    }
    return out
  }
}

// ---------------- the encrypted channel ----------------

function keys(secret: Buffer, nonceGuest: Buffer, nonceHost: Buffer) {
  const salt = Buffer.concat([nonceGuest, nonceHost])
  const k = (info: string) => Buffer.from(crypto.hkdfSync('sha256', secret, salt, Buffer.from(info), 32))
  return { g2h: k('wbx-coop guest->host'), h2g: k('wbx-coop host->guest') }
}

/**
 * One end of an encrypted co-op connection, after the handshake. Emits 'message' (kind, data),
 * 'close' and 'error'. `send` encrypts; anything that fails to decrypt closes the connection.
 */
export class SecureChannel extends EventEmitter {
  private sendCounter = 0n
  private recvCounter = 0n
  private reader = new FrameReader(false)
  private closed = false

  constructor(readonly socket: net.Socket, private sendKey: Buffer, private recvKey: Buffer, leftover?: Buffer) {
    super()
    socket.on('data', d => this.onData(d))
    socket.on('close', () => this.finish())
    socket.on('error', e => { this.emit('error', e); this.finish() })
    if (leftover?.length) setImmediate(() => this.onData(leftover))
  }

  get open() { return !this.closed }
  /** Bytes waiting to go out: a slow connection makes this grow, and the host skips droppable updates. */
  get backlog() { return this.socket.writableLength }

  send(kind: number, data: Buffer) {
    if (this.closed) return
    const iv = Buffer.alloc(12)
    iv.writeBigUInt64BE(this.sendCounter++, 4)
    const c = crypto.createCipheriv('aes-256-gcm', this.sendKey, iv)
    const body = Buffer.concat([c.update(Buffer.concat([Buffer.from([kind]), data])), c.final(), c.getAuthTag()])
    const head = Buffer.alloc(4)
    head.writeUInt32BE(body.length)
    this.socket.write(Buffer.concat([head, body]))
  }

  sendJson(msg: unknown, compress = false) {
    const p = jsonPayload(msg, compress)
    this.send(p.kind, p.data)
  }

  close() {
    if (this.closed) return
    this.socket.end()
    setTimeout(() => this.socket.destroy(), 500).unref?.()
    this.finish()
  }

  private finish() {
    if (this.closed) return
    this.closed = true
    this.emit('close')
  }

  private onData(d: Buffer) {
    if (this.closed) return
    let frames: Buffer[]
    try { frames = this.reader.push(d) } catch { this.socket.destroy(); this.finish(); return }
    for (const f of frames) {
      if (f.length < 17) { this.socket.destroy(); this.finish(); return }
      const iv = Buffer.alloc(12)
      iv.writeBigUInt64BE(this.recvCounter++, 4)
      try {
        const dc = crypto.createDecipheriv('aes-256-gcm', this.recvKey, iv)
        dc.setAuthTag(f.subarray(f.length - 16))
        const plain = Buffer.concat([dc.update(f.subarray(0, f.length - 16)), dc.final()])
        this.emit('message', plain[0], plain.subarray(1))
      } catch {
        // wrong key or a tampered frame
        this.socket.destroy()
        this.finish()
        return
      }
    }
  }
}

function helloFrame(nonce: Buffer): Buffer {
  const body = Buffer.concat([Buffer.from(HELLO_MAGIC), Buffer.from([PROTOCOL]), nonce])
  const head = Buffer.alloc(4)
  head.writeUInt32BE(body.length)
  return Buffer.concat([head, body])
}

function readHello(buf: Buffer): { nonce: Buffer; version: number; rest: Buffer } | null | 'more' {
  if (buf.length < 4) return 'more'
  const len = buf.readUInt32BE(0)
  if (len !== HELLO_MAGIC.length + 1 + 16) return null
  if (buf.length < 4 + len) return 'more'
  const body = buf.subarray(4, 4 + len)
  if (body.subarray(0, HELLO_MAGIC.length).toString() !== HELLO_MAGIC) return null
  return { version: body[HELLO_MAGIC.length], nonce: Buffer.from(body.subarray(HELLO_MAGIC.length + 1)), rest: buf.subarray(4 + len) }
}

/** Read the clear-text hello off a fresh socket (a few seconds at most). */
function awaitHello(socket: net.Socket, timeoutMs: number): Promise<{ nonce: Buffer; version: number; rest: Buffer }> {
  return new Promise((resolve, reject) => {
    let buf = Buffer.alloc(0)
    const timer = setTimeout(() => { cleanup(); reject(new Error('timed out')) }, timeoutMs)
    const onData = (d: Buffer) => {
      buf = Buffer.concat([buf, d])
      const r = readHello(buf)
      if (r === 'more') { if (buf.length > 256) { cleanup(); reject(new Error('bad hello')) } return }
      cleanup()
      if (!r) reject(new Error('not a WorldBox Studio co-op host'))
      else resolve(r)
    }
    const onClose = () => { cleanup(); reject(new Error('connection closed')) }
    const onError = (e: Error) => { cleanup(); reject(e) }
    const cleanup = () => {
      clearTimeout(timer)
      socket.off('data', onData)
      socket.off('close', onClose)
      socket.off('error', onError)
    }
    socket.on('data', onData)
    socket.on('close', onClose)
    socket.on('error', onError)
  })
}

/** Host side of the handshake on an accepted socket. */
export async function acceptSecure(socket: net.Socket, secret: Buffer, timeoutMs = 8000): Promise<SecureChannel> {
  const h = await awaitHello(socket, timeoutMs)
  if (h.version !== PROTOCOL) throw new Error(`guest speaks co-op version ${h.version}, this Studio ${PROTOCOL}`)
  const mine = crypto.randomBytes(16)
  socket.write(helloFrame(mine))
  const k = keys(secret, h.nonce, mine)
  return new SecureChannel(socket, k.h2g, k.g2h, h.rest)
}

/** Guest side: connect and handshake. Fails if the host isn't there or doesn't answer like one. */
export async function connectSecure(host: string, port: number, secret: Buffer, timeoutMs = 6000): Promise<SecureChannel> {
  const socket = await new Promise<net.Socket>((resolve, reject) => {
    const s = net.connect({ host, port })
    const timer = setTimeout(() => { s.destroy(); reject(new Error('timed out')) }, timeoutMs)
    s.once('connect', () => { clearTimeout(timer); resolve(s) })
    s.once('error', e => { clearTimeout(timer); reject(e) })
  })
  socket.setNoDelay(true)
  const mine = crypto.randomBytes(16)
  socket.write(helloFrame(mine))
  try {
    const h = await awaitHello(socket, timeoutMs)
    if (h.version !== PROTOCOL) throw new Error(`the host's Studio speaks co-op version ${h.version}, this one ${PROTOCOL}: update both`)
    const k = keys(secret, mine, h.nonce)
    return new SecureChannel(socket, k.g2h, k.h2g, h.rest)
  } catch (e) {
    socket.destroy()
    throw e
  }
}

/** Try every address in the invite at once; the first that completes the handshake wins. */
export async function connectInvite(inv: Invite, timeoutMs = 6000): Promise<{ channel: SecureChannel; addr: string }> {
  const attempts = inv.addrs.map(a => connectSecure(a, inv.port, inv.secret, timeoutMs).then(channel => ({ channel, addr: a })))
  const errors: string[] = []
  return new Promise((resolve, reject) => {
    let left = attempts.length
    let won = false
    for (const p of attempts) {
      p.then(r => {
        if (won) r.channel.close()
        else { won = true; resolve(r) }
      }, e => {
        errors.push(String((e as Error).message ?? e))
        if (--left === 0 && !won) reject(new Error(errors.join('; ')))
      })
    }
  })
}

// ---------------- map pictures ----------------

/** One layer of the world's picture (0: the map, 1: kingdom borders), RGBA, row 0 at the bottom like the game. */
export interface MapLayer { w: number; h: number; rgba: Buffer }

export interface MapBlock { x: number; y: number; w: number; h: number; rgba: Buffer }
export interface MapUpdate { layer: number; w: number; h: number; blocks: MapBlock[] }

/** Unpack a deflated block update from the game. */
export function decodeMapUpdate(deflated: Buffer): MapUpdate {
  const b = zlib.inflateRawSync(deflated, { maxOutputLength: 64 * 1024 * 1024 })
  let o = 0
  const layer = b[o]; o += 1
  const w = b.readUInt16LE(o); o += 2
  const h = b.readUInt16LE(o); o += 2
  const count = b.readUInt16LE(o); o += 2
  const blocks: MapBlock[] = []
  for (let i = 0; i < count; i++) {
    const x = b.readUInt16LE(o), y = b.readUInt16LE(o + 2), bw = b[o + 4], bh = b[o + 5]
    o += 6
    if (x + bw > w || y + bh > h || o + bw * bh * 4 > b.length) throw new Error('bad map block')
    blocks.push({ x, y, w: bw, h: bh, rgba: b.subarray(o, o + bw * bh * 4) })
    o += bw * bh * 4
  }
  return { layer, w, h, blocks }
}

/** Apply an update to the layers it names; returns it, decoded. */
export function applyDecoded(layers: (MapLayer | null)[], u: MapUpdate): MapUpdate {
  if (u.layer > 1) throw new Error('bad layer')
  let L = layers[u.layer]
  if (!L || L.w !== u.w || L.h !== u.h) L = layers[u.layer] = { w: u.w, h: u.h, rgba: Buffer.alloc(u.w * u.h * 4) }
  for (const k of u.blocks) {
    for (let y = 0; y < k.h; y++) k.rgba.copy(L.rgba, ((k.y + y) * u.w + k.x) * 4, y * k.w * 4, (y + 1) * k.w * 4)
  }
  return u
}

/** Apply a deflated block update from the game to the layers it names; returns the layer touched. */
export function applyMapUpdate(layers: (MapLayer | null)[], deflated: Buffer): number {
  return applyDecoded(layers, decodeMapUpdate(deflated)).layer
}

/** The whole layer as one update in the game's format, for a guest who just joined. */
export function encodeFullLayer(layer: number, L: MapLayer): Buffer {
  const BLOCK = 32
  const parts: Buffer[] = []
  let count = 0
  for (let by = 0; by < L.h; by += BLOCK) {
    for (let bx = 0; bx < L.w; bx += BLOCK) {
      const bw = Math.min(BLOCK, L.w - bx), bh = Math.min(BLOCK, L.h - by)
      const head = Buffer.alloc(6)
      head.writeUInt16LE(bx, 0); head.writeUInt16LE(by, 2); head[4] = bw; head[5] = bh
      parts.push(head)
      for (let y = 0; y < bh; y++) parts.push(L.rgba.subarray(((by + y) * L.w + bx) * 4, ((by + y) * L.w + bx + bw) * 4))
      count++
    }
  }
  const top = Buffer.alloc(7)
  top[0] = layer
  top.writeUInt16LE(L.w, 1); top.writeUInt16LE(L.h, 3); top.writeUInt16LE(count, 5)
  return zlib.deflateRawSync(Buffer.concat([top, ...parts]), { level: 3 })
}
