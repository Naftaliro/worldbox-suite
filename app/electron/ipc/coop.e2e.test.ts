/**
 * Co-op against the real game: run while WorldBox runs with CoopHost (the Balance Lab starts it).
 *   COOP_E2E=<the game's mods_config folder> COOP_OUT=<folder for the guest's map picture> npx vitest run electron/ipc/coop.e2e.test.ts
 * A host and a guest made from Studio's own co-op code: the guest joins, gets the game's powers and
 * picture, spawns creatures and paints mountains in the real game, and is refused a bomb.
 */
import { describe, it, expect } from 'vitest'
import path from 'path'
import zlib from 'zlib'
import { promises as fs, statSync } from 'fs'
import { CoopHost, readBridgeInfo } from './coopHost'
import { CoopGuest } from './coopGuest'
import type { MapLayer } from './coopCore'

const DIR = process.env.COOP_E2E
const until = async (what: string, fn: () => boolean, ms = 60000) => {
  const end = Date.now() + ms
  while (!fn()) {
    if (Date.now() > end) throw new Error(`timed out: ${what}`)
    await new Promise(r => setTimeout(r, 100))
  }
}

/** A PNG of a layer, flipped so north is up (the game's row 0 is the bottom). */
function png(L: MapLayer): Buffer {
  const crcTable = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0 })
  const crc = (b: Buffer) => { let c = 0xffffffff; for (const x of b) c = crcTable[(c ^ x) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0 }
  const chunk = (type: string, data: Buffer) => {
    const t = Buffer.concat([Buffer.from(type), data])
    const len = Buffer.alloc(4); len.writeUInt32BE(data.length)
    const c = Buffer.alloc(4); c.writeUInt32BE(crc(t))
    return Buffer.concat([len, t, c])
  }
  const ihdr = Buffer.alloc(13)
  ihdr.writeUInt32BE(L.w, 0); ihdr.writeUInt32BE(L.h, 4); ihdr[8] = 8; ihdr[9] = 6
  const rows: Buffer[] = []
  for (let y = L.h - 1; y >= 0; y--) rows.push(Buffer.from([0]), L.rgba.subarray(y * L.w * 4, (y + 1) * L.w * 4))
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(Buffer.concat(rows))), chunk('IEND', Buffer.alloc(0))])
}

describe.runIf(!!DIR)('co-op with the real game', () => {
  it('a guest joins, sees the world and changes it', { timeout: 300000 }, async () => {
    const file = path.join(DIR!, 'DEV_3HZ_WORLDBOX_COOPHOST', 'coop_bridge.json')
    // the file of a game that's running now (its process is alive)
    let info = null as Awaited<ReturnType<typeof readBridgeInfo>>
    await until('a running game coop_bridge.json', () => {
      try { statSync(file) } catch { return false }
      void readBridgeInfo(file).then(i => {
        if (!i?.pid) return
        try { process.kill(i.pid, 0); info = i } catch { info = null }
      })
      return !!info
    }, 240000)
    const host = new CoopHost({ port: 27791, bindAddress: '127.0.0.1', hostName: () => 'LabHost' })
    const guest = new CoopGuest()
    try {
      await until('the link to the game', () => { void host.bridge.connect(info!); return host.bridge.connected }, 30000)
      await until('the power list', () => host.getCatalog() !== null, 60000)
      const st = await host.start({ port: 27791, defaultLevel: 'build' })
      expect(st.hosting).toBe(true)

      const joined = await guest.join(st.invite!, 'LabGuest')
      expect(joined.state).toBe('joined')
      // the lab's world, not the title screen's (a few creatures, no kingdoms)
      await until('the guest getting the loaded world', () => !!guest.catalog && !!guest.layers[0] && ((guest.state as { kingdoms?: unknown[] } | null)?.kingdoms?.length ?? 0) > 0, 180000)

      const cat = guest.catalog!
      const all = cat.tabs.flatMap(t => t.powers)
      console.log(`tabs: ${cat.tabs.map(t => `${t.name} (${t.powers.length})`).join(', ')}; brushes ${cat.brushes.join(',')}`)
      console.log(`powers with icons: ${all.filter(p => p.icon).length} of ${all.length}; harmful: ${all.filter(p => p.harm).map(p => p.id).join(' ')}`)
      expect(all.length).toBeGreaterThan(30)
      console.log(`with icon: ${all.filter(p => p.icon).slice(0, 12).map(p => p.id).join(' ')}`)
      console.log(`no icon: ${all.filter(p => !p.icon).slice(0, 25).map(p => p.id).join(' ')}`)
      if (!process.env.COOP_SOFT_ICONS) expect(all.filter(p => p.icon).length).toBeGreaterThan(all.length * 0.8)

      const L = guest.layers[0]!
      console.log(`map ${L.w}x${L.h}, borders ${guest.layers[1] ? `${guest.layers[1].w}x${guest.layers[1].h}` : 'none'}`)
      const s = guest.state as { units: number[]; cities: [string, number, number, number, number][]; kingdoms: unknown[]; year: number; population: number }
      console.log(`state: year ${s.year}, ${s.population} alive, ${s.units.length / 5} units sent, ${s.kingdoms.length} kingdoms, ${s.cities.length} cities`)
      expect(s.units.length / 5).toBeGreaterThan(100)

      const out = process.env.COOP_OUT
      if (out) await fs.writeFile(path.join(out, 'coop-guest-map.png'), png(L))
      if (out) await fs.writeFile(path.join(out, 'coop-catalog.json'), JSON.stringify(guest.catalog))
      if (out) await fs.writeFile(path.join(out, 'coop-state.json'), JSON.stringify(guest.state))
      if (out && guest.layers[1]) await fs.writeFile(path.join(out, 'coop-guest-borders.png'), png(guest.layers[1]))

      const acks: Record<string, unknown>[] = []
      guest.on('ack', a => acks.push(a))
      const [, cx, cy] = s.cities[0]

      // creatures
      const sheep = all.find(p => p.id === 'sheep') ?? all.find(p => p.kind === 'PowerSpawnActor' && !p.harm)!
      const seq1 = guest.act(sheep.id, cx, cy, 1, true)
      await until('the spawn being carried out', () => acks.some(a => a.seq === seq1))
      console.log('spawn', sheep.id, JSON.stringify(acks.find(a => a.seq === seq1)))
      expect(acks.find(a => a.seq === seq1)?.ok).toBe(true)

      // terrain: paint mountains a little away from the city, and see the picture change
      const mountains = all.find(p => p.id === 'tile_mountains') ?? all.find(p => p.id.startsWith('tile_') && !p.harm)!
      const tx = Math.min(L.w - 6, cx + 4), ty = Math.min(L.h - 6, cy + 4)
      const before = Buffer.from(L.rgba.subarray((ty * L.w + tx) * 4, (ty * L.w + tx) * 4 + 4))
      const seq2 = guest.act(mountains.id, tx, ty, 3, true)
      await until('the terrain being painted', () => acks.some(a => a.seq === seq2))
      console.log('paint', mountains.id, JSON.stringify(acks.find(a => a.seq === seq2)))
      expect(acks.find(a => a.seq === seq2)?.ok).toBe(true)
      await until('the picture showing it', () => !Buffer.from(guest.layers[0]!.rgba.subarray((ty * L.w + tx) * 4, (ty * L.w + tx) * 4 + 4)).equals(before), 15000)

      // a bomb is refused at "build"
      const bomb = all.find(p => p.harm)!
      const seq3 = guest.act(bomb.id, cx, cy, 1, true)
      await until('the bomb being refused', () => acks.some(a => a.seq === seq3))
      expect(acks.find(a => a.seq === seq3)?.ok).toBe(false)

      if (out) await fs.writeFile(path.join(out, 'coop-guest-map-after.png'), png(guest.layers[0]!))
    } finally {
      guest.leave()
      await host.stop()
      host.bridge.close()
    }
  })
})
