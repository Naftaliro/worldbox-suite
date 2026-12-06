import { describe, it, expect, afterEach } from 'vitest'
import net from 'net'
import zlib from 'zlib'
import crypto from 'crypto'
import {
  encodeInvite, decodeInvite, mayUse, RateLimit, cleanName, uniqueName, GUEST_COLORS, HOST_COLOR, applyMapUpdate, encodeFullLayer, connectSecure, FrameReader,
  type Catalog, type MapLayer,
} from './coopCore'
import { CoopHost, localAddresses } from './coopHost'
import { CoopGuest } from './coopGuest'

const until = async (fn: () => boolean, ms = 4000) => {
  const end = Date.now() + ms
  while (!fn()) {
    if (Date.now() > end) throw new Error('timed out waiting')
    await new Promise(r => setTimeout(r, 15))
  }
}

const catalog: Catalog = {
  brushes: [1, 2, 3],
  tabs: [{ id: 'creatures', name: 'Creatures', powers: [
    { id: 'sheep', name: 'Sheep', icon: '', hold: true, interval: 0.1, sizes: false, harm: false, kind: 'PowerSpawnActor' },
    { id: 'atomic_bomb', name: 'Atomic bomb', icon: '', hold: false, interval: 0, sizes: false, harm: true, kind: 'PowerSpawnDrops' },
  ] }],
}

/** The game's map update format: layer, size, then blocks of RGBA. */
function mapUpdate(layer: number, w: number, h: number, blocks: { x: number; y: number; w: number; h: number; fill: number[] }[]): Buffer {
  const parts: Buffer[] = []
  const top = Buffer.alloc(7)
  top[0] = layer; top.writeUInt16LE(w, 1); top.writeUInt16LE(h, 3); top.writeUInt16LE(blocks.length, 5)
  parts.push(top)
  for (const b of blocks) {
    const head = Buffer.alloc(6)
    head.writeUInt16LE(b.x, 0); head.writeUInt16LE(b.y, 2); head[4] = b.w; head[5] = b.h
    parts.push(head)
    const px = Buffer.alloc(b.w * b.h * 4)
    for (let i = 0; i < b.w * b.h; i++) px.set(b.fill, i * 4)
    parts.push(px)
  }
  return zlib.deflateRawSync(Buffer.concat(parts))
}

/** A stand-in for the game's CoopHost link: checks the token, sends the world, answers acts. */
async function fakeGame(token: string) {
  const got: Record<string, unknown>[] = []
  let sock: net.Socket | null = null
  const send = (kind: number, body: Buffer) => {
    const head = Buffer.alloc(5)
    head.writeUInt32LE(body.length + 1, 0); head[4] = kind
    sock?.write(Buffer.concat([head, body]))
  }
  const json = (m: unknown) => send(1, Buffer.from(JSON.stringify(m)))
  const server = net.createServer(s => {
    const r = new FrameReader(true)
    let authed = false
    s.on('data', d => {
      for (const f of r.push(d)) {
        const m = JSON.parse(f.subarray(1).toString())
        if (!authed) {
          if (m.t !== 'auth' || m.token !== token) { s.destroy(); return }
          authed = true
          sock = s
          continue
        }
        got.push(m)
        if (m.t === 'hello') {
          json({ t: 'hello', world: { name: 'Testland', w: 64, h: 64 }, catalog })
          send(2, mapUpdate(0, 64, 64, [{ x: 0, y: 0, w: 32, h: 32, fill: [10, 20, 30, 255] }]))
          json({ t: 'state', year: 12, units: [1, 2, 0, 0, 0], species: ['sheep'], kingdoms: [] })
        }
        if (m.t === 'act') json({ t: 'ack', gid: m.gid, seq: m.seq, ok: true })
      }
    })
  })
  await new Promise<void>(r => server.listen(0, '127.0.0.1', r))
  const port = (server.address() as net.AddressInfo).port
  return { port, got, json, send, close: () => { sock?.destroy(); server.close() } }
}

const cleanups: (() => unknown)[] = []
afterEach(async () => { for (const c of cleanups.splice(0)) await c() })

describe('invite codes', () => {
  it('round-trip the secret, port and addresses', () => {
    const secret = crypto.randomBytes(16)
    const code = encodeInvite({ secret, port: 27780, addrs: ['203.0.113.7', '100.101.102.103', '192.168.1.20', 'fe80::1'] })
    expect(code.startsWith('WBX1-')).toBe(true)
    const inv = decodeInvite(`  ${code}\n`)!
    expect(inv.port).toBe(27780)
    expect(inv.secret.equals(secret)).toBe(true)
    expect(inv.addrs).toEqual(['203.0.113.7', '100.101.102.103', '192.168.1.20', 'fe80:0:0:0:0:0:0:1'])
  })

  it('refuse codes that are not invites', () => {
    expect(decodeInvite('hello')).toBeNull()
    expect(decodeInvite('WBX1-')).toBeNull()
    expect(decodeInvite('WBX1-AAAA')).toBeNull()
  })
})

describe('rules', () => {
  it('watchers use nothing, builders nothing harmful, everything means everything', () => {
    const [sheep, bomb] = catalog.tabs[0].powers
    expect(mayUse('watch', sheep)).toBe(false)
    expect(mayUse('build', sheep)).toBe(true)
    expect(mayUse('build', bomb)).toBe(false)
    expect(mayUse('all', bomb)).toBe(true)
    expect(mayUse('all', undefined)).toBe(false)
  })

  it('rate limit allows a burst then the steady rate', () => {
    const r = new RateLimit(10, 3)
    const t = Date.now()
    expect([r.take(t), r.take(t), r.take(t), r.take(t)]).toEqual([true, true, true, false])
    expect(r.take(t + 150)).toBe(true)
  })

  it('names are cleaned', () => {
    expect(cleanName('  <b>Ana</b>\u0007 ')).toBe('bAna/b')
    expect(cleanName('')).toBe('Guest')
    expect(cleanName('x'.repeat(50)).length).toBe(24)
  })

  it("a guest can't take the host's name or colour", () => {
    expect(GUEST_COLORS).not.toContain(HOST_COLOR)
    expect(uniqueName('Sam', ['Host'])).toBe('Sam')
    expect(uniqueName('host', ['Host'])).toBe('host (2)')
    expect(uniqueName('Alex', ['Host', 'alex', 'Alex (2)'])).toBe('Alex (3)')
    expect(uniqueName('x'.repeat(24), ['Host', 'x'.repeat(24)]).length).toBe(24)
  })

  it('tailscale and home addresses are found, virtual adapters skipped', () => {
    const r = localAddresses({
      Ethernet: [{ address: '192.168.1.20', family: 'IPv4', internal: false } as os.NetworkInterfaceInfo],
      Tailscale: [{ address: '100.88.1.2', family: 'IPv4', internal: false } as os.NetworkInterfaceInfo],
      'vEthernet (WSL)': [{ address: '172.20.0.1', family: 'IPv4', internal: false } as os.NetworkInterfaceInfo],
      lo: [{ address: '127.0.0.1', family: 'IPv4', internal: true } as os.NetworkInterfaceInfo],
    })
    expect(r).toEqual({ tailscale: ['100.88.1.2'], lan: ['192.168.1.20'] })
  })
})

describe('map pictures', () => {
  it('apply block updates and re-encode the whole layer', () => {
    const layers: (MapLayer | null)[] = [null, null]
    expect(applyMapUpdate(layers, mapUpdate(1, 40, 40, [{ x: 32, y: 32, w: 8, h: 8, fill: [1, 2, 3, 4] }]))).toBe(1)
    const L = layers[1]!
    expect(L.w).toBe(40)
    const at = (x: number, y: number) => [...L.rgba.subarray((y * 40 + x) * 4, (y * 40 + x) * 4 + 4)]
    expect(at(35, 39)).toEqual([1, 2, 3, 4])
    expect(at(0, 0)).toEqual([0, 0, 0, 0])
    const copy: (MapLayer | null)[] = [null, null]
    applyMapUpdate(copy, encodeFullLayer(1, L))
    expect(copy[1]!.rgba.equals(L.rgba)).toBe(true)
  })
})

describe('host and guests', () => {
  async function setup() {
    const token = 'a'.repeat(64)
    const game = await fakeGame(token)
    const host = new CoopHost({ port: 0, bindAddress: '127.0.0.1' })
    cleanups.push(() => host.stop(), () => host.bridge.close(), () => game.close())
    expect(await host.bridge.connect({ port: game.port, token })).toBe(true)
    await until(() => host.getCatalog() !== null)
    // port 0: let the OS pick, then read it back from the server
    const st = await host.start({ port: await freePort() })
    expect(st.hosting).toBe(true)
    return { host, game, invite: st.invite! }
  }

  it('a guest joins with the invite, gets the world, and uses an allowed power', async () => {
    const { host, game, invite } = await setup()
    const guest = new CoopGuest()
    cleanups.push(() => guest.leave())
    const s = await guest.join(invite, 'Ana')
    expect(s.state).toBe('joined')
    expect(s.you?.level).toBe('build')
    await until(() => guest.catalog !== null && guest.layers[0] !== null && guest.state !== null)
    expect(guest.status.world?.name).toBe('Testland')
    expect([...guest.layers[0]!.rgba.subarray(0, 4)]).toEqual([10, 20, 30, 255])
    expect(host.getStatus().guests.map(g => g.name)).toEqual(['Ana'])

    const acks: Record<string, unknown>[] = []
    guest.on('ack', a => acks.push(a))
    const seq = guest.act('sheep', 5, 6, 2, true)
    await until(() => acks.length === 1)
    expect(acks[0]).toMatchObject({ seq, ok: true })
    expect(game.got.find(m => m.t === 'act')).toMatchObject({ power: 'sheep', x: 5, y: 6, size: 2, guest: 'Ana' })

    // a harmful power needs "everything"
    guest.act('atomic_bomb', 5, 6, 1, true)
    await until(() => acks.length === 2)
    expect(acks[1]).toMatchObject({ ok: false })
    expect(game.got.filter(m => m.t === 'act')).toHaveLength(1)

    host.setLevel(host.getStatus().guests[0].id, 'all')
    await until(() => guest.status.you?.level === 'all')
    guest.act('atomic_bomb', 5, 6, 1, true)
    await until(() => acks.length === 3)
    expect(acks[2]).toMatchObject({ ok: true })
  })

  it('map changes reach guests, and a guest joining later gets the whole picture', async () => {
    const { game, invite } = await setup()
    const a = new CoopGuest()
    cleanups.push(() => a.leave())
    await a.join(invite, 'A')
    await until(() => a.layers[0] !== null)
    game.send(2, mapUpdate(0, 64, 64, [{ x: 32, y: 32, w: 32, h: 32, fill: [200, 0, 0, 255] }]))
    const px = (L: MapLayer) => [...L.rgba.subarray((40 * 64 + 40) * 4, (40 * 64 + 40) * 4 + 4)]
    await until(() => px(a.layers[0]!)[0] === 200)
    const b = new CoopGuest()
    cleanups.push(() => b.leave())
    await b.join(invite, 'B')
    await until(() => b.layers[0] !== null)
    expect(px(b.layers[0]!)).toEqual([200, 0, 0, 255])
    expect([...b.layers[0]!.rgba.subarray(0, 4)]).toEqual([10, 20, 30, 255])
  })

  it('a wrong secret gets nowhere, and a new invite shuts out the old code', async () => {
    const { host, invite } = await setup()
    const inv = decodeInvite(invite)!
    const wrong = encodeInvite({ ...inv, secret: crypto.randomBytes(16) })
    const g = new CoopGuest()
    cleanups.push(() => g.leave())
    expect((await g.join(wrong, 'Mallory')).state).not.toBe('joined')
    expect(host.getStatus().guests).toHaveLength(0)

    const ok = new CoopGuest()
    cleanups.push(() => ok.leave())
    expect((await ok.join(invite, 'Ana')).state).toBe('joined')
    host.newInvite()
    const late = new CoopGuest()
    cleanups.push(() => late.leave())
    expect((await late.join(invite, 'Late')).state).not.toBe('joined')
    // the guest already in stays
    expect(host.getStatus().guests.map(x => x.name)).toEqual(['Ana'])
  })

  it('a raw connection without the handshake is dropped', async () => {
    const { host, invite } = await setup()
    const inv = decodeInvite(invite)!
    const s = net.connect({ host: '127.0.0.1', port: inv.port })
    cleanups.push(() => s.destroy())
    await new Promise(r => s.once('connect', r))
    s.write('GET / HTTP/1.1\r\n\r\n')
    await new Promise(r => s.once('close', r))
    expect(host.getStatus().guests).toHaveLength(0)
    // and the right secret but no join message never becomes a guest either
    const ch = await connectSecure('127.0.0.1', inv.port, inv.secret)
    cleanups.push(() => ch.close())
    await new Promise(r => setTimeout(r, 100))
    expect(host.getStatus().guests).toHaveLength(0)
  })

  it('kicking a guest closes their connection and tells them why', async () => {
    const { host, invite } = await setup()
    const g = new CoopGuest()
    cleanups.push(() => g.leave())
    await g.join(invite, 'Ana')
    host.kick(host.getStatus().guests[0].id)
    await until(() => g.status.state === 'left')
    expect(g.status.message).toMatch(/removed/)
    expect(host.getStatus().guests).toHaveLength(0)
  })

  it('chat goes to everyone, and the game gets a log line', async () => {
    const { host, game, invite } = await setup()
    const a = new CoopGuest(), b = new CoopGuest()
    cleanups.push(() => a.leave(), () => b.leave())
    await a.join(invite, 'A')
    await b.join(invite, 'B')
    const heard: Record<string, unknown>[] = []
    b.on('chat', m => heard.push(m))
    const hostHeard: unknown[] = []
    host.on('chat', m => hostHeard.push(m))
    a.chat('hello there')
    await until(() => heard.some(m => m.text === 'hello there'))
    expect(hostHeard.some(m => (m as { text: string }).text === 'hello there')).toBe(true)
    await until(() => game.got.some(m => m.t === 'log' && String(m.text).includes('hello there')))
  })

  it('the game asking to start hosting starts it', async () => {
    const token = 'b'.repeat(64)
    const game = await fakeGame(token)
    const host = new CoopHost({ port: await freePort(), bindAddress: '127.0.0.1' })
    cleanups.push(() => host.stop(), () => host.bridge.close(), () => game.close())
    await host.bridge.connect({ port: game.port, token })
    await until(() => game.got.some(m => m.t === 'hello'))
    game.json({ t: 'startHosting' })
    await until(() => host.getStatus().hosting)
    await until(() => game.got.some(m => m.t === 'hosting' && m.on === true))
  })
})

async function freePort(): Promise<number> {
  const s = net.createServer()
  await new Promise<void>(r => s.listen(0, '127.0.0.1', r))
  const p = (s.address() as net.AddressInfo).port
  await new Promise(r => s.close(r))
  return p
}

import type os from 'os'
