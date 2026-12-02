/**
 * Joining a friend's world from Studio: connect with their invite code, keep a copy of the world's
 * picture and state, and send god powers, the cursor and chat. Pure Node (tests drive it directly).
 */
import { EventEmitter } from 'events'
import {
  applyDecoded, decodeMapUpdate, connectInvite, decodeInvite, KIND_MAP, parsePayload,
  type Catalog, type GuestLevel, type MapLayer, type SecureChannel,
} from './coopCore'

export interface GuestStatus {
  state: 'idle' | 'connecting' | 'joined' | 'left'
  host: string
  addr: string
  you: { id: string; name: string; color: string; level: GuestLevel } | null
  world: { name: string; w: number; h: number } | null
  message: string | null
}

export class CoopGuest extends EventEmitter {
  private ch: SecureChannel | null = null
  private seq = 0
  readonly layers: (MapLayer | null)[] = [null, null]
  catalog: Catalog | null = null
  state: Record<string, unknown> | null = null
  status: GuestStatus = { state: 'idle', host: '', addr: '', you: null, world: null, message: null }

  private set(p: Partial<GuestStatus>) {
    this.status = { ...this.status, ...p }
    this.emit('status', this.status)
  }

  async join(code: string, name: string): Promise<GuestStatus> {
    if (this.ch) this.leave()
    const inv = decodeInvite(code)
    if (!inv) { this.set({ state: 'idle', message: 'That doesn’t look like an invite code. It starts with WBX1-.' }); return this.status }
    this.set({ state: 'connecting', message: null, you: null, world: null })
    try {
      const { channel, addr } = await connectInvite(inv)
      this.ch = channel
      this.set({ addr })
      channel.on('message', (kind: number, data: Buffer) => this.onMessage(kind, data))
      channel.on('close', () => {
        if (this.ch !== channel) return
        this.ch = null
        this.set({ state: 'left', message: this.status.message ?? 'The connection to the host was lost.' })
      })
      channel.sendJson({ t: 'join', name })
      // the host answers with a welcome; a wrong code closes the connection instead
      await new Promise<void>((resolve, reject) => {
        const t = setTimeout(() => reject(new Error('The host didn’t answer. Check the invite code is the latest one.')), 8000)
        const ok = (s: GuestStatus) => { if (s.state === 'joined') { clearTimeout(t); this.off('status', ok); resolve() } else if (s.state === 'left') { clearTimeout(t); this.off('status', ok); reject(new Error(s.message ?? 'The host closed the connection: the invite code may be old.')) } }
        this.on('status', ok)
      })
    } catch (e) {
      this.ch?.close()
      this.ch = null
      this.set({ state: 'idle', message: friendly((e as Error).message) })
    }
    return this.status
  }

  leave() {
    const ch = this.ch
    this.ch = null
    ch?.close()
    this.layers[0] = this.layers[1] = null
    this.catalog = null
    this.state = null
    this.set({ state: 'idle', you: null, world: null, message: null })
  }

  /** Use a power on a tile; `first` marks the start of a stroke (the host's feed shows only those). */
  act(power: string, x: number, y: number, size: number, first: boolean): number {
    const seq = ++this.seq
    this.ch?.sendJson({ t: 'act', seq, power, x, y, size, first })
    return seq
  }

  cursor(x: number, y: number) { this.ch?.sendJson({ t: 'cursor', x, y }) }
  pause(on: boolean) { this.ch?.sendJson({ t: 'pause', on }) }
  chat(text: string) { this.ch?.sendJson({ t: 'chat', text }) }

  private onMessage(kind: number, data: Buffer) {
    if (kind === KIND_MAP) {
      try {
        this.emit('map', applyDecoded(this.layers, decodeMapUpdate(data)))
      } catch { this.ch?.sendJson({ t: 'resync' }) }
      return
    }
    let m: Record<string, unknown>
    try { m = parsePayload(kind, data) as Record<string, unknown> } catch { return }
    if (!m) return
    switch (m.t) {
      case 'welcome':
        this.set({ state: 'joined', host: String(m.host ?? 'Host'), you: { id: String(m.id), name: String(m.name), color: String(m.color), level: m.level as GuestLevel } })
        return
      case 'hello':
        this.catalog = (m.catalog as Catalog) ?? null
        this.set({ world: (m.world as GuestStatus['world']) ?? null })
        this.emit('hello', this.catalog)
        return
      case 'state':
        this.state = m
        this.emit('state', m)
        return
      case 'level':
        if (this.status.you) this.set({ you: { ...this.status.you, level: m.level as GuestLevel } })
        return
      case 'bye':
        this.status.message = String(m.reason ?? 'The host closed the connection.')
        return
      case 'ack':
      case 'chat':
      case 'cursors':
        this.emit(m.t, m)
        return
    }
  }
}

function friendly(msg: string): string {
  if (/ECONNREFUSED|ETIMEDOUT|EHOSTUNREACH|ENETUNREACH|timed out/i.test(msg)) {
    return 'Couldn’t reach the host. Check they’re hosting, that the code is their latest, and that you’re on the same network or Tailscale (or they turned on “Let friends join over the internet”).'
  }
  return msg
}
